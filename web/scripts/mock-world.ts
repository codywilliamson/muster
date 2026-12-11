// a small simulated fleet for `pnpm dev`: starts from mock/roster.json, shifts
// its timestamps to "now", and moves sessions through states over time.
import { readFileSync } from "node:fs";
import { MAX_TRAIL_STEPS, type Child, type Roster, type Session, type SessionState, type SourceHealth, type SourceStatus, type TrailStep } from "../src/roster.ts";

const ACTIVITIES = [
  "Bash: pnpm test",
  "Edit: src/render/strip.ts",
  "Read: docs/decisions.md",
  "Grep: \"state_since\" in src/**",
  "Bash: dotnet build.cs test",
  "Task: review the ranking diff",
  "WebFetch: https://learn.microsoft.com/dotnet/core/deploying/native-aot/",
  "Write: tests/Muster.Tests/RosterTests.cs",
];

// synthetic names only: the repo is public
const CHILD_TITLES = [
  "map the session sources",
  "write roster round-trip tests",
  "audit contrast in the light scene",
  "profile the jsonl tail reader",
  "review the layout diff",
  "draft the release notes",
  "port the backoff to the poller",
];

const CHILD_ACTIVITIES = ["Read: src/roster.ts", "Bash: pnpm test", "Edit: src/map-layout.ts", "Grep: \"children\" in src/**"];

/** finished children pile up like they do on a long orchestrator run, then the oldest drop */
const MAX_MOCK_CHILDREN = 12;
/** every few child steps one child stops to ask you something */
const CHILD_ASKS_EVERY = 3;
const SEEDED_FINISHED = 6;
const CHILD_STEP_TICKS = 5;

// extra synthetic sessions so the dev board shows a realistic spread: a second
// agent in the orchestrator's folder, a fresh idle one, and one project open
// in two worktree folders
const EXTRA: Omit<Session, "state_since" | "started_at" | "last_activity_at" | "trail">[] = [
  {
    id: "mock-codex-working",
    agent: "codex",
    title: "wire SSE heartbeat into the roster endpoint",
    cwd: "C:\\Users\\dev\\source\\muster",
    project: "muster",
    branch: "feat/sse",
    model: "gpt-5.4-codex",
    state: "working",
    activity: "Edit: src/Muster/Features/Serve/EventStream.cs",
    context_tokens: 61200,
    context_window: null,
    subagents: 0,
    pid: 40112,
    entrypoint: "cli",
    resume_command: "codex resume mock-codex-working",
    stale: false,
    pulse: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 4, 6, 9, 12, 10, 8, 11, 14, 9, 7, 10, 12],
    children: [],
  },
  {
    id: "mock-claude-fresh",
    agent: "claude",
    title: "write release notes for 0.3.0 with a deliberately long title that has to truncate",
    cwd: "/home/dev/src/ledger",
    project: "ledger",
    branch: "docs/release-notes-0.3.0-and-some-extra-branch-name",
    model: "claude-opus-5-5",
    state: "idle",
    activity: null,
    context_tokens: 182400,
    context_window: 200000,
    subagents: 0,
    pid: 51220,
    entrypoint: "claude-vscode",
    resume_command: "claude --resume mock-claude-fresh",
    stale: false,
    pulse: [0, 0, 0, 0, 1, 3, 6, 8, 5, 9, 12, 7, 4, 6, 10, 13, 8, 6, 9, 5, 3, 7, 11, 6, 4, 2, 5, 3, 1, 0],
    children: [],
  },
  {
    id: "mock-claude-atlas",
    agent: "claude",
    title: "add a search index to the catalog",
    cwd: "/home/dev/src/atlas",
    project: "atlas",
    branch: "main",
    model: "claude-sonnet-5-5",
    state: "working",
    activity: "Edit: src/catalog/index.ts",
    context_tokens: 48200,
    context_window: 200000,
    subagents: 1,
    pid: 33410,
    entrypoint: "cli",
    resume_command: "claude --resume mock-claude-atlas",
    stale: false,
    pulse: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 3, 5, 4, 6, 8, 7, 5, 6, 9, 8, 6, 7, 5, 8, 10, 7, 6, 9, 8],
    children: [{ id: "atlas-child-1", title: "benchmark the tokenizer", state: "working", activity: "Bash: pnpm bench", started_at: null }],
  },
  {
    id: "mock-opencode-atlas-wt",
    agent: "opencode",
    title: "try a trigram ranking",
    cwd: "/home/dev/worktrees/atlas",
    project: "atlas",
    branch: "spike/trigram-ranking",
    model: "anthropic/claude-sonnet-5-5",
    state: "idle",
    activity: null,
    context_tokens: 31000,
    context_window: null,
    subagents: 0,
    pid: 33522,
    entrypoint: "cli",
    resume_command: "opencode --session mock-opencode-atlas-wt",
    stale: false,
    pulse: [0, 0, 1, 2, 4, 6, 5, 3, 2, 4, 6, 5, 3, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
    children: [],
  },
  {
    id: "mock-cursor-relay",
    agent: "cursor",
    title: "add jitter to the reconnect backoff",
    cwd: "/home/dev/src/relay-kit",
    project: "relay-kit",
    branch: "fix/backoff-jitter",
    model: "composer-1",
    state: "working",
    activity: "Edit: src/connect/backoff.ts",
    context_tokens: 41200,
    context_window: 200000,
    subagents: 0,
    pid: null,
    entrypoint: "ide",
    resume_command: null,
    stale: false,
    pulse: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 5, 3, 6, 4, 7, 5, 3, 6, 4],
    children: [],
  },
  {
    id: "mock-grok-tide",
    agent: "grok",
    title: "export the tide table as csv",
    cwd: "/home/dev/src/tide-chart",
    project: "tide-chart",
    branch: "feat/export",
    model: "grok-code-fast-1",
    state: "idle",
    activity: null,
    context_tokens: 18600,
    context_window: null,
    subagents: 0,
    pid: null,
    entrypoint: "cli",
    resume_command: null,
    stale: false,
    pulse: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 3, 6, 5, 7, 4, 2, 5, 3, 0, 1, 2],
    children: [],
  },
];

