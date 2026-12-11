import { agentLabel } from "./agents.ts";
import type { SourceHealth } from "./roster.ts";

// words for the per-agent readers the server reports on

const names = (sources: readonly SourceHealth[], status: SourceHealth["status"]): string[] =>
  sources.filter((s) => s.status === status).map((s) => agentLabel(s.agent));

/** the header warning, or null when every reader is fine. failing is the louder wording and comes first */
export function sourceWarning(sources: readonly SourceHealth[]): string | null {
  const failing = names(sources, "failing");
  const degraded = names(sources, "degraded");
  const parts: string[] = [];
  if (failing.length > 0) parts.push(`${failing.join(", ")} ${failing.length === 1 ? "reader" : "readers"} failing`);
  if (degraded.length > 0) parts.push(`${degraded.join(", ")} could not read some files`);
  return parts.length === 0 ? null : parts.join("; ");
}

const count = (n: number): string => `${n} ${n === 1 ? "session" : "sessions"}`;

/** the status half of one row in the sources list */
export function sourceLine(source: SourceHealth): string {
  if (source.status === "absent") return "not found";
  if (source.status === "failing") return `failing · ${count(source.sessions)} kept`;
  if (source.status === "degraded") return `${count(source.sessions)} · ${source.skipped} unreadable`;
  return count(source.sessions);
}
