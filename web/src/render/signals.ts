import type { SignalKind } from "../motion/change.ts";
import { ringScale, type Box } from "../motion/flip.ts";
import type { MotionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { el } from "./dom.ts";

// the one-shot marks a strip or map node gives when its state changes. each
// plays once and ends; none loops. they differ in shape and weight, not only in color:
//   needs you: the whole strip flashes once under a heavy ink frame that leaves it outward, and the glyph knocks
//   turn done: a thin ring closes inward onto the strip, and the glyph settles
//   moved:     a plain ring that fades, for reduced motion where nothing travels

export interface SignalParts {
  ring: HTMLElement;
  glyph: Element;
}

const RING_REACH_PX = 10;
const GLYPH_KNOCK = 1.3;
const GLYPH_SETTLE_FROM = "scale(0.55) rotate(-18deg)";
const RING_PEAK = 1;
/** needs you holds at full strength this far in before it lets go, long enough to register in the corner of an eye */
const NEEDS_HOLD = 0.3;
/** turn done is the commonest event, so it is the shorter of the two */
const DONE_SHARE = 0.75;

/** an invisible frame around a strip or node, drawn only while a signal plays */
export function createRing(): HTMLElement {
  const ring = el("span", "signal-ring");
  ring.setAttribute("aria-hidden", "true");
  return ring;
}

function needsYou(parts: SignalParts, mode: MotionMode, reach: string, delay: number): void {
  const tokens = motionTokens();
  if (mode === "reduced") {
    parts.ring.animate([{ opacity: RING_PEAK }, { opacity: RING_PEAK, offset: 0.7 }, { opacity: 0 }], { duration: tokens.signal, delay });
    return;
  }
  parts.ring.animate(
    [
      { opacity: RING_PEAK, transform: "none" },
      { opacity: RING_PEAK, transform: "none", offset: NEEDS_HOLD, easing: tokens.easeOut },
      { opacity: 0, transform: reach },
    ],
    { duration: tokens.signal, delay },
  );
  parts.glyph.animate([{ transform: "none", easing: tokens.easeOut }, { transform: `scale(${GLYPH_KNOCK})`, offset: NEEDS_HOLD, easing: tokens.easeOut }, { transform: "none" }], {
    duration: tokens.signal,
    delay,
  });
}

function turnDone(parts: SignalParts, mode: MotionMode, reach: string, delay: number): void {
  const tokens = motionTokens();
  const duration = tokens.signal * DONE_SHARE;
  if (mode === "reduced") {
    parts.ring.animate([{ opacity: RING_PEAK }, { opacity: 0 }], { duration, delay });
    return;
  }
  parts.ring.animate(
    [
      { opacity: 0, transform: reach, easing: tokens.easeOut },
      { opacity: RING_PEAK, offset: 0.45 },
      { opacity: 0, transform: "none" },
    ],
    { duration, delay },
  );
  parts.glyph.animate([{ transform: GLYPH_SETTLE_FROM }, { transform: "none" }], { duration: tokens.move, delay, easing: tokens.easeOut, fill: "backwards" });
}

/** `box` is the strip's size when it is known, so the ring reaches the same distance on every side */
export function playSignal(kind: SignalKind, parts: SignalParts, mode: MotionMode, box: Pick<Box, "w" | "h"> | null, delay = 0): void {
  if (mode === "off") return;
  parts.ring.dataset.tone = kind;
  const { sx, sy } = box ? ringScale(box, RING_REACH_PX) : { sx: 1.02, sy: 1.1 };
  const reach = `scale(${sx.toFixed(4)}, ${sy.toFixed(4)})`;
  if (kind === "needs") needsYou(parts, mode, reach, delay);
  else if (kind === "done") turnDone(parts, mode, reach, delay);
  else parts.ring.animate([{ opacity: 0.7 }, { opacity: 0 }], { duration: motionTokens().slow * 2, delay });
}

/** one beat on a small element: it swells and comes back. used when a meter crosses its warning */
export function playBeat(node: HTMLElement, mode: MotionMode): void {
  if (mode === "off") return;
  const tokens = motionTokens();
  const frames = mode === "full" ? [{ opacity: 1, transform: "none" }, { opacity: 0.35, transform: "scale(1.06)" }, { opacity: 1, transform: "none" }] : [{ opacity: 1 }, { opacity: 0.35 }, { opacity: 1 }];
  node.animate(frames, { duration: tokens.slow, iterations: 2, easing: tokens.easeOut });
}

/** one ring out of a dot: the link came back */
export function playPing(node: HTMLElement, mode: MotionMode): void {
  if (mode === "off") return;
  const tokens = motionTokens();
  const to = mode === "full" ? { opacity: 0, transform: "scale(3.2)" } : { opacity: 0 };
  node.animate([{ opacity: 0.9, transform: "none" }, to], { duration: tokens.slow * 2, easing: tokens.easeOut });
}
