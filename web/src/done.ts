import { sessionKey, type Session } from "./roster.ts";

const STORAGE_KEY = "muster.done.v1";
const done = new Map<string, string>();

try {
  const raw: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? "{}");
  if (raw && typeof raw === "object" && !Array.isArray(raw)) {
    for (const [key, since] of Object.entries(raw)) if (typeof since === "string") done.set(key, since);
  }
} catch {
  // storage can be unavailable; the page still remembers until it closes
}

function save(): void {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(Object.fromEntries(done)));
  } catch {
    // keep the page-local state
  }
}

export function isDone(session: Session): boolean {
  return session.state === "idle" && done.get(sessionKey(session)) === session.state_since;
}

export function setDone(session: Session, value: boolean): void {
  const key = sessionKey(session);
  if (value && session.state === "idle") done.set(key, session.state_since);
  else done.delete(key);
  save();
}

export function reconcileDone(sessions: readonly Session[]): void {
  const active = new Map(sessions.map((session) => [sessionKey(session), session]));
  let changed = false;
  for (const [key, since] of done) {
    const session = active.get(key);
    if (session && (session.state !== "idle" || session.state_since !== since)) {
      done.delete(key);
      changed = true;
    }
  }
  if (changed) save();
}
