import type { BayGroup } from "../attention.ts";
import { sessionKey } from "../roster.ts";

// everything that decides where strips sit: which bay, what order, and how
// tall an open drawer is. the board only measures and animates when this
// string changes, so a tick where nothing moved costs one comparison.

export function boardShape(groups: readonly BayGroup[], openKeys: ReadonlySet<string>): string {
  return groups
    .map((group) => {
      const strips = group.sessions.map((session) => {
        const key = sessionKey(session);
        return openKeys.has(key) ? `${key}+${session.trail.length}+${session.children.length}` : key;
      });
      return `${group.bay}=${strips.join(",")}`;
    })
    .join("|");
}
