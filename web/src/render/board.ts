import { BAY_ORDER, groupByAttention, type Bay } from "../attention.ts";
import { BAY_COPY } from "../bays.ts";
import { displayTitle } from "../labels.ts";
import { boardShape } from "../motion/board-shape.ts";
import { boardMotion, stateSignal, type SignalKind } from "../motion/change.ts";
import { changesColumn, dampedMove, planFlip, staggerDelay, type Box } from "../motion/flip.ts";
import { motionMode, type MotionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { sessionKey, type Session } from "../roster.ts";
import { el, setHidden } from "./dom.ts";
import { appear, arrive, boxOf, depart, measure, nudge, settle, travel } from "./flip-play.ts";
import { createRoller, type Roller } from "./roller.ts";
import { createStrip, type StripView } from "./strip.ts";

interface BaySection {
  root: HTMLElement;
  heading: HTMLElement;
  count: Roller;
  list: HTMLElement;
}

export interface Board {
  /**
   * renders the sessions; returns titles of sessions that just moved into needs_you.
   * `instant` is for a change the user made by typing or filtering: no travel, no ghosts, no waiting
   */
  render(sessions: readonly Session[], now: number, instant?: boolean): string[];
  /** shows a short message on one session's strip */
  flash(key: string, text: string): void;
  /** opens or closes one session's drawer: its trail and subagents */
  toggleMore(key: string): void;
  /** opens one session's drawer, leaving it open if it already was */
  openMore(key: string): void;
  /** marks strips that changed while the tab was hidden */
  markNews(keys: readonly string[]): void;
}

/** headings are tracked with the strips so they glide and fade with them; no session key starts with this */
const HEADING_PREFIX = "#";
/** the first board staggers in over this many steps, then everything is on screen */
const REVEAL_STEPS = 6;
/** how far apart the displaced strips set off, and the most any of them waits */
const RIPPLE_STEP_MS = 6;
const RIPPLE_CAP_MS = 72;
/** a strip making room that would have to cross columns nods this far instead, so only the one that changed travels */
const NUDGE_PX = 12;
const MOVING_CLASS = "is-moving";

interface BayChange {
  from: Bay;
  to: Bay;
}

// a strip that changed bay: which one-shot it plays on landing
function signalFor(change: BayChange, mode: MotionMode): SignalKind | null {
  // with motion on, the travel itself says "this one moved"
  return stateSignal(change.from, change.to) ?? (mode === "reduced" ? "moved" : null);
}

function createSection(bay: Bay): BaySection {
  const root = el("section", "bay");
  root.dataset.bay = bay;
  const headingId = `bay-${bay}`;
  root.setAttribute("aria-labelledby", headingId);
  const heading = el("h2", "bay-heading");
  heading.id = headingId;
  const name = el("span", "bay-name", BAY_COPY[bay].heading);
  const count = createRoller("bay-count");
  heading.append(name, count.root);
  const list = el("div", "bay-list");
  root.append(heading, list);
  root.hidden = true;
  return { root, heading, count, list };
}

// keeps child order matching `wanted` with the fewest moves. (Element.moveBefore would keep a moved
// strip's focus and animations, but chromium skipped the restyle for a data-bay written just before
// the move, so strips kept the old bay's colors; a plain insert and a refocus is the safe path.)
function placeInOrder(list: HTMLElement, wanted: readonly HTMLElement[]): void {
  wanted.forEach((node, index) => {
    if (list.children[index] !== node) list.insertBefore(node, list.children[index] ?? null);
  });
}

export function createBoard(host: HTMLElement, onCopy: (text: string) => Promise<boolean>): Board {
  const sections = new Map<Bay, BaySection>();
  for (const bay of BAY_ORDER) {
    const section = createSection(bay);
    sections.set(bay, section);
    host.append(section.root);
  }
  // strips and headings that have left fade out here, out of reach
  const ghosts = el("div", "board-ghosts");
  ghosts.setAttribute("aria-hidden", "true");
  host.append(ghosts);

  // keyed by sessionKey, never the bare id
  const strips = new Map<string, StripView>();
  // drawers stay open through re-renders, and through a filter that hides the strip for a while
  const openKeys = new Set<string>();
  let shape = "";
  let revealed = false;
  let restTimer = 0;

  // strips get their own layers for the length of a reorder and its signals, and give them
  // back together once everything is still: handing them back mid-flight repaints under moving strips
  function holdLayers(): void {
    const tokens = motionTokens();
    host.classList.add(MOVING_CLASS);
    window.clearTimeout(restTimer);
    restTimer = window.setTimeout(() => host.classList.remove(MOVING_CLASS), tokens.move + tokens.signal + RIPPLE_CAP_MS);
  }

  // everything whose place on the board can change
  function tracked(): Map<string, HTMLElement> {
    const nodes = new Map<string, HTMLElement>();
    for (const [bay, section] of sections) if (!section.root.hidden) nodes.set(HEADING_PREFIX + bay, section.heading);
    for (const [key, view] of strips) nodes.set(key, view.root);
    return nodes;
  }

  return {
    flash(key, text) {
      strips.get(key)?.flash(text);
    },
    toggleMore(key) {
      strips.get(key)?.toggleMore();
    },
    openMore(key) {
      strips.get(key)?.openMore();
    },
    markNews(keys) {
      for (const key of keys) strips.get(key)?.markNews();
    },
    render(sessions, now, instant = false) {
      const arrivals: string[] = [];
      const seen = new Set<string>();
      const groups = groupByAttention(sessions, now);
      const shown = new Set<Bay>();
      const mode = motionMode();

      // measure only when the layout is about to change and someone can see it
      const nextShape = boardShape(groups, openKeys);
      const motion = boardMotion({ shapeChanged: nextShape !== shape, mode, hidden: host.hidden !== false, instant });
      shape = nextShape;
      // an instant change lands where things rest: nothing is left in the air
      if (motion === "instant") settle(tracked().values());
      const before = motion === "full" ? tracked() : null;
      const first = before ? measure(before) : null;
      const hostBox = before ? boxOf(host) : null;
      if (before) settle(before.values());
      if (before && mode === "full") holdLayers();
      const focused = document.activeElement;
      const changed = new Map<string, BayChange>();
      const created: HTMLElement[] = [];

      for (const group of groups) {
        const section = sections.get(group.bay);
        if (!section) continue;
        shown.add(group.bay);
        const nodes = group.sessions.map((session) => {
          const key = sessionKey(session);
          seen.add(key);
          let view = strips.get(key);
          if (!view) {
            view = createStrip(onCopy, openKeys);
            strips.set(key, view);
            created.push(view.root);
          }
          const previous = view.bay;
          view.update(session, group.bay, now, mode);
          if (previous !== null && previous !== group.bay) {
            changed.set(key, { from: previous, to: group.bay });
            if (group.bay === "needs_you") arrivals.push(displayTitle(session));
          }
          return view.root;
        });
        placeInOrder(section.list, nodes);
        section.count.set(group.sessions.length, !instant);
      }

      for (const [key, view] of strips) {
        if (seen.has(key)) continue;
        const box = first?.get(key);
        if (box && hostBox) depart(view.root, box, ghosts, hostBox, mode);
        else view.root.remove();
        strips.delete(key);
      }
      for (const [bay, section] of sections) {
        const hide = !shown.has(bay);
        const box = first?.get(HEADING_PREFIX + bay);
        if (hide && !section.root.hidden && box && hostBox) depart(section.heading.cloneNode(true) as HTMLElement, box, ghosts, hostBox, mode);
        setHidden(section.root, hide);
      }
      // a plain insert drops focus from a strip that moved; put it back
      if (focused instanceof HTMLElement && focused !== document.activeElement && focused.isConnected) focused.focus({ preventScroll: true });

      if (motion === "instant") created.forEach(appear);
      if (!first) return arrivals;

      const after = tracked();
      const last = measure(after);
      const plan = planFlip(first, last, { top: 0, bottom: window.innerHeight });
      const tokens = motionTokens();
      const place = (key: string): number => {
        const box = last.get(key);
        return box ? box.y * window.innerWidth + box.x : 0;
      };
      plan.enters.sort((a, b) => place(a) - place(b));
      if (mode === "full") {
        // what changed is the one thing that travels the whole way. strips making room slide straight
        // over in a short ripple down the board (which also spreads the repaint when their flights end);
        // one that would have to cross columns only nods, or a bay of them criss-crossing hides the news
        let rank = 0;
        plan.moves.sort((a, b) => place(a.key) - place(b.key));
        for (const move of plan.moves) {
          const node = after.get(move.key);
          if (!node) continue;
          if (changed.has(move.key)) travel(node, move, true, 0);
          else if (changesColumn(move)) nudge(node, dampedMove(move, NUDGE_PX));
          else travel(node, move, false, staggerDelay(++rank, RIPPLE_STEP_MS, RIPPLE_CAP_MS));
        }
      }
      plan.enters.forEach((key, index) => {
        const node = after.get(key);
        // the first board staggers in once; later arrivals wait a beat for room to be made
        const delay = revealed ? tokens.fast : staggerDelay(index, tokens.stagger, tokens.stagger * REVEAL_STEPS);
        if (node) arrive(node, mode, delay);
      });
      revealed = true;

      // the signal lands as the strip does
      const landing = mode === "full" ? tokens.move / 2 : 0;
      for (const [key, change] of changed) {
        const kind = signalFor(change, mode);
        const box: Box | null = last.get(key) ?? null;
        if (kind && box) strips.get(key)?.signal(kind, mode, box, landing);
      }
      return arrivals;
    },
  };
}
