import type { TrailRow } from "../trail.ts";
import { motionTokens } from "../motion/tokens.ts";
import { el, setAttr, setText } from "./dom.ts";

// a strip's recent steps, newest first, one line each: mark, text, age.
// lines are reused by position, so a tick only rewrites the ages.

export interface StripTrail {
  root: HTMLElement;
  /** with `slide`, a step that is new since the last update pushes the list down instead of replacing it */
  update(rows: readonly TrailRow[], slide: boolean): void;
}

interface Line {
  root: HTMLElement;
  lead: HTMLElement;
  text: HTMLElement;
  age: HTMLTimeElement;
}

const LIVE_LEAD = "now: ";

function createLine(): Line {
  const root = el("li", "strip-step");
  const mark = el("span", "strip-step-mark");
  mark.setAttribute("aria-hidden", "true");
  const lead = el("span", "visually-hidden");
  const text = el("span", "strip-step-text");
  const age = el("time", "strip-step-age");
  root.append(mark, lead, text, age);
  return { root, lead, text, age };
}

export function createStripTrail(): StripTrail {
  const root = el("ol", "strip-trail");
  root.setAttribute("role", "list");
  root.setAttribute("aria-label", "recent steps, newest first");
  const lines: Line[] = [];
  let newest: string | null = null;

  // lines are reused by position, so the list itself slides down one row and the top line fades in
  function slideIn(count: number): void {
    const tokens = motionTokens();
    const timing = { duration: tokens.move, easing: tokens.easeOut };
    root.animate([{ transform: `translateY(calc((-100% - var(--trail-gap)) / ${count}))` }, { transform: "none" }], timing);
    lines[0]?.root.animate([{ opacity: 0 }, { opacity: 1 }], timing);
  }

  return {
    root,
    update(rows, slide) {
      const first = rows[0]?.at ?? null;
      const advanced = newest !== null && first !== null && first !== newest;
      newest = first;
      rows.forEach((row, index) => {
        let line = lines[index];
        if (!line) {
          line = createLine();
          lines.push(line);
          root.append(line.root);
        }
        line.root.classList.toggle("is-live", row.live);
        setText(line.lead, row.live ? LIVE_LEAD : "");
        setText(line.text, row.text);
        setAttr(line.text, "title", row.text);
        setText(line.age, row.age);
        setAttr(line.age, "datetime", row.at);
      });
      for (const line of lines.splice(rows.length)) line.root.remove();
      if (advanced && slide) slideIn(rows.length);
    },
  };
}
