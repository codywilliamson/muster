import type { Bay } from "../attention.ts";
import { setAgentMark } from "../agent-mark.ts";
import { agentLabel } from "../agents.ts";
import { agePrefixOf, BAY_COPY, BAY_GLYPH, STALE_NOTE } from "../bays.ts";
import { CHILD_GLYPH, CHILD_LABEL, childActivity } from "../child-state.ts";
import { COPY_FEEDBACK, RESUME_GLYPH } from "../copy.ts";
import { compactModel, contextFill, displayTitle } from "../labels.ts";
import { GEOMETRY, CHILD_W } from "../map-layout.ts";
import { sessionKey, type Child, type Session } from "../roster.ts";
import { elapsedSince, formatDuration } from "../time.ts";
import { mapTrailRows } from "../trail.ts";
import { stateSignal } from "../motion/change.ts";
import { motionMode } from "../motion/mode.ts";
import { el, setAttr, setText } from "./dom.ts";
import { createNewsTag } from "./news-tag.ts";
import { createRing, playSignal } from "./signals.ts";
import type { DetailActionSource, DetailRow, MapDetail } from "./map-detail.ts";

// the two kinds of node on the map: a session (state head, title, state +
// age, agent) and a child satellite (glyph and title). both are focusable
// and feed the shared detail card on hover and focus.

export interface SessionNode {
  root: HTMLElement;
  /** `quiet` skips the state signal: the map was hidden, so the change is not news to play now */
  update(session: Session, bay: Bay, now: number, quiet: boolean): void;
  /** marks the node as changed while the tab was hidden; clears itself */
  markNews(): void;
}

export interface ChildNode {
  root: HTMLElement;
  update(child: Child, parentTitle: string, now: number): void;
}

function bindDetail(node: HTMLElement, detail: MapDetail, rows: () => DetailRow[], action?: DetailActionSource, secondary?: DetailActionSource): void {
  const show = (): void => detail.show(node, rows, action, secondary);
  const hide = (): void => detail.hide(node);
  node.addEventListener("mouseenter", show);
  node.addEventListener("focus", show);
  node.addEventListener("mouseleave", hide);
  node.addEventListener("blur", hide);
}

export function setPosition(node: HTMLElement, x: number, y: number): void {
  const transform = `translate(${x}px, ${y}px)`;
  if (node.style.transform !== transform) node.style.transform = transform;
}

function sessionRows(session: Session, bay: Bay, now: number): DetailRow[] {
  const rows: DetailRow[] = [{ text: displayTitle(session), className: "map-detail-title" }];
  rows.push({ text: [session.project, session.branch].filter(Boolean).join(" on ") });
  rows.push({
    text: `${BAY_COPY[bay].label} · ${agePrefixOf(session, bay)} ${formatDuration(elapsedSince(session.state_since, now))}${session.stale ? `, ${STALE_NOTE}` : ""}`,
    className: `map-detail-state is-${bay}`,
  });
  rows.push({ text: session.activity ?? "no activity reported", className: "map-detail-activity" });
  const fill = contextFill(session);
  const crew = [agentLabel(session.agent), compactModel(session.model), fill ? `${fill.text} context` : null];
  rows.push({ text: crew.filter(Boolean).join(" · ") });
  // the count comes from `subagents` (it includes background ones past the list cap); nodes from children
  if (session.subagents > 0 || session.children.length > 0) {
    rows.push({ text: `${session.subagents} subagents running · ${session.children.length} listed` });
  }
  for (const step of mapTrailRows(session, now)) {
    rows.push({ text: `${step.age} · ${step.text}`, className: step.live ? "map-detail-step is-live" : "map-detail-step" });
  }
  rows.push({ text: `${session.cwd} · click to copy`, className: "map-detail-path" });
  return rows;
}

