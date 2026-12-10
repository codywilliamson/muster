import { agentsPresent } from "./agents.ts";
import { countByBay } from "./attention.ts";
import { connectRoster, type LinkStatus } from "./connection.ts";
import { createBoard } from "./render/board.ts";
import { createHeader, type AgentFilter } from "./render/header.ts";
import { createMap } from "./render/map.ts";
import { createViewSwitch } from "./render/view-switch.ts";
import { hashForView, viewFromHash, type View } from "./view.ts";
import type { Roster, Session } from "./roster.ts";
import { clockOffset, serverNow } from "./server-clock.ts";
import { applySignal } from "./signal.ts";
import "./styles/app.css";

const TICK_MS = 1000;

function required<T extends Element>(selector: string): T {
  const node = document.querySelector<T>(selector);
  if (!node) throw new Error(`muster: missing ${selector} in index.html`);
  return node;
}

async function copyText(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}

function start(): void {
  const app = required<HTMLElement>("#app");
  const boardHost = required<HTMLElement>("#board");
  const empty = required<HTMLElement>("#empty");
  const mapHost = required<HTMLElement>("#map");
  const mapEmpty = required<HTMLElement>("#map-empty");
  const announcer = required<HTMLElement>("#announcer");
  const icon = required<HTMLLinkElement>("link[rel=icon]");

  let roster: Roster | null = null;
  let filter: AgentFilter = "all";
  let status: LinkStatus = "connecting";
  let lastFreshAt: number | null = null;
  let offset = 0;
  let view: View = viewFromHash(location.hash);

  const board = createBoard(boardHost, copyText);
  const map = createMap(mapHost, copyText);
  const views = createViewSwitch((next) => {
    if (next === view) return;
    history.pushState(null, "", hashForView(next) || `${location.pathname}${location.search}`);
    showView(next);
  });
  required<HTMLElement>(".brand").after(views.root);

  function showView(next: View): void {
    view = next;
    app.dataset.view = next;
    views.setActive(next);
    render();
  }
  window.addEventListener("hashchange", () => showView(viewFromHash(location.hash)));
  window.addEventListener("popstate", () => showView(viewFromHash(location.hash)));
  const header = createHeader(required<HTMLElement>("#header-status"), (next) => {
    filter = next;
    render();
  });

  const visible = (sessions: readonly Session[]): Session[] =>
    filter === "all" ? [...sessions] : sessions.filter((s) => s.agent === filter);

  function render(): void {
    const now = serverNow(Date.now(), offset);
    const all = roster?.sessions ?? [];
    const agents = agentsPresent(all.map((s) => s.agent));
    // a filter for an agent that has left the board would hide everything
    if (filter !== "all" && !agents.includes(filter)) filter = "all";
    const shown = visible(all);
    const arrivals = board.render(shown, now);
    if (arrivals.length > 0) announcer.textContent = `${arrivals.join(", ")} needs you`;

    const counts = countByBay(all, now);
    header.setCounts(counts);
    header.setAgents(agents, filter);
    applySignal(counts, status === "down", icon);

    app.dataset.loaded = String(roster !== null);
    const nobody = roster !== null && all.length === 0;
    empty.hidden = view !== "board" || !nobody;
    mapEmpty.hidden = view !== "map" || !nobody;
    // the board always renders (it tracks needs-you arrivals), but only one view shows
    boardHost.hidden = view !== "board" || all.length === 0;
    mapHost.hidden = view !== "map" || all.length === 0;
    map.render(shown, now);
  }

  function showLink(): void {
    app.dataset.link = status;
    header.setLink(status, lastFreshAt);
  }

  connectRoster({
    onRoster(next) {
      roster = next;
      lastFreshAt = Date.now();
      offset = clockOffset(next.generated_at, lastFreshAt);
      render();
    },
    onStatus(next) {
      status = next;
      showLink();
      render();
    },
  });

  // relative times tick locally; a full render also lets fresh idle recede on time
  window.setInterval(render, TICK_MS);
  showLink();
  showView(view);
}

start();
