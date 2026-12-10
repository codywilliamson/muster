import { BAY_GLYPH } from "./bays.ts";
import type { Child, SessionState } from "./roster.ts";

// a child has no "your move": when it goes idle its parent picks the result
// up, so idle reads as done and recedes

export const CHILD_LABEL: Record<SessionState, string> = {
  needs_you: "Needs you",
  working: "Working",
  idle: "Done",
};

export const CHILD_GLYPH: Record<SessionState, string> = {
  needs_you: BAY_GLYPH.needs_you,
  working: BAY_GLYPH.working,
  idle: BAY_GLYPH.your_move,
};

export function childActivity(child: Child): string {
  return child.activity ?? (child.state === "idle" ? "finished" : child.state === "working" ? "thinking" : "waiting on you");
}
