// keyboard map for the dashboard. pure, so the dom listener stays a thin shell.

export type KeyAction = "search" | "next" | "previous" | "copy" | "trail" | "legend" | "dismiss" | "palette";

export interface KeyPress {
  key: string;
  ctrlKey: boolean;
  metaKey: boolean;
  altKey: boolean;
  shiftKey?: boolean;
}

// not a letter: screen readers take the letters for quick navigation
export const TRAIL_KEY = ".";

const ACTIONS: Readonly<Record<string, KeyAction>> = {
  "/": "search",
  j: "next",
  ArrowDown: "next",
  k: "previous",
  ArrowUp: "previous",
  c: "copy",
  [TRAIL_KEY]: "trail",
  "?": "legend",
  Escape: "dismiss",
};

export const PALETTE_KEY = "k";

/** ctrl+k, or cmd+k on a mac: one modifier, never both, never with alt or shift */
function isPaletteChord(press: KeyPress): boolean {
  return press.key.toLowerCase() === PALETTE_KEY && press.ctrlKey !== press.metaKey && !press.altKey && press.shiftKey !== true;
}

/**
 * `typing` is true while focus is in a text field: every key but the palette chord belongs to the field then.
 * `modal` is true while the palette is open: the page behind it takes no keys at all
 */
export function keyAction(press: KeyPress, typing: boolean, modal = false): KeyAction | null {
  if (isPaletteChord(press)) return "palette";
  if (modal || typing || press.ctrlKey || press.metaKey || press.altKey) return null;
  return ACTIONS[press.key] ?? null;
}

/** the key one step away in display order; stops at the ends, starts at the nearest end */
export function stepKey(order: readonly string[], current: string | null, step: 1 | -1): string | null {
  if (order.length === 0) return null;
  const index = current === null ? -1 : order.indexOf(current);
  if (index < 0) return order[step === 1 ? 0 : order.length - 1] ?? null;
  return order[Math.max(0, Math.min(order.length - 1, index + step))] ?? null;
}

export const KEY_LEGEND: readonly { keys: readonly string[]; does: string }[] = [
  { keys: ["Ctrl", "K"], does: "command palette: jump to a session, run a command (Cmd+K on a Mac)" },
  { keys: ["/"], does: "search sessions" },
  { keys: ["j", "k"], does: "next, previous session (arrows work too)" },
  { keys: ["c"], does: "copy the resume command, or the path when there is none" },
  { keys: ["Enter"], does: "copy the folder path" },
  { keys: [TRAIL_KEY], does: "open or close the session's trail and subagents" },
  { keys: ["Esc"], does: "clear the search, close this panel" },
  { keys: ["?"], does: "show or hide this panel" },
];
