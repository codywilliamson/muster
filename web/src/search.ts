import { compactModel, displayTitle } from "./labels.ts";
import type { Session } from "./roster.ts";

// header search: every whitespace-separated term must appear somewhere in
// what a strip shows about the session. the folder path is left out on purpose,
// since a home folder name would match every session.

export function searchTerms(query: string): string[] {
  return query.toLowerCase().split(/\s+/).filter((term) => term !== "");
}

function haystack(session: Session): string {
  return [
    displayTitle(session),
    session.project,
    session.branch,
    session.agent,
    session.model,
    compactModel(session.model),
    session.activity,
  ]
    .filter((part): part is string => part !== null)
    .join("\n")
    .toLowerCase();
}

export function matchesSearch(session: Session, terms: readonly string[]): boolean {
  if (terms.length === 0) return true;
  const text = haystack(session);
  return terms.every((term) => text.includes(term));
}

export function filterSessions(sessions: readonly Session[], query: string): Session[] {
  const terms = searchTerms(query);
  return sessions.filter((session) => matchesSearch(session, terms));
}
