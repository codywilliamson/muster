import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { listChildren, MAX_FINISHED_NODES, MAX_LIVE_NODES } from "../src/child-list.ts";
import { deriveClusters, isNestedWorktree, normalizePath } from "../src/clusters.ts";
import { busiestColumn, PULSE_MINUTES, stackPulses } from "../src/fleet.ts";
import { layoutCluster, sessionsPerRow } from "../src/map-layout.ts";
import { parseRoster, type Child, type Session } from "../src/roster.ts";
import { hashForView, viewFromHash } from "../src/view.ts";

const NOW = Date.parse("2026-12-09T15:04:05Z");
const minutesAgo = (m: number): string => new Date(NOW - m * 60_000).toISOString();

function session(overrides: Partial<Session>): Session {
  return {
    id: "s",
    agent: "claude",
    title: "t",
    cwd: "/x",
    project: "x",
    branch: null,
    model: null,
    state: "working",
    state_since: minutesAgo(1),
    started_at: minutesAgo(60),
    last_activity_at: minutesAgo(0),
    activity: null,
    context_tokens: null,
    context_window: null,
    subagents: 0,
    pid: null,
    entrypoint: null,
    resume_command: null,
    stale: false,
    pulse: [],
    children: [],
    trail: [],
    ...overrides,
  };
}

function child(id: string, state: Child["state"], startedMin: number): Child {
  return { id, title: id, state, activity: null, started_at: minutesAgo(startedMin) };
}

const fleet: Session[] = [
  session({ id: "orch", cwd: "/src/atlas", project: "atlas", children: [child("a", "working", 3), child("b", "idle", 9)] }),
  session({ id: "pair", agent: "codex", cwd: "/src/atlas", project: "atlas", started_at: minutesAgo(30) }),
  session({ id: "tree", cwd: "/wt/atlas", project: "atlas", started_at: minutesAgo(10) }),
  session({ id: "nested", cwd: "/src/atlas/.worktrees/search", project: "search" }),
  session({ id: "solo", agent: "opencode", cwd: "/src/beacon", project: "beacon" }),
  session({ id: "win", cwd: "C:\\Users\\dev\\Ledger\\", project: "Ledger" }),
  session({ id: "win2", agent: "codex", cwd: "c:/users/dev/ledger", project: "ledger" }),
];

describe("wire children", () => {
  it("treats a missing children field as empty and drops malformed children", () => {
    const base = { id: "1", agent: "claude", state: "idle", project: "p", state_since: minutesAgo(1), pulse: [] };
    const roster = parseRoster(
      JSON.stringify({
        generated_at: minutesAgo(0),
        sessions: [base, { ...base, id: "2", children: [{ id: "c", title: "x", state: "working" }, { id: 3 }] }],
      }),
    );
    assert.deepEqual(roster?.sessions[0]?.children, []);
    assert.deepEqual(roster?.sessions[1]?.children, [{ id: "c", title: "x", state: "working", activity: null, started_at: null }]);
  });

  it("reads the mock roster's children", () => {
    const mock = parseRoster(readFileSync(new URL("../mock/roster.json", import.meta.url), "utf8"));
    assert.equal(mock?.sessions[0]?.children.length, 3);
  });
});

describe("clusters", () => {
  it("normalizes windows paths and spots nested worktrees", () => {
    assert.equal(normalizePath("C:\\Users\\dev\\Ledger\\"), "c:/users/dev/ledger");
    assert.equal(normalizePath("/home/Dev/src/"), "/home/Dev/src");
    assert.ok(isNestedWorktree("/src/atlas", "/src/atlas/.worktrees/search"));
    assert.ok(!isNestedWorktree("/src/atlas", "/src/atlas-admin"));
    assert.ok(!isNestedWorktree("/src", "/src/atlas"));
  });

  it("joins same workspace, same project and nested worktrees; leaves the rest alone", () => {
    const clusters = deriveClusters(fleet);
    assert.deepEqual(
      clusters.map((c) => [c.name, c.sessions.map((s) => s.id)]),
      [
        ["atlas", ["orch", "pair", "nested", "tree"]],
        ["beacon", ["solo"]],
        ["Ledger", ["win", "win2"]],
      ],
    );
    const atlas = clusters[0]!;
    assert.deepEqual(
      atlas.workspaces.map((w) => [w.key, w.sessions.length]),
      [
        ["/src/atlas", 2],
        ["/src/atlas/.worktrees/search", 1],
        ["/wt/atlas", 1],
      ],
    );
  });

  it("gives the same clusters whatever order the sessions arrive in", () => {
    const shape = (list: Session[]): string => JSON.stringify(deriveClusters(list).map((c) => [c.key, c.sessions.map((s) => s.id)]));
    assert.equal(shape([...fleet].reverse()), shape(fleet));
  });

  it("does not move a cluster when a session changes state", () => {
    const before = deriveClusters(fleet).map((c) => c.key);
    const after = deriveClusters(fleet.map((s) => (s.id === "solo" ? { ...s, state: "needs_you" as const } : s))).map((c) => c.key);
    assert.deepEqual(after, before);
  });
});

