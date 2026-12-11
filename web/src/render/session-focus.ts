import { stepKey } from "../keys.ts";
import { travelFocus } from "./focus-travel.ts";

// moving between sessions with the keyboard, and jumping to one from a
// notification. works on whatever carries data-key in the visible view:
// strips on the board, nodes on the map. dom order is display order.

const SESSION_SELECTOR = ".strip[data-key], .map-node[data-key]";
const LOCATED_CLASS = "is-located";
const LOCATED_MS = 2400;

const reducedMotion = (): boolean => matchMedia("(prefers-reduced-motion: reduce)").matches;

function sessionNodes(host: HTMLElement): HTMLElement[] {
  return [...host.querySelectorAll<HTMLElement>(SESSION_SELECTOR)];
}

function reveal(node: HTMLElement, block: ScrollLogicalPosition): void {
  node.scrollIntoView({ block, behavior: reducedMotion() ? "auto" : "smooth" });
  node.focus({ preventScroll: true });
}

/** the focused session's key, wherever inside its strip or node focus sits */
export function focusedKey(): string | null {
  const active = document.activeElement;
  return active instanceof HTMLElement ? (active.closest<HTMLElement>(SESSION_SELECTOR)?.dataset.key ?? null) : null;
}

export function focusStep(host: HTMLElement, step: 1 | -1): void {
  const nodes = sessionNodes(host);
  const key = stepKey(nodes.map((node) => node.dataset.key ?? ""), focusedKey(), step);
  const target = nodes.find((node) => node.dataset.key === key);
  if (!target) return;
  const from = document.activeElement instanceof HTMLElement ? document.activeElement.closest<HTMLElement>(SESSION_SELECTOR) : null;
  reveal(target, "nearest");
  travelFocus(from, target);
}

/** scrolls to a session, focuses it and marks it for a moment; false when it isn't shown */
export function locateSession(host: HTMLElement, key: string): boolean {
  const target = sessionNodes(host).find((node) => node.dataset.key === key);
  if (!target) return false;
  reveal(target, "center");
  target.classList.add(LOCATED_CLASS);
  window.setTimeout(() => target.classList.remove(LOCATED_CLASS), LOCATED_MS);
  return true;
}
