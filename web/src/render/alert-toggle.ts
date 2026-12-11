import { motionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { el, setAttr } from "./dom.ts";

// the bell in the header: desktop notifications on or off. when the browser
// can't or won't notify it stays focusable and says why, instead of vanishing.

export interface AlertToggleState {
  on: boolean;
  /** why notifications can't work here, or null */
  blocked: string | null;
}

export interface AlertToggle {
  root: HTMLButtonElement;
  set(state: AlertToggleState): void;
}

// outline bell; the fill and the strike are switched by css so state never rides on color alone
const BELL =
  '<svg class="bell-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path class="bell-body" d="M8 2.2a3.6 3.6 0 0 0-3.6 3.6v2.5L3 10.9h10l-1.4-2.6V5.8A3.6 3.6 0 0 0 8 2.2Z" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round"/><path d="M6.6 13.1a1.5 1.5 0 0 0 2.8 0" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/><path class="bell-strike" d="M2.5 2.5l11 11" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>';

export function createAlertToggle(onClick: () => void): AlertToggle {
  const root = el("button", "tool bell");
  root.type = "button";
  root.innerHTML = BELL;
  root.addEventListener("click", onClick);
  let was: string | null = null;

  // turning notifications on swings the bell once: the answer to the click, and a preview of being rung
  function swing(): void {
    if (motionMode() !== "full") return;
    const tokens = motionTokens();
    const turns = ["0deg", "16deg", "-12deg", "7deg", "0deg"].map((angle) => ({ transform: `rotate(${angle})` }));
    root.firstElementChild?.animate(turns, { duration: tokens.slow, easing: tokens.easeOut });
  }

  return {
    root,
    set({ on, blocked }) {
      const unavailable = blocked !== null;
      const state = unavailable ? "blocked" : on ? "on" : "off";
      if (was === "off" && state === "on") swing();
      was = state;
      root.dataset.state = state;
      setAttr(root, "aria-pressed", unavailable ? null : String(on));
      setAttr(root, "aria-disabled", unavailable ? "true" : null);
      const name = unavailable
        ? `desktop notifications unavailable: ${blocked}`
        : on
          ? "desktop notifications on"
          : "desktop notifications off";
      setAttr(root, "aria-label", name);
      setAttr(root, "title", unavailable ? name : `${name}. click to turn ${on ? "off" : "on"}`);
    },
  };
}