export function createSessionNode(detail: MapDetail, onCopy: (text: string) => Promise<boolean>): SessionNode {
  const root = el("div", "map-node");
  root.tabIndex = 0;
  root.style.inlineSize = `${GEOMETRY.sessionW}px`;
  root.style.blockSize = `${GEOMETRY.sessionH}px`;
  const head = el("span", "map-node-head");
  const body = el("span", "map-node-body");
  const title = el("span", "map-node-title");
  const state = el("span", "map-node-state");
  const stateLabel = el("span", "map-node-state-label");
  const age = el("span", "map-node-age");
  state.append(stateLabel, age);
  const crewLine = el("span", "map-node-crew-line");
  const crew = el("span", "map-node-crew");
  const subs = el("span", "map-node-subs");
  crewLine.append(crew, subs);
  body.append(title, state, crewLine);
  const ring = createRing();
  const news = createNewsTag(root);
  root.append(head, body, news.root, ring);
  const size = { w: GEOMETRY.sessionW, h: GEOMETRY.sessionH };

  let current: { session: Session; bay: Bay; now: number } | null = null;

  function resumeAction(): ReturnType<DetailActionSource> {
    const command = current?.session.resume_command;
    if (!current || !command) return null;
    return {
      label: "copy resume command",
      name: `copy resume command for ${displayTitle(current.session)}`,
      glyph: RESUME_GLYPH,
      run: () => void onCopy(command).then((ok) => detail.flash(root, ok ? COPY_FEEDBACK.resume : COPY_FEEDBACK.blocked)),
    };
  }
  function doneAction(): ReturnType<DetailActionSource> {
    if (!current || current.session.state !== "idle") return null;
    const done = current.bay === "done";
    const key = sessionKey(current.session);
    return {
      label: done ? "Undo" : "Mark done",
      name: `${done ? "undo done for" : "mark done"} ${displayTitle(current.session)}`,
      glyph: "",
      run: () => root.dispatchEvent(new CustomEvent("muster-done", { bubbles: true, detail: key })),
    };
  }
  bindDetail(root, detail, () => (current ? sessionRows(current.session, current.bay, current.now) : []), resumeAction, doneAction);

  async function copy(): Promise<void> {
    if (!current) return;
    const ok = await onCopy(current.session.cwd);
    detail.flash(root, ok ? COPY_FEEDBACK.path : COPY_FEEDBACK.blocked);
  }
  root.addEventListener("click", () => void copy());
  root.addEventListener("keydown", (event) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      void copy();
    }
    // the card's button comes next in tab order, though it lives elsewhere in the dom
    if (event.key === "Tab" && !event.shiftKey && detail.focusAction(root)) event.preventDefault();
  });

  return {
    root,
    markNews: news.mark,
    update(session, bay, now, quiet) {
      if (current?.bay !== bay) {
        head.innerHTML = BAY_GLYPH[bay];
        root.dataset.bay = bay;
        setText(stateLabel, BAY_COPY[bay].label);
        // nodes never change place, so the same one-shots as the board mark the change
        const kind = current ? stateSignal(current.bay, bay) : null;
        const glyph = head.firstElementChild;
        if (kind && glyph && !quiet) playSignal(kind, { ring, glyph }, motionMode(), size);
      }
      current = { session, bay, now };
      root.dataset.key = sessionKey(session);
      const name = displayTitle(session);
      const ageText = formatDuration(elapsedSince(session.state_since, now));
      setText(title, name);
      setText(age, ageText);
      setText(crew, [agentLabel(session.agent), session.branch].filter(Boolean).join(" · "));
      setAgentMark(crew, session.agent);
      setText(subs, session.subagents > 0 ? `+${session.subagents} sub` : "");
      subs.hidden = session.subagents <= 0;
      setAttr(
        root,
        "aria-label",
        `${name}, ${agentLabel(session.agent)} in ${session.project}: ${BAY_COPY[bay].label.toLowerCase()}, ${agePrefixOf(session, bay)} ${ageText}${session.stale ? `, ${STALE_NOTE}` : ""}. activate to copy path`,
      );
    },
  };
}

function childRows(child: Child, parentTitle: string, now: number): DetailRow[] {
  const rows: DetailRow[] = [{ text: child.title.trim() || "untitled subagent", className: "map-detail-title" }];
  rows.push({ text: `subagent of ${parentTitle}` });
  const ran = child.started_at === null ? "" : ` · started ${formatDuration(elapsedSince(child.started_at, now))} ago`;
  rows.push({ text: `${CHILD_LABEL[child.state]}${ran}`, className: `map-detail-state is-child-${child.state}` });
  rows.push({ text: childActivity(child), className: "map-detail-activity" });
  return rows;
}

export function createChildNode(detail: MapDetail): ChildNode {
  const root = el("li", "map-child");
  root.tabIndex = 0;
  root.style.inlineSize = `${CHILD_W}px`;
  root.style.blockSize = `${GEOMETRY.childH}px`;
  const glyph = el("span", "map-child-glyph");
  const title = el("span", "map-child-title");
  root.append(glyph, title);
  let current: { child: Child; parentTitle: string; now: number } | null = null;
  bindDetail(root, detail, () => (current ? childRows(current.child, current.parentTitle, current.now) : []));

  return {
    root,
    update(child, parentTitle, now) {
      if (current?.child.state !== child.state) {
        glyph.innerHTML = CHILD_GLYPH[child.state];
        root.dataset.state = child.state;
      }
      current = { child, parentTitle, now };
      const name = child.title.trim() || "untitled subagent";
      setText(title, name);
      setAttr(root, "aria-label", `${name}: ${CHILD_LABEL[child.state].toLowerCase()}, ${childActivity(child)}`);
    },
  };
}
