import type { Bay } from "../attention.ts";
import { agentLabel } from "../agents.ts";
import { BAY_COPY, BAY_GLYPH } from "../bays.ts";
import { COPY_FEEDBACK, RESUME_GLYPH } from "../copy.ts";
import { compactModel, contextFill, contextPressure, displayTitle, hasOwnTitle } from "../labels.ts";
import { pulsePaths, pulseTotal } from "../pulse.ts";
import { sessionKey, type Session } from "../roster.ts";
import { elapsedSince, formatDuration } from "../time.ts";
import { el, setAttr, setHidden, setText, svgEl } from "./dom.ts";
import { createStripChildren } from "./strip-children.ts";

const PULSE_WIDTH = 120;
const PULSE_HEIGHT = 28;
const CONTEXT_WARN_RATIO = 0.8;
const COPIED_FLASH_MS = 1600;
let stripCount = 0;

// what the activity line says when the agent reported nothing
const QUIET_ACTIVITY: Record<Bay, string> = {
  needs_you: "waiting on your answer",
  your_move: "turn ended",
  working: "thinking",
  standing_by: "turn ended",
};

export interface StripView {
  root: HTMLElement;
  bay: Bay | null;
  update(session: Session, bay: Bay, now: number): void;
  tick(now: number): void;
  /** shows a short message in the strip's corner, the way a copy does */
  flash(text: string): void;
}

