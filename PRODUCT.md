# Product

<!-- impeccable:product-schema 1 -->

How this file was written: the owner did not sit an interview. Every line was read from `README.md`, `AGENTS.md`, `docs/decisions.md`, `docs/specs/cli.md` or the owner's standing brief, except the lines marked (inferred), which are conclusions drawn from those and have not been confirmed.

## Platform

web

## Users

A developer who runs several coding-agent sessions at once on one machine: Claude Code, Codex, Antigravity, opencode, Cursor, Grok Build. They are doing their own work in an editor or terminal while the agents run, and they lose time tabbing around to find the session that is stuck on a permission prompt or has finished a turn.

The dashboard sits on a side monitor or in a background tab and is glanced at, not read. (inferred, from the owner's "glance at one screen" outcome and from the dark theme being described in the code as the default scene for a second monitor in a dim room)

Scripts and other agents are a second user. They read the same roster through `muster ls --json`, `muster wait`, `GET /api/roster` and `GET /api/events`, and the agent skill printed by `muster skill`.

## Product Purpose

Muster shows every coding agent running on the machine on one local page, and which one is waiting on you. The owner's brief for it: visualize active agentic coding sessions in a way that is visually pleasing, durable, easy to use, and not a hindrance.

Success is the owner's stated outcome: glance at one screen and know which agent needs you in under 2 seconds.

## Positioning

Muster only reads the files the agents already write, about once a second. It installs no hooks, edits no agent settings, keeps no state on disk, and by default listens only on 127.0.0.1. Its promise, in the words of `docs/decisions.md`, is that it can't affect the agents at all. A tool built on hooks or on an agent's own plugin system could not say that.

It covers six agents in one sorted list, where each agent's own UI only knows about itself.

## Operating Context

- Started with `muster` in a terminal; the dashboard is at `http://127.0.0.1:4590/`. `muster ls` prints the same list once, `muster wait` blocks until a session needs you, `muster doctor` says which agent folders were found.
- The roster arrives over server-sent events and falls back to polling. The page keeps the last roster on screen, dimmed, when the link drops.
- The Board racks sessions as strips in four bays, loudest first: needs you, just finished, working, standing by. The Map draws the same roster grouped by project.
- Reaching the user away from the tab is opt-in: desktop notifications from the bell, a turn-finished alert and a soft chime from the `?` panel. Nothing fires while the dashboard is the tab in front, and nothing fires for sessions that were already waiting when it opened.
- Used alongside a terminal: clicking a strip copies its folder path, and the resume chip copies the command that reopens the session.
- Operated by keyboard as much as by mouse: `/`, `j` `k`, `c`, `.`, `?`, `Enter`, `Esc`, and `Ctrl+K` for the command palette.

## Capabilities and Constraints

- A native binary (NativeAOT, .NET 10) with the dashboard embedded. The frontend is TypeScript bundled by esbuild with zero runtime dependencies.
- No auth. Loopback by default, and a Host header check on every bind. `--host 0.0.0.0` exposes session titles, folders and agent command lines to the network, and muster warns about it.
- The page makes no network requests except to its own origin.
- Session-controlled strings (titles, activity lines, paths) reach the page only as text, never as markup.
- States are only as fresh as the agents' files. Known blind spots are listed under Limits in the README: a Codex session waiting on an approval shows as working, as do opencode permission prompts and anything Grok Build is waiting on.
- The activity line and the trail can hold command lines the agents ran, including a secret typed into one. Anyone who can open the dashboard can read them.
- Terms that are fixed: session, strip, bay, Board, Map, trail, drawer, subagent, needs you, your move (heading "Just finished"), working, standing by, roster, reader.
- Tracked files hold mock data only. No real paths, names, session ids, titles or prompts from a real machine go into the repository.
- Undecided: whether the dashboard should ever act on an agent (answer a prompt, stop a session). Today it does not, and the read-only promise argues against it. (inferred that this is open rather than ruled out for good)

## Brand Commitments

- The name is Muster, as in mustering the troops: a roll call of every agent in one place. Lowercase `muster` in the header and as the command.
- The mark is three stacked bars of decreasing length: a rack of strips.
- Voice: plain, short, lowercase in the interface, says what a thing does. Controls name their action. No hype. (inferred from the existing copy and the owner's writing rules for the repo)
- The board is a flight-strip bay, the form air-traffic control uses for exactly this job. That is recorded as the page's thesis in `web/index.html`.

## Evidence on Hand

- `web/mock/roster.json` and the dev server's simulated fleet (`web/scripts/mock-world.ts`): the only session data that may appear in screenshots or docs.
- Screenshots of the board, map, drawer and palette in both themes under `web/screenshots/`, and `docs/screenshot.png`.
- Measurements recorded with their method in `docs/decisions.md`: server CPU and memory, `muster ls` wall time, and the dashboard's motion budget.
- There are no testimonials, user counts, customers or benchmarks against other tools. Future work must not invent any.

## Product Principles

1. The one that needs you is the loudest thing on the screen. Everything else is ranked under it.
2. Never a hindrance. It reads and never writes, costs well under 1% of a core on the server, and the page does no work when nothing changed.
3. State never rides on color alone. Every state has its own shape, its own word, and its own place.
4. Quiet until asked. Notifications, sound and anything else that interrupts is off until the user turns it on.
5. Durable over clever. One binary, no dependencies in the page, every decision written down with the evidence that settled it.

## Accessibility & Inclusion

- Full keyboard operation, with visible focus everywhere.
- A polite live region announces a session that starts needing you.
- `prefers-reduced-motion` is honored: nothing travels, and every change still shows as a fade or a mark.
- Light and dark themes follow the system setting. Agent colors in the fleet band were checked for colorblind separation (noted in `web/src/styles/tokens.css`).
- No formal standard has been named for the project. WCAG 2.2 AA contrast is the working target. (inferred)
