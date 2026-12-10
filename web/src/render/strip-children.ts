import { CHILD_GLYPH, CHILD_LABEL, childActivity } from "../child-state.ts";
import { orderChildren } from "../child-list.ts";
import type { Child } from "../roster.ts";
import { el, setAttr, setText } from "./dom.ts";

// the expandable list of a strip's children, one line each: glyph, title, activity

export interface StripChildren {
  root: HTMLElement;
  update(children: readonly Child[]): void;
}

interface Line {
  root: HTMLElement;
  glyph: HTMLElement;
  state: string | null;
  label: HTMLElement;
  title: HTMLElement;
  activity: HTMLElement;
}

function createLine(): Line {
  const root = el("li", "strip-child");
  const glyph = el("span", "strip-child-glyph");
  const label = el("span", "visually-hidden");
  const title = el("span", "strip-child-title");
  const activity = el("span", "strip-child-activity");
  root.append(glyph, label, title, activity);
  return { root, glyph, state: null, label, title, activity };
}

export function createStripChildren(id: string): StripChildren {
  const root = el("ul", "strip-children");
  root.id = id;
  root.setAttribute("role", "list");
  root.setAttribute("aria-label", "subagents");
  const lines = new Map<string, Line>();

  return {
    root,
    update(children) {
      const seen = new Set<string>();
      orderChildren(children).forEach((child, index) => {
        seen.add(child.id);
        let line = lines.get(child.id);
        if (!line) {
          line = createLine();
          lines.set(child.id, line);
        }
        if (line.state !== child.state) {
          line.glyph.innerHTML = CHILD_GLYPH[child.state];
          setText(line.label, `${CHILD_LABEL[child.state]}: `);
          line.root.dataset.state = child.state;
          line.state = child.state;
        }
        setText(line.title, child.title.trim() || "untitled subagent");
        setAttr(line.title, "title", child.title);
        setText(line.activity, childActivity(child));
        line.activity.classList.toggle("is-quiet", child.activity === null);
        if (root.children[index] !== line.root) root.insertBefore(line.root, root.children[index] ?? null);
      });
      for (const [key, line] of lines) {
        if (!seen.has(key)) {
          line.root.remove();
          lines.delete(key);
        }
      }
    },
  };
}
