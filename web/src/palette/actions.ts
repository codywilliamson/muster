import { displayTitle } from "../labels.ts";
import { sessionKey, type Session } from "../roster.ts";
import type { View } from "../view.ts";

// what the palette can do besides jumping to a session. the list depends only
// on the facts passed in, so it can be tested without a page.

export type ActionId =
  | "copy-resume"
  | "copy-path"
  | "open-trail"
  | "switch-view"
  | "toggle-notify"
  | "toggle-chime"
  | "clear-search"
  | "show-keys";

export interface PaletteFacts {
  view: View;
  /** desktop notifications are on and permitted */
  notifying: boolean;
  /** why notifications can't work here, or null */
  notifyBlocked: string | null;
  chime: boolean;
  /** a search or an agent filter is hiding sessions */
  filtering: boolean;
  /** the session the per-session actions act on: the focused one, else the one that most needs you */
  target: Session | null;
}

export interface PaletteAction {
  id: ActionId;
  label: string;
  /** the quiet second line: what it acts on, or what it will change */
  detail: string;
  /** extra words that should find it */
  keywords: string;
  /** the session it acts on, when it acts on one */
  sessionKey: string | null;
}

const hasTrail = (session: Session): boolean => session.trail.length > 0 || session.children.length > 0;

export function paletteActions(facts: PaletteFacts): PaletteAction[] {
  const actions: PaletteAction[] = [];
  const { target } = facts;
  if (target) {
    const key = sessionKey(target);
    const detail = `for ${displayTitle(target)}`;
    if (target.resume_command !== null) {
      actions.push({ id: "copy-resume", label: "Copy resume command", detail, keywords: "reopen continue", sessionKey: key });
    }
    actions.push({ id: "copy-path", label: "Copy path", detail, keywords: "folder directory cwd", sessionKey: key });
    if (hasTrail(target)) {
      actions.push({ id: "open-trail", label: "Open trail", detail, keywords: "steps history subagents drawer", sessionKey: key });
    }
  }
  const other = facts.view === "board" ? "Map" : "Board";
  actions.push({ id: "switch-view", label: `Switch to ${other}`, detail: `now showing the ${facts.view}`, keywords: "view board map", sessionKey: null });
  actions.push(
    facts.notifyBlocked !== null
      ? { id: "toggle-notify", label: "Notifications unavailable", detail: facts.notifyBlocked, keywords: "desktop alerts bell", sessionKey: null }
      : {
          id: "toggle-notify",
          label: `Turn notifications ${facts.notifying ? "off" : "on"}`,
          detail: `desktop notifications are ${facts.notifying ? "on" : "off"}`,
          keywords: "desktop alerts bell",
          sessionKey: null,
        },
  );
  actions.push({
    id: "toggle-chime",
    label: `Turn chime ${facts.chime ? "off" : "on"}`,
    detail: `the soft chime is ${facts.chime ? "on" : "off"}`,
    keywords: "sound audio alerts",
    sessionKey: null,
  });
  if (facts.filtering) {
    actions.push({ id: "clear-search", label: "Clear search", detail: "show every session again", keywords: "filter reset all agents", sessionKey: null });
  }
  actions.push({ id: "show-keys", label: "Keys and settings", detail: "the ? panel", keywords: "help shortcuts legend readers", sessionKey: null });
  return actions;
}
