import { BAY_ORDER, type Bay, type BayCounts } from "../attention.ts";
import { BAY_COPY, BAY_GLYPH } from "../bays.ts";
import type { LinkStatus } from "../connection.ts";
import { agentLabel } from "../agents.ts";
import type { AgentKind } from "../roster.ts";
import { formatClock } from "../time.ts";
import { el, setHidden, setText } from "./dom.ts";

export type AgentFilter = AgentKind | "all";

export interface Header {
  setCounts(counts: BayCounts): void;
  setLink(status: LinkStatus, lastFreshAt: number | null): void;
  /** offers one button per agent on the board; hidden when there is only one */
  setAgents(agents: readonly AgentKind[], active: AgentFilter): void;
}

/** pieces built elsewhere that sit in the rail between the header's own */
export interface HeaderSlots {
  warning: HTMLElement;
  search: HTMLElement;
  tools: readonly HTMLElement[];
}

export function createHeader(host: HTMLElement, slots: HeaderSlots, onFilter: (filter: AgentFilter) => void): Header {
  const tally = el("ul", "tally");
  tally.setAttribute("aria-label", "sessions by state");
  const tallyItems = new Map<Bay, { item: HTMLElement; count: HTMLElement }>();
  for (const bay of BAY_ORDER) {
    const item = el("li", "tally-item");
    item.dataset.bay = bay;
    const glyph = el("span", "tally-glyph");
    glyph.innerHTML = BAY_GLYPH[bay];
    const count = el("span", "tally-count", "0");
    const label = el("span", "tally-label", BAY_COPY[bay].label);
    item.append(glyph, count, label);
    tally.append(item);
    tallyItems.set(bay, { item, count });
  }

  const filter = el("div", "filter");
  filter.setAttribute("role", "group");
  filter.setAttribute("aria-label", "show agent");
  setHidden(filter, true);
  let offered = "";

  function buildFilter(options: readonly AgentFilter[]): void {
    filter.replaceChildren(
      ...options.map((value) => {
        const button = el("button", "filter-option", value === "all" ? "all" : agentLabel(value));
        button.type = "button";
        button.dataset.value = value;
        button.addEventListener("click", () => onFilter(value));
        return button;
      }),
    );
  }

  const link = el("p", "link");
  const linkDot = el("span", "link-dot");
  const linkText = el("span", "link-text", "connecting");
  link.append(linkDot, linkText);

  const tools = el("div", "tools");
  tools.append(...slots.tools);

  host.append(tally, slots.warning, slots.search, filter, link, tools);

  return {
    setCounts(counts) {
      for (const [bay, { item, count }] of tallyItems) {
        setText(count, String(counts[bay]));
        item.classList.toggle("is-zero", counts[bay] === 0);
      }
    },
    setLink(status, lastFreshAt) {
      link.dataset.status = status;
      const text =
        status === "live"
          ? "live"
          : status === "polling"
            ? "polling"
            : status === "connecting"
              ? "connecting"
              : lastFreshAt === null
                ? "can't reach muster · retrying"
                : `stale since ${formatClock(lastFreshAt)} · retrying`;
      setText(linkText, text);
    },
    setAgents(agents, active) {
      const options: AgentFilter[] = ["all", ...agents];
      const key = JSON.stringify(options);
      if (key !== offered) {
        offered = key;
        buildFilter(options);
      }
      for (const button of filter.querySelectorAll<HTMLButtonElement>(".filter-option")) {
        button.setAttribute("aria-pressed", String(button.dataset.value === active));
      }
      setHidden(filter, agents.length < 2);
    },
  };
}
