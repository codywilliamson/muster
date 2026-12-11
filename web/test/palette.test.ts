import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { paletteActions, type PaletteFacts } from "../src/palette/actions.ts";
import { fuzzyMatch, mergeRanges, splitByRanges } from "../src/palette/fuzzy.ts";
import { itemSignature, MAX_SESSION_ROWS, MAX_UNSEARCHED_ROWS, paletteItems, rankActions, rankSessions, stepIndex } from "../src/palette/items.ts";
import { TIME } from "../src/time.ts";
import { NOW, session } from "./fixtures.ts";

const facts = (overrides: Partial<PaletteFacts> = {}): PaletteFacts => ({
  view: "board",
  notifying: false,
  notifyBlocked: null,
  chime: false,
  filtering: false,
  target: null,
  ...overrides,
});

describe("fuzzy match", () => {
  it("finds letters in order and says where", () => {
    assert.deepEqual(fuzzyMatch("rls", "release notes")?.ranges, [[0, 1], [2, 3], [5, 6]]);
    assert.equal(fuzzyMatch("xyz", "release notes"), null);
    assert.equal(fuzzyMatch("", "anything"), null);
  });

  it("ignores case", () => {
    assert.deepEqual(fuzzyMatch("REL", "Release")?.ranges, [[0, 3]]);
  });

  it("ranks a prefix over a word start over mid-word over scattered", () => {
    const score = (text: string): number => fuzzyMatch("map", text)?.score ?? 0;
    const prefix = score("map the sources");
    const word = score("draw the map");
    const middle = score("remapping");
    const scattered = score("make a plan");
    assert.ok(prefix > word && word > middle && middle > scattered && scattered > 0, `${prefix} ${word} ${middle} ${scattered}`);
  });

  it("prefers the occurrence at a word start for the highlight", () => {
    assert.deepEqual(fuzzyMatch("at", "format atlas")?.ranges, [[7, 9]]);
  });

  it("marks the original text when lowercasing changes its length", () => {
    // "\u0130" lowercases to two code units; the mark must still cover "stan"
    const text = "\u0130stanbul trip";
    const hit = fuzzyMatch("stan", text);
    assert.deepEqual(hit?.ranges, [[1, 5]]);
    assert.deepEqual(splitByRanges(text, hit?.ranges ?? []).filter((part) => part.hit).map((part) => part.text), ["stan"]);
    assert.deepEqual(fuzzyMatch("i", text)?.ranges, [[0, 1]]);
  });

  it("never cuts an emoji in half", () => {
    const text = "\u{1F680} ship it";
    assert.deepEqual(fuzzyMatch("ship", text)?.ranges, [[3, 7]]);
    const scattered = fuzzyMatch("\u{1F680}st", text);
    assert.deepEqual(scattered?.ranges, [[0, 2], [3, 4], [9, 10]]);
    const loneSurrogate = /[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/;
    for (const part of splitByRanges(text, scattered?.ranges ?? [])) assert.doesNotMatch(part.text, loneSurrogate);
  });

  it("merges ranges and cuts text into marked runs", () => {
    assert.deepEqual(mergeRanges([[4, 6], [0, 2], [1, 3], [6, 7]]), [[0, 3], [4, 7]]);
    assert.deepEqual(splitByRanges("atlas", [[0, 2], [4, 5]]), [
      { text: "at", hit: true },
      { text: "la", hit: false },
      { text: "s", hit: true },
    ]);
    assert.deepEqual(splitByRanges("atlas", []), [{ text: "atlas", hit: false }]);
  });
});

describe("palette sessions", () => {
  const waiting = session({ id: "w", title: "fix the flaky retry test", project: "harbor", branch: "fix/retry", state: "needs_you" });
  const busy = session({ id: "b", title: "add csv export", project: "retry-kit", branch: "main", agent: "codex", state: "working" });
  const done = session({ id: "d", title: "draft the notes", project: "quill", state: "idle", state_since: new Date(NOW - TIME.MINUTE).toISOString() });
  const all = [busy, done, waiting];

  it("lists by attention when the query is empty: needs you first", () => {
    assert.deepEqual(rankSessions(all, "", NOW).map((item) => item.key), ["claude:w", "claude:d", "codex:b"]);
  });

  it("matches title, project, branch and agent", () => {
    assert.deepEqual(rankSessions(all, "csv", NOW).map((item) => item.key), ["codex:b"]);
    assert.deepEqual(rankSessions(all, "quill", NOW).map((item) => item.key), ["claude:d"]);
    assert.deepEqual(rankSessions(all, "fix/", NOW).map((item) => item.key), ["claude:w"]);
    assert.deepEqual(rankSessions(all, "codex", NOW).map((item) => item.key), ["codex:b"]);
  });

  it("ranks a title match over a project match for the same word", () => {
    assert.deepEqual(rankSessions(all, "retry", NOW).map((item) => item.key), ["claude:w", "codex:b"]);
  });

  it("needs every term, each in any field, and marks where each landed", () => {
    const [hit, ...rest] = rankSessions(all, "flaky harbor", NOW);
    assert.equal(rest.length, 0);
    assert.deepEqual(hit?.title.ranges, [[8, 13]]);
    assert.deepEqual(hit?.project.ranges, [[0, 6]]);
    assert.deepEqual(rankSessions(all, "flaky quill", NOW), []);
  });

  it("breaks ties by attention order and caps the list", () => {
    const many = Array.from({ length: 12 }, (_, i) => session({ id: `m${String(i).padStart(2, "0")}`, title: "same title", state: i === 5 ? "needs_you" : "working" }));
    const ranked = rankSessions(many, "same", NOW);
    assert.equal(ranked.length, MAX_SESSION_ROWS);
    assert.equal(ranked[0]?.key, "claude:m05");
    assert.equal(rankSessions(many, "", NOW).length, MAX_UNSEARCHED_ROWS);
  });
});

describe("palette actions", () => {
  const ids = (list: readonly { id: string }[]): string[] => list.map((a) => a.id);

  it("offers the global actions with nothing selected", () => {
    assert.deepEqual(ids(paletteActions(facts())), ["switch-view", "toggle-notify", "toggle-chime", "show-keys"]);
  });

  it("adds the session actions that apply to the target", () => {
    const bare = session({ id: "x", title: "bare" });
    assert.deepEqual(ids(paletteActions(facts({ target: bare }))).slice(0, 2), ["copy-path", "switch-view"]);
    const full = session({ id: "y", title: "full", resume_command: "claude --resume y", trail: [{ at: new Date(NOW).toISOString(), text: "Bash: x" }] });
    const actions = paletteActions(facts({ target: full }));
    assert.deepEqual(ids(actions).slice(0, 3), ["copy-resume", "copy-path", "open-trail"]);
    assert.equal(actions[0]?.detail, "for full");
    assert.equal(actions[0]?.sessionKey, "claude:y");
  });

  it("words each toggle by what it will do", () => {
    const label = (f: PaletteFacts, id: string): string | undefined => paletteActions(f).find((a) => a.id === id)?.label;
    assert.equal(label(facts(), "switch-view"), "Switch to Map");
    assert.equal(label(facts({ view: "map" }), "switch-view"), "Switch to Board");
    assert.equal(label(facts({ notifying: true }), "toggle-notify"), "Turn notifications off");
    assert.equal(label(facts({ notifyBlocked: "needs https" }), "toggle-notify"), "Notifications unavailable");
    assert.equal(label(facts({ chime: true }), "toggle-chime"), "Turn chime off");
  });

  it("offers clear search only while something is filtered", () => {
    assert.equal(ids(paletteActions(facts())).includes("clear-search"), false);
    assert.equal(ids(paletteActions(facts({ filtering: true }))).includes("clear-search"), true);
  });

  it("finds actions by label or keyword, label first", () => {
    assert.deepEqual(rankActions(facts(), "map").map((a) => a.action), ["switch-view"]);
    assert.equal(rankActions(facts(), "sound")[0]?.action, "toggle-chime");
    assert.deepEqual(rankActions(facts(), "sound")[0]?.label.ranges, []);
    assert.equal(rankActions(facts(), "notif")[0]?.action, "toggle-notify");
    assert.deepEqual(rankActions(facts(), "zzz"), []);
  });

  it("names a session command after its session, so a retargeted row is a different row", () => {
    const a = session({ id: "a", title: "first" });
    const b = session({ id: "b", title: "second" });
    const idOf = (target: typeof a): string | undefined => rankActions(facts({ target }), "").find((item) => item.action === "copy-path")?.id;
    assert.equal(idOf(a), "action:copy-path:claude:a");
    assert.notEqual(idOf(a), idOf(b));
    assert.equal(rankActions(facts(), "").find((item) => item.action === "switch-view")?.id, "action:switch-view");
  });

  it("signs a row by what it shows, never by its ticking age", () => {
    const at = (minutes: number) => session({ id: "a", title: "map the sources", state_since: new Date(NOW - minutes * TIME.MINUTE).toISOString() });
    const sign = (list: Parameters<typeof rankSessions>[0], query: string): string | undefined => rankSessions(list, query, NOW).map(itemSignature)[0];
    assert.equal(sign([at(1)], ""), sign([at(2)], ""));
    assert.notEqual(sign([at(1)], ""), sign([{ ...at(1), title: "other" }], ""));
    assert.notEqual(sign([at(1)], ""), sign([{ ...at(1), state: "needs_you" }], ""));
    assert.notEqual(sign([at(1)], "map"), sign([at(1)], "sources"));
    const [action] = rankActions(facts(), "map");
    assert.ok(action && itemSignature(action).includes("Switch to Map"));
  });

  it("lists sessions before actions and gives every row its own id", () => {
    const items = paletteItems([session({ id: "a", title: "map the sources" })], facts(), "map", NOW);
    assert.deepEqual(items.map((item) => item.kind), ["session", "action"]);
    assert.equal(new Set(items.map((item) => item.id)).size, items.length);
  });
});

describe("palette stepping", () => {
  it("wraps at both ends and starts from the nearest end", () => {
    assert.equal(stepIndex(3, 0, 1), 1);
    assert.equal(stepIndex(3, 2, 1), 0);
    assert.equal(stepIndex(3, 0, -1), 2);
    assert.equal(stepIndex(3, -1, 1), 0);
    assert.equal(stepIndex(3, -1, -1), 2);
    assert.equal(stepIndex(0, 0, 1), -1);
  });
});
