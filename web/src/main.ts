import { agentsPresent } from "./agents.ts";
import { createAlerts } from "./alerts.ts";
import { countByBay } from "./attention.ts";
import { connectRoster, type LinkStatus } from "./connection.ts";
import { COPY_FEEDBACK, quickCopyTarget } from "./copy.ts";
import { keyAction } from "./keys.ts";
import { createAlertToggle } from "./render/alert-toggle.ts";
import { createBoard } from "./render/board.ts";
import { createHeader, type AgentFilter } from "./render/header.ts";
import { createLegend } from "./render/legend.ts";
import { createMap } from "./render/map.ts";
import { createSearchField } from "./render/search-field.ts";
import { focusedKey, focusStep, locateSession } from "./render/session-focus.ts";
import { createSourceChip } from "./render/source-chip.ts";
import { createViewSwitch } from "./render/view-switch.ts";
import { hashForView, viewFromHash, type View } from "./view.ts";
import { sessionKey, type Roster, type Session } from "./roster.ts";
import { filterSessions } from "./search.ts";
import { clockOffset, serverNow } from "./server-clock.ts";
import { applySignal } from "./signal.ts";
import "./styles/app.css";

const TICK_MS = 1000;
const TEXT_INPUT_SKIP = ["checkbox", "radio", "button", "submit", "reset"];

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

/** true when keys should go to the focused field instead of the board */
function isTyping(target: EventTarget | null): boolean {
  if (target instanceof HTMLInputElement) return !TEXT_INPUT_SKIP.includes(target.type);
  if (target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement) return true;
  return target instanceof HTMLElement && target.isContentEditable;
}

function start(): void {
  const app = required<HTMLElement>("#app");
  const rail = required<HTMLElement>(".rail");
  const boardHost = required<HTMLElement>("#board");
  const empty = required<HTMLElement>("#empty");
  const mapHost = required<HTMLElement>("#map");
  const mapEmpty = required<HTMLElement>("#map-empty");
  const noMatch = required<HTMLElement>("#no-match");
  const announcer = required<HTMLElement>("#announcer");
  const icon = required<HTMLLinkElement>("link[rel=icon]");

  let roster: Roster | null = null;
  let filter: AgentFilter = "all";
  let query = "";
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

  const viewHost = (): HTMLElement => (view === "map" ? mapHost : boardHost);

  const search = createSearchField((next) => {
    query = next;
    render();
  });
  const sourceChip = createSourceChip();
  const alerts = createAlerts(showAlerts, openSession);
  const legend = createLegend((patch) => alerts.set(patch));
  const bell = createAlertToggle(() => {
    // an unavailable bell can't be turned on; the panel spells out why
    if (alerts.blocked() !== null) legend.toggle();
    else void alerts.toggleNotify();
  });
  rail.append(legend.panel);

  const header = createHeader(
    required<HTMLElement>("#header-status"),
    { warning: sourceChip.root, search: search.root, tools: [bell.root, legend.button] },
    (next) => {
      filter = next;
      render();
    },
  );

  function showAlerts(): void {
    const blocked = alerts.blocked();
    bell.set({ on: alerts.notifying(), blocked });
    legend.setAlerts({ prefs: alerts.prefs(), blocked });
  }

  const visible = (sessions: readonly Session[]): Session[] =>
    filterSessions(filter === "all" ? sessions : sessions.filter((s) => s.agent === filter), query);

  // a notification was clicked: drop whatever hides that session, then go to it
  function openSession(key: string): void {
    const all = roster?.sessions ?? [];
    if (!visible(all).some((s) => sessionKey(s) === key)) {
      filter = "all";
      search.clear();
      render();
    }
    locateSession(viewHost(), key);
  }

  async function copyFocused(): Promise<void> {
    const key = focusedKey();
    const session = roster?.sessions.find((s) => sessionKey(s) === key);
    if (!key || !session) return;
    const target = quickCopyTarget(session);
    const text = (await copyText(target.text)) ? target.done : COPY_FEEDBACK.blocked;
    if (view === "map") map.flash(key, text);
    else board.flash(key, text);
  }

  function render(): void {
    const now = serverNow(Date.now(), offset);
    const all = roster?.sessions ?? [];
    const agents = agentsPresent(all.map((s) => s.agent));
    // a filter for an agent that has left the board would hide everything
    if (filter !== "all" && !agents.includes(filter)) filter = "all";
    const shown = visible(all);
    const arrivals = board.render(shown, now);
    if (arrivals.length > 0) announcer.textContent = `${arrivals.join(", ")} needs you`;

    // the tally, title and favicon always count the whole roster, never the filtered one
    const counts = countByBay(all, now);
    header.setCounts(counts);
    header.setAgents(agents, filter);
    applySignal(counts, status === "down", icon);
    sourceChip.set(roster?.sources ?? []);
    legend.setSources(roster?.sources ?? []);

    app.dataset.loaded = String(roster !== null);
    const nobody = roster !== null && all.length === 0;
    const nothingFits = all.length > 0 && shown.length === 0;
    empty.hidden = view !== "board" || !nobody;
    mapEmpty.hidden = view !== "map" || !nobody;
    noMatch.hidden = !nothingFits;
    // the board always renders (it tracks needs-you arrivals), but only one view shows
    boardHost.hidden = view !== "board" || shown.length === 0;
    mapHost.hidden = view !== "map" || shown.length === 0;
    map.render(shown, now);
  }

  function showLink(): void {
    app.dataset.link = status;
    header.setLink(status, lastFreshAt);
  }

  window.addEventListener("keydown", (event) => {
    const action = keyAction(event, isTyping(event.target));
    if (action === null) return;
    switch (action) {
      case "search":
        event.preventDefault();
        search.focus();
        break;
      case "next":
      case "previous":
        // the open panel scrolls with the arrows itself
        if (event.target instanceof Node && legend.panel.contains(event.target)) return;
        event.preventDefault();
        focusStep(viewHost(), action === "next" ? 1 : -1);
        break;
      case "copy":
        void copyFocused();
        break;
      case "trail": {
        // the map shows a node's trail in its card already
        const key = focusedKey();
        if (view === "board" && key) board.toggleMore(key);
        break;
      }
      case "legend":
        event.preventDefault();
        legend.toggle();
        break;
      case "dismiss":
        if (!legend.close()) search.clear();
        break;
    }
  });

  // strips scroll clear of the sticky rail, however many rows it wraps to
  new ResizeObserver(() => app.style.setProperty("--rail-clear", `${rail.offsetHeight}px`)).observe(rail);
  // permission can change in browser settings while the page is open
  window.addEventListener("focus", showAlerts);

  connectRoster({
    onRoster(next) {
      roster = next;
      lastFreshAt = Date.now();
      offset = clockOffset(next.generated_at, lastFreshAt);
      alerts.onRoster(next.sessions);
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
  showAlerts();
  showView(view);
}

start();
