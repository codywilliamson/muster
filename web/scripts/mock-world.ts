// a small simulated fleet for `pnpm dev`: starts from mock/roster.json, shifts
// its timestamps to "now", and moves sessions through states over time.
import { readFileSync } from "node:fs";
import type { Roster, Session, SessionState } from "../src/roster.ts";

const ACTIVITIES = [
  "Bash: pnpm test",
  "Edit: src/render/strip.ts",
  "Read: docs/decisions.md",
  "Grep: \"state_since\" in src/**",
  "Bash: dotnet build.cs test",
  "Task: review the ranking diff",
  "WebFetch: https://learn.microsoft.com/dotnet/core/deploying/native-aot/",
  "Write: tests/Muster.Tests/RosterTests.cs",
];

// two extra synthetic sessions so the dev board shows a realistic spread
const EXTRA: Omit<Session, "state_since" | "started_at" | "last_activity_at">[] = [
  {
    id: "mock-codex-working",
    agent: "codex",
    title: "wire SSE heartbeat into the roster endpoint",
    cwd: "C:\\Users\\dev\\source\\muster",
    project: "muster",
    branch: "feat/sse",
    model: "gpt-5.4-codex",
    state: "working",
    activity: "Edit: src/Muster/Features/Serve/EventStream.cs",
    context_tokens: 61200,
    context_window: null,
    subagents: 0,
    pid: 40112,
    entrypoint: "cli",
    pulse: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 4, 6, 9, 12, 10, 8, 11, 14, 9, 7, 10, 12],
  },
  {
    id: "mock-claude-fresh",
    agent: "claude",
    title: "write release notes for 0.3.0 with a deliberately long title that has to truncate",
    cwd: "/home/dev/src/ledger",
    project: "ledger",
    branch: "docs/release-notes-0.3.0-and-some-extra-branch-name",
    model: "claude-opus-5-5",
    state: "idle",
    activity: null,
    context_tokens: 182400,
    context_window: 200000,
    subagents: 0,
    pid: 51220,
    entrypoint: "claude-vscode",
    pulse: [0, 0, 0, 0, 1, 3, 6, 8, 5, 9, 12, 7, 4, 6, 10, 13, 8, 6, 9, 5, 3, 7, 11, 6, 4, 2, 5, 3, 1, 0],
  },
];

const SECOND = 1000;

export interface MockWorld {
  roster(): Roster;
  /** advances the simulation one step; returns true when something changed */
  step(): boolean;
}

function shiftIso<T extends string | null>(iso: T, offsetMs: number): T {
  return (iso === null ? null : new Date(Date.parse(iso) + offsetMs).toISOString()) as T;
}

export function createMockWorld(rosterPath: string, withExtras: boolean): MockWorld {
  const base = JSON.parse(readFileSync(rosterPath, "utf8")) as Roster;
  const offset = Date.now() - Date.parse(base.generated_at);
  const now = (): string => new Date().toISOString();
  const ago = (ms: number): string => new Date(Date.now() - ms).toISOString();

  const sessions: Session[] = base.sessions.map((s) => ({
    ...s,
    state_since: shiftIso(s.state_since, offset),
    started_at: shiftIso(s.started_at, offset),
    last_activity_at: shiftIso(s.last_activity_at, offset),
    pulse: [...s.pulse],
  }));
  if (withExtras) {
    sessions.push(
      { ...EXTRA[0]!, state_since: ago(7 * 60 * SECOND), started_at: ago(13 * 60 * SECOND), last_activity_at: now() },
      { ...EXTRA[1]!, state_since: ago(40 * SECOND), started_at: ago(50 * 60 * SECOND), last_activity_at: ago(40 * SECOND) },
    );
  }

  let tick = 0;

  function setState(session: Session, state: SessionState, activity: string | null): void {
    session.state = state;
    session.state_since = now();
    session.last_activity_at = now();
    session.activity = activity;
  }

  // the first session cycles working -> needs you -> working -> idle -> working,
  // so every transition (including the needs-you cue) shows up within a minute
  const cycle: { state: SessionState; activity: string | null }[] = [
    { state: "needs_you", activity: "Bash: git push origin main" },
    { state: "working", activity: "Bash: git push origin main" },
    { state: "idle", activity: null },
    { state: "working", activity: "Read: README.md" },
  ];

  return {
    roster: () => ({ generated_at: now(), sessions: sessions.map((s) => ({ ...s, pulse: [...s.pulse] })) }),
    step() {
      tick += 1;
      let changed = false;
      for (const session of sessions) {
        if (session.state !== "working") continue;
        if (tick % 2 === 0) {
          session.activity = ACTIVITIES[(tick + (session.pid ?? 0)) % ACTIVITIES.length] ?? null;
          session.last_activity_at = now();
          if (session.context_tokens !== null) session.context_tokens += 800 + (tick % 5) * 300;
          changed = true;
        }
        if (tick % 15 === 0) {
          session.pulse.shift();
          session.pulse.push(4 + (tick % 9));
          session.subagents = Math.max(0, session.subagents + (tick % 30 === 0 ? -1 : 1)) % 4;
        }
      }
      const first = sessions[0];
      if (first && tick % 12 === 0) {
        const next = cycle[(tick / 12 - 1) % cycle.length]!;
        setState(first, next.state, next.activity);
        changed = true;
      }
      return changed;
    },
  };
}
