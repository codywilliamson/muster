import { VIEWS, type View } from "../view.ts";
import { el } from "./dom.ts";

// board / map toggle in the rail

export interface ViewSwitch {
  root: HTMLElement;
  setActive(view: View): void;
}

const LABELS: Record<View, string> = { board: "Board", map: "Map" };

export function createViewSwitch(onPick: (view: View) => void): ViewSwitch {
  const root = el("div", "views");
  root.setAttribute("role", "group");
  root.setAttribute("aria-label", "view");
  const buttons = VIEWS.map((view) => {
    const button = el("button", "views-option", LABELS[view]);
    button.type = "button";
    button.dataset.view = view;
    button.addEventListener("click", () => onPick(view));
    return button;
  });
  root.append(...buttons);
  return {
    root,
    setActive(view) {
      for (const button of buttons) button.setAttribute("aria-pressed", String(button.dataset.view === view));
    },
  };
}
