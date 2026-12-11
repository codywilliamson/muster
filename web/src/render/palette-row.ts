import { BAY_COPY, BAY_GLYPH } from "../bays.ts";
import { splitByRanges } from "../palette/fuzzy.ts";
import type { Marked, PaletteItem, SessionItem } from "../palette/items.ts";
import { elapsedSince, formatDuration } from "../time.ts";
import { el, setText } from "./dom.ts";

// one option in the palette's list. session text is session-controlled, so
// every piece goes in as a text node; matches are wrapped in <mark>.

const ACTION_GLYPH =
  '<svg class="palette-action-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="m5 4 4 4-4 4" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';

const STATUS_CLASS = "palette-status";

function marked(className: string, part: Marked): HTMLElement {
  const node = el("span", className);
  for (const run of splitByRanges(part.text, part.ranges)) {
    node.append(run.hit ? el("mark", "palette-hit", run.text) : document.createTextNode(run.text));
  }
  return node;
}

/** the words on the right of a session row: its state and how long it has been in it */
export function sessionStatus(item: SessionItem, now: number): string {
  return `${BAY_COPY[item.bay].label} · ${formatDuration(elapsedSince(item.stateSince, now))}`;
}

/** rewrites a session row's ticking status in place, so the row itself never has to be rebuilt for it */
export function setRowStatus(row: HTMLElement, item: SessionItem, now: number): void {
  const status = row.querySelector<HTMLElement>(`.${STATUS_CLASS}`);
  if (status) setText(status, sessionStatus(item, now));
}

function sessionRow(item: SessionItem, now: number): HTMLElement[] {
  const glyph = el("span", "palette-glyph");
  glyph.innerHTML = BAY_GLYPH[item.bay];
  const text = el("span", "palette-text");
  const detail = el("span", "palette-detail");
  detail.append(marked("palette-project", item.project));
  if (item.branch) detail.append(" on ", marked("palette-branch", item.branch));
  detail.append(" · ", marked("palette-agent", item.agent));
  text.append(marked("palette-title", item.title), detail);
  return [glyph, text, el("span", STATUS_CLASS, sessionStatus(item, now))];
}

export function createRow(item: PaletteItem, id: string, now: number): HTMLElement {
  const row = el("div", "palette-option");
  row.id = id;
  row.setAttribute("role", "option");
  row.setAttribute("aria-selected", "false");
  row.dataset.kind = item.kind;
  if (item.kind === "session") {
    row.dataset.bay = item.bay;
    row.append(...sessionRow(item, now));
  } else {
    const glyph = el("span", "palette-glyph");
    glyph.innerHTML = ACTION_GLYPH;
    const text = el("span", "palette-text");
    text.append(marked("palette-title", item.label), el("span", "palette-detail", item.detail));
    row.append(glyph, text);
  }
  return row;
}
