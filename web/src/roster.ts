// the wire shape of /api/roster and every `roster` SSE event. one source of truth.

export const KNOWN_AGENTS = ["claude", "codex", "antigravity", "opencode", "grok", "cursor"] as const;

export type KnownAgent = (typeof KNOWN_AGENTS)[number];

// newer binaries may report agents this page has never heard of; keep the
// known names for autocomplete but accept any string on the wire
export type AgentKind = KnownAgent | (string & {});

export type SessionState = "working" | "needs_you" | "idle";

/** a subagent or child thread of a session */
export interface Child {
  id: string;
  title: string;
  state: SessionState;
  activity: string | null;
  started_at: string | null;
}

/** one thing a session did: the same kind of line as `activity` */
export interface TrailStep {
  at: string;
  text: string;
}

export const MAX_TRAIL_STEPS = 8;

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
  /** idle, but the agent's own data says the turn is still active and it has been quiet a while: it may still be running. an older server omits it, parsed as false */
  stale: boolean;
  /** the command that reopens this session in its agent; null when the agent has none */
  resume_command: string | null;
  /** events per minute for the last 30 minutes, oldest first */
  pulse: number[];
  /** subagents / child threads; an older server omits it, parsed as empty */
  children: Child[];
  /** recent steps, oldest first, at most MAX_TRAIL_STEPS; empty when the agent or an older server has none */
  trail: TrailStep[];
}

export type SourceStatus = "ok" | "failing" | "degraded" | "absent";

/** how one agent's reader is doing on the server */
export interface SourceHealth {
  agent: AgentKind;
  status: SourceStatus;
  sessions: number;
  /** files the reader could stat but not read; 0 from an older server */
  skipped: number;
}

export interface Roster {
  generated_at: string;
  /** one entry per agent reader; an older server omits it, parsed as empty */
  sources: SourceHealth[];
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

const isNullableString = (value: unknown): value is string | null => value === null || typeof value === "string";

function isChild(value: unknown): value is Child {
  if (!isRecord(value)) return false;
  return (
    typeof value.id === "string" &&
    typeof value.title === "string" &&
    typeof value.state === "string" &&
    STATES.includes(value.state) &&
    isNullableString(value.activity ?? null) &&
    isNullableString(value.started_at ?? null)
  );
}

function readChildren(value: unknown): Child[] {
  if (!Array.isArray(value)) return [];
  return value.filter(isChild).map((c) => ({ ...c, activity: c.activity ?? null, started_at: c.started_at ?? null }));
}

function isTrailStep(value: unknown): value is TrailStep {
  if (!isRecord(value)) return false;
  return typeof value.at === "string" && !Number.isNaN(Date.parse(value.at)) && typeof value.text === "string" && value.text.trim() !== "";
}

// a server that sends too many keeps its newest
function readTrail(value: unknown): TrailStep[] {
  if (!Array.isArray(value)) return [];
  return value
    .filter(isTrailStep)
    .slice(-MAX_TRAIL_STEPS)
    .map((step) => ({ at: step.at, text: step.text }));
}

type WireSession = Omit<Session, "children" | "resume_command" | "trail" | "stale"> & {
  children?: unknown;
  resume_command?: unknown;
  trail?: unknown;
  stale?: unknown;
};

const SOURCE_STATUSES: readonly string[] = ["ok", "failing", "degraded", "absent"];

function isSource(value: unknown): value is SourceHealth {
  if (!isRecord(value)) return false;
  return (
    typeof value.agent === "string" &&
    value.agent.trim() !== "" &&
    typeof value.status === "string" &&
    SOURCE_STATUSES.includes(value.status) &&
    typeof value.sessions === "number"
  );
}

function readSources(value: unknown): SourceHealth[] {
  if (!Array.isArray(value)) return [];
  return value.filter(isSource).map((s) => ({ agent: s.agent, status: s.status, sessions: s.sessions, skipped: typeof s.skipped === "number" ? s.skipped : 0 }));
}

const readResume = (value: unknown): string | null => (typeof value === "string" && value.trim() !== "" ? value : null);

function isSession(value: unknown): value is WireSession {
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
  const sessions = raw.sessions
    .filter(isSession)
    .map((s) => ({ ...s, children: readChildren(s.children), resume_command: readResume(s.resume_command), trail: readTrail(s.trail), stale: s.stale === true }));
  return { generated_at: generatedAt, sources: readSources(raw.sources), sessions };
}
