import { motionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { boxOf } from "./flip-play.ts";
import { el } from "./dom.ts";

// j and k move the focus ring instead of teleporting it: a copy of the ring
// flies from the session you left to the one you landed on, and the real
// outline takes over when it arrives. the real outline is never removed, only
// held back for the flight, so focus stays visible if this code never runs.

const LANDING_CLASS = "is-ring-landing";
const FLIGHT_CLASS = "focus-flight";

export function travelFocus(from: HTMLElement | null, to: HTMLElement): void {
  if (!from || from === to || motionMode() !== "full") return;
  const start = boxOf(from);
  const end = boxOf(to);
  if (!start || !end) return;
  const tokens = motionTokens();
  const ring = el("span", FLIGHT_CLASS);
  ring.setAttribute("aria-hidden", "true");
  to.classList.add(LANDING_CLASS);
  to.append(ring);
  const fromTransform = `translate(${start.x - end.x}px, ${start.y - end.y}px) scale(${start.w / end.w}, ${start.h / end.h})`;
  const flight = ring.animate([{ transform: fromTransform }, { transform: "none" }], { duration: tokens.fast, easing: tokens.easeMove });
  const land = (): void => {
    ring.remove();
    to.classList.remove(LANDING_CLASS);
  };
  flight.onfinish = land;
  flight.oncancel = land;
}
