import { el } from "./dom.ts";

// the header search box. `/` focuses it from anywhere; escape clears and leaves it.

export interface SearchField {
  root: HTMLElement;
  focus(): void;
  /** empties the box and reports the empty query; false when it was already empty */
  clear(): boolean;
}

const GLYPH =
  '<svg class="search-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><circle cx="7" cy="7" r="4.25" fill="none" stroke="currentColor" stroke-width="1.6"/><path d="m10.4 10.4 3.1 3.1" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>';

export function createSearchField(onQuery: (query: string) => void): SearchField {
  const root = el("label", "search");
  const glyph = el("span", "search-icon");
  glyph.innerHTML = GLYPH;
  const input = el("input", "search-input");
  input.type = "search";
  input.placeholder = "search";
  input.autocomplete = "off";
  input.spellcheck = false;
  input.setAttribute("aria-label", "search sessions");
  input.setAttribute("aria-keyshortcuts", "/");
  const hint = el("kbd", "search-key", "/");
  hint.setAttribute("aria-hidden", "true");
  root.append(glyph, input, hint);

  function clear(): boolean {
    if (input.value === "") return false;
    input.value = "";
    onQuery("");
    return true;
  }

  input.addEventListener("input", () => onQuery(input.value));
  input.addEventListener("keydown", (event) => {
    if (event.key !== "Escape") return;
    event.preventDefault();
    clear();
    input.blur();
  });

  return {
    root,
    focus() {
      input.focus();
      input.select();
    },
    clear,
  };
}
