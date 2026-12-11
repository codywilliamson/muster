import { itemSignature, stepIndex, type PaletteItem } from "../palette/items.ts";
import { el, setHidden, setText } from "./dom.ts";
import { createRow, setRowStatus } from "./palette-row.ts";
import { closeThen, openFrom } from "./popover-motion.ts";

// the command palette: a modal dialog holding a combobox over a listbox. the
// native <dialog> gives the focus trap, the inert page behind, Escape, and
// focus going back where it came from. results are worked out in the same task
// as the keystroke, so there is nothing to wait for. a row's node lives as long
// as what it shows: the live roster re-reads the list every second, and only
// the ticking ages are rewritten, so a slow click still lands on its row.

export interface PaletteDeps {
  /** what to list for a query, best first */
  items(query: string): PaletteItem[];
  run(item: PaletteItem): void;
  now(): number;
  /** called as it opens, before the first list is read */
  onOpen(): void;
}

export interface Palette {
  /** the rail button that opens it, for people on a mouse */
  button: HTMLButtonElement;
  root: HTMLDialogElement;
  isOpen(): boolean;
  toggle(): void;
  /** re-reads the list while open, so it follows the live roster */
  refresh(): void;
}

const LIST_ID = "palette-list";
const OPTION_ID = "palette-option-";
const GROUPS = { session: "Sessions", action: "Commands" } as const;
const GROUP_ORDER = ["session", "action"] as const;
/** what a keydown reports while an input method is still composing, where isComposing is not set */
const IME_KEYCODE = 229;
const IS_MAC = /mac|iphone|ipad/i.test(navigator.platform);
const CHORD = IS_MAC ? "Cmd+K" : "Ctrl+K";

const BUTTON_GLYPH =
  '<svg class="palette-button-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="m3 4.5 3.5 3.5L3 11.5M8.5 11.5H13" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';

function hint(key: string, does: string): HTMLElement {
  const item = el("span", "palette-hint");
  item.append(el("kbd", "key", key), does);
  return item;
}

