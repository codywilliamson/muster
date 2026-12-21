import { KNOWN_AGENTS, type AgentKind } from "./roster.ts";

export function setAgentMark(host: HTMLElement, agent: AgentKind): void {
  const known = KNOWN_AGENTS.find((name) => name === agent.toLowerCase());
  const src = known ? `agent-${known}.svg` : null;
  const current = host.querySelector(".agent-mark");
  if (current?.getAttribute("src") === src) return;
  current?.remove();
  if (!src) return;
  const mark = document.createElement("img");
  mark.className = "agent-mark";
  mark.src = src;
  mark.alt = "";
  mark.width = mark.height = 16;
  host.prepend(mark);
}
