import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { keyAction, KEY_LEGEND } from "../src/keys.ts";
import { MAX_TRAIL_STEPS, parseRoster, type TrailStep } from "../src/roster.ts";
import { formatAgo, TIME } from "../src/time.ts";
import { MAP_TRAIL_STEPS, mapTrailRows, trailRows } from "../src/trail.ts";

const NOW = Date.parse("2026-12-09T15:04:05Z");
const mockText = readFileSync(new URL("../mock/roster.json", import.meta.url), "utf8");

const ago = (ms: number): string => new Date(NOW - ms).toISOString();
const step = (msAgo: number, text: string): TrailStep => ({ at: ago(msAgo), text });

function rosterWith(trail: unknown): string {
  const session: Record<string, unknown> = {
    id: "s",
    agent: "claude",
    title: "t",
    cwd: "/x",
    project: "p",
    state: "working",
    state_since: ago(TIME.MINUTE),
    last_activity_at: ago(0),
    pulse: [],
  };
  if (trail !== undefined) session.trail = trail;
  return JSON.stringify({ generated_at: ago(0), sessions: [session] });
}

const parsedTrail = (trail: unknown): TrailStep[] | undefined => parseRoster(rosterWith(trail))?.sessions[0]?.trail;

describe("trail on the wire", () => {
  it("reads the mock's trails, oldest first, never more than the cap", () => {
    const roster = parseRoster(mockText);
    assert.ok(roster);
    const first = roster.sessions[0];
    assert.equal(first?.trail.length, 5);
    assert.deepEqual(first?.trail.at(-1), { at: "2026-12-09T15:04:03Z", text: "Bash: dotnet build.cs test" });
    assert.ok(roster.sessions.some((s) => s.trail.length === 0));
    assert.ok(roster.sessions.every((s) => s.trail.length <= MAX_TRAIL_STEPS));
  });

  it("is an empty list when an older server sends none", () => {
    assert.deepEqual(parsedTrail(undefined), []);
    assert.deepEqual(parsedTrail(null), []);
    assert.deepEqual(parsedTrail("Bash: ls"), []);
  });

  it("drops malformed steps and keeps the good ones in order", () => {
    const good = step(TIME.MINUTE, "Bash: pnpm test");
    const later = step(TIME.SECOND, "Edit: src/retry.ts");
    const trail = parsedTrail([null, 7, { at: good.at }, { text: "no time" }, { at: "soon", text: "bad time" }, { at: good.at, text: "  " }, good, { at: 5, text: "x" }, { ...later, extra: true }]);
    assert.deepEqual(trail, [good, later]);
  });

  it("keeps the newest steps when a server sends more than the cap", () => {
    const many = Array.from({ length: MAX_TRAIL_STEPS + 3 }, (_, i) => step((20 - i) * TIME.SECOND, `Bash: step ${i}`));
    const trail = parsedTrail(many);
    assert.equal(MAX_TRAIL_STEPS, 8);
    assert.equal(trail?.length, MAX_TRAIL_STEPS);
    assert.equal(trail?.[0]?.text, "Bash: step 3");
    assert.equal(trail?.at(-1)?.text, "Bash: step 10");
  });
});

describe("formatAgo", () => {
  it("reads as an age that ticks", () => {
    assert.equal(formatAgo(0), "just now");
    assert.equal(formatAgo(4 * TIME.SECOND + 999), "just now");
    assert.equal(formatAgo(5 * TIME.SECOND), "5s ago");
    assert.equal(formatAgo(59 * TIME.SECOND), "59s ago");
    assert.equal(formatAgo(TIME.MINUTE), "1m ago");
    assert.equal(formatAgo(2 * TIME.MINUTE + 40 * TIME.SECOND), "2m ago");
    assert.equal(formatAgo(59 * TIME.MINUTE + 59 * TIME.SECOND), "59m ago");
    assert.equal(formatAgo(TIME.HOUR), "1h ago");
    assert.equal(formatAgo(23 * TIME.HOUR + 59 * TIME.MINUTE), "23h ago");
    assert.equal(formatAgo(3 * TIME.DAY + TIME.HOUR), "3d ago");
  });

  it("never goes negative on clock skew", () => {
    assert.equal(formatAgo(-5000), "just now");
  });
});

