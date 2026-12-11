import type { Session } from "../roster.ts";
import { trailRows } from "../trail.ts";
import { el, setHidden } from "./dom.ts";
import { createStripChildren } from "./strip-children.ts";
import { createStripTrail } from "./strip-trail.ts";

// the one drawer under a strip: what the session has been doing, then who is
// working for it. a section with nothing to list is left out.

export interface StripMore {
  root: HTMLElement;
  update(session: Session, now: number): void;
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
  root.append(trailSection, childSection);
  // text in the drawer can be selected without the strip copying its path
  root.addEventListener("click", (event) => event.stopPropagation());

  return {
    root,
    update(session, now) {
      trail.update(trailRows(session, now));
      children.update(session.children);
      setHidden(trailSection, session.trail.length === 0);
      setHidden(childSection, session.children.length === 0);
    },
  };
}
