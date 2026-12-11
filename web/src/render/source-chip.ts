import type { SourceHealth } from "../roster.ts";
import { sourceWarning } from "../sources.ts";
import { el, setHidden, setText } from "./dom.ts";

// header warning for a reader that keeps failing. hidden while all is well.

export interface SourceChip {
  root: HTMLElement;
  set(sources: readonly SourceHealth[]): void;
}

const GLYPH =
  '<svg class="source-warn-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="M8 2 14.5 13.5h-13Z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6.5v3.2M8 11.6v.2" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>';

export function createSourceChip(): SourceChip {
  const root = el("p", "source-warn");
  root.setAttribute("role", "status");
  const glyph = el("span", "source-warn-icon");
  glyph.innerHTML = GLYPH;
  const text = el("span", "source-warn-text");
  root.append(glyph, text);
  setHidden(root, true);

  return {
    root,
    set(sources) {
      const warning = sourceWarning(sources);
      setHidden(root, warning === null);
      setText(text, warning ?? "");
    },
  };
}
