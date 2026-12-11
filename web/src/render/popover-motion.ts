import { originFrom } from "../motion/flip.ts";
import { motionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { boxOf } from "./flip-play.ts";

// panels open out of the control that opened them and close faster than they opened

const OPEN_SCALE = 0.96;

/** call after the panel is shown; it grows from `trigger`'s position */
export function openFrom(panel: HTMLElement, trigger: HTMLElement | null): void {
  const mode = motionMode();
  if (mode === "off") return;
  const tokens = motionTokens();
  const panelBox = boxOf(panel);
  const triggerBox = trigger ? boxOf(trigger) : null;
  if (panelBox && triggerBox) panel.style.transformOrigin = originFrom(panelBox, triggerBox);
  const from = mode === "full" ? { opacity: 0, transform: `scale(${OPEN_SCALE})` } : { opacity: 0 };
  panel.animate([from, { opacity: 1, transform: "none" }], { duration: tokens.base, easing: tokens.easeOut });
}

/** fades the panel, then calls `hide`; `hide` runs at once when motion is off */
export function closeThen(panel: HTMLElement, hide: () => void): void {
  if (motionMode() === "off") {
    hide();
    return;
  }
  const tokens = motionTokens();
  const exit = panel.animate([{ opacity: 1 }, { opacity: 0 }], { duration: tokens.fast, easing: tokens.easeExit });
  exit.onfinish = hide;
  exit.oncancel = hide;
}
