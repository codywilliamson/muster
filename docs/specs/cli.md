# CLI spec

Reference for every command, flag, route and output mode. Behavior described here is the contract the e2e suite tests. When behavior and spec disagree, fix one of them in the same change.

## Commands

| command | does |
|---|---|
| `muster` | Same as `muster serve`. A first argument of `--port`, `--host`, `--allow-host` or `--open` also means serve. |
| `muster serve` | Start the dashboard server, print its url, run until ctrl+c. |
| `muster ls` | Scan once and print the live sessions. |
| `muster wait` | Block until a session needs you or finishes its turn, print that session, exit 0. |
| `muster doctor` | Report which agent directories exist and what one scan finds. |
| `muster update` | Replace this install with the latest GitHub release. |
| `muster skill` | Print the agent skill (`skills/muster/SKILL.md`, embedded in the exe) to stdout. |
| `muster help [command]` | Long help: examples first, then the command's flags. |

## Flags

| flag | commands | meaning |
|---|---|---|
| `--port <n>` | `serve` | Port to listen on, default 4590. Anything outside 1-65535 is a usage error. |
| `--host <ip>` | `serve` | Address to bind, default `127.0.0.1`. `localhost` means 127.0.0.1. A non-loopback address prints a warning on stderr that the dashboard has no auth and shows folder paths and agent command lines. A name that isn't an ip address is a usage error. |
| `--allow-host <name>` | `serve` | A host name the server also answers to, on top of `localhost`, ip literals and the machine's own host name. Repeatable. For a name the machine doesn't know it has, like a tailnet or reverse proxy name. Anything that isn't a plain dns name (a port, a scheme, spaces) is a usage error. |
| `--open` | `serve` | Open the url in the default browser after the server starts. A failure to launch is a warning, not an error. |
| `--for <what>` | `wait` | What to wait for: `needs-you` (the default), `done` or `any`. Anything else is a usage error. |
| `--session <id-prefix>` | `wait` | Only sessions whose id starts with this, compared exactly. A prefix that matches nothing, or several sessions, is not an error. |
| `--timeout <duration>` | `wait` | Give up after this long and exit 5. A whole number above zero and a unit: `30s`, `10m`, `2h`. Anything else is a usage error. Without it, wait runs until a match or ctrl+c. |
| `--check` | `update` | Report the current and latest version and stop. No download, exit 0 whether or not an update exists. |
| `--yes` | `update` | Skip the confirmation question. Without a terminal, or in agent mode, update refuses to run without it. |
| `--force` | `update` | Update a dev build (version `0.0.0`), which otherwise refuses. |
| `--json` | `ls`, `wait`, `doctor`, `update` | JSON on stdout. Errors go to stderr as JSON. |
| `--agent` | all | Force agent mode, even without an agent env var. |
| `--plain` | all | Plain output even on a terminal. |
| `--verbose` | all | More detail on stderr, and live widgets off. |
| `--help` | all | One screen: usage, flags, examples and the exit codes. |
| `--version` | root | Print the version. |

## Environment

| variable | meaning |
|---|---|
| `MUSTER_CLAUDE_DIR` | Claude Code directory. Falls back to `CLAUDE_CONFIG_DIR`, then `~/.claude`. |
| `MUSTER_CODEX_DIR` | Codex directory. Falls back to `CODEX_HOME`, then `~/.codex`. |
| `MUSTER_ANTIGRAVITY_DIR` | Antigravity directory. Falls back to `~/.gemini/antigravity`. |
| `MUSTER_OPENCODE_DIR` | opencode data directory. Falls back to `$XDG_DATA_HOME/opencode`, then `~/.local/share/opencode`. |
| `MUSTER_CURSOR_DIR` | Cursor app data directory. Falls back to `Cursor` under the OS app data folder: `%APPDATA%` on Windows, `~/Library/Application Support` on macOS, `$XDG_CONFIG_HOME` or `~/.config` on Linux. |
| `MUSTER_GROK_DIR` | Grok Build directory. Falls back to `GROK_HOME`, then `~/.grok`. |
| `MUSTER_RELEASES_URL` | For tests. The full url `update` fetches the latest-release json from, instead of `https://api.github.com/repos/codywilliamson/muster/releases/latest`. When set, only plain http to loopback addresses is accepted, redirects included. |

