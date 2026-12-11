import { agentLabel } from "./agents.ts";
import type { SourceHealth } from "./roster.ts";

// words for the per-agent readers the server reports on

/** the header warning, or null when no reader is failing */
export function sourceWarning(sources: readonly SourceHealth[]): string | null {
  const failing = sources.filter((s) => s.status === "failing").map((s) => agentLabel(s.agent));
  if (failing.length === 0) return null;
  return `${failing.join(", ")} ${failing.length === 1 ? "reader" : "readers"} failing`;
}

const count = (n: number): string => `${n} ${n === 1 ? "session" : "sessions"}`;

/** the status half of one row in the sources list */
export function sourceLine(source: SourceHealth): string {
  if (source.status === "absent") return "not found";
  if (source.status === "failing") return `failing · ${count(source.sessions)} kept`;
  return count(source.sessions);
}
