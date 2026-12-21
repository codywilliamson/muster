import { el, setAttr, setHidden, setText } from "./dom.ts";

// one floating card for the whole map: shows the hovered or focused node's
// detail. the rows are visual only (aria-hidden); every node already carries
// the same facts in its accessible name. the one real control is an optional
// action button, reachable by mouse and by tab from the node.

export interface DetailRow {
  text: string;
  className?: string;
}

export type DetailSource = () => DetailRow[];

export interface DetailAction {
  /** the visible words on the button */
  label: string;
  /** the accessible name */
  name: string;
  /** svg markup shown before the label */
  glyph: string;
  run(): void;
}

export type DetailActionSource = () => DetailAction | null;

export interface MapDetail {
  root: HTMLElement;
  show(anchor: HTMLElement, source: DetailSource, action?: DetailActionSource, secondary?: DetailActionSource): void;
  /** asks to close the card; it stays while the pointer or focus is on the anchor or the card */
  hide(anchor: HTMLElement): void;
  /** re-reads the current source so durations keep ticking */
  refresh(): void;
  flash(anchor: HTMLElement, text: string): void;
  /** moves focus to the action button; false when there is none */
  focusAction(anchor: HTMLElement): boolean;
}

const GAP_PX = 8;
const FLASH_MS = 1600;
/** long enough to cross the gap between a node and the card */
const HIDE_GRACE_MS = 350;

export function createMapDetail(host: HTMLElement): MapDetail {
  const root = el("div", "map-detail");
  const rowsHost = el("div", "map-detail-rows");
  rowsHost.setAttribute("aria-hidden", "true");
  const button = el("button", "map-detail-action");
  button.type = "button";
  const buttonGlyph = el("span", "map-detail-action-glyph");
  const buttonText = el("span");
  button.append(buttonGlyph, buttonText);
  const flashLine = el("p", "map-detail-flash");
  flashLine.setAttribute("aria-hidden", "true");
  const secondaryButton = el("button", "map-detail-action");
  secondaryButton.type = "button";
  root.append(rowsHost, button, secondaryButton, flashLine);
  setHidden(root, true);
  setHidden(button, true);
  setHidden(secondaryButton, true);
  setHidden(flashLine, true);

  let anchor: HTMLElement | null = null;
  let source: DetailSource | null = null;
  let actionSource: DetailActionSource | null = null;
  let action: DetailAction | null = null;
  let secondarySource: DetailActionSource | null = null;
  let secondaryAction: DetailAction | null = null;
  let flashTimer = 0;
  let hideTimer = 0;

  function draw(): void {
    if (!anchor || !source) return;
    rowsHost.replaceChildren(...source().map((row) => el("p", row.className ?? "map-detail-row", row.text)));
    action = actionSource?.() ?? null;
    setHidden(button, action === null);
    secondaryAction = secondarySource?.() ?? null;
    setHidden(secondaryButton, secondaryAction === null);
    if (secondaryAction) {
      setText(secondaryButton, secondaryAction.label);
      setAttr(secondaryButton, "aria-label", secondaryAction.name);
    }
    if (action) {
      if (buttonGlyph.dataset.glyph !== action.glyph) {
        buttonGlyph.dataset.glyph = action.glyph;
        buttonGlyph.innerHTML = action.glyph;
      }
      setText(buttonText, action.label);
      setAttr(button, "aria-label", action.name);
    }
  }

  function place(): void {
    if (!anchor) return;
    const box = host.getBoundingClientRect();
    const target = anchor.getBoundingClientRect();
    const width = root.offsetWidth;
    const height = root.offsetHeight;
    const left = Math.max(0, Math.min(target.left - box.left, host.clientWidth - width));
    const below = target.bottom - box.top + GAP_PX;
    const roomBelow = window.innerHeight - target.bottom > height + GAP_PX;
    const top = roomBelow || target.top < height + GAP_PX ? below : target.top - box.top - height - GAP_PX;
    root.style.transform = `translate(${Math.round(left)}px, ${Math.round(top)}px)`;
  }

  function close(): void {
    anchor = null;
    source = null;
    actionSource = null;
    secondarySource = null;
    secondaryAction = null;
    action = null;
    setHidden(root, true);
    setHidden(flashLine, true);
  }

  const held = (node: HTMLElement): boolean => node.matches(":hover") || node.contains(document.activeElement);

  function closeUnlessHeld(): void {
    if (anchor && !held(anchor) && !held(root)) close();
  }

  function closeSoon(): void {
    window.clearTimeout(hideTimer);
    hideTimer = window.setTimeout(closeUnlessHeld, HIDE_GRACE_MS);
  }

  root.addEventListener("mouseleave", closeSoon);
  root.addEventListener("focusout", closeSoon);
  button.addEventListener("click", () => action?.run());
  secondaryButton.addEventListener("click", () => secondaryAction?.run());
  secondaryButton.addEventListener("keydown", (event) => {
    if (event.key !== "Tab" || !anchor) return;
    (event.shiftKey && action ? button : anchor).focus({ preventScroll: true });
    if (event.shiftKey) event.preventDefault();
  });
  // the card sits at the end of the map, so tab order is put right by hand:
  // both directions land back on the node, and tab then carries on from there
  button.addEventListener("keydown", (event) => {
    if (event.key !== "Tab" || !anchor) return;
    if (!event.shiftKey && secondaryAction) return;
    anchor.focus({ preventScroll: true });
    if (event.shiftKey) event.preventDefault();
  });

  return {
    root,
    show(next, nextSource, nextAction, nextSecondary) {
      window.clearTimeout(hideTimer);
      if (anchor !== next) setHidden(flashLine, true);
      anchor = next;
      source = nextSource;
      actionSource = nextAction ?? null;
      secondarySource = nextSecondary ?? null;
      draw();
      setHidden(root, false);
      place();
    },
    hide(from) {
      if (anchor === from) closeSoon();
    },
    refresh() {
      if (!anchor) return;
      if (!anchor.isConnected) {
        close();
        return;
      }
      draw();
      place();
    },
    flash(from, text) {
      if (anchor !== from) return;
      setText(flashLine, text);
      setHidden(flashLine, false);
      place();
      window.clearTimeout(flashTimer);
      flashTimer = window.setTimeout(() => {
        setHidden(flashLine, true);
        place();
      }, FLASH_MS);
    },
    focusAction(from) {
      if (anchor !== from || (action === null && secondaryAction === null)) return false;
      (action ? button : secondaryButton).focus({ preventScroll: true });
      return true;
    },
  };
}