## Output modes

| mode | when | shape |
|---|---|---|
| json | `--json` | One JSON object per line, snake_case keys. |
| plain | `--plain`, `CI` set, or stdout redirected | No escape bytes, stable line prefixes, no live widgets. |
| agent | `--agent`, or an agent env var: `CLAUDECODE`, `CODEX_SANDBOX` | Plain output, never prompts, plus one summary line on stderr. |
| pretty | everything else (a terminal) | Color, aligned tables, clickable urls (OSC 8), dim metadata. `NO_COLOR` drops color. |

The first match wins, in this order: `--json`, `--plain`, agent flag or env var, `CI` or redirected stdout, pretty. Only pretty mode may start live widgets.

Results go to stdout. Progress, warnings, errors and the agent footer go to stderr.

### ls

Pretty mode prints a dim header and one row per session: a state glyph (yellow `●` needs you, green `●` working, dim `○` idle) with the state name, project, branch (`-` when none), agent, age of the state (`45s`, `12m`, `3h`, `2d`) and activity. Idle sessions with no activity show their title dimmed in that column. Under a session, each child that isn't idle gets one line (`└`, its glyph, its title and its activity dimmed), and idle children collapse into one dim `└ +N finished` line. Columns shrink to the terminal width and long text is cut with `…`, never wrapped. An empty roster prints `no live agent sessions right now` and exits 0.

Plain mode prints `sessions <n>`, then one line per session, in roster order:

```
session <state> <agent> <project> <branch|-> <age> <activity|->
```

`state` and `agent` use the wire spelling below. Fields are separated by one space and a missing value is a bare `-`. Project, branch and activity are free text: each is written bare unless it is empty, is `-`, or contains whitespace, a control character, `"` or `\`. Then it is wrapped in double quotes with backslash escapes as in a JSON string (`\"`, `\\`, `\n`, `\r`, `\t`, `\u0007`). So a line always splits into the same seven fields:

```
session working claude "My Project" main 3m "Bash: dotnet test"
```

Each session line is followed by one line per entry of its `children`, in the same order:

```
child <state> <age|-> <title> <activity|->
```

`age` is the time since the child started, `-` when the agent doesn't record it. Title and activity follow the same quoting rule, so an empty title is `""`. `sessions <n>` counts sessions only.

After its children, a session that has a `resume_command` gets one more line. The command is everything after the first space, never quoted:

```
resume claude --resume 0b1c2d3e-0000-4000-8000-000000000002
```

After the last session comes one line per source whose status is `failing` or `degraded`. `ok` and `absent` sources print nothing here: an agent that isn't installed is the normal case, `--json` lists every source and `doctor` names the missing directories.

```
source <status> <agent> <sessions>
```

`session` and `child` lines are unchanged by this. Read lines by their first word and skip the ones you don't know, so a new line kind never breaks a script.

In pretty mode a session that needs you gets a dim `└ resume: <command>` line under its children when the whole command fits the width, and each failing or degraded source gets a line under the table: `! codex scans are failing, its rows are the last good ones`, or `! grok has 2 unreadable files, some sessions may be missing`.

Agent mode adds the footer `ls: 3 sessions, 1 need you, 12ms`.

### wait

`muster wait` scans the way `serve` does, in its own process, once a second, with no server needed. It exits 0 at the first match and prints the matched session. It is meant to exit within 3 seconds of the agent writing the change; the e2e suite holds it to that.

| `--for` | matches |
|---|---|
| `needs-you` | A session whose state is `needs_you`. One that already needs you when wait starts matches at once, because the human still has to act. |
| `done` | A session that wait has seen `working` and that is now `idle`. A turn that ended before wait started doesn't count. A `needs_you` in between doesn't break it: working, needs you, idle is still done. A session that disappears while working (its agent closed) is not done. A session that is `idle` with `stale: true` (its agent still marks the turn active, but it has been quiet 10 minutes) is not done, and wait keeps it in its seen-working set, so the real end later still fires. Use `--timeout` to bound the wait. |
| `any` | Either of the two. |

When several sessions match in the same scan, the first in roster order wins, so a `needs_you` session beats a `done` one.

