import type { Bay } from "./attention.ts";
import type { Session } from "./roster.ts";

// words and shapes for each bay. state never rides on color alone:
// every bay has its own glyph silhouette and its own label.
export interface BayCopy {
  label: string;
  heading: string;
  /** what the duration next to the label means */
  agePrefix: string;
}

export const BAY_COPY: Record<Bay, BayCopy> = {
  needs_you: { label: "Needs you", heading: "Needs you", agePrefix: "waiting" },
  your_move: { label: "Your move", heading: "Just finished", agePrefix: "done" },
  working: { label: "Working", heading: "Working", agePrefix: "for" },
  done: { label: "Done", heading: "Done", agePrefix: "idle" },
  standing_by: { label: "Standing by", heading: "Standing by", agePrefix: "idle" },
};

/** the word before the duration: a stale session has not been idle, it has been quiet */
export function agePrefixOf(session: Pick<Session, "stale">, bay: Bay): string {
  return session.stale ? STALE_AGE_PREFIX : BAY_COPY[bay].agePrefix;
}

export const STALE_AGE_PREFIX = "quiet";
export const STALE_NOTE = "may still be running";

const SVG_OPEN = '<svg class="glyph" viewBox="0 0 24 24" aria-hidden="true" focusable="false">';

// diamond with a bar: the one shape on the board that points at you
const NEEDS_YOU = `${SVG_OPEN}<path class="glyph-fill" d="M12 1.8 22.2 12 12 22.2 1.8 12Z"/><path class="glyph-cut" d="M12 6.8v6.4M12 16.2v.9" stroke-width="2.6" stroke-linecap="round" fill="none"/></svg>`;

// filled disc with a check: done, over to you
const YOUR_MOVE = `${SVG_OPEN}<circle class="glyph-fill" cx="12" cy="12" r="10"/><path class="glyph-cut" d="m7.4 12.3 3 3 6.2-6.4" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" fill="none"/></svg>`;

// ring with a core: the core breathes while the agent works
const WORKING = `${SVG_OPEN}<circle class="glyph-ring" cx="12" cy="12" r="9" fill="none" stroke-width="2.2"/><circle class="glyph-core" cx="12" cy="12" r="4.2"/></svg>`;

// hollow ring with a rest bar: present, nothing happening
const STANDING_BY = `${SVG_OPEN}<circle class="glyph-ring" cx="12" cy="12" r="9" fill="none" stroke-width="2"/><path class="glyph-ring" d="M8 12h8" stroke-width="2" stroke-linecap="round" fill="none"/></svg>`;

export const BAY_GLYPH: Record<Bay, string> = {
  needs_you: NEEDS_YOU,
  your_move: YOUR_MOVE,
  working: WORKING,
  standing_by: STANDING_BY,
  done: `${SVG_OPEN}<circle class="glyph-ring" cx="12" cy="12" r="9" fill="none" stroke-width="2"/><path class="glyph-ring" d="m8 12 2.7 2.7L16 9" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" fill="none"/></svg>`,
};
