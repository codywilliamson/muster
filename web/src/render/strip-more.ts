import type { Session } from "../roster.ts";
import { trailRows } from "../trail.ts";
import { el, setHidden } from "./dom.ts";
import { createStripChildren } from "./strip-children.ts";
import { createStripTrail } from "./strip-trail.ts";

// the one drawer under a strip: what the session has been doing, then who is
// working for it. a section with nothing to list is left out.

export interface StripMore {
  root: HTMLElement;
  /** `slide` lets a new trail step slide in; pass it only while the drawer is open and motion is on */
  update(session: Session, now: number, slide: boolean): void;
  /** the lines inside, top to bottom, for the opening stagger */
  rows(): HTMLElement[];
}

function createSection(label: string, list: HTMLElement): HTMLElement {
  const root = el("div", "strip-more-section");
  const name = el("span", "strip-more-label", label);
  // the list carries its own accessible name
  name.setAttribute("aria-hidden", "true");
  root.append(name, list);
  return root;
}

export function createStripMore(id: string): StripMore {
  const root = el("div", "strip-more");
  root.id = id;
  const trail = createStripTrail();
  const children = createStripChildren();
  const trailSection = createSection("trail", trail.root);
  const childSection = createSection("subagents", children.root);
  // the grid row that opens and closes needs one child that can shrink to nothing
  const inner = el("div", "strip-more-inner");
  inner.append(trailSection, childSection);
  root.append(inner);
  // text in the drawer can be selected without the strip copying its path
  root.addEventListener("click", (event) => event.stopPropagation());

  return {
    root,
    rows: () => [...root.querySelectorAll<HTMLElement>(".strip-step, .strip-child")],
    update(session, now, slide) {
      trail.update(trailRows(session, now), slide);
      children.update(session.children);
      setHidden(trailSection, session.trail.length === 0);
      setHidden(childSection, session.children.length === 0);
    },
  };
}
