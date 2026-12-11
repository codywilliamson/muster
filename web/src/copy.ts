import type { Session } from "./roster.ts";

// what gets copied for a session, and the words that confirm it

export const COPY_FEEDBACK = {
  path: "path copied",
  resume: "resume copied, run it in this folder",
  blocked: "copy blocked",
} as const;

export interface CopyTarget {
  text: string;
  /** what to say once it is on the clipboard */
  done: string;
}

/** the resume command when the agent has one, otherwise the folder path */
export function quickCopyTarget(session: Pick<Session, "resume_command" | "cwd">): CopyTarget {
  return session.resume_command === null
    ? { text: session.cwd, done: COPY_FEEDBACK.path }
    : { text: session.resume_command, done: COPY_FEEDBACK.resume };
}

// a check: it is on the clipboard
export const COPIED_GLYPH =
  '<svg class="copied-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="m3.5 8.5 3 3 6-6.5" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>';

// a return arrow: back into the session
export const RESUME_GLYPH =
  '<svg class="resume-glyph" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="M6 4.5 2.5 8 6 11.5M3 8h7a3.5 3.5 0 0 1 3.5 3.5V13" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';
