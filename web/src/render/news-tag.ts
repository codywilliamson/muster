import { el, setHidden } from "./dom.ts";

// "changed while away": a small tag on a strip or map node that changed bay
// while the tab was hidden. it holds for a few seconds once you are back, and
// goes as soon as you point at or focus what it sits on.

export interface NewsTag {
  root: HTMLElement;
  /** shows the tag; it clears itself */
  mark(): void;
}

/** how long the tag stays up once you are back */
export const NEWS_HOLD_MS = 8000;
const NEWS_FADE = 0.06;

/** `owner` is the strip or node the tag sits on: looking at it is reading the news */
export function createNewsTag(owner: HTMLElement): NewsTag {
  const root = el("span", "news-tag", "changed while away");
  setHidden(root, true);
  let fade: Animation | null = null;

  function clear(): void {
    fade?.cancel();
    fade = null;
    setHidden(root, true);
  }
  owner.addEventListener("pointerenter", clear);
  owner.addEventListener("focusin", clear);

  return {
    root,
    mark() {
      clear();
      setHidden(root, false);
      const hold = [{ opacity: 0 }, { opacity: 1, offset: NEWS_FADE }, { opacity: 1, offset: 1 - NEWS_FADE }, { opacity: 0 }];
      const running = root.animate(hold, { duration: NEWS_HOLD_MS });
      fade = running;
      running.onfinish = () => {
        if (fade === running) clear();
      };
    },
  };
}
