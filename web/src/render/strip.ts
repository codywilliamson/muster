import type { Bay } from "../attention.ts";
import { agentLabel } from "../agents.ts";
import { BAY_COPY, BAY_GLYPH } from "../bays.ts";
import { COPIED_GLYPH, COPY_FEEDBACK, RESUME_GLYPH } from "../copy.ts";
import { TRAIL_KEY } from "../keys.ts";
import { compactModel, contextFill, contextPressure, CONTEXT_PRESSURE_RATIO, displayTitle, hasOwnTitle } from "../labels.ts";
import { crossedUp, type SignalKind } from "../motion/change.ts";
import type { Box } from "../motion/flip.ts";
import { motionMode, type MotionMode } from "../motion/mode.ts";
import { motionTokens } from "../motion/tokens.ts";
import { pulsePaths, pulseTotal } from "../pulse.ts";
import { sessionKey, type Session } from "../roster.ts";
import { elapsedSince, formatDuration } from "../time.ts";
import { el, setAttr, setHidden, setText, svgEl } from "./dom.ts";
import { createDrawer } from "./drawer.ts";
import { createRing, playBeat, playSignal, type SignalKind } from "./signals.ts";
import { createStripMore } from "./strip-more.ts";

const PULSE_WIDTH = 120;
const PULSE_HEIGHT = 28;
const CONTEXT_WARN_RATIO = 0.8;
const COPIED_FLASH_MS = 1600;
/** how long "changed while away" stays up once you are back */
const NEWS_HOLD_MS = 8000;
const NEWS_FADE = 0.06;
const RESUME_LABEL = "resume";
const RESUME_DONE_LABEL = "copied";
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
  /** `mode` is how much may move during this update */
  update(session: Session, bay: Bay, now: number, mode: MotionMode): void;
  tick(now: number): void;
  /** shows a short message in the strip's corner, the way a copy does */
  flash(text: string): void;
  /** opens or closes the drawer (trail and subagents), when there is anything in it */
  toggleMore(): void;
  /** opens the drawer if it has anything in it; does nothing when it is already open */
  openMore(): void;
  /** plays a one-shot state signal; `box` is the strip's measured size when known */
  signal(kind: SignalKind, mode: MotionMode, box: Box | null, delay: number): void;
  /** marks the strip as changed while the tab was hidden; clears itself */
  markNews(): void;
}