Plain mode prints `wait <reason>`, `reason` being `needs_you` or `done`, then the `session` line and the `resume` line exactly as `ls` prints them (no `child` lines):

```
wait needs_you
session needs_you claude relay fix/relay-reconnect 4s "Bash: git push origin fix/relay-reconnect"
resume claude --resume 0b1c2d3e-0000-4000-8000-000000000002
```

`--json` prints one object, `session` being a session object of the roster JSON below:

```json
{"reason":"needs_you","session":{"id":"…","agent":"claude","state":"needs_you","resume_command":"claude --resume …"}}
```

Pretty mode prints one row (glyph, state or `done`, project, branch, agent, age, activity or title) and the resume command on the next line.

Nothing is printed while waiting. On a timeout stdout stays empty, the error is `muster: timed out after 10m00s waiting for needs-you` with the hint `try: muster ls`, and the exit code is 5. Ctrl+C exits 3.

Agent mode adds the footer `wait: needs_you claude relay, 4.2s` on a match.

### update

`muster update` asks GitHub for the latest release (`GET` with a `User-Agent: muster/<version>` header, no auth, nothing else about you or the machine), and compares its tag with the running version. If the tag is not newer it prints the result and exits 0. `--check` stops there too, when a newer release exists.

Otherwise it picks the archive for the running runtime id (`muster-<version>-win-x64.zip`, `-linux-x64.tar.gz` or `-osx-arm64.tar.gz`; any other id is exit 1 with a hint to download by hand), downloads it and its `.sha256` next to it, and checks the hash. A missing, malformed or mismatching checksum is exit 1 and nothing is installed. Only https urls on GitHub's hosts are followed (`api.github.com`, `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com`), redirects included, at most 5 by hand. Each fetch has a 5 minute limit and a size cap (archive 64 MB, 256 MB unpacked), and archive entries that are links, special files or outside the unpack folder are refused.

It installs next to the running exe. The archive is unpacked into a hidden folder in that directory, then each file is swapped in: a leftover `<name>.old` is deleted, the existing file is renamed to `<name>.old`, the new one is moved in. A failure at any step renames everything back. Windows lets a running exe or a loaded `e_sqlite3.dll` be renamed but not overwritten, which is why it renames first. The `.old` files stay until the next `update` run of any outcome (up to date, `--check` or updating) deletes them, and a locked one is left quietly. When an old copy is locked because an earlier `serve` still runs it, the current file is renamed to `<name>.old.<n>` instead. A dev build, or a process that is not the `muster` executable, is not updated.

On a terminal update asks before replacing. `--yes` skips the question. In agent mode or without a terminal, no `--yes` is exit 2 with the hint `try: muster update --yes`.

Plain mode prints one line, `update <status> <current> <latest>`, where status is `up_to_date`, `available` (`--check` only) or `updated`. After a successful update a note on stderr says a running `muster serve` keeps the old version until restarted. `--json` prints one object:

```json
{"asset":"muster-1.5.2-win-x64.zip","current":"1.5.1","files":3,"latest":"1.5.2","status":"updated"}
```

`asset` and `files` (how many files were installed) are omitted unless status is `updated`. Agent mode adds the footer `update: 1.5.1 -> 1.5.2, 2.3s`.

### serve

When opened on loopback, the dashboard asks `GET /api/update` for the latest release. The server caches successful checks for six hours. To install, the page confirms the version with the user and sends `POST /api/update` with that version in `X-Muster-Update`. Both operations require a loopback bind, client and host. Installation requires a matching browser origin and returns 409 if the version changed. Successful responses use the update JSON fields. A dev build returns 204. Restart the server to run the installed version.

Plain mode prints `listening <url>` on stdout as its first line, so a script can wait for it. Pretty mode prints `muster  <url>  ctrl+c to stop`. A build without the dashboard adds a note on stderr that the api still works. Ctrl+C stops the server and exits 0. A busy port exits 1 straight away:

```
muster: port 4590 on 127.0.0.1 is already in use, maybe another muster is running there
  try: muster serve --port 4591
```

### doctor

One step per agent directory, then a `sessions` step. A missing directory is skipped with the path and the variable that overrides it. When no directory exists, `sessions` fails with a fix naming the variables and the command exits 1. Otherwise `sessions` reports counts per agent and how many need you.

### Roster JSON

