import type { Child } from "./roster.ts";

// which children get their own node. live ones (working, needs you) come
// first in start order, so a tick never shuffles them; then the most recent
// finished ones. real sessions run up to ~20 children, mostly finished, so
// only a handful of finished ones get a node and the rest fold into one
// "+N finished" satellite.

export const MAX_LIVE_NODES = 5;
export const MAX_FINISHED_NODES = 2;

export interface ChildList {
  shown: Child[];
  hidden: Child[];
  /** what the fold line says: "+3 finished", or "+3 more" when live ones are folded too */
  foldLabel: string;
}

const startedMs = (c: Child): number => (c.started_at === null ? 0 : Date.parse(c.started_at) || 0);

export function orderChildren(children: readonly Child[]): Child[] {
  const live = children.filter((c) => c.state !== "idle").sort((a, b) => startedMs(a) - startedMs(b) || a.id.localeCompare(b.id));
  const done = children.filter((c) => c.state === "idle").sort((a, b) => startedMs(b) - startedMs(a) || a.id.localeCompare(b.id));
  return [...live, ...done];
}

export function listChildren(children: readonly Child[]): ChildList {
  const ordered = orderChildren(children);
  const live = ordered.filter((c) => c.state !== "idle");
  const done = ordered.filter((c) => c.state === "idle");
  const shown = [...live.slice(0, MAX_LIVE_NODES), ...done.slice(0, MAX_FINISHED_NODES)];
  const hidden = [...live.slice(MAX_LIVE_NODES), ...done.slice(MAX_FINISHED_NODES)];
  const foldLabel = hidden.length === 0 ? "" : `+${hidden.length} ${live.length > MAX_LIVE_NODES ? "more" : "finished"}`;
  return { shown, hidden, foldLabel };
}
