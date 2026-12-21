import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { agentLabel, agentsPresent } from "../src/agents.ts";
import { agePrefixOf, STALE_NOTE } from "../src/bays.ts";
import { bayOf, countByBay, FRESH_IDLE_MS, groupByAttention } from "../src/attention.ts";
import { isDone, reconcileDone, setDone } from "../src/done.ts";
import { nextBackoff } from "../src/connection.ts";
import { compactModel, compactTokens, contextFill, displayTitle } from "../src/labels.ts";
import { pulsePaths, pulseTotal } from "../src/pulse.ts";
import { parseRoster, sessionKey, type Session } from "../src/roster.ts";
import { clockOffset, serverNow } from "../src/server-clock.ts";
import { documentTitle } from "../src/signal.ts";
import { elapsedSince, formatDuration, TIME } from "../src/time.ts";

const NOW = Date.parse("2026-12-09T15:04:05Z");
const mock = parseRoster(readFileSync(new URL("../mock/roster.json", import.meta.url), "utf8"));
assert.ok(mock, "mock roster parses");

function session(overrides: Partial<Session>): Session {
  return {
    id: "s",
    agent: "claude",
    title: "t",
    cwd: "/x",
    project: "p",
    branch: null,
    model: null,
    state: "working",
    state_since: new Date(NOW - TIME.MINUTE).toISOString(),
    started_at: new Date(NOW - TIME.HOUR).toISOString(),
    last_activity_at: new Date(NOW).toISOString(),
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

describe("relative time", () => {
  it("formats each range compactly", () => {
    assert.equal(formatDuration(0), "0s");
    assert.equal(formatDuration(42 * TIME.SECOND), "42s");
    assert.equal(formatDuration(3 * TIME.MINUTE + 5 * TIME.SECOND), "3m 05s");
    assert.equal(formatDuration(TIME.HOUR + 12 * TIME.MINUTE), "1h 12m");
    assert.equal(formatDuration(2 * TIME.DAY + 4 * TIME.HOUR), "2d 4h");
  });

  it("treats future and garbage timestamps as zero elapsed", () => {
    assert.equal(elapsedSince(new Date(NOW + 5000).toISOString(), NOW), 0);
    assert.equal(elapsedSince("not a date", NOW), 0);
  });
});

describe("server clock", () => {
  it("measures how far the browser clock is from the server's at receive time", () => {
    // browser runs 3 minutes slow: the roster says 15:04:05, the local clock says 15:01:05
    const offset = clockOffset("2026-12-09T15:04:05Z", NOW - 3 * TIME.MINUTE);
    assert.equal(offset, 3 * TIME.MINUTE);
    assert.equal(serverNow(NOW - 3 * TIME.MINUTE + 10 * TIME.SECOND, offset), NOW + 10 * TIME.SECOND);
  });

  it("ages a session by the server's clock, not the browser's", () => {
    const fast = NOW + 20 * TIME.MINUTE; // browser 20 minutes ahead
    const offset = clockOffset("2026-12-09T15:04:05Z", fast);
    const done = session({ state: "idle", state_since: new Date(NOW - 2 * TIME.MINUTE).toISOString() });
    assert.equal(bayOf(done, fast), "standing_by");
    assert.equal(bayOf(done, serverNow(fast, offset)), "your_move");
  });

  it("trusts the local clock when generated_at is not a date", () => {
    assert.equal(clockOffset("garbage", NOW), 0);
  });
});

describe("session keys", () => {
  it("keeps the same id from two agents apart", () => {
    const keys = new Set([session({ id: "1", agent: "claude" }), session({ id: "1", agent: "opencode" })].map(sessionKey));
    assert.equal(keys.size, 2);
    assert.equal(sessionKey(session({ id: "abc", agent: "codex" })), "codex:abc");
  });
});

describe("attention order", () => {
  it("splits idle into fresh and stale at the threshold", () => {
    const fresh = session({ state: "idle", state_since: new Date(NOW - FRESH_IDLE_MS + 1000).toISOString() });
    const stale = session({ state: "idle", state_since: new Date(NOW - FRESH_IDLE_MS).toISOString() });
    assert.equal(bayOf(fresh, NOW), "your_move");
    assert.equal(bayOf(stale, NOW), "standing_by");
  });

  it("orders the mock roster loudest first", () => {
    const groups = groupByAttention(mock.sessions, NOW);
    assert.deepEqual(
      groups.map((g) => [g.bay, g.sessions.map((s) => s.project)]),
      [
        ["needs_you", ["relay"]],
        ["your_move", ["notes-sync", "quickfind"]],
        ["working", ["relay-kit", "muster", "storefront-admin"]],
        ["standing_by", ["tide-chart", "infra"]],
      ],
    );
  });

  it("puts the longest wait first and the latest finish first", () => {
    const at = (min: number): string => new Date(NOW - min * TIME.MINUTE).toISOString();
    const groups = groupByAttention(
      [
        session({ id: "n-new", state: "needs_you", state_since: at(1) }),
        session({ id: "n-old", state: "needs_you", state_since: at(5) }),
        session({ id: "i-old", state: "idle", state_since: at(10) }),
        session({ id: "i-new", state: "idle", state_since: at(2) }),
      ],
      NOW,
    );
    assert.deepEqual(
      groups.map((g) => g.sessions.map((s) => s.id)),
      [["n-old", "n-new"], ["i-new", "i-old"]],
    );
  });

  it("keeps a stale idle session out of the just finished bay", () => {
    const quiet = session({ state: "idle", state_since: new Date(NOW - 12 * TIME.MINUTE).toISOString(), stale: true });
    const ended = session({ state: "idle", state_since: new Date(NOW - 12 * TIME.MINUTE).toISOString() });
    assert.equal(bayOf(quiet, NOW), "standing_by");
    assert.equal(bayOf(ended, NOW), "your_move");
  });

  it("moves a handled idle turn into done, then clears on a new turn", () => {
    const ended = session({ state: "idle", state_since: new Date(NOW).toISOString() });
    setDone(ended, true);
    assert.equal(isDone(ended), true);
    assert.equal(bayOf(ended, NOW), "done");
    assert.equal(countByBay([ended], NOW).done, 1);
    const restarted = { ...ended, state: "working" as const, state_since: new Date(NOW + 1000).toISOString() };
    reconcileDone([restarted]);
    assert.equal(isDone(ended), false);
    assert.equal(bayOf(restarted, NOW), "working");
    setDone(ended, true);
    setDone(ended, false);
    assert.equal(isDone(ended), false);
  });

  it("counts every bay", () => {
    assert.deepEqual(countByBay(mock.sessions, NOW), { needs_you: 1, your_move: 2, working: 3, standing_by: 2, done: 0 });
  });
});

describe("pulse path", () => {
  it("spans the full width and maps zero to the baseline", () => {
    const { line, area } = pulsePaths([0, 8], 100, 20, 0);
    assert.equal(line, "M0,20L100,0");
    assert.equal(area, "M0,20L100,0L100,20L0,20Z");
  });

  it("keeps small pulses small against the scale floor", () => {
    const { line } = pulsePaths([0, 1], 100, 20, 0);
    assert.equal(line, "M0,20L100,17.5");
  });

  it("survives an empty pulse", () => {
    assert.match(pulsePaths([], 100, 20).line, /^M50,/);
    assert.equal(pulseTotal([1, 2, -3]), 3);
  });
});

describe("labels", () => {
  it("falls back to the project when the title is blank", () => {
    assert.equal(displayTitle(session({ title: "  ", project: "infra" })), "infra");
    assert.equal(displayTitle(session({ title: "fix it", project: "infra" })), "fix it");
  });

  it("compacts models and tokens", () => {
    assert.equal(compactModel("claude-sonnet-5-5"), "sonnet 5.5");
    assert.equal(compactModel("claude-fable-5-2"), "fable 5.2");
    assert.equal(compactModel("gpt-5.4"), "gpt-5.4");
    assert.equal(compactModel("anthropic/claude-sonnet-5-5"), "sonnet 5.5");
    assert.equal(compactModel("gemini-3-pro"), "gemini-3-pro");
    assert.equal(compactModel("grok-code-fast-1"), "grok-code-fast-1");
    assert.equal(compactModel("grok-4"), "grok-4");
    assert.equal(compactModel("cursor-small"), "cursor-small");
    assert.equal(compactModel("composer-1"), "composer-1");
    assert.equal(compactModel("claude-4.5-sonnet-thinking"), "sonnet 4.5");
    assert.equal(compactModel("claude-3-5-sonnet-20241022"), "sonnet 3.5");
    assert.equal(compactModel("claude-3-opus-20240229"), "opus 3");
    assert.equal(compactModel(null), null);
    assert.equal(compactTokens(640), "640");
    assert.equal(compactTokens(91755), "92k");
    assert.equal(compactTokens(1_200_000), "1.2M");
  });

  it("shows tokens only when the window is unknown", () => {
    assert.deepEqual(contextFill(session({ context_tokens: 61200 })), { text: "61k tok", ratio: null });
    assert.deepEqual(contextFill(session({ context_tokens: 100_000, context_window: 200_000 })), {
      text: "100k / 200k",
      ratio: 0.5,
    });
    assert.equal(contextFill(session({})), null);
  });
});

describe("agents", () => {
  it("orders known agents first and keeps unknown ones as plain labels", () => {
    assert.deepEqual(agentsPresent(["cursor", "opencode", "zed-agent", "grok", "claude", "codex", "claude"]), [
      "claude",
      "codex",
      "opencode",
      "grok",
      "cursor",
      "zed-agent",
    ]);
    assert.equal(agentLabel("cursor"), "cursor");
    assert.equal(agentLabel("grok"), "grok");
    assert.equal(agentLabel("antigravity"), "antigravity");
    assert.equal(agentLabel("Some-Very-Long-Future-Agent"), "some-very-long-…");
  });

  it("accepts an agent the page has never heard of", () => {
    const parsed = parseRoster(JSON.stringify({ generated_at: "x", sessions: [{ ...mock.sessions[0], agent: "zed-agent" }] }));
    assert.equal(parsed?.sessions[0]?.agent, "zed-agent");
  });
});

describe("wire parsing and signals", () => {
  it("reads stale from the wire and treats a missing or odd value as false", () => {
    const raw = (stale: unknown): unknown => ({ ...mock.sessions[0], stale });
    const parsed = parseRoster(JSON.stringify({ generated_at: "x", sessions: [raw(true), raw(undefined), raw("yes")] }));
    assert.deepEqual(parsed?.sessions.map((s) => s.stale), [true, false, false]);
    assert.deepEqual(mock.sessions.filter((s) => s.stale).map((s) => s.project), ["tide-chart"]);
  });

  it("words a stale session as quiet and possibly still running", () => {
    const stale = session({ state: "idle", stale: true });
    assert.equal(agePrefixOf(stale, "standing_by"), "quiet");
    assert.equal(agePrefixOf(session({ state: "idle" }), "standing_by"), "idle");
    assert.equal(STALE_NOTE, "may still be running");
  });

  it("rejects junk and drops malformed sessions", () => {
    assert.equal(parseRoster("nope"), null);
    assert.equal(parseRoster("{}"), null);
    const parsed = parseRoster(JSON.stringify({ generated_at: "x", sessions: [{ id: 1 }, mock.sessions[0]] }));
    assert.equal(parsed?.sessions.length, 1);
  });

  it("titles the tab by the loudest bay", () => {
    assert.equal(documentTitle({ needs_you: 2, your_move: 1, working: 0, standing_by: 0, done: 0 }), "(2) muster");
    assert.equal(documentTitle({ needs_you: 0, your_move: 1, working: 3, standing_by: 0, done: 0 }), "muster · 1 your move");
    assert.equal(documentTitle({ needs_you: 0, your_move: 0, working: 3, standing_by: 0, done: 0 }), "muster");
  });

  it("backs off exponentially up to a cap", () => {
    assert.equal(nextBackoff(0), 1000);
    assert.equal(nextBackoff(1000), 2000);
    assert.equal(nextBackoff(20_000), 30_000);
  });
});
