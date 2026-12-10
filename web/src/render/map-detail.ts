import { el, setHidden } from "./dom.ts";

// one floating card for the whole map: shows the hovered or focused node's
// detail. it is visual only (aria-hidden); every node already carries the
// same facts in its accessible name.

export interface DetailRow {
  text: string;
  className?: string;
}

export type DetailSource = () => DetailRow[];

export interface MapDetail {
  root: HTMLElement;
  show(anchor: HTMLElement, source: DetailSource): void;
  hide(anchor: HTMLElement): void;
  /** re-reads the current source so durations keep ticking */
  refresh(): void;
  flash(anchor: HTMLElement, text: string): void;
}

const GAP_PX = 8;
const FLASH_MS = 1600;

export function createMapDetail(host: HTMLElement): MapDetail {
  const root = el("div", "map-detail");
  root.setAttribute("aria-hidden", "true");
  setHidden(root, true);
  let anchor: HTMLElement | null = null;
  let source: DetailSource | null = null;
  let flashText: string | null = null;
  let flashTimer = 0;

  function draw(): void {
    if (!anchor || !source) return;
    const rows = source();
    if (flashText) rows.push({ text: flashText, className: "map-detail-flash" });
    root.replaceChildren(...rows.map((row) => el("p", row.className ?? "map-detail-row", row.text)));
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

  return {
    root,
    show(next, nextSource) {
      if (anchor !== next) flashText = null;
      anchor = next;
      source = nextSource;
      draw();
      setHidden(root, false);
      place();
    },
    hide(from) {
      // focus and hover can both hold the card; only the current anchor clears it
      if (anchor !== from || from.matches(":hover") || from === document.activeElement) return;
      anchor = null;
      source = null;
      setHidden(root, true);
    },
    refresh() {
      if (!anchor) return;
      if (!anchor.isConnected) {
        anchor = null;
        setHidden(root, true);
        return;
      }
      draw();
      place();
    },
    flash(from, text) {
      if (anchor !== from) return;
      flashText = text;
      draw();
      window.clearTimeout(flashTimer);
      flashTimer = window.setTimeout(() => {
        flashText = null;
        draw();
      }, FLASH_MS);
    },
  };
}