`ls --json`, `GET /api/roster` and every `/api/events` event carry the same object. [web/mock/roster.json](../web/mock/roster.json) is the reference sample, and a unit test round-trips it.

```json
{"generated_at":"2026-12-09T15:04:05Z","sources":[{"agent":"claude","status":"ok","sessions":1,"skipped":0},{"agent":"codex","status":"absent","sessions":0,"skipped":0}],"sessions":[{"id":"…","agent":"claude","title":"fix flaky relay reconnect test","cwd":"/home/dev/src/relay","project":"relay","branch":"fix/relay-reconnect","model":"claude-sonnet-5-5","state":"needs_you","state_since":"2026-12-09T15:02:40Z","started_at":"2026-12-09T13:05:00Z","last_activity_at":"2026-12-09T15:02:40Z","activity":"Bash: git push origin fix/relay-reconnect","context_tokens":158000,"context_window":200000,"subagents":0,"pid":61640,"entrypoint":"cli","resume_command":"claude --resume …","stale":false,"pulse":[0,3,1],"children":[],"trail":[{"at":"2026-12-09T15:01:42Z","text":"Edit: RelayClient.cs"},{"at":"2026-12-09T15:02:40Z","text":"Bash: git push origin fix/relay-reconnect"}]}]}
```

- Every field is always present; missing values are `null`.
- `agent` is `claude`, `codex`, `antigravity`, `opencode`, `cursor` or `grok`. `state` is `needs_you`, `working` or `idle`.
- `needs_you` only comes from agents that record a pending prompt: Claude Code, Cursor (its blocking-pending-actions flag) and opencode (a pending question). Codex, Antigravity and Grok Build never report it.
- `cursor` sessions are Cursor IDE chats from `User/globalStorage/state.vscdb` under `MUSTER_CURSOR_DIR`, with `entrypoint` `ide`. `grok` sessions come from `sessions/<encoded folder>/<session id>/` under `MUSTER_GROK_DIR`.
- Times are UTC ISO-8601 with a `Z`, whole seconds.
- Sessions are sorted `needs_you`, then `working`, then `idle`, most recent `state_since` first, then `id`.
- `stale` is true only on an `idle` session whose agent's own data still says the turn is active (Codex and Grok Build an open turn, Cursor a run marker, opencode an unfinished reply, Antigravity a busy status) but that has been quiet past 10 minutes, so muster stopped calling it `working`. It may still be running, for example inside one long tool call. It is false for Claude Code, for a Cursor composer with no run marker, for an Antigravity row with an unknown status, and for any turn that ended. A `stale` flip alone counts as a roster change. Plain output has no field for it.
- `pulse` is transcript events per minute, 30 buckets, oldest first.
- `children` is always an array: the subagents and child threads the session started, as `{"id","title","state","activity","started_at"}`. Nesting is one level; a grandchild is listed under the top session. Children that aren't idle come first, then the most recently written, cut to 24. `activity` is null unless the child is working; `started_at` is null when the agent doesn't record it (Antigravity never does).
- `subagents` is how many children are working, counted before the cut, so it can exceed the working entries in `children`. A background Claude subagent can be working while its parent is idle.
- `trail` is always an array: the last things the session did, as `{"at","text"}`, oldest first, at most 8. `text` is what `activity` read at that step, shaped and cut to 80 characters the same way, and `at` is when the agent recorded it. A step that repeats the one before it only moves that step's `at`. It is history, so it stays when the session goes idle or a new prompt clears `activity`, and its last step is not always equal to `activity`. Per agent: Claude Code lists tool calls only (no reply text); Codex lists every tool call and reply; Grok Build lists tool calls and each turn's final result; opencode lists the newest tool parts among the session's 20 newest messages; Cursor lists the chat's last 8 bubbles. Few of its bubbles carry a time (`createdAt`, or `timingInfo.clientStartTime`), so one without takes the time of the next bubble that has one, and the newest takes the chat's last update: a Cursor step's `at` means "no later than". Antigravity's is always `[]`. Muster keeps no state on disk, so after it starts the trail holds only what its first read covers: the last 4 MB of a Claude Code, Codex or Grok Build transcript, and whatever the opencode and Cursor stores hold. `ls` prints the trail only with `--json`.
- `resume_command` is the shell command that reopens the session in its own CLI, or `null`: `claude --resume <id>`, `codex resume <id>`, `opencode --session <id>`, `grok --resume <id>`. Antigravity and Cursor have none, so theirs is always `null`. It is also `null` when the id is anything but 1 to 128 ASCII letters, digits, `-` and `_` starting with a letter or digit, so the string is always safe to paste into a shell. The command carries no folder: Claude Code and Grok Build look a session up from the folder it ran in, so run it from the session's `cwd`.
- `sources` has one entry per agent muster reads, always all six, in the order of the `agent` list above: `{"agent","status","sessions","skipped"}`. `status` is `ok` (the directory exists, the last scan didn't throw and skipped no file), `failing` (the last scan threw; that agent's sessions are the last good ones, and are dropped after 30 failed scans in a row), `degraded` (the last scan worked but skipped files it could stat and not read, so some sessions may be missing) or `absent` (the directory isn't there). Precedence is `absent`, then `failing`, then `degraded`, then `ok`. `skipped` is how many files the latest successful scan skipped, always present, counted in files and never lines; a file that is only briefly locked doesn't count, and neither does one written in the last 5 seconds that doesn't parse yet (it counts once it has sat unchanged past that). A sqlite db counts as 1 only when it is corrupt or not a database (`SQLITE_CORRUPT`, `SQLITE_NOTADB`) or can't be opened for lack of permission; busy, locked and can't-open codes keep the last good result, and a db without the tables muster reads (an older app build) reads as zero sessions. Antigravity rows with a missing or never-run time are not counted. `sessions` is how many of the roster's sessions came from it. There is no error text, no reason and no path in it. A status or `skipped` change alone counts as a roster change and reaches the event stream.
- `generated_at` is the time of the last scan, refreshed every poll.

### Errors

Text mode prints `muster: message` and an indented hint line to stderr. The hint is a literal next command when one exists, like `try: muster serve --port 4591`. In json mode an expected failure prints `{"error","hint","exit_code"}` to stderr instead, `hint` omitted when there is none. Errors from the argument parser itself (an unknown flag) are text on stderr, still exit 2.

## HTTP routes

The server answers only these, on the bound address. On every bind, a request whose `Host` header isn't `localhost`, an ip literal (`192.168.1.20`, `[::1]`), the machine's own host name or a name given with `--allow-host` gets `421` with no body. That stops a page on another site from reading the roster through DNS rebinding, including through the loopback side of a `0.0.0.0` bind. No CORS headers are sent.

Every response, a `421` included, carries `Content-Security-Policy: default-src 'self'; img-src 'self' data:` (the favicon is redrawn as a `data:` svg), `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer`.

| route | answers |
|---|---|
| `GET`, `HEAD /api/roster` | The roster JSON, `application/json`, `Cache-Control: no-cache`. |
| `GET /api/events` | Server-sent events. `retry: 1000` first, then `event: roster` with the roster as `data` immediately and on every change, plus a `: heartbeat` comment after 15 quiet seconds. |
| `GET`, `HEAD /healthz` | `ok`. |
| `GET`, `HEAD /<file>` | The dashboard from `web/dist`, embedded in the exe. `/` is `index.html`. `Cache-Control: no-cache`. Unknown files are 404, other methods 405. A build without `web/dist` serves a one-page note instead. |

A change reaches open event streams within one poll, about a second. Identical scans send nothing.

## Exit codes

| code | meaning |
|---|---|
| 0 | Success, including an empty roster, a server stopped with ctrl+c and a `wait` that matched. |
| 1 | A command ran and failed: a busy port, doctor finding no agent directory, or update failing to fetch, verify or install. |
| 2 | Usage error: bad arguments, unknown command, a bad port or host. |
| 3 | Cancelled with ctrl+c (any command but a running server). |
| 4 | Declined a confirmation (`update`'s question on a terminal). |
| 5 | `wait` reached its `--timeout` with no match. |

## Agent skill

`skills/muster/SKILL.md` teaches an agent when to use the tool, the commands, the JSON shape and the exit codes. `muster skill` prints it, so `muster skill > ~/.claude/skills/muster/SKILL.md` installs it. An e2e test fails when a command listed in `--help` is missing from the skill.
