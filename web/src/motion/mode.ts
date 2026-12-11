import { forgetMotionTokens } from "./tokens.ts";

// the one rule for when things move: if you can see it, it moves; if you asked
// for less motion, it fades in place; if the tab is hidden, nothing animates
// and the change is marked when you come back.

export type MotionMode = "full" | "reduced" | "off";

export function motionModeFor(hidden: boolean, reduced: boolean): MotionMode {
  if (hidden) return "off";
  return reduced ? "reduced" : "full";
}

const REDUCED_QUERY = "(prefers-reduced-motion: reduce)";
let reduced: MediaQueryList | null = null;

export function motionMode(): MotionMode {
  reduced ??= matchMedia(REDUCED_QUERY);
  return motionModeFor(document.hidden, reduced.matches);
}

/** pauses the working loop while the tab is hidden, and re-reads the tokens when the setting flips */
export function watchMotion(app: HTMLElement, onReturn: () => void, onLeave: () => void): void {
  matchMedia(REDUCED_QUERY).addEventListener("change", forgetMotionTokens);
  document.addEventListener("visibilitychange", () => {
    app.toggleAttribute("data-asleep", document.hidden);
    if (document.hidden) onLeave();
    else onReturn();
  });
}
