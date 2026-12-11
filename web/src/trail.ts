import type { Session } from "./roster.ts";
import { elapsedSince, formatAgo } from "./time.ts";

// what the board and the map show of a session's trail. the wire is oldest
// first; a reader wants the newest step next to the live activity line.

export const MAP_TRAIL_STEPS = 3;

export interface TrailRow {
  at: string;
  text: string;
  /** "2m ago", against the server's clock */
  age: string;
  /** the step a working session is on right now */
  live: boolean;
}

type Trailed = Pick<Session, "state" | "activity" | "trail">;

export function trailRows(session: Trailed, now: number): TrailRow[] {
  const newest = session.trail.length - 1;
  return session.trail
    .map((step, index) => ({
      at: step.at,
      text: step.text,
      age: formatAgo(elapsedSince(step.at, now)),
      live: index === newest && session.state === "working" && session.activity === step.text,
    }))
    .reverse();
}

/** the few newest steps the map's detail card has room for */
export function mapTrailRows(session: Trailed, now: number): TrailRow[] {
  return trailRows(session, now).slice(0, MAP_TRAIL_STEPS);
}
