import { agentLabel } from "../agents.ts";
import { groupByAttention, type Bay } from "../attention.ts";
import { displayTitle } from "../labels.ts";
import { sessionKey, type Session } from "../roster.ts";
import { paletteActions, type ActionId, type PaletteFacts } from "./actions.ts";
import { fuzzyMatch, type Range } from "./fuzzy.ts";

// what the palette lists for a query: sessions first, ranked by how well the
// title, project, branch or agent matches, then the actions that match.

export interface Marked {
  text: string;
  ranges: Range[];
}

export interface SessionItem {
  kind: "session";
  /** unique within the list; used for the option's dom id */
  id: string;
  key: string;
  bay: Bay;
  title: Marked;
  project: Marked;
  branch: Marked | null;
  agent: Marked;
  stateSince: string;
}

export interface ActionItem {
  kind: "action";
  id: string;
  action: ActionId;
  label: Marked;
  detail: string;
  sessionKey: string | null;
}

export type PaletteItem = SessionItem | ActionItem;

export const MAX_SESSION_ROWS = 7;
/** with nothing typed, fewer sessions, so the commands show without scrolling */
export const MAX_UNSEARCHED_ROWS = 5;

/** a match in the title counts for more than one in the agent name */
const FIELD_WEIGHT = { title: 1, project: 0.75, branch: 0.65, agent: 0.55 } as const;
type Field = keyof typeof FIELD_WEIGHT;
const FIELDS = Object.keys(FIELD_WEIGHT) as Field[];

export function paletteTerms(query: string): string[] {
  return query.trim().split(/\s+/).filter((term) => term !== "");
}

interface SessionHit {
  score: number;
  ranges: Record<Field, Range[]>;
}

/** every term must land in some field; each term counts where it matched best */
function matchSession(texts: Record<Field, string | null>, terms: readonly string[]): SessionHit | null {
  const hit: SessionHit = { score: 0, ranges: { title: [], project: [], branch: [], agent: [] } };
  for (const term of terms) {
    let best: { field: Field; score: number; ranges: Range[] } | null = null;
    for (const field of FIELDS) {
      const text = texts[field];
      const found = text === null ? null : fuzzyMatch(term, text);
      if (!found) continue;
      const score = found.score * FIELD_WEIGHT[field];
      if (!best || score > best.score) best = { field, score, ranges: found.ranges };
    }
    if (!best) return null;
    hit.score += best.score;
    hit.ranges[best.field].push(...best.ranges);
  }
  return hit;
}

function sessionItem(session: Session, bay: Bay, ranges: Record<Field, Range[]>): SessionItem {
  const key = sessionKey(session);
  return {
    kind: "session",
    id: `session:${key}`,
    key,
    bay,
    title: { text: displayTitle(session), ranges: ranges.title },
    project: { text: session.project, ranges: ranges.project },
    branch: session.branch === null ? null : { text: session.branch, ranges: ranges.branch },
    agent: { text: agentLabel(session.agent), ranges: ranges.agent },
    stateSince: session.state_since,
  };
}

/** sessions in attention order when the query is empty, best match first otherwise */
export function rankSessions(sessions: readonly Session[], query: string, now: number): SessionItem[] {
  const terms = paletteTerms(query);
  const ordered = groupByAttention(sessions, now).flatMap((group) => group.sessions.map((session) => ({ session, bay: group.bay })));
  const none: Record<Field, Range[]> = { title: [], project: [], branch: [], agent: [] };
  if (terms.length === 0) return ordered.slice(0, MAX_UNSEARCHED_ROWS).map(({ session, bay }) => sessionItem(session, bay, none));
  return ordered
    .flatMap(({ session, bay }, order) => {
      const texts = { title: displayTitle(session), project: session.project, branch: session.branch, agent: agentLabel(session.agent) };
      const hit = matchSession(texts, terms);
      return hit ? [{ item: sessionItem(session, bay, hit.ranges), score: hit.score, order }] : [];
    })
    .sort((a, b) => b.score - a.score || a.order - b.order)
    .slice(0, MAX_SESSION_ROWS)
    .map((ranked) => ranked.item);
}

export function rankActions(facts: PaletteFacts, query: string): ActionItem[] {
  const terms = paletteTerms(query);
  const actions = paletteActions(facts).map((action, order) => ({ action, order }));
  const item = (action: (typeof actions)[number]["action"], ranges: Range[]): ActionItem => ({
    kind: "action",
    // a session command is a different row for a different session
    id: action.sessionKey === null ? `action:${action.id}` : `action:${action.id}:${action.sessionKey}`,
    action: action.id,
    label: { text: action.label, ranges },
    detail: action.detail,
    sessionKey: action.sessionKey,
  });
  if (terms.length === 0) return actions.map(({ action }) => item(action, []));
  return actions
    .flatMap(({ action, order }) => {
      let score = 0;
      const ranges: Range[] = [];
      for (const term of terms) {
        const inLabel = fuzzyMatch(term, action.label);
        // keywords find an action but have nothing to highlight
        const found = inLabel ?? fuzzyMatch(term, action.keywords);
        if (!found) return [];
        score += inLabel ? found.score : found.score / 2;
        if (inLabel) ranges.push(...inLabel.ranges);
      }
      return [{ item: item(action, ranges), score, order }];
    })
    .sort((a, b) => b.score - a.score || a.order - b.order)
    .map((ranked) => ranked.item);
}

export function paletteItems(sessions: readonly Session[], facts: PaletteFacts, query: string, now: number): PaletteItem[] {
  return [...rankSessions(sessions, query, now), ...rankActions(facts, query)];
}

const rangesText = (part: Marked | null): string => (part === null ? "" : `${part.text}[${part.ranges.join(";")}]`);

/** everything a row draws except its ticking age: equal signatures mean the row's node can stay */
export function itemSignature(item: PaletteItem): string {
  if (item.kind === "action") return [item.id, rangesText(item.label), item.detail].join("|");
  return [item.id, item.bay, rangesText(item.title), rangesText(item.project), rangesText(item.branch), rangesText(item.agent)].join("|");
}

/** the index one step from `current`, wrapping at both ends; -1 when the list is empty */
export function stepIndex(count: number, current: number, step: 1 | -1): number {
  if (count <= 0) return -1;
  if (current < 0) return step === 1 ? 0 : count - 1;
  return (current + step + count) % count;
}
