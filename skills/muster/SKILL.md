---
name: muster
description: Use when you need to know which Claude Code, Codex, Antigravity, opencode, Cursor or Grok Build sessions are running on this machine, which of them is waiting on the human, want to block until one needs the human or finishes, or want to start the muster dashboard.
---

# muster

Reads the session files that local coding agents already write and reports every live session: its project, branch, state and current activity. It never modifies agent data or creates files in agent directories, and keeps nothing on disk.

## Commands

- `muster ls` prints the live sessions once. Use `--json` to parse them.
- `muster wait` blocks until a session needs the human, prints that session and exits 0. `--for done` waits for a session to go from working to idle instead, `--for any` for either. `--session <id-prefix>` limits it to matching ids. Always pass `--timeout` (`30s`, `10m`, `2h`): without one it runs until a match, and on a timeout it exits 5 with nothing on stdout. A session that went quiet for 10 minutes while its agent still marks the turn active shows `idle` with `"stale": true` in `--json`; wait does not count that as done and keeps waiting for the real end.
- `muster serve` (or just `muster`) starts the dashboard at `http://127.0.0.1:4590/` and runs until ctrl+c. Do not start it from an agent unless asked; it does not exit on its own.
- `muster doctor` says which agent directories were found and what one scan sees. Exit 1 means no agent directory exists at all.
- `muster update` replaces this muster with the latest GitHub release, next to the running exe. Opening the dashboard on loopback also checks for releases every six hours. Its update button asks before installing. `--check` only reports current and latest (exit 0 either way), `--yes` skips the question. Under an agent it needs `--yes`, otherwise exit 2. A running `muster serve` keeps the old version until restarted.
- `muster help <command>` is the long help with examples first.
- `muster skill` prints this file.

## States

- `needs_you`: the agent is blocked on the human mid-turn, for example a permission prompt or a question.
- `working`: a turn is running.
- `idle`: the turn ended and the next move is the human's. `state_since` says how long ago. With `"stale": true` (`--json` only) the agent still marks the turn active and it has been quiet for over 10 minutes, so it may still be running.

Codex, Antigravity and Grok Build never report `needs_you`, and opencode reports it only for a pending question, so a session blocked on a permission prompt there shows as `working`. Cursor reports it from its own blocking-pending-actions flag; it covers the Cursor IDE only, not the `cursor-agent` CLI or cloud agents. Grok Build support was built from xAI's source and not yet checked against real sessions. `activity` is the latest tool call or a snippet of assistant text and can contain command lines.

## Flags

- `--json` (ls, wait, doctor, update) prints JSON on stdout. Errors go to stderr as JSON.
- `--for needs-you|done|any`, `--session <id-prefix>`, `--timeout <duration>` (wait). A session that already needs the human matches at once; `done` only counts a turn that wait saw running.
- `--port <n>`, `--host <ip>`, `--open` (serve). Any host other than loopback warns, because the dashboard has no auth and shows folder paths and agent command lines.
- `--allow-host <name>` (serve, repeatable) lets the server answer a host name it would otherwise refuse with 421, like a tailnet name. `localhost`, ip addresses and the machine's own name always work.
- `--check`, `--yes`, `--force` (update). `muster update --json` prints `{"asset","current","files","latest","status"}`, status being `up_to_date`, `available` or `updated`; `asset` and `files` only when updated.
- `--agent` forces agent output. `CLAUDECODE` and `CODEX_*` env vars switch it on by itself.
- `--plain` forces plain output. `muster ls --plain` prints `session <state> <agent> <project> <branch|-> <age> <activity|->`, each followed by one `child <state> <age|-> <title> <activity|->` line per subagent (age since it started); free text is double-quoted with JSON-style escapes when it holds whitespace, quotes or backslashes, or is empty. A session with a resume command then gets a `resume <command>` line, and a source whose scans are failing or degraded gets a `source <failing|degraded> <agent> <sessions>` line at the end. `muster wait --plain` prints `wait <needs_you|done>`, then the same `session` and `resume` lines. Prefer `--json` when you parse.

## JSON shape

`muster ls --json` prints one object, the same shape as `GET /api/roster`. Sessions are sorted `needs_you`, then `working`, then `idle`, most recent state change first. Times are UTC ISO-8601. Missing values are `null`, never absent.