export function createStrip(onCopy: (text: string) => Promise<boolean>): StripView {
  const root = el("article", "strip");
  root.tabIndex = 0;

  const state = el("div", "strip-state");
  const glyph = el("span", "strip-glyph");
  const stateLabel = el("span", "strip-state-label");
  const age = el("span", "strip-age");
  const agePrefix = el("span", "strip-age-prefix");
  const ageValue = el("span", "strip-age-value");
  age.append(agePrefix, ageValue);
  state.append(glyph, stateLabel, age);

  const body = el("div", "strip-body");
  const title = el("h3", "strip-title");
  const meta = el("p", "strip-meta");
  const project = el("span", "strip-project");
  const branch = el("span", "strip-branch");
  const resume = el("button", "strip-resume");
  resume.type = "button";
  resume.innerHTML = RESUME_GLYPH;
  resume.append(el("span", "strip-resume-text", "resume"));
  setHidden(resume, true);
  meta.append(project, branch, resume);
  const activity = el("p", "strip-activity");
  body.append(title, meta, activity);

  const side = el("div", "strip-side");
  const crew = el("p", "strip-crew");
  const agent = el("span", "strip-agent");
  const model = el("span", "strip-model");
  // a disclosure when the server sends children, a plain count when it doesn't
  const subagents = el("button", "strip-subagents");
  subagents.type = "button";
  const childrenId = `strip-children-${++stripCount}`;
  const childList = createStripChildren(childrenId);
  setHidden(childList.root, true);
  let expanded = false;
  let listed = 0;
  crew.append(agent, model, subagents);

  const pulse = svgEl("svg", "strip-pulse");
  pulse.setAttribute("viewBox", `0 0 ${PULSE_WIDTH} ${PULSE_HEIGHT}`);
  pulse.setAttribute("preserveAspectRatio", "none");
  pulse.setAttribute("role", "img");
  const pulseArea = svgEl("path", "pulse-area");
  const pulseLine = svgEl("path", "pulse-line");
  pulse.append(pulseArea, pulseLine);

  const context = el("div", "strip-context");
  const meter = el("span", "strip-meter");
  const meterFill = el("span", "strip-meter-fill");
  meter.append(meterFill);
  const contextText = el("span", "strip-context-text");
  context.append(meter, contextText);

  side.append(crew, pulse, context);

  const copied = el("span", "strip-copied", "path copied");
  copied.setAttribute("role", "status");
  setHidden(copied, true);

  root.append(state, body, side, childList.root, copied);

  function setExpanded(next: boolean): void {
    expanded = next;
    setHidden(childList.root, !next);
    root.classList.toggle("is-expanded", next);
    describeToggle();
  }

  function describeToggle(): void {
    const hasList = listed > 0;
    setAttr(subagents, "aria-controls", hasList ? childrenId : null);
    setAttr(subagents, "aria-expanded", hasList ? String(expanded) : null);
    setAttr(subagents, "aria-label", hasList ? `${expanded ? "hide" : "show"} ${listed} subagents` : null);
  }

  subagents.addEventListener("click", (event) => {
    event.stopPropagation();
    if (!subagents.disabled) setExpanded(!expanded);
  });

  let current: Session | null = null;
  let copiedTimer = 0;

  function flash(text: string): void {
    setText(copied, text);
    setHidden(copied, false);
    window.clearTimeout(copiedTimer);
    copiedTimer = window.setTimeout(() => setHidden(copied, true), COPIED_FLASH_MS);
  }

  async function copyPath(): Promise<void> {
    if (!current) return;
    flash((await onCopy(current.cwd)) ? COPY_FEEDBACK.path : COPY_FEEDBACK.blocked);
  }

  resume.addEventListener("click", (event) => {
    event.stopPropagation();
    const command = current?.resume_command;
    if (!command) return;
    void onCopy(command).then((ok) => flash(ok ? COPY_FEEDBACK.resume : COPY_FEEDBACK.blocked));
  });

  root.addEventListener("click", () => void copyPath());
  root.addEventListener("keydown", (event) => {
    if (event.target !== root) return;
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      void copyPath();
    }
  });

  const view: StripView = {
    root,
    bay: null,
    update(session, bay, now) {
      current = session;
      if (view.bay !== bay) {
        glyph.innerHTML = BAY_GLYPH[bay];
        setText(stateLabel, BAY_COPY[bay].label);
        setText(agePrefix, BAY_COPY[bay].agePrefix);
        root.dataset.bay = bay;
        view.bay = bay;
      }
      root.dataset.agent = session.agent;
      root.dataset.key = sessionKey(session);

      const name = displayTitle(session);
      setText(title, name);
      setAttr(title, "title", name);
      root.classList.toggle("is-untitled", !hasOwnTitle(session));
      setText(project, session.project);
      setText(branch, session.branch ?? "");
      setHidden(branch, session.branch === null);
      setAttr(meta, "title", session.cwd);
      setHidden(resume, session.resume_command === null);
      // claude and grok look a session up by folder, so say where to run it
      setAttr(resume, "title", session.resume_command === null ? null : `${session.resume_command}\nrun it from ${session.cwd}`);
      setAttr(resume, "aria-label", `copy resume command for ${name}`);

      const activityText = session.activity ?? QUIET_ACTIVITY[bay];
      setText(activity, activityText);
      setAttr(activity, "title", session.activity);
      activity.classList.toggle("is-quiet", session.activity === null);

      setText(agent, agentLabel(session.agent));
      setAttr(agent, "title", session.agent);
      const modelText = compactModel(session.model);
      setText(model, modelText ?? "");
      setHidden(model, modelText === null);
      setAttr(model, "title", session.model);
      const kids = session.children;
      const hasList = kids.length > 0;
      setText(subagents, session.subagents > 0 ? `+${session.subagents} sub` : `${kids.length} sub`);
      setAttr(subagents, "title", `${session.subagents} subagents running, ${kids.length} listed`);
      setHidden(subagents, session.subagents <= 0 && !hasList);
      subagents.disabled = !hasList;
      subagents.classList.toggle("is-idle", session.subagents <= 0);
      listed = kids.length;
      if (!hasList && expanded) setExpanded(false);
      describeToggle();
      childList.update(kids);

      const paths = pulsePaths(session.pulse, PULSE_WIDTH, PULSE_HEIGHT);
      setAttr(pulseLine, "d", paths.line);
      setAttr(pulseArea, "d", paths.area);
      const total = pulseTotal(session.pulse);
      setAttr(pulse, "aria-label", `${total} events in the last 30 minutes`);
      pulse.classList.toggle("is-flat", total === 0);

      const fill = contextFill(session);
      setHidden(context, fill === null);
      if (fill) {
        const pressure = contextPressure(session);
        setText(contextText, pressure ?? fill.text);
        context.classList.toggle("is-pressed", pressure !== null);
        setHidden(meter, fill.ratio === null);
        if (fill.ratio !== null) {
          meterFill.style.inlineSize = `${(fill.ratio * 100).toFixed(1)}%`;
          context.classList.toggle("is-full", fill.ratio >= CONTEXT_WARN_RATIO);
          setAttr(context, "title", `context ${Math.round(fill.ratio * 100)}% full (${fill.text})`);
        } else {
          context.classList.remove("is-full");
          setAttr(context, "title", "context tokens (window unknown)");
        }
      }

      setAttr(root, "aria-label", `${name}, ${session.project}: ${BAY_COPY[bay].label.toLowerCase()}. activate to copy path`);
      view.tick(now);
    },
    tick(now) {
      if (current) setText(ageValue, formatDuration(elapsedSince(current.state_since, now)));
    },
    flash,
  };
  return view;
}
