import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { quickCopyTarget } from "../src/copy.ts";
import { keyAction, stepKey } from "../src/keys.ts";
import { CONTEXT_PRESSURE_RATIO, contextPressure } from "../src/labels.ts";
import { notifyBlockedReason } from "../src/notify-support.ts";
import { MAX_SEEN_MARKS, planNotices, type NoticeWants } from "../src/notify.ts";
import { DEFAULT_ALERT_PREFS, parseAlertPrefs } from "../src/prefs.ts";
import { parseRoster, type Session, type SessionState } from "../src/roster.ts";
import { filterSessions, matchesSearch, searchTerms } from "../src/search.ts";
import { sourceLine, sourceWarning } from "../src/sources.ts";

const T0 = "2026-12-09T15:00:00.000Z";
const T1 = "2026-12-09T15:01:00.000Z";
const T2 = "2026-12-09T15:02:00.000Z";

function session(overrides: Partial<Session>): Session {
  return {
    id: "s",
    agent: "claude",
    title: "tidy the tide table",
    cwd: "/home/dev/src/tide-chart",
    project: "tide-chart",
    branch: "feat/export",
    model: "claude-fable-5-2",
    state: "working",
    state_since: T0,
    started_at: T0,
    last_activity_at: T0,
    activity: "Bash: pnpm test",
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

const at = (state: SessionState, since: string, overrides: Partial<Session> = {}): Session =>
  session({ state, state_since: since, ...overrides });

const AWAY: NoticeWants = { needsYou: true, turnDone: true, attending: false };

describe("roster parser: reach fields", () => {
  const bare = JSON.stringify({
    generated_at: T0,
    sessions: [{ id: "a", agent: "claude", state: "idle", project: "p", state_since: T0, pulse: [] }],
  });

  it("defaults resume_command to null and sources to empty for an older server", () => {
    const roster = parseRoster(bare);
    assert.ok(roster);
    assert.deepEqual(roster.sources, []);
    assert.equal(roster.sessions[0]?.resume_command, null);
  });

  it("reads resume_command and sources from the mock contract", () => {
    const roster = parseRoster(readFileSync(new URL("../mock/roster.json", import.meta.url), "utf8"));
    assert.ok(roster);
    assert.equal(roster.sessions[0]?.resume_command, "claude --resume 0b1c2d3e-0000-4000-8000-000000000001");
    assert.equal(roster.sessions.find((s) => s.agent === "cursor")?.resume_command, null);
    assert.equal(roster.sources.length, 6);
    assert.deepEqual(roster.sources[0], { agent: "claude", status: "ok", sessions: 3, skipped: 0 });
    assert.deepEqual(roster.sources[5], { agent: "grok", status: "degraded", sessions: 1, skipped: 2 });
  });

  it("drops malformed sources and non-string resume commands instead of failing", () => {
    const roster = parseRoster(
      JSON.stringify({
        generated_at: T0,
        sources: [{ agent: "codex", status: "failing", sessions: 0 }, { agent: "x", status: "exploded" }, 7, { status: "ok" }, { agent: "grok", status: "degraded", sessions: 1, skipped: 2 }],
        sessions: [{ id: "a", agent: "claude", state: "idle", project: "p", state_since: T0, pulse: [], resume_command: 12 }],
      }),
    );
    assert.ok(roster);
    assert.deepEqual(roster.sources, [
      { agent: "codex", status: "failing", sessions: 0, skipped: 0 },
      { agent: "grok", status: "degraded", sessions: 1, skipped: 2 },
    ]);
    assert.equal(roster.sessions[0]?.resume_command, null);
  });

  it("treats a blank resume command as none", () => {
    const roster = parseRoster(
      JSON.stringify({ sessions: [{ id: "a", agent: "claude", state: "idle", project: "p", state_since: T0, pulse: [], resume_command: "  " }] }),
    );
    assert.equal(roster?.sessions[0]?.resume_command, null);
  });
});

describe("notification transitions", () => {
  it("sends nothing on first load, even for a session already waiting", () => {
    const plan = planNotices(null, [at("needs_you", T0)], [], AWAY);
    assert.deepEqual(plan.notices, []);
    assert.equal(plan.seen.length, 1);
  });

  it("notifies once when a session enters needs_you", () => {
    const before = [at("working", T0)];
    const after = [at("needs_you", T1, { activity: "Bash: git push origin main" })];
    const first = planNotices(before, after, [], AWAY);
    assert.equal(first.notices.length, 1);
    const notice = first.notices[0]!;
    assert.equal(notice.kind, "needs_you");
    assert.equal(notice.title, "tidy the tide table needs you");
    assert.equal(notice.body, "claude · tide-chart · Bash: git push origin main");
    assert.equal(notice.key, "claude:s");
    assert.equal(notice.tag, "muster:claude:s");
    // the same roster again (a tick, a reconnect) stays quiet
    assert.deepEqual(planNotices(after, after, first.seen, AWAY).notices, []);
  });

  it("dedupes on id, state and state_since even when the session drops out and returns", () => {
    const waiting = [at("needs_you", T1)];
    const first = planNotices([at("working", T0)], waiting, [], AWAY);
    const gone = planNotices(waiting, [], first.seen, AWAY);
    const back = planNotices([], waiting, gone.seen, AWAY);
    assert.deepEqual(back.notices, []);
  });

  it("notifies again for a later, separate needs_you", () => {
    const first = planNotices([at("working", T0)], [at("needs_you", T1)], [], AWAY);
    const answered = planNotices([at("needs_you", T1)], [at("working", T1)], first.seen, AWAY);
    const again = planNotices([at("working", T1)], [at("needs_you", T2)], answered.seen, AWAY);
    assert.equal(again.notices.length, 1);
  });

  it("notifies for a session that shows up already waiting after the first load", () => {
    const plan = planNotices([], [at("needs_you", T1)], [], AWAY);
    assert.equal(plan.notices.length, 1);
  });

  it("sends turn-finished only for working to idle, and only when asked", () => {
    const before = [at("working", T0)];
    const after = [at("idle", T1, { activity: null })];
    const on = planNotices(before, after, [], AWAY);
    assert.equal(on.notices[0]?.kind, "turn_done");
    assert.equal(on.notices[0]?.title, "tidy the tide table finished its turn");
    assert.equal(on.notices[0]?.body, "claude · tide-chart");
    assert.deepEqual(planNotices(before, after, [], { ...AWAY, turnDone: false }).notices, []);
    // a session that appears idle, or was never seen working, is not a finished turn
    assert.deepEqual(planNotices([], after, [], AWAY).notices, []);
    assert.deepEqual(planNotices([at("needs_you", T0)], after, [], AWAY).notices, []);
  });

  it("stays quiet while you are looking at the dashboard, and does not catch up later", () => {
    const before = [at("working", T0)];
    const after = [at("needs_you", T1)];
    const watching = planNotices(before, after, [], { ...AWAY, attending: true });
    assert.deepEqual(watching.notices, []);
    assert.deepEqual(planNotices(after, after, watching.seen, AWAY).notices, []);
  });

  it("sends nothing with needs-you alerts off", () => {
    const plan = planNotices([at("working", T0)], [at("needs_you", T1)], [], { ...AWAY, needsYou: false });
    assert.deepEqual(plan.notices, []);
  });

  it("keys by agent and id, so two agents sharing an id each notify", () => {
    const before = [at("working", T0), at("working", T0, { agent: "codex" })];
    const after = [at("needs_you", T1), at("needs_you", T1, { agent: "codex" })];
    assert.deepEqual(
      planNotices(before, after, [], AWAY).notices.map((n) => n.tag),
      ["muster:claude:s", "muster:codex:s"],
    );
  });

  it("falls back to the project when the session has no title", () => {
    const plan = planNotices([at("working", T0)], [at("needs_you", T1, { title: "" })], [], AWAY);
    assert.equal(plan.notices[0]?.title, "tide-chart needs you");
  });

  it("caps what it remembers", () => {
    const many = Array.from({ length: MAX_SEEN_MARKS + 40 }, (_, i) => at("working", T0, { id: `s${i}` }));
    assert.equal(planNotices(null, many, [], AWAY).seen.length, MAX_SEEN_MARKS);
  });
});

describe("notification support", () => {
  it("is fine when the api exists, the page is secure and nothing is blocked", () => {
    assert.equal(notifyBlockedReason({ hasApi: true, secure: true, permission: "default" }), null);
    assert.equal(notifyBlockedReason({ hasApi: true, secure: true, permission: "granted" }), null);
  });

  it("gives a short reason otherwise", () => {
    assert.match(notifyBlockedReason({ hasApi: false, secure: true, permission: "default" }) ?? "", /browser/);
    assert.match(notifyBlockedReason({ hasApi: true, secure: false, permission: "default" }) ?? "", /localhost/);
    assert.match(notifyBlockedReason({ hasApi: true, secure: true, permission: "denied" }) ?? "", /blocked/);
  });
});

describe("alert prefs", () => {
  it("is all off by default and for garbage", () => {
    assert.deepEqual(parseAlertPrefs(null), DEFAULT_ALERT_PREFS);
    assert.deepEqual(parseAlertPrefs("{nope"), DEFAULT_ALERT_PREFS);
    assert.deepEqual(parseAlertPrefs('"on"'), DEFAULT_ALERT_PREFS);
    assert.deepEqual(DEFAULT_ALERT_PREFS, { notify: false, turnDone: false, chime: false });
  });

  it("only accepts real booleans", () => {
    assert.deepEqual(parseAlertPrefs('{"notify":true,"turnDone":"yes","chime":1}'), { notify: true, turnDone: false, chime: false });
  });
});

describe("search", () => {
  const s = session({});

  it("matches everything for an empty query", () => {
    assert.deepEqual(searchTerms("   "), []);
    assert.ok(matchesSearch(s, searchTerms("")));
  });

  it("looks in title, project, branch, agent, model and activity, ignoring case", () => {
    for (const query of ["TIDY", "tide-chart", "feat/export", "Claude", "fable", "pnpm"]) {
      assert.ok(matchesSearch(s, searchTerms(query)), query);
    }
    assert.ok(!matchesSearch(s, searchTerms("/home/dev")), "the path is not searched");
  });

  it("needs every term, in any field", () => {
    assert.ok(matchesSearch(s, searchTerms("claude export  tide")));
    assert.ok(!matchesSearch(s, searchTerms("claude codex")));
  });

  it("matches the model the way the strip shows it", () => {
    assert.ok(matchesSearch(s, searchTerms("fable 5.2")));
  });

  it("copes with null fields", () => {
    const bare = session({ branch: null, model: null, activity: null, title: "" });
    assert.ok(matchesSearch(bare, searchTerms("tide-chart")));
    assert.ok(!matchesSearch(bare, searchTerms("null")));
  });

  it("filters a list and keeps its order", () => {
    const list = [session({ id: "a" }), session({ id: "b", agent: "codex", model: "gpt-5.4" }), session({ id: "c" })];
    assert.deepEqual(filterSessions(list, "claude").map((x) => x.id), ["a", "c"]);
    assert.equal(filterSessions(list, "").length, 3);
  });
});

describe("context pressure", () => {
  const withFill = (tokens: number | null, window: number | null): Session => session({ context_tokens: tokens, context_window: window });

  it("warns at and above the threshold", () => {
    assert.equal(CONTEXT_PRESSURE_RATIO, 0.85);
    assert.equal(contextPressure(withFill(170_000, 200_000)), "context 85%");
    assert.equal(contextPressure(withFill(182_400, 200_000)), "context 91%");
  });

  it("stays out of the way below it", () => {
    assert.equal(contextPressure(withFill(169_999, 200_000)), null);
    assert.equal(contextPressure(withFill(91_755, 200_000)), null);
  });

  it("needs a known window, and never reads past 100%", () => {
    assert.equal(contextPressure(withFill(500_000, null)), null);
    assert.equal(contextPressure(withFill(null, 200_000)), null);
    assert.equal(contextPressure(withFill(10, 0)), null);
    assert.equal(contextPressure(withFill(260_000, 200_000)), "context 100%");
  });
});

describe("source health", () => {
  it("says nothing when every source is ok or absent", () => {
    assert.equal(sourceWarning([]), null);
    assert.equal(
      sourceWarning([
        { agent: "claude", status: "ok", sessions: 3, skipped: 0 },
        { agent: "grok", status: "absent", sessions: 0, skipped: 0 },
      ]),
      null,
    );
  });

  it("names the failing readers", () => {
    assert.equal(sourceWarning([{ agent: "cursor", status: "failing", sessions: 0, skipped: 0 }]), "cursor reader failing");
    assert.equal(
      sourceWarning([
        { agent: "claude", status: "ok", sessions: 1, skipped: 0 },
        { agent: "cursor", status: "failing", sessions: 1, skipped: 0 },
        { agent: "grok", status: "failing", sessions: 0, skipped: 0 },
      ]),
      "cursor, grok readers failing",
    );
  });

  it("words degraded softer than failing and after it", () => {
    assert.equal(sourceWarning([{ agent: "grok", status: "degraded", sessions: 1, skipped: 2 }]), "grok could not read some files");
    assert.equal(
      sourceWarning([
        { agent: "grok", status: "degraded", sessions: 1, skipped: 2 },
        { agent: "cursor", status: "failing", sessions: 0, skipped: 0 },
      ]),
      "cursor reader failing; grok could not read some files",
    );
  });

  it("describes one source for the list", () => {
    assert.equal(sourceLine({ agent: "claude", status: "ok", sessions: 3, skipped: 0 }), "3 sessions");
    assert.equal(sourceLine({ agent: "codex", status: "ok", sessions: 1, skipped: 0 }), "1 session");
    assert.equal(sourceLine({ agent: "grok", status: "absent", sessions: 0, skipped: 0 }), "not found");
    assert.equal(sourceLine({ agent: "cursor", status: "failing", sessions: 2, skipped: 0 }), "failing · 2 sessions kept");
    assert.equal(sourceLine({ agent: "grok", status: "degraded", sessions: 1, skipped: 2 }), "1 session · 2 unreadable");
  });
});

describe("keyboard", () => {
  const press = (key: string, mods: Partial<{ ctrlKey: boolean; metaKey: boolean; altKey: boolean }> = {}) => ({
    key,
    ctrlKey: false,
    metaKey: false,
    altKey: false,
    ...mods,
  });

  it("maps the board keys", () => {
    assert.equal(keyAction(press("/"), false), "search");
    assert.equal(keyAction(press("j"), false), "next");
    assert.equal(keyAction(press("ArrowDown"), false), "next");
    assert.equal(keyAction(press("k"), false), "previous");
    assert.equal(keyAction(press("ArrowUp"), false), "previous");
    assert.equal(keyAction(press("c"), false), "copy");
    assert.equal(keyAction(press("?"), false), "legend");
    assert.equal(keyAction(press("Escape"), false), "dismiss");
    assert.equal(keyAction(press("x"), false), null);
  });

  it("ignores keys while typing and with a modifier held", () => {
    for (const key of ["/", "j", "k", "c", "?", "ArrowDown"]) assert.equal(keyAction(press(key), true), null, key);
    assert.equal(keyAction(press("c", { ctrlKey: true }), false), null);
    assert.equal(keyAction(press("c", { metaKey: true }), false), null);
    assert.equal(keyAction(press("j", { altKey: true }), false), null);
  });

  it("steps through keys in display order and stops at the ends", () => {
    const order = ["a", "b", "c"];
    assert.equal(stepKey(order, null, 1), "a");
    assert.equal(stepKey(order, null, -1), "c");
    assert.equal(stepKey(order, "a", 1), "b");
    assert.equal(stepKey(order, "c", 1), "c");
    assert.equal(stepKey(order, "a", -1), "a");
    assert.equal(stepKey(order, "gone", 1), "a");
    assert.equal(stepKey([], null, 1), null);
  });
});

describe("quick copy", () => {
  it("prefers the resume command and falls back to the path", () => {
    assert.deepEqual(quickCopyTarget({ resume_command: "codex resume abc", cwd: "/x" }), {
      text: "codex resume abc",
      done: "resume copied, run it in this folder",
    });
    assert.deepEqual(quickCopyTarget({ resume_command: null, cwd: "/x" }), { text: "/x", done: "path copied" });
  });
});