```json
{"generated_at":"2026-12-09T15:04:05Z","sources":[{"agent":"claude","status":"ok","sessions":1,"skipped":0},{"agent":"codex","status":"absent","sessions":0,"skipped":0}],"sessions":[{"id":"0b1c2d3e-0000-4000-8000-000000000002","agent":"claude","title":"fix flaky relay reconnect test","cwd":"/home/dev/src/relay","project":"relay","branch":"fix/relay-reconnect","model":"claude-sonnet-5-5","state":"needs_you","state_since":"2026-12-09T15:02:40Z","started_at":"2026-12-09T13:05:00Z","last_activity_at":"2026-12-09T15:02:40Z","activity":"Bash: git push origin fix/relay-reconnect","context_tokens":158000,"context_window":200000,"subagents":1,"pid":61640,"entrypoint":"cli","resume_command":"claude --resume 0b1c2d3e-0000-4000-8000-000000000002","pulse":[0,0,3,1],"children":[{"id":"0b1c2d3e-0000-4000-8000-0000000000a1","title":"run the test suite","state":"working","activity":"Bash: dotnet test","started_at":"2026-12-09T15:00:10Z"}],"trail":[{"at":"2026-12-09T15:01:42Z","text":"Edit: RelayClient.cs"},{"at":"2026-12-09T15:02:40Z","text":"Bash: git push origin fix/relay-reconnect"}]}]}
```

`agent` is one of `claude`, `codex`, `antigravity`, `opencode`, `cursor`, `grok`. `pulse` is transcript events per minute for the last 30 minutes, oldest first. `children` is the subagents and child threads the session started, one level deep (grandchildren are flattened in), working ones first, at most 24; each has `id`, `title`, `state`, `activity` (null unless working) and `started_at` (nullable). `subagents` counts the working children, also ones past the cap. Antigravity children have no activity or start time. Cursor and Grok Build subagents show as children too.

`trail` is the last things the session did, oldest first, at most 8, each `{"at","text"}` with `text` shaped like `activity`. Read it to see what a session was doing before it stopped: it stays after the session goes idle, when `activity` may be `null`. Claude Code and opencode list tool calls only, Codex tool calls and replies, Grok Build tool calls and each turn's result, Cursor its last chat bubbles; Antigravity's is always `[]`. Right after muster starts it holds only what the tail of the agent's files covers. Only `--json` carries it, `ls --plain` does not.

`resume_command` is the shell command that reopens the session in its own CLI (`claude --resume <id>`, `codex resume <id>`, `opencode --session <id>`, `grok --resume <id>`), or `null` for Antigravity, Cursor and any id that isn't a plain token. Hand it to the human; run it from the session's `cwd`. Do not run it yourself unless asked: it starts an interactive agent.

`sources` has one entry per agent, all six, in the order above. `status` is `ok`, `failing` (the last scan threw, so that agent's sessions may be stale), `degraded` (the scan worked but skipped `skipped` files it could not read, so some sessions may be missing) or `absent` (its directory isn't on this machine). `sessions` counts that agent's sessions in the roster.

`muster wait --json` prints one object: `{"reason":"needs_you"|"done","session":{...}}`, the session in the same shape as above.

## Where it reads

Defaults are under the home directory, except Cursor's, which is its app data folder (`%APPDATA%\Cursor`, `~/Library/Application Support/Cursor`, `~/.config/Cursor`). Override any of them with an env var: `MUSTER_CLAUDE_DIR`, `MUSTER_CODEX_DIR`, `MUSTER_ANTIGRAVITY_DIR`, `MUSTER_OPENCODE_DIR`, `MUSTER_CURSOR_DIR`, `MUSTER_GROK_DIR`.

## Exit codes

| code | meaning |
|---|---|
| 0 | success, including an empty roster and a server stopped with ctrl+c |
| 1 | a command ran and failed, for example a busy port or an update that could not be verified |
| 2 | usage error, the hint names the fix |
| 3 | cancelled |
| 5 | `wait` reached its `--timeout` with no match |

## Examples

```sh
muster ls
muster ls --json
muster wait --timeout 10m --json
muster wait --for done --session 0b1c2d3e --timeout 30m
muster doctor
muster update --check
muster update --yes
muster serve --port 4591 --open
```
