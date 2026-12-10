import { KNOWN_AGENTS, type AgentKind } from "./roster.ts";

const MAX_UNKNOWN_LABEL = 16;

const isKnown = (agent: string): boolean => (KNOWN_AGENTS as readonly string[]).includes(agent);

/** label for the agent badge; unknown future agents show as their own (clipped) name */
export function agentLabel(agent: AgentKind): string {
  const name = agent.trim().toLowerCase();
  if (isKnown(name)) return name;
  return name.length > MAX_UNKNOWN_LABEL ? `${name.slice(0, MAX_UNKNOWN_LABEL - 1)}…` : name;
}

/** distinct agents on the board: known ones in a fixed order, then unknown alphabetically */
export function agentsPresent(agents: Iterable<AgentKind>): AgentKind[] {
  const seen = new Set(agents);
  const known = KNOWN_AGENTS.filter((a) => seen.has(a));
  const unknown = [...seen].filter((a) => !isKnown(a)).sort();
  return [...known, ...unknown];
}
