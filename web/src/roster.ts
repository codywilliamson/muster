// the wire shape of /api/roster and every `roster` SSE event. one source of truth.

export const KNOWN_AGENTS = ["claude", "codex", "antigravity", "opencode"] as const;

export type KnownAgent = (typeof KNOWN_AGENTS)[number];

// newer binaries may report agents this page has never heard of; keep the
// known names for autocomplete but accept any string on the wire
export type AgentKind = KnownAgent | (string & {});

export type SessionState = "working" | "needs_you" | "idle";

export interface Session {
  id: string;
  agent: AgentKind;
  title: string;
  cwd: string;
  project: string;
  branch: string | null;
  model: string | null;
  state: SessionState;
  state_since: string;
  started_at: string | null;
  last_activity_at: string;
  activity: string | null;
  context_tokens: number | null;
  context_window: number | null;
  subagents: number;
  pid: number | null;
  entrypoint: string | null;
  /** events per minute for the last 30 minutes, oldest first */
  pulse: number[];
}

export interface Roster {
  generated_at: string;
  sessions: Session[];
}

/** ids are only unique within one agent, so the board keys strips by both */
export function sessionKey(session: Pick<Session, "agent" | "id">): string {
  return `${session.agent}:${session.id}`;
}

const STATES: readonly string[] = ["working", "needs_you", "idle"];

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isSession(value: unknown): value is Session {
  if (!isRecord(value)) return false;
  return (
    typeof value.id === "string" &&
    typeof value.agent === "string" &&
    value.agent.trim() !== "" &&
    typeof value.state === "string" &&
    STATES.includes(value.state) &&
    typeof value.project === "string" &&
    typeof value.state_since === "string" &&
    Array.isArray(value.pulse)
  );
}

// light structural check so a malformed payload can't take the page down.
// unknown sessions are dropped rather than rendered half-broken.
export function parseRoster(text: string): Roster | null {
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch {
    return null;
  }
  if (!isRecord(raw) || !Array.isArray(raw.sessions)) return null;
  const generatedAt = typeof raw.generated_at === "string" ? raw.generated_at : new Date().toISOString();
  return { generated_at: generatedAt, sessions: raw.sessions.filter(isSession) };
}