export function createPalette(deps: PaletteDeps): Palette {
  const button = el("button", "tool palette-button");
  button.type = "button";
  button.innerHTML = BUTTON_GLYPH;
  button.setAttribute("aria-label", "command palette");
  button.setAttribute("aria-haspopup", "dialog");
  button.setAttribute("aria-keyshortcuts", "Control+K Meta+K");
  button.title = `command palette (${CHORD})`;

  const root = el("dialog", "palette");
  root.setAttribute("aria-label", "command palette");
  const box = el("div", "palette-box");
  const field = el("label", "palette-field");
  const input = el("input", "palette-input");
  input.type = "text";
  input.placeholder = "Jump to a session or run a command";
  input.autocomplete = "off";
  input.spellcheck = false;
  input.setAttribute("role", "combobox");
  input.setAttribute("aria-label", "jump to a session or run a command");
  input.setAttribute("aria-expanded", "true");
  input.setAttribute("aria-controls", LIST_ID);
  input.setAttribute("aria-autocomplete", "list");
  const escape = el("kbd", "key", "Esc");
  escape.setAttribute("aria-hidden", "true");
  field.append(input, escape);

  const list = el("div", "palette-list");
  list.id = LIST_ID;
  list.setAttribute("role", "listbox");
  list.setAttribute("aria-label", "sessions and commands");
  const empty = el("p", "palette-empty", "No session or command matches. Try a title, project, branch or agent.");
  setHidden(empty, true);
  const foot = el("p", "palette-foot");
  foot.setAttribute("aria-hidden", "true");
  foot.append(hint("Up", "and"), hint("Down", "to move"), hint("Enter", "to go"), hint("Esc", "to close"));
  const status = el("p", "visually-hidden");
  status.setAttribute("role", "status");
  box.append(field, list, empty, foot, status);
  root.append(box);

  const groups = new Map(
    GROUP_ORDER.map((kind) => {
      const group = el("div", "palette-group");
      group.setAttribute("role", "group");
      const label = el("div", "palette-group-label", GROUPS[kind]);
      label.id = `palette-group-${kind}`;
      group.setAttribute("aria-labelledby", label.id);
      group.append(label);
      setHidden(group, true);
      list.append(group);
      return [kind, group] as const;
    }),
  );

  interface Drawn {
    signature: string;
    row: HTMLElement;
  }

  let items: PaletteItem[] = [];
  let rows: HTMLElement[] = [];
  let drawn = new Map<string, Drawn>();
  let rowCount = 0;
  let active = -1;
  let closing = false;

  function setActive(index: number, reveal: boolean): void {
    const row = rows[index] ?? null;
    active = row ? index : -1;
    for (const other of rows) if (other !== row && other.getAttribute("aria-selected") === "true") other.setAttribute("aria-selected", "false");
    if (!row) {
      input.removeAttribute("aria-activedescendant");
      return;
    }
    row.setAttribute("aria-selected", "true");
    input.setAttribute("aria-activedescendant", row.id);
    if (reveal) row.scrollIntoView({ block: "nearest" });
  }

  // a row whose content is unchanged keeps its node; only its age is rewritten
  function rowFor(item: PaletteItem, now: number): Drawn {
    const signature = itemSignature(item);
    const kept = drawn.get(item.id);
    if (kept?.signature === signature) {
      if (item.kind === "session") setRowStatus(kept.row, item, now);
      return kept;
    }
    return { signature, row: createRow(item, OPTION_ID + ++rowCount, now) };
  }

  /** `keep` holds the highlighted row through a live refresh; a new query starts from the top */
  function draw(keep: boolean): void {
    const now = deps.now();
    const keptId = keep ? items[active]?.id : undefined;
    items = deps.items(input.value);
    const next = new Map<string, Drawn>();
    rows = items.map((item) => {
      const entry = rowFor(item, now);
      next.set(item.id, entry);
      return entry.row;
    });
    for (const [id, entry] of drawn) if (next.get(id)?.row !== entry.row) entry.row.remove();
    drawn = next;
    for (const [kind, group] of groups) {
      const members = rows.filter((_, index) => items[index]?.kind === kind);
      // the label is the group's first child; rows already in place are not touched
      members.forEach((row, index) => {
        if (group.children[index + 1] !== row) group.insertBefore(row, group.children[index + 1] ?? null);
      });
      setHidden(group, members.length === 0);
    }
    setHidden(list, rows.length === 0);
    setHidden(empty, rows.length > 0);
    input.setAttribute("aria-expanded", String(rows.length > 0));
    setText(status, rows.length === 0 ? "no matches" : `${rows.length} ${rows.length === 1 ? "result" : "results"}`);
    const kept = keptId === undefined ? -1 : items.findIndex((item) => item.id === keptId);
    setActive(kept >= 0 ? kept : rows.length > 0 ? 0 : -1, !keep);
  }

  function open(): void {
    if (root.open) return;
    closing = false;
    input.value = "";
    deps.onOpen();
    root.showModal();
    draw(false);
    list.scrollTop = 0;
    openFrom(box, button);
  }

  /** dismissed without choosing: fades out, and focus goes back where it was */
  function dismiss(): void {
    if (!root.open || closing) return;
    closing = true;
    closeThen(box, () => {
      closing = false;
      if (root.open) root.close();
    });
  }

  function choose(index: number): void {
    const item = items[index];
    if (!item) return;
    // the result is the feedback: close now, so the jump or the copy is the next thing seen
    root.close();
    deps.run(item);
  }

  button.addEventListener("click", open);
  input.addEventListener("input", () => draw(false));
  input.addEventListener("keydown", (event) => {
    // enter and the arrows belong to the input method while it is composing
    if (event.isComposing || event.keyCode === IME_KEYCODE) return;
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      setActive(stepIndex(rows.length, active, event.key === "ArrowDown" ? 1 : -1), true);
    } else if (event.key === "Enter") {
      event.preventDefault();
      choose(active);
    }
  });
  root.addEventListener("cancel", (event) => {
    event.preventDefault();
    dismiss();
  });
  // a click on the dialog itself is a click on the backdrop
  root.addEventListener("click", (event) => {
    if (event.target === root) dismiss();
  });
  // the field is the only place focus can be: a press on a row, the hints or the backdrop leaves it there
  root.addEventListener("mousedown", (event) => {
    if (event.target === input) return;
    event.preventDefault();
    input.focus();
  });
  list.addEventListener("pointermove", (event) => {
    const index = rows.indexOf((event.target as Element).closest<HTMLElement>(".palette-option") ?? list);
    if (index >= 0 && index !== active) setActive(index, false);
  });
  list.addEventListener("click", (event) => {
    const index = rows.indexOf((event.target as Element).closest<HTMLElement>(".palette-option") ?? list);
    if (index >= 0) choose(index);
  });

  return {
    button,
    root,
    isOpen: () => root.open,
    toggle() {
      if (root.open) dismiss();
      else open();
    },
    refresh() {
      if (root.open && !closing) draw(true);
    },
  };
}
