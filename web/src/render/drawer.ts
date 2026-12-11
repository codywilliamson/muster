import { staggerDelay } from "../motion/flip.ts";
import type { MotionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";

// opens and closes a strip's drawer with real height: the wrapper is a grid
// whose one row runs between 0fr and 1fr, so the strip grows and the strips
// below move with it in the same frames. a browser that can't interpolate grid
// rows jumps open, which is what the board did before. the rows inside fade
// in a few milliseconds apart.

export interface Drawer {
  /** `mode` decides how: full animates height, reduced fades the rows, off just switches */
  set(open: boolean, mode: MotionMode): void;
}

const CLOSED_ROWS = "0fr";
const OPEN_ROWS = "1fr";
const STAGGER_STEPS = 6;

export function createDrawer(root: HTMLElement, rows: () => Iterable<HTMLElement>): Drawer {
  let wanted = !root.hidden;
  let running: Animation | null = null;

  function revealRows(mode: MotionMode): void {
    const tokens = motionTokens();
    const from = mode === "full" ? { opacity: 0, transform: `translateY(${-tokens.shift1}px)` } : { opacity: 0 };
    let index = 0;
    for (const row of rows()) {
      const delay = staggerDelay(index++, tokens.stagger, tokens.stagger * STAGGER_STEPS);
      row.animate([from, { opacity: 1, transform: "none" }], { duration: tokens.base, delay, easing: tokens.easeOut, fill: "backwards" });
    }
  }

  return {
    set(open, mode) {
      if (open === wanted) return;
      wanted = open;
      if (mode !== "full") {
        running?.cancel();
        running = null;
        root.hidden = !open;
        if (open && mode === "reduced") revealRows(mode);
        return;
      }
      // toggled again mid-flight: turn around from where it is
      if (running) {
        running.reverse();
        return;
      }
      const tokens = motionTokens();
      root.hidden = false;
      const frames = open ? [CLOSED_ROWS, OPEN_ROWS] : [OPEN_ROWS, CLOSED_ROWS];
      const motion = root.animate({ gridTemplateRows: frames }, { duration: tokens.move, easing: tokens.easeMove });
      running = motion;
      const done = (): void => {
        if (running !== motion) return;
        running = null;
        root.hidden = !wanted;
      };
      motion.onfinish = done;
      motion.oncancel = done;
      if (open) revealRows(mode);
    },
  };
}
