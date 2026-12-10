import { bayOf } from "../attention.ts";
import { BAY_GLYPH } from "../bays.ts";
import { displayTitle } from "../labels.ts";
import { sessionKey, type Session } from "../roster.ts";
import { elapsedSince, formatDuration } from "../time.ts";
import { el, setHidden } from "./dom.ts";

// clusters keep a fixed order so nothing jumps, which means a waiting session
// can sit below the fold. this line keeps needs-you at the top of the map:
// each entry jumps to (and focuses) its node.

export interface MapCallout {
  root: HTMLElement;
  render(sessions: readonly Session[], now: number): void;
}

export function createMapCallout(findNode: (key: string) => HTMLElement | null): MapCallout {
  const root = el("div", "map-callout");
  const glyph = el("span", "map-callout-glyph");
  glyph.innerHTML = BAY_GLYPH.needs_you;
  const label = el("h2", "map-callout-label", "Needs you");
  const list = el("ul", "map-callout-list");
  root.append(glyph, label, list);
  setHidden(root, true);
  let drawn = "";

  function jump(key: string): void {
    const node = findNode(key);
    if (!node) return;
    node.scrollIntoView({ block: "center", behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth" });
    node.focus({ preventScroll: true });
  }

  return {
    root,
    render(sessions, now) {
      const waiting = sessions
        .filter((s) => bayOf(s, now) === "needs_you")
        .sort((a, b) => (Date.parse(a.state_since) || 0) - (Date.parse(b.state_since) || 0));
      // a child waiting on you is just as loud; it jumps to its parent's node
      const children = sessions.flatMap((s) =>
        s.children
          .filter((c) => c.state === "needs_you")
          .map((c) => ({ key: sessionKey(s), text: `${c.title.trim() || "subagent"} (in ${displayTitle(s)})`, title: `${s.project}, ${s.agent}` })),
      );
      const items = [
        ...waiting.map((s) => ({
          key: sessionKey(s),
          text: `${displayTitle(s)} · ${formatDuration(elapsedSince(s.state_since, now))}`,
          title: `${s.project}, ${s.agent}`,
        })),
        ...children,
      ];
      setHidden(root, items.length === 0);
      const key = JSON.stringify(items);
      if (key === drawn) return;
      drawn = key;
      list.replaceChildren(
        ...items.map((item) => {
          const li = el("li");
          const button = el("button", "map-callout-item", item.text);
          button.type = "button";
          button.title = item.title;
          button.addEventListener("click", () => jump(item.key));
          li.append(button);
          return li;
        }),
      );
    },
  };
}
