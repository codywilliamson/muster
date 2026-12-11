import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { groupByAttention } from "../src/attention.ts";
import { keyAction } from "../src/keys.ts";
import { boardShape } from "../src/motion/board-shape.ts";
import { bayByKey, boardMotion, changedSince, crossedUp, rollDirection, stateSignal } from "../src/motion/change.ts";
import { changesColumn, dampedMove, flipDelta, originFrom, planFlip, ringScale, staggerDelay, type Box } from "../src/motion/flip.ts";
import { motionModeFor } from "../src/motion/mode.ts";
import { parseMs, parsePx, readMotionTokens } from "../src/motion/tokens.ts";
import { TIME } from "../src/time.ts";
import { NOW, session } from "./fixtures.ts";

const box = (x: number, y: number, w = 100, h = 40): Box => ({ x, y, w, h });

describe("flip", () => {
  it("measures how far the old place is from the new one", () => {
    assert.deepEqual(flipDelta(box(10, 200), box(10, 50)), { dx: 0, dy: 150 });
    assert.deepEqual(flipDelta(box(300, 50), box(10, 50)), { dx: 290, dy: 0 });
  });

  it("treats a sub-pixel drift as standing still", () => {
    assert.equal(flipDelta(box(10, 50), box(10.3, 50.4)), null);
  });

  it("sorts keys into moves, enters and exits", () => {
    const first = new Map([["a", box(0, 0)], ["b", box(0, 50)], ["gone", box(0, 100)]]);
    const last = new Map([["a", box(0, 50)], ["b", box(0, 50)], ["new", box(0, 0)]]);
    assert.deepEqual(planFlip(first, last), { moves: [{ key: "a", dx: 0, dy: -50 }], enters: ["new"], exits: ["gone"] });
  });

  it("skips a move that starts and ends off screen, keeps one that crosses into view", () => {
    const first = new Map([["below", box(0, 2000)], ["rising", box(0, 1500)]]);
    const last = new Map([["below", box(0, 1800)], ["rising", box(0, 100)]]);
    const plan = planFlip(first, last, { top: 0, bottom: 900 });
    assert.deepEqual(plan.moves.map((m) => m.key), ["rising"]);
  });

  it("an unchanged board plans nothing", () => {
    const same = new Map([["a", box(0, 0)], ["b", box(0, 50)]]);
    assert.deepEqual(planFlip(same, new Map(same)), { moves: [], enters: [], exits: [] });
  });

  it("scales a ring so it reaches the same distance past a wide strip and a tall one", () => {
    assert.deepEqual(ringScale({ w: 600, h: 100 }, 6), { sx: 1.02, sy: 1.12 });
    assert.deepEqual(ringScale({ w: 0, h: 0 }, 6), { sx: 1, sy: 1 });
  });

  it("caps a stagger so a long list doesn't keep you waiting", () => {
    assert.equal(staggerDelay(0, 24, 144), 0);
    assert.equal(staggerDelay(3, 24, 144), 72);
    assert.equal(staggerDelay(40, 24, 144), 144);
  });

  it("opens a panel from its trigger", () => {
    assert.equal(originFrom(box(100, 60, 200, 300), box(280, 20, 20, 20)), "95.0% 0.0%");
    assert.equal(originFrom(box(0, 0, 0, 0), box(5, 5, 10, 10)), "50.0% 0.0%");
  });
});

describe("displaced strips", () => {
  it("calls a move that crosses columns a column change, and a straight drop not", () => {
    assert.equal(changesColumn({ key: "a", dx: 0, dy: -120 }), false);
    assert.equal(changesColumn({ key: "a", dx: 0.3, dy: -120 }), false);
    assert.equal(changesColumn({ key: "a", dx: -640, dy: 120 }), true);
    assert.equal(changesColumn({ key: "a", dx: 640, dy: 0 }), true);
  });

  it("shortens a long move to a nudge the same way, and leaves a short one alone", () => {
    const nudge = dampedMove({ key: "a", dx: -600, dy: 800 }, 10);
    assert.equal(nudge.key, "a");
    assert.ok(Math.abs(nudge.dx - -6) < 1e-9 && Math.abs(nudge.dy - 8) < 1e-9, JSON.stringify(nudge));
    assert.deepEqual(dampedMove({ key: "a", dx: 3, dy: 4 }, 10), { key: "a", dx: 3, dy: 4 });
  });
});

describe("board shape", () => {
  const a = session({ id: "a", state: "needs_you" });
  const b = session({ id: "b", state: "working", trail: [{ at: new Date(NOW).toISOString(), text: "Bash: x" }] });
  const shape = (sessions: Parameters<typeof groupByAttention>[0], open: string[] = []): string =>
    boardShape(groupByAttention(sessions, NOW), new Set(open));

  it("stays the same while only text and ages change", () => {
    assert.equal(shape([a, b]), shape([{ ...a, activity: "Bash: other" }, { ...b, context_tokens: 9 }]));
  });

  it("changes when a strip changes bay, arrives or leaves", () => {
    assert.notEqual(shape([a, b]), shape([a, { ...b, state: "needs_you" }]));
    assert.notEqual(shape([a, b]), shape([a]));
  });

  it("changes when an open drawer gains a row, not when a closed one does", () => {
    const longer = { ...b, trail: [...b.trail, { at: new Date(NOW).toISOString(), text: "Edit: y" }] };
    assert.equal(shape([a, b]), shape([a, longer]));
    assert.notEqual(shape([a, b], ["claude:b"]), shape([a, longer], ["claude:b"]));
    assert.notEqual(shape([a, b]), shape([a, b], ["claude:b"]));
  });
});

