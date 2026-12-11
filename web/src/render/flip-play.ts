import type { Box, FlipMove } from "../motion/flip.ts";
import type { MotionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";

// the dom half of first-last-invert-play. every animation here is transform
// and opacity through the Web Animations API, so the compositor can run it,
// it can be interrupted mid-flight, and a re-render never restarts it.

const TRAVELING_CLASS = "is-traveling";
const ARRIVE_SCALE = 0.985;
/** a strip that only nods toward where it came from starts this faint */
const NUDGE_OPACITY = 0.55;
const DEPART_SCALE = 0.97;

/** null for anything not laid out (hidden, or not in the page) */
export function boxOf(node: Element): Box | null {
  const rect = node.getBoundingClientRect();
  return rect.width === 0 && rect.height === 0 ? null : { x: rect.left, y: rect.top, w: rect.width, h: rect.height };
}

export function measure(nodes: ReadonlyMap<string, HTMLElement>): Map<string, Box> {
  const boxes = new Map<string, Box>();
  for (const [key, node] of nodes) {
    const box = boxOf(node);
    if (box) boxes.set(key, box);
  }
  return boxes;
}

const travels = new WeakMap<HTMLElement, Animation>();

/** stops any travel in flight, so the next measurement reads where things rest */
export function settle(nodes: Iterable<HTMLElement>): void {
  for (const node of nodes) travels.get(node)?.cancel();
}

/** glides a node from where it was to where it now sits; `lifted` keeps the one that changed above its neighbours */
export function travel(node: HTMLElement, move: FlipMove, lifted: boolean, delay: number): void {
  const tokens = motionTokens();
  if (lifted) node.classList.add(TRAVELING_CLASS);
  const flight = node.animate([{ transform: `translate(${move.dx}px, ${move.dy}px)` }, { transform: "none" }], {
    duration: tokens.move,
    easing: tokens.easeMove,
    delay,
    fill: "backwards",
  });
  travels.set(node, flight);
  const done = (): void => {
    if (travels.get(node) !== flight) return;
    travels.delete(node);
    node.classList.remove(TRAVELING_CLASS);
  };
  flight.onfinish = done;
  flight.oncancel = done;
}

/** for a displaced strip whose real trip would cross columns: it settles in place from a short way back along it */
export function nudge(node: HTMLElement, move: FlipMove): void {
  const tokens = motionTokens();
  const settleIn = node.animate([{ opacity: NUDGE_OPACITY, transform: `translate(${move.dx}px, ${move.dy}px)` }, { opacity: 1, transform: "none" }], {
    duration: tokens.base,
    easing: tokens.easeOut,
  });
  travels.set(node, settleIn);
  const done = (): void => {
    if (travels.get(node) === settleIn) travels.delete(node);
  };
  settleIn.onfinish = done;
  settleIn.oncancel = done;
}

const arrivals = new WeakMap<HTMLElement, { fade: Animation; delay: number }>();

export function arrive(node: HTMLElement, mode: MotionMode, delay: number): void {
  const tokens = motionTokens();
  const from = mode === "full" ? { opacity: 0, transform: `translateY(${-tokens.shift2}px) scale(${ARRIVE_SCALE})` } : { opacity: 0 };
  const fade = node.animate([from, { opacity: 1, transform: "none" }], { duration: tokens.base, delay, easing: tokens.easeOut, fill: "backwards" });
  arrivals.set(node, { fade, delay });
}

/** the whole of an instant change: what a search or a filter just let back in fades up, nothing waits and nothing travels */
export function appear(node: HTMLElement): void {
  const tokens = motionTokens();
  node.animate([{ opacity: 0 }, { opacity: 1 }], { duration: tokens.fast, easing: tokens.easeOut });
}

// still waiting out its arrive delay: nobody has seen it yet
function unseen(node: HTMLElement): boolean {
  const arrival = arrivals.get(node);
  return arrival !== undefined && arrival.fade.playState === "running" && Number(arrival.fade.currentTime ?? 0) < arrival.delay;
}

/** lets a node that has left the board fade out where it stood, as a dead copy nobody can reach */
export function depart(node: HTMLElement, box: Box, layer: HTMLElement, layerBox: Box, mode: MotionMode): void {
  // a strip that never became visible has nothing to fade from; showing it now would be a flash
  if (unseen(node)) {
    node.remove();
    return;
  }
  const tokens = motionTokens();
  node.inert = true;
  node.setAttribute("aria-hidden", "true");
  node.removeAttribute("data-key");
  node.removeAttribute("id");
  node.classList.add("is-ghost");
  node.style.left = `${box.x - layerBox.x}px`;
  node.style.top = `${box.y - layerBox.y}px`;
  node.style.width = `${box.w}px`;
  node.style.height = `${box.h}px`;
  layer.append(node);
  const to = mode === "full" ? { opacity: 0, transform: `scale(${DEPART_SCALE})` } : { opacity: 0 };
  const exit = node.animate([{ opacity: 1, transform: "none" }, to], { duration: tokens.base, easing: tokens.easeExit, fill: "forwards" });
  const remove = (): void => node.remove();
  exit.onfinish = remove;
  exit.oncancel = remove;
}

/** fades a node out in place, then removes it; for things that are positioned and can't jump */
export function fadeAway(node: HTMLElement, mode: MotionMode): void {
  if (mode === "off") {
    node.remove();
    return;
  }
  const tokens = motionTokens();
  node.inert = true;
  node.setAttribute("aria-hidden", "true");
  for (const keyed of [node, ...node.querySelectorAll("[data-key]")]) keyed.removeAttribute("data-key");
  const exit = node.animate([{ opacity: 1 }, { opacity: 0 }], { duration: tokens.base, easing: tokens.easeExit, fill: "forwards" });
  const remove = (): void => node.remove();
  exit.onfinish = remove;
  exit.oncancel = remove;
}
