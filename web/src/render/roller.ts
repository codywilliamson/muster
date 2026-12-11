import { rollDirection } from "../motion/change.ts";
import { motionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { el } from "./dom.ts";

// a count that rolls to its new value like an odometer: up when it grows,
// down when it shrinks. the first value is just written. under reduced motion
// the distance token is zero, so the same code cross-fades in place.

export interface Roller {
  root: HTMLElement;
  set(value: number): void;
}

export function createRoller(className: string): Roller {
  const root = el("span", `${className} roll`);
  const shown = el("span", "roll-value");
  root.append(shown);
  let current: number | null = null;

  return {
    root,
    set(value) {
      if (value === current) return;
      const direction = rollDirection(current, value);
      const previous = shown.textContent ?? "";
      current = value;
      shown.textContent = String(value);
      if (direction === 0 || motionMode() === "off") return;
      const tokens = motionTokens();
      const timing = { duration: tokens.base, easing: tokens.easeOut };
      const offset = direction * tokens.shift2;
      shown.animate([{ opacity: 0, transform: `translateY(${offset}px)` }, { opacity: 1, transform: "none" }], timing);
      const ghost = el("span", "roll-ghost", previous);
      ghost.setAttribute("aria-hidden", "true");
      root.append(ghost);
      const leave = ghost.animate([{ opacity: 1, transform: "none" }, { opacity: 0, transform: `translateY(${-offset}px)` }], timing);
      const remove = (): void => ghost.remove();
      leave.onfinish = remove;
      leave.oncancel = remove;
    },
  };
}