const SECOND = 1000;

// what each extra session did before the page opened, newest last
const EXTRA_TRAILS: readonly (readonly [secondsAgo: number, text: string])[][] = [
  [
    [410, "Read: src/Muster/Features/Serve/ServeCommand.cs"],
    [320, "Grep: \"text/event-stream\" in src/**"],
    [95, "Bash: dotnet build.cs test"],
    [20, "Edit: src/Muster/Features/Serve/EventStream.cs"],
  ],
  [
    [260, "Read: CHANGELOG.md"],
    [130, "Write: docs/release-notes-0.3.0.md"],
    [40, "Bash: git status"],
  ],
  [
    [540, "Read: src/catalog/schema.ts"],
    [385, "Grep: \"lookup\" in src/**"],
    [372, "Bash: pnpm test catalog"],
    [230, "Edit: src/catalog/index.ts"],
  ],
  [
    [720, "Edit: src/rank/trigram.ts"],
    [545, "Bash: pnpm typecheck"],
  ],
];

// more synthetic sessions for `--crowd <n>`: enough strips to measure a full-board reorder
const CROWD_TITLES = [
  "cache the tile index",
  "port the importer to streams",
  "fix the flaky retry test",
  "split the settings reducer",
  "add csv export to reports",
  "trim the docker image",
  "rename the ledger columns",
  "profile cold start",
  "draft the migration guide",
  "tighten the rate limiter",
  "upgrade the lint rules",
  "replace the date parser",
];
const CROWD_PROJECTS = ["harbor", "quill", "lantern", "ferry"];
const CROWD_AGENTS = ["claude", "codex", "opencode", "cursor"] as const;
const SHUFFLE_STATES: readonly SessionState[] = ["needs_you", "idle", "working", "idle"];
/** past the fresh-idle window, so a shuffled idle session lands in standing by */
const STALE_IDLE_MS = 20 * 60 * 1000;

export interface MockWorld {
  roster(): Roster;
  /** pads the fleet with synthetic sessions until it has `count` */
  crowd(count: number): void;
  /** moves every session to another state and order, so every strip changes place */
  shuffle(): void;
  /** forces one session's state; false when the id is unknown */
  setSessionState(id: string, state: SessionState): boolean;
  /** adds one synthetic session and returns its id */
  spawn(): string;
  /** removes a session; false when the id is unknown */
  drop(id: string): boolean;
  /** overrides what one agent's reader reports, to show the header warning */
  setSourceStatus(agent: string, status: SourceStatus): void;
  /** advances the simulation one step; returns true when something changed */
  step(): boolean;
}

function shiftIso<T extends string | null>(iso: T, offsetMs: number): T {
  return (iso === null ? null : new Date(Date.parse(iso) + offsetMs).toISOString()) as T;
}

