import type { Session } from "../src/roster.ts";
import { TIME } from "../src/time.ts";

export const NOW = Date.parse("2026-12-09T15:04:05Z");

export function session(overrides: Partial<Session>): Session {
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
    stale: false,
    resume_command: null,
    pulse: [],
    children: [],
    trail: [],
    ...overrides,
  };
}
