// alert settings, kept in localStorage. everything is off until asked for.

export interface AlertPrefs {
  /** desktop notifications */
  notify: boolean;
  /** also alert when a turn finishes, not only when a session needs you */
  turnDone: boolean;
  chime: boolean;
}

export const DEFAULT_ALERT_PREFS: AlertPrefs = { notify: false, turnDone: false, chime: false };

const STORAGE_KEY = "muster.alerts";

export function parseAlertPrefs(text: string | null): AlertPrefs {
  if (text === null) return { ...DEFAULT_ALERT_PREFS };
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch {
    return { ...DEFAULT_ALERT_PREFS };
  }
  if (typeof raw !== "object" || raw === null) return { ...DEFAULT_ALERT_PREFS };
  const record = raw as Record<string, unknown>;
  return { notify: record.notify === true, turnDone: record.turnDone === true, chime: record.chime === true };
}

// storage can throw (private mode, blocked cookies); prefs then last for the page only
export function loadAlertPrefs(): AlertPrefs {
  try {
    return parseAlertPrefs(localStorage.getItem(STORAGE_KEY));
  } catch {
    return { ...DEFAULT_ALERT_PREFS };
  }
}

export function saveAlertPrefs(prefs: AlertPrefs): void {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(prefs));
  } catch {
    // nothing to do
  }
}
