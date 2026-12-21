import { agentsPresent } from "./agents.ts";
import { createAlerts } from "./alerts.ts";
import { countByBay, groupByAttention, type Bay } from "./attention.ts";
import { connectRoster, type LinkStatus } from "./connection.ts";
import { isDone, reconcileDone, setDone } from "./done.ts";
import { COPY_FEEDBACK, quickCopyTarget } from "./copy.ts";
import { keyAction } from "./keys.ts";
import { bayByKey, changedSince } from "./motion/change.ts";
import { watchMotion } from "./motion/mode.ts";
import { transitionView } from "./motion/view-switch.ts";
import type { PaletteFacts } from "./palette/actions.ts";
import { paletteItems, type PaletteItem } from "./palette/items.ts";
import { createAlertToggle } from "./render/alert-toggle.ts";
import { createBoard } from "./render/board.ts";
import { createHeader, type AgentFilter } from "./render/header.ts";
import { createLegend } from "./render/legend.ts";
import { createMap } from "./render/map.ts";
import { createPalette } from "./render/palette.ts";
import { createSearchField } from "./render/search-field.ts";
import { focusedKey, focusStep, locateSession } from "./render/session-focus.ts";
import { createSourceChip } from "./render/source-chip.ts";
import { createViewSwitch } from "./render/view-switch.ts";
import { createUpdateChip } from "./render/update-chip.ts";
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
  // the view asked for; it leads `view` while a transition's callback is still to run
  let wantedView: View = view;
  // the tally shows its first real values plainly and rolls only on later changes
  let counted = false;
  // the session you were last on: it keeps your place across a view switch
  let keptKey: string | null = null;
  // where every session stood when the tab was hidden
  let awayBays: Map<string, Bay> | null = null;

  const board = createBoard(boardHost, copyText);
  const map = createMap(mapHost, copyText);
  function pickView(next: View): void {
    if (next === wantedView) return;
    history.pushState(null, "", hashForView(next) || `${location.pathname}${location.search}`);
    showView(next);
  }
  const views = createViewSwitch(pickView);
  required<HTMLElement>(".brand").after(views.root);
  views.root.after(createUpdateChip());

  const viewHost = (): HTMLElement => (view === "map" ? mapHost : boardHost);
  const sessionNode = (key: string | null): HTMLElement | null =>
    key === null ? null : viewHost().querySelector<HTMLElement>(`.strip[data-key="${CSS.escape(key)}"], .map-node[data-key="${CSS.escape(key)}"]`);
  const onScreen = (node: HTMLElement | null): HTMLElement | null => {
    const box = node?.getBoundingClientRect();
    return node && box && box.bottom > 0 && box.top < window.innerHeight ? node : null;
  };

  function setView(next: View): void {
    view = next;
    wantedView = next;
    app.dataset.view = next;
    views.setActive(next);
    render();
  }

  // switching keeps your place: the session you were on is brought into view,
  // keeps focus if it had it, and is the shared element of the transition
  function showView(next: View): void {
    // back and forward fire popstate and then hashchange for the same view: the second is not a new request
    if (next === wantedView) return;
    wantedView = next;
    const focused = focusedKey();
    const kept = focused ?? keptKey;
    const swap = (): void => {
      setView(next);
      const target = sessionNode(kept);
      target?.scrollIntoView({ block: "nearest" });
      if (focused) target?.focus({ preventScroll: true });
    };
    transitionView(swap, { from: onScreen(sessionNode(kept)), to: () => sessionNode(kept) }, viewHost);
  }
  window.addEventListener("hashchange", () => showView(viewFromHash(location.hash)));
  window.addEventListener("popstate", () => showView(viewFromHash(location.hash)));
  document.addEventListener("focusin", () => {
    keptKey = focusedKey() ?? keptKey;
  });

  const search = createSearchField((next) => {
    query = next;
    render(true);
  });
  const sourceChip = createSourceChip();
  const alerts = createAlerts(showAlerts, openSession);
  const legend = createLegend((patch) => alerts.set(patch));
  const bell = createAlertToggle(() => toggleNotify());
  rail.append(legend.panel);

  function toggleNotify(): void {
    // an unavailable bell can't be turned on; the panel spells out why
    if (alerts.blocked() !== null) legend.toggle();
    else void alerts.toggleNotify();
  }

  let paletteTarget: string | null = null;

  function paletteFacts(): PaletteFacts {
    const all = roster?.sessions ?? [];
    const now = serverNow(Date.now(), offset);
    const target = all.find((s) => sessionKey(s) === paletteTarget) ?? groupByAttention(all, now)[0]?.sessions[0] ?? null;
    return {
      view,
      notifying: alerts.notifying(),
      notifyBlocked: alerts.blocked(),
      chime: alerts.prefs().chime,
      filtering: query.trim() !== "" || filter !== "all",
      target,
    };
  }

  async function copyFor(key: string | null, pick: (session: Session) => { text: string; done: string } | null): Promise<void> {
    const session = roster?.sessions.find((s) => sessionKey(s) === key);
    const target = session ? pick(session) : null;
    if (!key || !target) return;
    const text = (await copyText(target.text)) ? target.done : COPY_FEEDBACK.blocked;
    if (view === "map") map.flash(key, text);
    else board.flash(key, text);
    // the strip may be filtered out or off screen; the words still land
    announcer.textContent = text;
  }

  function runPaletteItem(item: PaletteItem): void {
    if (item.kind === "session") {
      openSession(item.key);
      return;
    }
    switch (item.action) {
      case "copy-resume":
        void copyFor(item.sessionKey, (s) => (s.resume_command === null ? null : { text: s.resume_command, done: COPY_FEEDBACK.resume }));
        break;
      case "copy-path":
        void copyFor(item.sessionKey, (s) => ({ text: s.cwd, done: COPY_FEEDBACK.path }));
        break;
      case "open-trail":
        if (item.sessionKey === null) break;
        // straight to the board, no transition: the drawer opening is the thing to watch
        if (view !== "board") {
          history.pushState(null, "", `${location.pathname}${location.search}`);
          setView("board");
        }
        openSession(item.sessionKey);
        board.openMore(item.sessionKey);
        break;
      case "switch-view":
        pickView(view === "board" ? "map" : "board");
        break;
      case "toggle-notify":
        toggleNotify();
        break;
      case "toggle-chime":
        alerts.set({ chime: !alerts.prefs().chime });
        break;
      case "clear-search":
        filter = "all";
        search.clear();
        render(true);
        break;
      case "show-keys":
        legend.toggle();
        break;
    }
  }

  const palette = createPalette({
    items: (text) => paletteItems(roster?.sessions ?? [], paletteFacts(), text, serverNow(Date.now(), offset)),
    run: runPaletteItem,
    now: () => serverNow(Date.now(), offset),
    // per-session commands act on the session you were on when it opened, by key or by button
    onOpen() {
      paletteTarget = focusedKey();
    },
  });
  app.append(palette.root);

  const header = createHeader(
    required<HTMLElement>("#header-status"),
    { warning: sourceChip.root, search: search.root, tools: [palette.button, bell.root, legend.button] },
    (next) => {
      filter = next;
      render(true);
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
      render(true);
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

  /** `instant` is for a change the user just made by typing or filtering: it lands without choreography */
  function render(instant = false): void {
    const now = serverNow(Date.now(), offset);
    const all = roster?.sessions ?? [];
    const agents = agentsPresent(all.map((s) => s.agent));
    // a filter for an agent that has left the board would hide everything
    if (filter !== "all" && !agents.includes(filter)) filter = "all";
    const shown = visible(all);
    // hosts are shown before they render, so the board can measure what it is about to move.
    // the board always renders (it tracks needs-you arrivals), but only one view shows
    boardHost.hidden = view !== "board" || shown.length === 0;
    mapHost.hidden = view !== "map" || shown.length === 0;
    // the rail is written first, so the one layout the board forces when it measures covers both.
    // the tally, title and favicon always count the whole roster, never the filtered one
    const counts = countByBay(all, now);
    header.setCounts(counts, counted);
    counted ||= roster !== null;
    header.setAgents(agents, filter);
    const arrivals = board.render(shown, now, instant);
    if (arrivals.length > 0) announcer.textContent = `${arrivals.join(", ")} needs you`;

    applySignal(counts, status === "down", icon);
    sourceChip.set(roster?.sources ?? []);
    legend.setSources(roster?.sources ?? []);

    app.dataset.loaded = String(roster !== null);
    const nobody = roster !== null && all.length === 0;
    const nothingFits = all.length > 0 && shown.length === 0;
    empty.hidden = view !== "board" || !nobody;
    mapEmpty.hidden = view !== "map" || !nobody;
    noMatch.hidden = !nothingFits;
    map.render(shown, now);
    palette.refresh();
  }

  for (const host of [boardHost, mapHost]) host.addEventListener("muster-done", (event) => {
    const key = (event as CustomEvent<string>).detail;
    const session = roster?.sessions.find((s) => sessionKey(s) === key);
    if (!session) return;
    setDone(session, !isDone(session));
    render(true);
  });

  function showLink(): void {
    app.dataset.link = status;
    header.setLink(status, lastFreshAt);
  }

  window.addEventListener("keydown", (event) => {
    // while the palette is open the page behind it takes no keys, wherever focus has ended up
    const action = keyAction(event, isTyping(event.target), palette.isOpen());
    if (action === null) return;
    switch (action) {
      case "palette":
        event.preventDefault();
        palette.toggle();
        break;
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
      reconcileDone(next.sessions);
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

  // motion sleeps while the tab is hidden, so what changed in the meantime is marked on return
  watchMotion(
    app,
    () => {
      const now = serverNow(Date.now(), offset);
      const keys = awayBays ? changedSince(awayBays, roster?.sessions ?? [], now) : [];
      awayBays = null;
      if (keys.length === 0) return;
      render();
      // both views are tagged, so the news is there whichever one is showing or shown next
      board.markNews(keys);
      map.markNews(keys);
      announcer.textContent = `${keys.length} ${keys.length === 1 ? "session" : "sessions"} changed while you were away`;
    },
    () => {
      // the first snapshot stands: a second hide event must not hide what changed in between
      awayBays ??= bayByKey(roster?.sessions ?? [], serverNow(Date.now(), offset));
    },
  );

  // relative times tick locally; a full render also lets fresh idle recede on time
  window.setInterval(() => render(), TICK_MS);
  showLink();
  showAlerts();
  setView(view);
}

start();