export function createMockWorld(rosterPath: string, withExtras: boolean): MockWorld {
  const base = JSON.parse(readFileSync(rosterPath, "utf8")) as Roster;
  const offset = Date.now() - Date.parse(base.generated_at);
  const now = (): string => new Date().toISOString();
  const ago = (ms: number): string => new Date(Date.now() - ms).toISOString();

  const sessions: Session[] = base.sessions.map((s) => ({
    ...s,
    state_since: shiftIso(s.state_since, offset),
    started_at: shiftIso(s.started_at, offset),
    last_activity_at: shiftIso(s.last_activity_at, offset),
    pulse: [...s.pulse],
    children: (s.children ?? []).map((c) => ({ ...c, started_at: shiftIso(c.started_at, offset) })),
    trail: (s.trail ?? []).map((step) => ({ ...step, at: shiftIso(step.at, offset) })),
  }));
  const trailFor = (index: number): TrailStep[] => (EXTRA_TRAILS[index] ?? []).map(([secondsAgo, text]) => ({ at: ago(secondsAgo * SECOND), text }));
  if (withExtras) {
    sessions.push(
      { ...EXTRA[0]!, trail: trailFor(0), state_since: ago(7 * 60 * SECOND), started_at: ago(13 * 60 * SECOND), last_activity_at: now() },
      { ...EXTRA[1]!, trail: trailFor(1), state_since: ago(40 * SECOND), started_at: ago(50 * 60 * SECOND), last_activity_at: ago(40 * SECOND) },
      {
        ...EXTRA[2]!,
        trail: trailFor(2),
        state_since: ago(4 * 60 * SECOND),
        started_at: ago(26 * 60 * SECOND),
        last_activity_at: now(),
        children: EXTRA[2]!.children.map((c) => ({ ...c, started_at: ago(3 * 60 * SECOND) })),
      },
      { ...EXTRA[3]!, trail: trailFor(3), state_since: ago(9 * 60 * SECOND), started_at: ago(31 * 60 * SECOND), last_activity_at: ago(9 * 60 * SECOND) },
    );
  }

  // a long run already behind the orchestrator: a pile of finished children
  const orchestrator = sessions[0];
  if (withExtras && orchestrator) {
    const finished = CHILD_TITLES.slice(0, SEEDED_FINISHED).map(
      (title, i): Child => ({ id: `mock-done-${i}`, title: `${title} (earlier)`, state: "idle", activity: null, started_at: ago((50 - i * 4) * 60 * SECOND) }),
    );
    orchestrator.children.unshift(...finished);
  }

  let tick = 0;
  let spawned = 0;
  const overrides = new Map<string, SourceStatus>();

  // counts follow the simulated sessions; statuses start from the contract file
  function sources(): SourceHealth[] {
    return (base.sources ?? []).map((source) => ({
      agent: source.agent,
      status: overrides.get(source.agent) ?? source.status,
      sessions: sessions.filter((s) => s.agent === source.agent).length,
      skipped: source.skipped,
    }));
  }

  // the orchestrator's children: every few ticks the oldest live one finishes,
  // a new one starts, and finished ones past the cap drop off
  function stepChildren(parent: Session): void {
    const kids = parent.children;
    const asking = kids.find((c) => c.state === "needs_you");
    if (asking) asking.state = "working";
    else if (spawned % CHILD_ASKS_EVERY === 2) {
      const newest = kids.filter((c) => c.state === "working").at(-1);
      if (newest) newest.state = "needs_you";
    }
    const live = kids.filter((c) => c.state !== "idle");
    const oldest = live[0];
    if (oldest && live.length >= 2) {
      oldest.state = "idle";
      oldest.activity = null;
    }
    const title = CHILD_TITLES[spawned % CHILD_TITLES.length]!;
    spawned += 1;
    kids.push({ id: `mock-child-${spawned}`, title, state: "working", activity: CHILD_ACTIVITIES[0]!, started_at: now() });
    while (kids.length > MAX_MOCK_CHILDREN) {
      const done = kids.findIndex((c) => c.state === "idle");
      if (done < 0) break;
      kids.splice(done, 1);
    }
  }

  function workChildren(session: Session): void {
    for (const child of session.children) {
      if (child.state !== "idle") child.activity = CHILD_ACTIVITIES[(tick + child.id.length) % CHILD_ACTIVITIES.length] ?? null;
    }
  }

  // a new step joins the trail of any session that has one; the oldest falls off
  function logStep(session: Session): void {
    if (session.trail.length === 0 || session.activity === null) return;
    session.trail.push({ at: now(), text: session.activity });
    session.trail.splice(0, session.trail.length - MAX_TRAIL_STEPS);
  }

  function setState(session: Session, state: SessionState, activity: string | null): void {
    session.state = state;
    session.state_since = now();
    session.last_activity_at = now();
    session.activity = activity;
    if (state === "working") logStep(session);
  }

  // the first session cycles working -> needs you -> working -> idle -> working,
  // so every transition (including the needs-you cue) shows up within a minute
  const cycle: { state: SessionState; activity: string | null }[] = [
    { state: "needs_you", activity: "Bash: git push origin main" },
    { state: "working", activity: "Bash: git push origin main" },
    { state: "idle", activity: null },
    { state: "working", activity: "Read: README.md" },
  ];

  let crowded = 0;
  let shuffles = 0;

  function spawn(): string {
    const n = crowded++;
    const id = `mock-crowd-${n}`;
    const project = CROWD_PROJECTS[n % CROWD_PROJECTS.length]!;
    sessions.push({
      id,
      agent: CROWD_AGENTS[n % CROWD_AGENTS.length]!,
      title: CROWD_TITLES[n % CROWD_TITLES.length]!,
      cwd: `/home/dev/src/${project}`,
      project,
      branch: n % 3 === 0 ? "main" : `feat/task-${n}`,
      model: "claude-sonnet-5-5",
      state: SHUFFLE_STATES[n % SHUFFLE_STATES.length]!,
      state_since: ago((n + 1) * 50 * SECOND + (n % 4 === 3 ? STALE_IDLE_MS : 0)),
      started_at: ago((n + 30) * 60 * SECOND),
      last_activity_at: now(),
      activity: n % 4 === 1 || n % 4 === 3 ? null : ACTIVITIES[n % ACTIVITIES.length]!,
      context_tokens: 20000 + n * 9000,
      context_window: 200000,
      subagents: 0,
      pid: 60000 + n,
      entrypoint: "cli",
      resume_command: `claude --resume ${id}`,
      stale: false,
      pulse: Array.from({ length: 30 }, (_, i) => (i * (n + 3)) % 11),
      children: [],
      trail: [{ at: ago(90 * SECOND), text: ACTIVITIES[(n + 1) % ACTIVITIES.length]! }, { at: ago(30 * SECOND), text: ACTIVITIES[n % ACTIVITIES.length]! }],
    });
    return id;
  }

  return {
    crowd(count) {
      while (sessions.length < count) spawn();
    },
    shuffle() {
      shuffles += 1;
      sessions.forEach((session, index) => {
        const turn = (index + shuffles) % SHUFFLE_STATES.length;
        session.state = SHUFFLE_STATES[turn]!;
        // reversed ages each time, so order inside a bay flips too
        const rank = shuffles % 2 === 0 ? index : sessions.length - index;
        session.state_since = ago((rank + 1) * 20 * SECOND + (turn === 3 ? STALE_IDLE_MS : 0));
        session.activity = session.state === "idle" ? null : ACTIVITIES[index % ACTIVITIES.length]!;
      });
    },
    setSessionState(id, state) {
      const session = sessions.find((s) => s.id === id);
      if (!session) return false;
      setState(session, state, state === "idle" ? null : ACTIVITIES[0]!);
      return true;
    },
    spawn,
    drop(id) {
      const index = sessions.findIndex((s) => s.id === id);
      if (index < 0) return false;
      sessions.splice(index, 1);
      return true;
    },
    roster: () => ({
      generated_at: now(),
      sources: sources(),
      sessions: sessions.map((s) => ({ ...s, pulse: [...s.pulse], children: s.children.map((c): Child => ({ ...c })), trail: s.trail.map((step) => ({ ...step })) })),
    }),
    setSourceStatus(agent, status) {
      overrides.set(agent, status);
    },
    step() {
      tick += 1;
      let changed = false;
      for (const session of sessions) {
        if (session.state !== "working") continue;
        if (tick % 2 === 0) {
          session.activity = ACTIVITIES[(tick + (session.pid ?? 0)) % ACTIVITIES.length] ?? null;
          session.last_activity_at = now();
          logStep(session);
          if (session.context_tokens !== null) session.context_tokens += 800 + (tick % 5) * 300;
          changed = true;
        }
        if (tick % 15 === 0) {
          session.pulse.shift();
          session.pulse.push(4 + (tick % 9));
        }
        if (tick % 2 === 0) workChildren(session);
      }
      const first = sessions[0];
      if (first && tick % CHILD_STEP_TICKS === 0) {
        stepChildren(first);
        changed = true;
      }
      for (const session of sessions) session.subagents = session.children.filter((c) => c.state === "working").length;
      if (first && tick % 12 === 0) {
        const next = cycle[(tick / 12 - 1) % cycle.length]!;
        setState(first, next.state, next.activity);
        changed = true;
      }
      return changed;
    },
  };
}