describe("children list", () => {
  it("shows live children in start order, then only the latest finished, and folds the rest", () => {
    // 17 children, 3 live: like a real long-running orchestrator
    const many = Array.from({ length: 17 }, (_, i) => child(`c${i}`, i % 6 === 0 ? "working" : "idle", 40 - i));
    const { shown, hidden, foldLabel } = listChildren(many);
    assert.deepEqual(shown.map((c) => c.id), ["c0", "c6", "c12", "c16", "c15"]);
    assert.equal(shown.length, 3 + MAX_FINISHED_NODES);
    assert.equal(hidden.length, 17 - shown.length);
    assert.equal(foldLabel, `+${hidden.length} finished`);
  });

  it("says more instead of finished when live children are folded too", () => {
    const busy = Array.from({ length: MAX_LIVE_NODES + 2 }, (_, i) => child(`w${i}`, "working", 10 - i));
    const list = listChildren(busy);
    assert.equal(list.shown.length, MAX_LIVE_NODES);
    assert.equal(list.foldLabel, "+2 more");
  });

  it("makes no fold line when everything fits", () => {
    assert.equal(listChildren([child("a", "needs_you", 1), child("b", "idle", 2)]).foldLabel, "");
  });
});

describe("map layout", () => {
  const atlas = (): ReturnType<typeof deriveClusters>[number] => deriveClusters(fleet)[0]!;

  it("is identical for the same roster", () => {
    assert.deepEqual(layoutCluster(atlas(), 3), layoutCluster(atlas(), 3));
  });

  it("does not move anything when a field that is not structure changes", () => {
    const before = layoutCluster(atlas(), 3);
    const changed = fleet.map((s) =>
      s.id === "pair" ? { ...s, state: "needs_you" as const, activity: "Bash: pnpm test", context_tokens: 9000 } : s,
    );
    assert.deepEqual(layoutCluster(deriveClusters(changed)[0]!, 3), before);
  });

  it("moves only what sits below a newly started child", () => {
    const before = layoutCluster(atlas(), 4);
    const grown = fleet.map((s) => (s.id === "orch" ? { ...s, children: [...s.children, child("c", "working", 1)] } : s));
    const after = layoutCluster(deriveClusters(grown)[0]!, 4);
    assert.deepEqual(
      after.sessions.map((p) => [p.x, p.y]),
      before.sessions.map((p) => [p.x, p.y]),
    );
    assert.ok(after.height > before.height);
  });

  it("wraps sessions into rows and lanes shared folders", () => {
    const one = layoutCluster(atlas(), 1);
    assert.equal(new Set(one.sessions.map((p) => p.x)).size, 1);
    assert.ok(one.sessions.every((p, i, all) => i === 0 || p.y > all[i - 1]!.y));
    const wide = layoutCluster(atlas(), 4);
    assert.equal(wide.lanes.length, 1, "orch and pair share /src/atlas");
  });

  it("draws a lone session with no links", () => {
    const solo = layoutCluster(deriveClusters(fleet)[1]!, 4);
    assert.equal(solo.links, "");
    assert.equal(solo.childLinks, "");
    assert.equal(solo.sessions.length, 1);
  });

  it("fits one column at phone width and several on a wide screen", () => {
    assert.equal(sessionsPerRow(366), 1);
    assert.ok(sessionsPerRow(1880) >= 6);
  });
});

describe("fleet activity band", () => {
  it("stacks pulses per agent per minute, aligned to now", () => {
    const stack = stackPulses([
      session({ agent: "claude", pulse: [1, 2, 3] }),
      session({ agent: "codex", pulse: new Array(PULSE_MINUTES).fill(1) }),
      session({ agent: "mystery", pulse: [5] }),
    ]);
    assert.equal(stack.columns.length, PULSE_MINUTES);
    const last = stack.columns.at(-1)!;
    assert.equal(last.minutesAgo, 0);
    assert.deepEqual(last.parts, [
      { series: "claude", value: 3 },
      { series: "codex", value: 1 },
      { series: "other", value: 5 },
    ]);
    assert.equal(stack.columns[0]!.total, 1);
    assert.deepEqual(stack.series, ["claude", "codex", "other"]);
    assert.equal(stack.peak, 9);
    assert.equal(stack.total, 1 + 2 + 3 + PULSE_MINUTES + 5);
  });

  it("ignores negative and garbage values and finds the latest busiest minute", () => {
    const stack = stackPulses([session({ pulse: [4, -2, Number.NaN, 4, 0] })]);
    assert.equal(stack.total, 8);
    assert.equal(busiestColumn(stack)?.minutesAgo, 1);
    assert.equal(busiestColumn(stackPulses([])), null);
  });
});

describe("hash routing", () => {
  it("shows the map only for #map and the board for anything else", () => {
    assert.equal(viewFromHash("#map"), "map");
    assert.equal(viewFromHash("#MAP"), "map");
    assert.equal(viewFromHash(""), "board");
    assert.equal(viewFromHash("#board"), "board");
    assert.equal(viewFromHash("#nonsense"), "board");
    assert.equal(hashForView("map"), "#map");
    assert.equal(hashForView("board"), "");
  });
});
