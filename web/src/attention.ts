import type { Session } from "./roster.ts";
import { isDone } from "./done.ts";
import { elapsedSince, TIME } from "./time.ts";

// an idle turn ages from "your move" to "standing by" unless marked done
export type Bay = "needs_you" | "your_move" | "working" | "standing_by" | "done";

export const BAY_ORDER: readonly Bay[] = ["needs_you", "your_move", "working", "standing_by", "done"];

export const FRESH_IDLE_MS = 15 * TIME.MINUTE;

export function bayOf(session: Session, now: number): Bay {
  if (isDone(session)) return "done";
  if (session.state === "needs_you") return "needs_you";
  if (session.state === "working") return "working";
  // a quiet turn the agent still marks active did not just finish
  if (session.stale) return "standing_by";
  return elapsedSince(session.state_since, now) < FRESH_IDLE_MS ? "your_move" : "standing_by";
}

const sinceMs = (s: Session): number => Date.parse(s.state_since) || 0;
const startedMs = (s: Session): number => (s.started_at === null ? 0 : Date.parse(s.started_at) || 0);

// within a bay: whoever has waited longest for you goes first; working
// sessions keep a stable order (by start) so they don't shuffle every event;
// idle ones show the most recently finished first.
function compareWithinBay(bay: Bay, a: Session, b: Session): number {
  switch (bay) {
    case "needs_you":
      return sinceMs(a) - sinceMs(b);
    case "working":
      return startedMs(a) - startedMs(b);
    case "your_move":
    case "standing_by":
    case "done":
      return sinceMs(b) - sinceMs(a);
  }
}

export interface BayGroup {
  bay: Bay;
  sessions: Session[];
}

/** groups sessions into bays in attention order; empty bays are omitted */
export function groupByAttention(sessions: readonly Session[], now: number): BayGroup[] {
  const buckets = new Map<Bay, Session[]>(BAY_ORDER.map((bay) => [bay, []]));
  for (const session of sessions) buckets.get(bayOf(session, now))?.push(session);
  return BAY_ORDER.flatMap((bay) => {
    const list = buckets.get(bay) ?? [];
    if (list.length === 0) return [];
    list.sort((a, b) => compareWithinBay(bay, a, b) || a.id.localeCompare(b.id));
    return [{ bay, sessions: list }];
  });
}

export type BayCounts = Record<Bay, number>;

export function countByBay(sessions: readonly Session[], now: number): BayCounts {
  const counts: BayCounts = { needs_you: 0, your_move: 0, working: 0, standing_by: 0, done: 0 };
  for (const session of sessions) counts[bayOf(session, now)] += 1;
  return counts;
}
