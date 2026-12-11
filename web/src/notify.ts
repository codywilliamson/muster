import { agentLabel } from "./agents.ts";
import { displayTitle } from "./labels.ts";
import { sessionKey, type Session } from "./roster.ts";

// which state changes are worth a notification. pure: takes the roster before
// and after plus what was already handled, returns what to send and the new
// memory. the caller owns the Notification api and the sound.

export type NoticeKind = "needs_you" | "turn_done";

export interface Notice {
  /** sessionKey of the session, for jumping back to its strip */
  key: string;
  kind: NoticeKind;
  title: string;
  body: string;
  /** one per session, so a newer notice replaces the older one */
  tag: string;
}

export interface NoticeWants {
  needsYou: boolean;
  turnDone: boolean;
  /** the dashboard is visible and focused: the board itself is the signal */
  attending: boolean;
}

export interface NoticePlan {
  notices: Notice[];
  /** marks to hand back on the next call */
  seen: string[];
}

export const MAX_SEEN_MARKS = 500;
const TAG_PREFIX = "muster:";
const BODY_SEPARATOR = " · ";

const TITLE_SUFFIX: Record<NoticeKind, string> = {
  needs_you: "needs you",
  turn_done: "finished its turn",
};

/** one mark per session per state change */
function markOf(session: Session): string {
  return `${sessionKey(session)}|${session.state}|${session.state_since}`;
}

function kindOf(before: Session | undefined, after: Session): NoticeKind | null {
  if (after.state === "needs_you") {
    return before?.state === "needs_you" && before.state_since === after.state_since ? null : "needs_you";
  }
  if (after.state === "idle" && before?.state === "working") return "turn_done";
  return null;
}

function wanted(kind: NoticeKind, wants: NoticeWants): boolean {
  if (wants.attending) return false;
  return kind === "needs_you" ? wants.needsYou : wants.turnDone;
}

function noticeFor(session: Session, kind: NoticeKind): Notice {
  const key = sessionKey(session);
  return {
    key,
    kind,
    title: `${displayTitle(session)} ${TITLE_SUFFIX[kind]}`,
    body: [agentLabel(session.agent), session.project, session.activity].filter(Boolean).join(BODY_SEPARATOR),
    tag: `${TAG_PREFIX}${key}`,
  };
}

/** `previous` is null on the first roster of a page load, which never notifies */
export function planNotices(
  previous: readonly Session[] | null,
  next: readonly Session[],
  seen: readonly string[],
  wants: NoticeWants,
): NoticePlan {
  const marks = new Set(seen);
  const before = new Map((previous ?? []).map((s) => [sessionKey(s), s]));
  const notices: Notice[] = [];
  for (const session of next) {
    const mark = markOf(session);
    const fresh = !marks.has(mark);
    // marked even when nothing is sent, so a skipped change never fires late
    marks.add(mark);
    if (previous === null || !fresh) continue;
    const kind = kindOf(before.get(sessionKey(session)), session);
    if (kind !== null && wanted(kind, wants)) notices.push(noticeFor(session, kind));
  }
  return { notices, seen: [...marks].slice(-MAX_SEEN_MARKS) };
}
