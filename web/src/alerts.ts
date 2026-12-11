import { createChime } from "./chime.ts";
import { planNotices, type Notice } from "./notify.ts";
import { notifyBlockedReason, readNotifyFacts } from "./notify-support.ts";
import { loadAlertPrefs, saveAlertPrefs, type AlertPrefs } from "./prefs.ts";
import type { Session } from "./roster.ts";

// the browser side of alerts: permission, the Notification api, the chime and
// the saved settings. what to send is decided by planNotices.

export interface Alerts {
  prefs(): AlertPrefs;
  /** why desktop notifications can't work here, or null */
  blocked(): string | null;
  /** asked for, permitted and possible */
  notifying(): boolean;
  /** the bell: off turns on (asking the browser first), on turns off */
  toggleNotify(): Promise<void>;
  set(patch: Partial<AlertPrefs>): void;
  /** call with every fresh, unfiltered roster */
  onRoster(sessions: readonly Session[]): void;
}

const ICON_URL = "icon.svg";

export function createAlerts(onChange: () => void, onOpen: (key: string) => void): Alerts {
  let prefs = loadAlertPrefs();
  let previous: readonly Session[] | null = null;
  let seen: string[] = [];
  const chime = createChime();

  const blocked = (): string | null => notifyBlockedReason(readNotifyFacts());
  const notifying = (): boolean => prefs.notify && blocked() === null && Notification.permission === "granted";

  function update(patch: Partial<AlertPrefs>): void {
    prefs = { ...prefs, ...patch };
    saveAlertPrefs(prefs);
    onChange();
  }

  const open = new Map<string, Notification>();

  function show(notice: Notice): void {
    try {
      // a same-tag replacement doesn't alert again, so close the old one first
      open.get(notice.tag)?.close();
      const popup = new Notification(notice.title, { body: notice.body, tag: notice.tag, icon: ICON_URL });
      open.set(notice.tag, popup);
      popup.onclose = () => {
        if (open.get(notice.tag) === popup) open.delete(notice.tag);
      };
      popup.onclick = () => {
        window.focus();
        popup.close();
        onOpen(notice.key);
      };
    } catch {
      // some browsers only allow notifications from a service worker; stay quiet there
    }
  }

  // after a reload the chime needs one gesture before the browser lets it sound
  if (prefs.chime) {
    const arm = (): void => chime.arm();
    window.addEventListener("pointerdown", arm, { once: true });
    window.addEventListener("keydown", arm, { once: true });
  }

  return {
    prefs: () => prefs,
    blocked,
    notifying,
    async toggleNotify() {
      if (prefs.notify && notifying()) {
        update({ notify: false });
        return;
      }
      if (blocked() !== null) return;
      // the permission prompt only ever comes from this click
      try {
        const permission = await Notification.requestPermission();
        update({ notify: permission === "granted" });
      } catch {
        update({ notify: false });
      }
    },
    set(patch) {
      if (patch.chime) chime.arm();
      update(patch);
    },
    onRoster(sessions) {
      const sendDesktop = notifying();
      const alerting = sendDesktop || prefs.chime;
      const plan = planNotices(previous, sessions, seen, {
        needsYou: alerting,
        turnDone: alerting && prefs.turnDone,
        attending: document.visibilityState === "visible" && document.hasFocus(),
      });
      previous = sessions;
      seen = plan.seen;
      if (plan.notices.length === 0) return;
      if (sendDesktop) plan.notices.forEach(show);
      if (prefs.chime) chime.play();
    },
  };
}
