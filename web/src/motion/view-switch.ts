import { motionMode } from "./mode.ts";
import { motionTokens } from "./tokens.ts";

// board <-> map. where the browser has view transitions, the page cross-fades
// and one shared element (the session you were on) travels to its place in
// the other view. where it doesn't, the new view fades in. the css in
// motion.css times it from the same tokens and stills it for reduced motion.

/** must match ::view-transition-group(kept-session) in motion.css */
const SHARED_NAME = "kept-session";

export interface SharedElement {
  /** the session's element in the view being left, if it is on screen */
  from: HTMLElement | null;
  /** looked up after the swap: the same session in the view being shown */
  to(): HTMLElement | null;
}

type TransitionDocument = Document & { startViewTransition?: (update: () => void) => { finished: Promise<void>; ready: Promise<void> } };

export function transitionView(swap: () => void, shared: SharedElement, incoming: () => HTMLElement): void {
  const mode = motionMode();
  const doc: TransitionDocument = document;
  if (mode === "off") {
    swap();
    return;
  }
  if (!doc.startViewTransition) {
    swap();
    const tokens = motionTokens();
    incoming().animate([{ opacity: 0 }, { opacity: 1 }], { duration: tokens.base, easing: tokens.easeOut });
    return;
  }
  shared.from?.style.setProperty("view-transition-name", SHARED_NAME);
  let landed: HTMLElement | null = null;
  const transition = doc.startViewTransition(() => {
    shared.from?.style.removeProperty("view-transition-name");
    swap();
    landed = shared.to();
    landed?.style.setProperty("view-transition-name", SHARED_NAME);
  });
  const clear = (): void => {
    landed?.style.removeProperty("view-transition-name");
    shared.from?.style.removeProperty("view-transition-name");
  };
  transition.finished.then(clear, clear);
  // a skipped transition (a resize mid-switch, say) still swapped the view; nothing to report
  transition.ready.catch(() => undefined);
}
