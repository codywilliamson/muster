import { agentLabel } from "../agents.ts";
import { KEY_LEGEND } from "../keys.ts";
import type { AlertPrefs } from "../prefs.ts";
import type { SourceHealth } from "../roster.ts";
import { sourceLine } from "../sources.ts";
import { el, setAttr, setHidden, setText } from "./dom.ts";
import { closeThen, openFrom } from "./popover-motion.ts";

// the `?` panel: key legend, the quieter alert options, and every reader's
// status. it is a plain disclosure, not a modal: the board stays live behind it.

export interface LegendAlerts {
  prefs: AlertPrefs;
  /** why desktop notifications can't work here, or null */
  blocked: string | null;
}

export interface Legend {
  button: HTMLButtonElement;
  panel: HTMLElement;
  toggle(): void;
  /** false when it was already closed */
  close(): boolean;
  setAlerts(alerts: LegendAlerts): void;
  setSources(sources: readonly SourceHealth[]): void;
}

const PANEL_ID = "legend-panel";

function heading(text: string): HTMLElement {
  return el("h3", "legend-heading", text);
}

function keyRows(): HTMLElement {
  const list = el("dl", "legend-keys");
  for (const row of KEY_LEGEND) {
    const keys = el("dt", "legend-key");
    keys.append(...row.keys.map((key) => el("kbd", "key", key)));
    list.append(keys, el("dd", "legend-does", row.does));
  }
  return list;
}

function option(text: string, onChange: (checked: boolean) => void): { root: HTMLElement; input: HTMLInputElement } {
  const root = el("label", "legend-option");
  const input = el("input");
  input.type = "checkbox";
  input.addEventListener("change", () => onChange(input.checked));
  root.append(input, el("span", undefined, text));
  return { root, input };
}

export function createLegend(onPrefs: (patch: Partial<AlertPrefs>) => void): Legend {
  const button = el("button", "tool legend-button", "?");
  button.type = "button";
  button.setAttribute("aria-label", "keys and settings");
  button.setAttribute("aria-keyshortcuts", "?");
  button.setAttribute("aria-controls", PANEL_ID);
  button.setAttribute("aria-expanded", "false");
  button.title = "keys and settings (?)";

  const panel = el("section", "legend");
  panel.id = PANEL_ID;
  panel.tabIndex = -1;
  panel.setAttribute("aria-label", "keys and settings");
  setHidden(panel, true);

  const notifyLine = el("p", "legend-note");
  const turnDone = option("Also alert when a turn finishes", (checked) => onPrefs({ turnDone: checked }));
  const chime = option("Soft chime with each alert", (checked) => onPrefs({ chime: checked }));
  const alertsNote = el("p", "legend-note", "Alerts stay quiet while this tab is in front of you.");

  const sourcesList = el("ul", "legend-sources");
  sourcesList.setAttribute("role", "list");
  const sourcesEmpty = el("p", "legend-note", "This muster build does not report on its readers.");
  let drawnSources = "";

  panel.append(
    heading("Keys"),
    keyRows(),
    heading("Alerts"),
    notifyLine,
    turnDone.root,
    chime.root,
    alertsNote,
    heading("Readers"),
    sourcesList,
    sourcesEmpty,
  );

  // `open` is what was asked for; the panel itself stays in the page a moment longer while it fades
  let open = false;

  function setOpen(next: boolean): void {
    if (next === open) return;
    open = next;
    button.setAttribute("aria-expanded", String(next));
    if (next) {
      setHidden(panel, false);
      openFrom(panel, button);
    } else {
      closeThen(panel, () => setHidden(panel, !open));
    }
  }

  function close(): boolean {
    if (!open) return false;
    const hadFocus = panel.contains(document.activeElement);
    setOpen(false);
    if (hadFocus) button.focus();
    return true;
  }

  function toggle(): void {
    if (open) {
      close();
      return;
    }
    setOpen(true);
    panel.focus({ preventScroll: true });
  }

  button.addEventListener("click", toggle);
  // a click anywhere else puts the panel away
  document.addEventListener("pointerdown", (event) => {
    if (!open || !(event.target instanceof Node)) return;
    if (!panel.contains(event.target) && !button.contains(event.target)) setOpen(false);
  });

  return {
    button,
    panel,
    toggle,
    close,
    setAlerts({ prefs, blocked }) {
      const state = blocked !== null ? `unavailable (${blocked})` : prefs.notify ? "on" : "off, the bell turns them on";
      setText(notifyLine, `Desktop notifications when a session needs you: ${state}.`);
      turnDone.input.checked = prefs.turnDone;
      chime.input.checked = prefs.chime;
    },
    setSources(sources) {
      const key = JSON.stringify(sources);
      if (key === drawnSources) return;
      drawnSources = key;
      setHidden(sourcesEmpty, sources.length > 0);
      setHidden(sourcesList, sources.length === 0);
      sourcesList.replaceChildren(
        ...sources.map((source) => {
          const row = el("li", "legend-source");
          row.dataset.status = source.status;
          const mark = el("span", "legend-source-mark");
          setAttr(mark, "aria-hidden", "true");
          row.append(mark, el("span", "legend-source-agent", agentLabel(source.agent)), el("span", "legend-source-status", sourceLine(source)));
          return row;
        }),
      );
    },
  };
}