describe("change detection", () => {
  it("rolls up when a count grows, down when it shrinks, not at all on first paint", () => {
    assert.equal(rollDirection(2, 3), 1);
    assert.equal(rollDirection(3, 0), -1);
    assert.equal(rollDirection(3, 3), 0);
    assert.equal(rollDirection(null, 3), 0);
  });

  it("rings needs you on any way in, and turn done only after work or a question", () => {
    assert.equal(stateSignal("working", "needs_you"), "needs");
    assert.equal(stateSignal("standing_by", "needs_you"), "needs");
    assert.equal(stateSignal("working", "your_move"), "done");
    assert.equal(stateSignal("needs_you", "your_move"), "done");
    // an old idle session crossing back over the freshness cutoff did not finish anything
    assert.equal(stateSignal("standing_by", "your_move"), null);
    assert.equal(stateSignal("your_move", "standing_by"), null);
    assert.equal(stateSignal("needs_you", "working"), null);
    assert.equal(stateSignal("working", "working"), null);
  });

  it("choreographs a roster change, snaps a filter change, and skips an unchanged or unseen board", () => {
    assert.equal(boardMotion({ shapeChanged: true, mode: "full", hidden: false, instant: false }), "full");
    assert.equal(boardMotion({ shapeChanged: true, mode: "reduced", hidden: false, instant: false }), "full");
    assert.equal(boardMotion({ shapeChanged: true, mode: "full", hidden: false, instant: true }), "instant");
    assert.equal(boardMotion({ shapeChanged: false, mode: "full", hidden: false, instant: false }), "none");
    assert.equal(boardMotion({ shapeChanged: true, mode: "off", hidden: false, instant: false }), "none");
    assert.equal(boardMotion({ shapeChanged: true, mode: "full", hidden: true, instant: true }), "none");
  });

  it("marks the context warning only on the way up", () => {
    assert.equal(crossedUp(0.8, 0.86, 0.85), true);
    assert.equal(crossedUp(0.86, 0.9, 0.85), false);
    assert.equal(crossedUp(0.9, 0.8, 0.85), false);
    assert.equal(crossedUp(null, 0.9, 0.85), false);
  });

  it("lists what changed bay or arrived while the tab was hidden", () => {
    const stay = session({ id: "stay", state: "working" });
    const flip = session({ id: "flip", state: "working" });
    const before = bayByKey([stay, flip], NOW);
    const later = [stay, { ...flip, state: "needs_you" as const }, session({ id: "new", state: "idle" })];
    assert.deepEqual(changedSince(before, later, NOW + TIME.MINUTE), ["claude:flip", "claude:new"]);
    assert.deepEqual(changedSince(before, [stay, flip], NOW), []);
  });
});

describe("motion mode and tokens", () => {
  it("is off in a hidden tab, reduced when asked, full otherwise", () => {
    assert.equal(motionModeFor(true, false), "off");
    assert.equal(motionModeFor(true, true), "off");
    assert.equal(motionModeFor(false, true), "reduced");
    assert.equal(motionModeFor(false, false), "full");
  });

  it("reads css times and lengths", () => {
    assert.equal(parseMs("220ms", 1), 220);
    assert.equal(parseMs(" 2.8s ", 1), 2800);
    assert.equal(parseMs(".2s", 1), 200);
    assert.equal(parseMs("", 7), 7);
    assert.equal(parsePx("8px", 1), 8);
    assert.equal(parsePx("0.5rem", 3), 3);
  });

  it("falls back per token when the stylesheet has none", () => {
    const tokens = readMotionTokens((name) => (name === "--dur-move" ? "500ms" : ""));
    assert.equal(tokens.move, 500);
    assert.equal(tokens.fast, 130);
    assert.match(tokens.easeOut, /^cubic-bezier/);
  });
});

describe("palette key", () => {
  const press = (key: string, mods: Partial<{ ctrlKey: boolean; metaKey: boolean; altKey: boolean; shiftKey: boolean }> = {}) => ({
    key,
    ctrlKey: false,
    metaKey: false,
    altKey: false,
    ...mods,
  });

  it("opens on ctrl+k or cmd+k, even while typing", () => {
    assert.equal(keyAction(press("k", { ctrlKey: true }), false), "palette");
    assert.equal(keyAction(press("k", { metaKey: true }), true), "palette");
    assert.equal(keyAction(press("K", { ctrlKey: true }), true), "palette");
  });

  it("gives every key but the chord to an open modal", () => {
    assert.equal(keyAction(press("j"), false, true), null);
    assert.equal(keyAction(press("Escape"), false, true), null);
    assert.equal(keyAction(press("/"), false, true), null);
    assert.equal(keyAction(press("k", { ctrlKey: true }), false, true), "palette");
  });

  it("leaves bare k, and chords with alt or shift, alone", () => {
    assert.equal(keyAction(press("k"), false), "previous");
    assert.equal(keyAction(press("k"), true), null);
    assert.equal(keyAction(press("k", { ctrlKey: true, altKey: true }), false), null);
    assert.equal(keyAction(press("k", { ctrlKey: true, shiftKey: true }), false), null);
    assert.equal(keyAction(press("k", { ctrlKey: true, metaKey: true }), false), null);
  });

  it("keeps every older key where it was", () => {
    assert.equal(keyAction(press("/"), false), "search");
    assert.equal(keyAction(press("j"), false), "next");
    assert.equal(keyAction(press("c"), false), "copy");
    assert.equal(keyAction(press("."), false), "trail");
    assert.equal(keyAction(press("?"), false), "legend");
    assert.equal(keyAction(press("Escape"), false), "dismiss");
    assert.equal(keyAction(press("c", { ctrlKey: true }), false), null);
  });
});