describe("trail rows", () => {
  const trail = [step(6 * TIME.MINUTE, "Read: docs/specs/cli.md"), step(3 * TIME.MINUTE, "Edit: src/retry.ts"), step(40 * TIME.SECOND, "Bash: dotnet test")];

  it("lists the newest step first, each with its age", () => {
    const rows = trailRows({ state: "idle", activity: null, trail }, NOW);
    assert.deepEqual(
      rows.map((r) => [r.text, r.age]),
      [
        ["Bash: dotnet test", "40s ago"],
        ["Edit: src/retry.ts", "3m ago"],
        ["Read: docs/specs/cli.md", "6m ago"],
      ],
    );
    assert.equal(rows[0]?.at, trail[2]?.at);
  });

  it("marks the newest step live only while the session is working on it", () => {
    const working = trailRows({ state: "working", activity: "Bash: dotnet test", trail }, NOW);
    assert.deepEqual(working.map((r) => r.live), [true, false, false]);
    for (const state of ["idle", "needs_you"] as const) {
      assert.ok(trailRows({ state, activity: "Bash: dotnet test", trail }, NOW).every((r) => !r.live));
    }
  });

  it("has no live step when the session has moved on from its newest one", () => {
    assert.ok(trailRows({ state: "working", activity: null, trail }, NOW).every((r) => !r.live));
    assert.ok(trailRows({ state: "working", activity: "Grep: retry", trail }, NOW).every((r) => !r.live));
  });

  it("keeps a stuck step live and lets its age say so", () => {
    const stuck = trailRows({ state: "working", activity: "Bash: dotnet test", trail: [step(7 * TIME.MINUTE, "Bash: dotnet test")] }, NOW);
    assert.deepEqual(stuck, [{ at: ago(7 * TIME.MINUTE), text: "Bash: dotnet test", age: "7m ago", live: true }]);
  });

  it("is empty for an empty trail", () => {
    assert.deepEqual(trailRows({ state: "working", activity: "Bash: ls", trail: [] }, NOW), []);
    assert.deepEqual(mapTrailRows({ state: "working", activity: "Bash: ls", trail: [] }, NOW), []);
  });

  it("gives the map the last three, newest first", () => {
    const long = [step(9 * TIME.MINUTE, "Grep: backoff"), ...trail];
    const rows = mapTrailRows({ state: "working", activity: "Bash: dotnet test", trail: long }, NOW);
    assert.equal(MAP_TRAIL_STEPS, 3);
    assert.deepEqual(rows.map((r) => r.text), ["Bash: dotnet test", "Edit: src/retry.ts", "Read: docs/specs/cli.md"]);
    assert.equal(rows[0]?.live, true);
  });
});

describe("the trail key", () => {
  const press = (key: string, mods: Partial<{ ctrlKey: boolean; metaKey: boolean; altKey: boolean }> = {}) => ({ key, ctrlKey: false, metaKey: false, altKey: false, ...mods });

  it("maps . to the trail toggle", () => {
    assert.equal(keyAction(press("."), false), "trail");
  });

  it("stays out of text fields and modifier chords", () => {
    assert.equal(keyAction(press("."), true), null);
    assert.equal(keyAction(press(".", { ctrlKey: true }), false), null);
    assert.equal(keyAction(press(".", { metaKey: true }), false), null);
    assert.equal(keyAction(press(".", { altKey: true }), false), null);
  });

  it("leaves the existing keys alone", () => {
    assert.equal(keyAction(press("c"), false), "copy");
    assert.equal(keyAction(press("j"), false), "next");
    assert.equal(keyAction(press("?"), false), "legend");
  });

  it("is in the legend", () => {
    assert.ok(KEY_LEGEND.some((row) => row.keys.includes(".") && /trail/.test(row.does)));
  });
});
