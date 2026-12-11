import { rollDirection } from "../motion/change.ts";
import { motionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { el } from "./dom.ts";

// a count that rolls to its new value like an odometer: up when it grows,
// down when it shrinks. the first value is just written. under reduced motion
// the distance token is zero, so the same code cross-fades in place.

export interface Roller {
  root: HTMLElement;
  /** `roll` false writes the value plainly: a first value, or a change the user made themselves */
  set(value: number, roll?: boolean): void;
}

export function createRoller(className: string): Roller {
  const root = el("span", `${className} roll`);
  const shown = el("span", "roll-value");
  // the outgoing value: always in the page and invisible at rest, so a roll never adds or removes a node
  const ghost = el("span", "roll-ghost");
  ghost.setAttribute("aria-hidden", "true");
  root.append(shown, ghost);
  let current: number | null = null;

  return {
    root,
    set(value, roll = true) {
      if (value === current) return;
      const direction = rollDirection(current, value);
      const previous = shown.textContent ?? "";
      current = value;
      shown.textContent = String(value);
      if (!roll || direction === 0 || motionMode() === "off") return;
      const tokens = motionTokens();
      const timing = { duration: tokens.base, easing: tokens.easeOut };
      const offset = direction * tokens.shift2;
      shown.animate([{ opacity: 0, transform: `translateY(${offset}px)` }, { opacity: 1, transform: "none" }], timing);
      ghost.textContent = previous;
      ghost.animate([{ opacity: 1, transform: "none" }, { opacity: 0, transform: `translateY(${-offset}px)` }], timing);
    },
  };
}
