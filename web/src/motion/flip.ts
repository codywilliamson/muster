// first-last-invert-play, the pure half: given where things were and where
// they are now, say what travels, what arrives and what leaves.

export interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface FlipMove {
  key: string;
  dx: number;
  dy: number;
}

export interface FlipPlan {
  moves: FlipMove[];
  enters: string[];
  exits: string[];
}

export interface Span {
  top: number;
  bottom: number;
}

/** anything closer than this already looks still */
export const FLIP_MIN_PX = 0.5;

/** how far `first` sits from `last`; null when it hasn't visibly moved */
export function flipDelta(first: Box, last: Box): { dx: number; dy: number } | null {
  const dx = first.x - last.x;
  const dy = first.y - last.y;
  return Math.abs(dx) < FLIP_MIN_PX && Math.abs(dy) < FLIP_MIN_PX ? null : { dx, dy };
}

const within = (box: Box, view: Span): boolean => box.y < view.bottom && box.y + box.h > view.top;

/** a move that starts and ends outside `view` is skipped: nobody sees it */
export function planFlip(first: ReadonlyMap<string, Box>, last: ReadonlyMap<string, Box>, view?: Span): FlipPlan {
  const plan: FlipPlan = { moves: [], enters: [], exits: [] };
  for (const [key, to] of last) {
    const from = first.get(key);
    if (!from) {
      plan.enters.push(key);
      continue;
    }
    const delta = flipDelta(from, to);
    if (delta && (!view || within(from, view) || within(to, view))) plan.moves.push({ key, ...delta });
  }
  for (const key of first.keys()) if (!last.has(key)) plan.exits.push(key);
  return plan;
}

/** true when a move crosses columns: in a grid of strips that is a diagonal or sideways trip */
export function changesColumn(move: FlipMove): boolean {
  return Math.abs(move.dx) >= FLIP_MIN_PX;
}

/** the same move cut down to at most `cap` px, for strips that should only nod toward where they came from */
export function dampedMove(move: FlipMove, cap: number): FlipMove {
  const length = Math.hypot(move.dx, move.dy);
  if (length <= cap) return move;
  const scale = cap / length;
  return { key: move.key, dx: move.dx * scale, dy: move.dy * scale };
}

/** scale that grows a box by `grow` px on every side: the needs-you ring's reach */
export function ringScale(box: Pick<Box, "w" | "h">, grow: number): { sx: number; sy: number } {
  const scale = (size: number): number => (size > 0 ? 1 + (2 * grow) / size : 1);
  return { sx: scale(box.w), sy: scale(box.h) };
}

/** the delay for the nth of a list appearing together, capped so a long list doesn't make you wait */
export function staggerDelay(index: number, step: number, cap: number): number {
  return Math.min(Math.max(0, index) * step, cap);
}

/** where a panel should grow from so it opens out of its trigger, as a css transform-origin */
export function originFrom(panel: Box, trigger: Box): string {
  const clamp = (value: number): number => Math.max(0, Math.min(100, value));
  const x = panel.w > 0 ? ((trigger.x + trigger.w / 2 - panel.x) / panel.w) * 100 : 50;
  const y = panel.h > 0 ? ((trigger.y + trigger.h / 2 - panel.y) / panel.h) * 100 : 0;
  return `${clamp(x).toFixed(1)}% ${clamp(y).toFixed(1)}%`;
}
