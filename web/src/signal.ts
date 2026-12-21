import type { Bay, BayCounts } from "./attention.ts";

// the background-tab signal: document title and favicon follow the loudest bay

export const APP_NAME = "muster";

export function documentTitle(counts: BayCounts): string {
  if (counts.needs_you > 0) return `(${counts.needs_you}) ${APP_NAME}`;
  if (counts.your_move > 0) return `${APP_NAME} · ${counts.your_move} your move`;
  return APP_NAME;
}

export function loudestBay(counts: BayCounts): Bay | null {
  if (counts.needs_you > 0) return "needs_you";
  if (counts.your_move > 0) return "your_move";
  if (counts.working > 0) return "working";
  if (counts.standing_by > 0) return "standing_by";
  if (counts.done > 0) return "done";
  return null;
}

// the favicon reuses the bay silhouettes so it reads even in grayscale tab strips
const FAVICON_COLORS: Record<Bay | "none", string> = {
  needs_you: "#f0a020",
  your_move: "#3dbb84",
  working: "#4f9be8",
  standing_by: "#8a94a3",
  done: "#687683",
  none: "#8a94a3",
};

export function faviconSvg(bay: Bay | null, offline: boolean): string {
  const color = FAVICON_COLORS[bay ?? "none"];
  const opacity = offline ? 0.45 : 1;
  const shape =
    bay === "needs_you"
      ? `<path d="M16 1 31 16 16 31 1 16Z" fill="${color}"/><path d="M16 8v10M16 22.5v1" stroke="#1b1206" stroke-width="3.6" stroke-linecap="round"/>`
      : bay === "your_move"
        ? `<circle cx="16" cy="16" r="14" fill="${color}"/><path d="m9.5 16.5 4.2 4.2 8.6-8.9" stroke="#06170f" stroke-width="3.4" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`
        : bay === "working"
          ? `<circle cx="16" cy="16" r="12" fill="none" stroke="${color}" stroke-width="3.5"/><circle cx="16" cy="16" r="5.5" fill="${color}"/>`
          : `<circle cx="16" cy="16" r="12" fill="none" stroke="${color}" stroke-width="3.5"/><path d="M10 16h12" stroke="${color}" stroke-width="3.5" stroke-linecap="round"/>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" opacity="${opacity}">${shape}</svg>`;
}

export function applySignal(counts: BayCounts, offline: boolean, icon: HTMLLinkElement): void {
  const title = documentTitle(counts);
  if (document.title !== title) document.title = title;
  const bay = loudestBay(counts);
  const href = !offline && (!bay || bay === "done" || bay === "standing_by")
    ? "favicon.svg"
    : `data:image/svg+xml,${encodeURIComponent(faviconSvg(bay, offline))}`;
  if (icon.getAttribute("href") !== href) icon.setAttribute("href", href);
}