/** `openKeys` holds the session keys whose drawer is open; it outlives any one strip */
export function createStrip(onCopy: (text: string) => Promise<boolean>, openKeys: Set<string>): StripView {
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
  // both glyphs share one box; the chip turns into a check in place when the copy lands
  const resumeMark = el("span", "strip-resume-mark");
  resumeMark.innerHTML = RESUME_GLYPH + COPIED_GLYPH;
  const resumeText = el("span", "strip-resume-text", RESUME_LABEL);
  resume.append(resumeMark, resumeText);
  setHidden(resume, true);
  meta.append(project, branch, resume);
  const now = el("div", "strip-now");
  const activity = el("p", "strip-activity");
  const trailToggle = el("button", "strip-trail-toggle", "trail");
  trailToggle.type = "button";
  trailToggle.setAttribute("aria-keyshortcuts", TRAIL_KEY);
  setHidden(trailToggle, true);
  now.append(activity, trailToggle);
  body.append(title, meta, now);

  const side = el("div", "strip-side");
  const crew = el("p", "strip-crew");
  const agent = el("span", "strip-agent");
  const model = el("span", "strip-model");
  // a second door to the drawer when the server sends children, a plain count when it doesn't
  const subagents = el("button", "strip-subagents");
  subagents.type = "button";
  const moreId = `strip-more-${++stripCount}`;
  const more = createStripMore(moreId);
  setHidden(more.root, true);
  const drawer = createDrawer(more.root, more.rows);
  crew.append(agent, model, subagents);

  const pulse = svgEl("svg", "strip-pulse");
  pulse.setAttribute("viewBox", `0 0 ${PULSE_WIDTH} ${PULSE_HEIGHT}`);
  pulse.setAttribute("preserveAspectRatio", "none");
  pulse.setAttribute("role", "img");
  const pulsePlot = svgEl("g", "pulse-plot");
  const pulseArea = svgEl("path", "pulse-area");
  const pulseLine = svgEl("path", "pulse-line");
  pulsePlot.append(pulseArea, pulseLine);
  pulse.append(pulsePlot);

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

  const news = el("span", "strip-news", "changed while away");
  setHidden(news, true);
  const ring = createRing();

  root.append(state, body, side, more.root, copied, news, ring);

  let current: Session | null = null;
  let copiedTimer = 0;
  let resumeTimer = 0;
  let lastPulse: readonly number[] = [];
  let lastFill = "";
  let lastRatio: number | null = null;
  let newsFade: Animation | null = null;

  const hasMore = (session: Session): boolean => session.trail.length > 0 || session.children.length > 0;

  // both toggles open the same drawer, so both report the same state
  function showMore(session: Session, mode: MotionMode): void {
    const key = sessionKey(session);
    if (!hasMore(session)) openKeys.delete(key);
    const open = openKeys.has(key);
    drawer.set(open, mode);
    const verb = open ? "hide" : "show";
    const name = displayTitle(session);
    const listed = session.children.length;
    setHidden(trailToggle, session.trail.length === 0);
    setAttr(trailToggle, "aria-controls", moreId);
    setAttr(trailToggle, "aria-expanded", String(open));
    setAttr(trailToggle, "aria-label", `${verb} trail for ${name}`);
    setAttr(trailToggle, "title", `${verb} what this session has been doing (${TRAIL_KEY})`);
    setAttr(subagents, "aria-controls", listed > 0 ? moreId : null);
    setAttr(subagents, "aria-expanded", listed > 0 ? String(open) : null);
    setAttr(subagents, "aria-label", listed > 0 ? `${verb} ${listed} subagents` : null);
  }

  function toggleMore(): void {
    if (!current || !hasMore(current)) return;
    const key = sessionKey(current);
    if (!openKeys.delete(key)) openKeys.add(key);
    showMore(current, motionMode());
  }

  for (const toggle of [trailToggle, subagents]) {
    toggle.addEventListener("click", (event) => {
      event.stopPropagation();
      toggleMore();
    });
  }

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

  function confirmResume(): void {
    resume.classList.add("is-done");
    setText(resumeText, RESUME_DONE_LABEL);
    window.clearTimeout(resumeTimer);
    resumeTimer = window.setTimeout(() => {
      resume.classList.remove("is-done");
      setText(resumeText, RESUME_LABEL);
    }, COPIED_FLASH_MS);
  }

  resume.addEventListener("click", (event) => {
    event.stopPropagation();
    const command = current?.resume_command;
    if (!command) return;
    void onCopy(command).then((ok) => {
      if (ok) confirmResume();
      flash(ok ? COPY_FEEDBACK.resume : COPY_FEEDBACK.blocked);
    });
  });

  // the strip gives under the pointer only when the press is the strip's own (it copies the path)
  root.addEventListener("pointerdown", (event) => {
    const inner = event.target instanceof Element && event.target.closest("button, .strip-more") !== null;
    root.classList.toggle("is-pressing-inside", inner);
  });
  root.addEventListener("click", () => void copyPath());
  root.addEventListener("keydown", (event) => {
    if (event.target !== root) return;
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      void copyPath();
    }
  });

  function clearNews(): void {
    newsFade?.cancel();
    newsFade = null;
    setHidden(news, true);
  }
  // looking at the strip is reading the news
  root.addEventListener("pointerenter", clearNews);
  root.addEventListener("focusin", clearNews);

  function drawPulse(session: Session, mode: MotionMode): void {
    if (session.pulse === lastPulse) return;
    const advanced = mode === "full" && pulseAdvanced(lastPulse, session.pulse);
    lastPulse = session.pulse;
    const paths = pulsePaths(session.pulse, PULSE_WIDTH, PULSE_HEIGHT);
    setAttr(pulseLine, "d", paths.line);
    setAttr(pulseArea, "d", paths.area);
    const total = pulseTotal(session.pulse);
    setAttr(pulse, "aria-label", `${total} events in the last 30 minutes`);
    pulse.classList.toggle("is-flat", total === 0);
    if (!advanced) return;
    // the line was one minute to the right a moment ago: let it walk left into place
    const tokens = motionTokens();
    const step = PULSE_WIDTH / (session.pulse.length - 1);
    pulse.classList.add("is-advancing");
    const walk = pulsePlot.animate([{ transform: `translateX(${step}px)` }, { transform: "none" }], { duration: tokens.move, easing: tokens.easeMove });
    const done = (): void => pulse.classList.remove("is-advancing");
    walk.onfinish = done;
    walk.oncancel = done;
  }

  function drawContext(session: Session, mode: MotionMode): void {
    const fill = contextFill(session);
    setHidden(context, fill === null);
    if (!fill) return;
    const pressure = contextPressure(session);
    setText(contextText, pressure ?? fill.text);
    context.classList.toggle("is-pressed", pressure !== null);
    setHidden(meter, fill.ratio === null);
    if (fill.ratio !== null) {
      // the bar is full width and scaled, so easing it never touches layout
      const scale = fill.ratio.toFixed(3);
      if (scale !== lastFill) {
        lastFill = scale;
        meterFill.style.setProperty("--fill", scale);
      }
      context.classList.toggle("is-full", fill.ratio >= CONTEXT_WARN_RATIO);
      setAttr(context, "title", `context ${Math.round(fill.ratio * 100)}% full (${fill.text})`);
      if (crossedUp(lastRatio, fill.ratio, CONTEXT_PRESSURE_RATIO)) playBeat(context, mode);
    } else {
      context.classList.remove("is-full");
      setAttr(context, "title", "context tokens (window unknown)");
    }
    lastRatio = fill.ratio;
  }

  const view: StripView = {
    root,
    bay: null,
    update(session, bay, now, mode) {
      const open = openKeys.has(sessionKey(session));
      // a tick with no new roster: only the clocks move
      if (session === current && view.bay === bay) {
        if (open) more.update(session, now, false);
        view.tick(now);
        return;
      }
      const fresh = current === null;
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
      more.update(session, now, open && mode === "full");
      // a strip that comes back with its drawer open just shows it; nothing was toggled
      showMore(session, fresh ? "off" : mode);

      drawPulse(session, fresh ? "off" : mode);
      drawContext(session, mode);

      setAttr(root, "aria-label", `${name}, ${session.project}: ${BAY_COPY[bay].label.toLowerCase()}. activate to copy path`);
      view.tick(now);
    },
    tick(now) {
      if (current) setText(ageValue, formatDuration(elapsedSince(current.state_since, now)));
    },
    flash,
    toggleMore,
    openMore() {
      if (current && !openKeys.has(sessionKey(current))) toggleMore();
    },
    signal(kind, mode, box, delay) {
      playSignal(kind, { ring, glyph }, mode, box, delay);
    },
    markNews() {
      clearNews();
      setHidden(news, false);
      const hold = [{ opacity: 0 }, { opacity: 1, offset: NEWS_FADE }, { opacity: 1, offset: 1 - NEWS_FADE }, { opacity: 0 }];
      const fade = news.animate(hold, { duration: NEWS_HOLD_MS });
      newsFade = fade;
      fade.onfinish = () => {
        if (newsFade === fade) clearNews();
      };
    },
  };
  return view;
}
