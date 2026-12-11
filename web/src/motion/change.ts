import { bayOf, type Bay } from "../attention.ts";
import { sessionKey, type Session } from "../roster.ts";
import type { MotionMode } from "./mode.ts";

// small pure questions the renderers ask before they animate anything

/** which way a count rolls: 1 when it grew, -1 when it shrank, 0 when there is nothing to roll */
export function rollDirection(from: number | null, to: number): 1 | -1 | 0 {
  if (from === null || from === to) return 0;
  return to > from ? 1 : -1;
}

/** true when the pulse is the old one moved a minute along, and there is something to see move */
export function pulseAdvanced(previous: readonly number[], next: readonly number[]): boolean {
  if (previous.length < 2 || previous.length !== next.length) return false;
  if (!next.some((value) => value > 0)) return false;
  for (let i = 1; i < previous.length; i++) if (previous[i] !== next[i - 1]) return false;
  return true;
}

/** true the one time a ratio climbs over a threshold */
export function crossedUp(previous: number | null, next: number | null, threshold: number): boolean {
  return previous !== null && next !== null && previous < threshold && next >= threshold;
}

export function bayByKey(sessions: readonly Session[], now: number): Map<string, Bay> {
  return new Map(sessions.map((session) => [sessionKey(session), bayOf(session, now)]));
}

/** sessions that arrived or changed bay since `before` was taken: what you missed while the tab was hidden */
export function changedSince(before: ReadonlyMap<string, Bay>, sessions: readonly Session[], now: number): string[] {
  return sessions.filter((session) => before.get(sessionKey(session)) !== bayOf(session, now)).map(sessionKey);
}

/** the one-shot marks a strip or node can give when its state changes */
export type SignalKind = "needs" | "done" | "moved";

/** needs you rings on any way in; turn done only when the session was at work or asking a moment ago */
export function stateSignal(from: Bay, to: Bay): "needs" | "done" | null {
  if (from === to) return null;
  if (to === "needs_you") return "needs";
  if (to === "your_move" && (from === "working" || from === "needs_you")) return "done";
  return null;
}

export interface BoardChange {
  shapeChanged: boolean;
  mode: MotionMode;
  /** the board is not on screen */
  hidden: boolean;
  /** the user caused it by typing or filtering; they are looking right at it */
  instant: boolean;
}

/** how a render shows a new layout: the full choreography, a plain swap with one quick fade, or nothing */
export function boardMotion(change: BoardChange): "full" | "instant" | "none" {
  if (!change.shapeChanged || change.mode === "off" || change.hidden) return "none";
  return change.instant ? "instant" : "full";
}
