import { BAY_ORDER, groupByAttention, type Bay } from "../attention.ts";
import { BAY_COPY } from "../bays.ts";
import { displayTitle } from "../labels.ts";
import { sessionKey, type Session } from "../roster.ts";
import { el, setHidden, setText } from "./dom.ts";
import { createStrip, type StripView } from "./strip.ts";

interface BaySection {
  root: HTMLElement;
  count: HTMLElement;
  list: HTMLElement;
}

export interface Board {
  /** renders the sessions; returns titles of sessions that just moved into needs_you */
  render(sessions: readonly Session[], now: number): string[];
  /** shows a short message on one session's strip */
  flash(key: string, text: string): void;
  /** opens or closes one session's drawer: its trail and subagents */
  toggleMore(key: string): void;
}

function createSection(bay: Bay): BaySection {
  const root = el("section", "bay");
  root.dataset.bay = bay;
  const headingId = `bay-${bay}`;
  root.setAttribute("aria-labelledby", headingId);
  const heading = el("h2", "bay-heading");
  heading.id = headingId;
  const name = el("span", "bay-name", BAY_COPY[bay].heading);
  const count = el("span", "bay-count");
  heading.append(name, count);
  const list = el("div", "bay-list");
  root.append(heading, list);
  root.hidden = true;
  return { root, count, list };
}

// keeps child order matching `wanted` with the fewest moves, so focus and
// running animations survive updates
function placeInOrder(list: HTMLElement, wanted: readonly HTMLElement[]): void {
  wanted.forEach((node, index) => {
    if (list.children[index] !== node) list.insertBefore(node, list.children[index] ?? null);
  });
}

export function createBoard(host: HTMLElement, onCopy: (text: string) => Promise<boolean>): Board {
  const sections = new Map<Bay, BaySection>();
  for (const bay of BAY_ORDER) {
    const section = createSection(bay);
    sections.set(bay, section);
    host.append(section.root);
  }
  // keyed by sessionKey, never the bare id
  const strips = new Map<string, StripView>();
  // drawers stay open through re-renders, and through a filter that hides the strip for a while
  const openKeys = new Set<string>();

  function cue(view: StripView): void {
    view.root.classList.remove("is-arriving");
    void view.root.offsetWidth; // restart the animation if it is mid-flight
    view.root.classList.add("is-arriving");
    view.root.addEventListener("animationend", () => view.root.classList.remove("is-arriving"), { once: true });
  }

  return {
    flash(key, text) {
      strips.get(key)?.flash(text);
    },
    toggleMore(key) {
      strips.get(key)?.toggleMore();
    },
    render(sessions, now) {
      const arrivals: string[] = [];
      const seen = new Set<string>();
      const groups = groupByAttention(sessions, now);
      const shown = new Set<Bay>();

      for (const group of groups) {
        const section = sections.get(group.bay);
        if (!section) continue;
        shown.add(group.bay);
        const nodes = group.sessions.map((session) => {
          const key = sessionKey(session);
          seen.add(key);
          let view = strips.get(key);
          if (!view) {
            view = createStrip(onCopy, openKeys);
            strips.set(key, view);
          }
          const previous = view.bay;
          view.update(session, group.bay, now);
          if (previous !== null && previous !== "needs_you" && group.bay === "needs_you") {
            cue(view);
            arrivals.push(displayTitle(session));
          }
          return view.root;
        });
        placeInOrder(section.list, nodes);
        setText(section.count, String(group.sessions.length));
      }

      for (const [key, view] of strips) {
        if (!seen.has(key)) {
          view.root.remove();
          strips.delete(key);
        }
      }
      for (const [bay, section] of sections) setHidden(section.root, !shown.has(bay));
      return arrivals;
    },
  };
}
