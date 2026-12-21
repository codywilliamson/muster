# Muster

One local page that shows every coding agent running on your machine, and which one is waiting on you.

![muster dashboard](docs/screenshot.png)

Run several Claude Code, Codex, Antigravity, opencode, Cursor or Grok Build sessions at once and you end up tabbing around to find the one stuck on a permission prompt. Muster reads the session files those agents already write, and keeps one sorted list: sessions that need you first, then the ones working, then the idle ones.

It is a native binary with the sqlite library next to it. It only reads, it keeps nothing on disk, and by default it only listens on 127.0.0.1.

## Windows desktop

Muster Desktop is a native Windows x64 app built with [Microsoft.UI.Reactor](https://github.com/microsoft/microsoft-ui-reactor). It reads sessions directly, so you can close your terminal. The CLI and browser dashboard still work independently on Windows, macOS and Linux.

Run `dotnet build.cs desktop` on Windows and open `artifacts/desktop/win-x64/Muster.Desktop.exe`. For a packaged build, extract the entire `muster-desktop-<version>-win-x64.zip` into its own folder first. Keep the DLLs and Assets folder alongside the executable. The app uses the Windows App Runtime 2.x installed on the machine.

Click the tray icon or press Ctrl+Alt+M to bring up your sessions. Closing the window hides it. Right-click the icon to quit, opt into notifications for new requests, or start in the tray at login. The shortcut is available when another application hasn't registered it. Notifications can show session titles on the lock screen.

Search by title, project, branch or agent. Copy resume and Path put text on the clipboard. Mark done clears an idle turn until it resumes or leaves the roster. Desktop keeps these marks and the notification preference in memory. The browser keeps its own choices.

To replace the desktop build, quit from the tray before extracting a newer archive. `muster update` manages the CLI install.

## Run the CLI

Install the latest release for your user, no admin or root:

```powershell
irm https://raw.githubusercontent.com/codywilliamson/muster/main/install.ps1 | iex
```

```sh
curl -fsSL https://raw.githubusercontent.com/codywilliamson/muster/main/install.sh | sh
```

Both look up the latest release, download the archive and its `.sha256`, refuse to install if the hash doesn't match, and print `muster --version`. The hash comes from the same release as the archive, so it catches a corrupted or truncated download, not a compromised release; for that, run `gh attestation verify` on the archive (see below). Windows on ARM gets the x64 build, which runs under emulation. On Windows it goes to `%LOCALAPPDATA%\Programs\muster` and that folder is added to your user PATH. On Linux and macOS it goes to `~/.local/share/muster` with a symlink at `~/.local/bin/muster`, and you get a hint if that folder isn't on your PATH (your shell rc files are never edited). Set `MUSTER_INSTALL_DIR` to put it elsewhere and `MUSTER_VERSION` to pin a release. If muster is already there the script stops and points you to `muster update`; `MUSTER_FORCE=1` reinstalls over it, and `MUSTER_NO_PATH=1` (Windows) skips the PATH edit. Read the scripts first if you like: [install.ps1](install.ps1), [install.sh](install.sh).

To install by hand instead, download the archive for your platform from the [latest release](https://github.com/codywilliamson/muster/releases/latest) and unpack it somewhere on your PATH. It is not a single file: keep the files in the archive together, because the exe loads the sqlite library (`e_sqlite3.dll`, `libe_sqlite3.so` or `libe_sqlite3.dylib`) that ships next to it.

```sh
muster            # dashboard at http://127.0.0.1:4590/, ctrl+c to stop
muster --open     # same, and open it in your browser
muster ls         # the same list once, in the terminal
muster wait       # block until a session needs you, then print it and how to resume it
muster doctor     # which agent folders it found, if the list is empty
muster update     # upgrade to the latest release
```

| platform | archive |
|---|---|
| Windows x64 | `muster-<version>-win-x64.zip` |
| Linux x64 | `muster-<version>-linux-x64.tar.gz` |
| macOS arm64 | `muster-<version>-osx-arm64.tar.gz` |

Once it is installed, `muster update` upgrades it in place: it fetches the latest release, checks its sha256 and swaps the files next to the exe. `muster update --check` only says whether a newer one exists. The local dashboard also checks for new releases.

Each archive has a `.sha256` file and a build provenance attestation, checked with `gh attestation verify <archive> --repo codywilliamson/muster`.

## The dashboard

The board groups sessions by attention, with Needs you first and Done last. The Map view draws the same roster grouped by project. Clicking a strip copies its folder path. When the agent has a resume command, the `resume` button on the strip (and in a map node's detail card) copies that instead, so you can paste it into a terminal and land back in the session.

Choose **Mark done** on a Your move or Standing by session to move it to Done. On the Map, open the session's detail card for the same action. **Undo** puts it back. This browser remembers the choice for that turn, even across a reload. New activity brings the session back automatically.

On a loopback-only server, opening the dashboard checks GitHub for a newer release and repeats the check every six hours. Select **Update to** and confirm to install the displayed version. Restart Muster to run it. A dashboard shared over the LAN has no update control.

A strip whose agent reports a trail has a small `trail` button at the end of its activity line. It opens a drawer under the strip with the session's last steps, up to 8, newest first, each with its age (`2m ago`). The step a working session is on right now is marked, so a build that has sat at `6m ago` reads as stuck without opening its terminal. The `+N sub` button opens the same drawer, which lists the subagents under the trail. The drawer stays open while the board updates. In the Map view a node's detail card shows the last three steps. A session with no trail has no button and looks as it did before.

Muster can reach you when the tab is in the background, and none of it is on until you ask. The bell in the header turns on desktop notifications: the browser asks for permission on that click, and from then on a session that starts needing you sends one notification. Clicking it brings the tab forward and jumps to that strip. The `?` panel has two more switches, one to also alert when a turn finishes and one for a soft chime. Nothing fires while the dashboard is the tab you are looking at, and nothing fires for sessions that were already waiting when you opened it. The settings live in the browser's localStorage. Browsers only allow notifications on `localhost`, `127.0.0.1` or https, so on a plain-http LAN address the bell shows as unavailable and says why. A notification carries the session title, agent, project and activity line, so it can show a command line on your lock screen.

The board moves only when something changed, so the movement is the news. A session that starts needing you travels to the top bay and flashes once under a bright frame; a turn that just finished travels to its bay and a green ring closes on it; a new session fades in and a gone one fades out. The strip that changed is the only one that travels far: the others shift a little to make room. Counts in the header roll to their new value. Searching and filtering are your own doing, so they change the board at once with no choreography. Nothing else animates except the breathing mark on a working session. While the tab is hidden nothing animates at all, and when you come back each session that changed bay carries a `changed while away` tag for a few seconds, on its strip and on its Map node. With reduced motion turned on in your system, nothing travels: changes fade in place and the frame appears without growing.

`Ctrl+K` (`Cmd+K` on a Mac), or the prompt button in the header, opens the command palette. Type part of a title, project, branch or agent name, letters in order is enough, and `Enter` jumps to that session and rings it. The same list runs commands: copy the resume command or the path, open the trail, switch between Board and Map, turn notifications or the chime on and off, clear the search. The session commands act on the session that had focus when you opened it, or on the one that has waited longest for you when none did. While it is open the board behind it takes no keys.

Keys, when you are not typing in a field:

| key | does |
|---|---|
| `Ctrl+K` / `Cmd+K` | command palette: jump to a session or run a command (works while typing too) |
| `/` | focus the search box |
| `j` `k` or arrows | move between sessions in display order |
| `c` | copy the focused session's resume command, or its path when it has none |
| `Enter` | copy the focused session's folder path |
| `.` | open or close the focused session's trail and subagents |
| `Esc` | clear the search, close the `?` panel |
| `?` | keys, alert switches and reader status |

Search matches title, project, branch, agent, model and activity. Every word has to match, case ignored, and it stacks with the agent filter in both views. The tab title, favicon, tally and notifications always count the whole roster, whatever is filtered.

A strip whose context window is 85% full or more says so in words (`context 91%`). If one agent's reader keeps failing on the server, or skips files it can't read, the header shows a chip naming it (`cursor reader failing`, `grok could not read some files`); the `?` panel lists every reader with its status and session count.

Chromium browsers offer to install the page as an app (the install icon in the address bar), which gives it its own window and taskbar entry. It still needs `muster` running: there is no offline mode.

## What it reads

| agent | folder | override |
|---|---|---|
| Claude Code | `~/.claude` (or `CLAUDE_CONFIG_DIR`) | `MUSTER_CLAUDE_DIR` |
| Codex | `~/.codex` (or `CODEX_HOME`) | `MUSTER_CODEX_DIR` |
| Antigravity | `~/.gemini/antigravity` | `MUSTER_ANTIGRAVITY_DIR` |
| opencode | `~/.local/share/opencode` (or `XDG_DATA_HOME`) | `MUSTER_OPENCODE_DIR` |
| Cursor | `%APPDATA%\Cursor`, `~/Library/Application Support/Cursor` or `$XDG_CONFIG_HOME/Cursor` (`~/.config/Cursor`) | `MUSTER_CURSOR_DIR` |
| Grok Build | `~/.grok` | `MUSTER_GROK_DIR` |

Muster opens these files read-only and shared. It polls about once a second and only reads what grew since the last look. It never modifies agent data, never creates files in agent folders, never sends anything anywhere, and never stores anything of its own.

Three agents keep a SQLite database: Antigravity, opencode and Cursor. While the app that owns it runs and has its `-wal` and `-shm` files open, muster reads like any other reader, which means taking a lock in the `-shm` file the app already created. When the app isn't running, muster opens the database immutable and touches nothing, even when the app left `-wal` and `-shm` behind. The cost is that rows still sitting in the WAL aren't seen until the app runs again. "Running" means a process named `opencode`, `Antigravity` or `agy`, or `Cursor`, checked at most every 3 seconds. If the app quits inside that window, or closes the database the moment muster opens it, SQLite can still do its own cleanup from muster's side.

## How it decides the state

Every session is in one of three states. `needs you` means the agent stopped mid-turn to wait on you. `working` means a turn is running. `idle` means the turn ended and the next move is yours, and the age next to it says how long it has been waiting. Each agent reports this differently.

Claude Code writes a status for every live session to `~/.claude/sessions/<pid>.json`. `busy` and `shell` read as working, `waiting` as needs you, `idle` as idle.

Codex has no status file. A turn that started in the rollout file and hasn't ended is working, unless the file has been quiet for 10 minutes, which reads as idle. Codex never shows needs you, because it doesn't write a pending approval anywhere muster can see.

Antigravity is read from `~/.gemini/antigravity/conversation_summaries.db` only, one row per conversation, which covers both the app and the `agy` CLI. A conversation is working when its run status is running, busy or canceling and the row was written in the last 10 minutes, otherwise idle. It never shows needs you. The database has no model, branch, activity or token data, so those stay empty. Step times aren't readable either, so the activity pulse starts empty when muster starts.

opencode is read from `opencode.db`. A session is working while its newest assistant message has no completion time and something was written in the last 10 minutes. It shows needs you only while a `question` tool call is pending. Permission prompts are not detectable and show as working.

Cursor is read from the IDE's own store: `User/globalStorage/state.vscdb` under the Cursor app data folder, plus `User/workspaceStorage/<id>/workspace.json` for each chat's folder. Sessions are the chats in its `composerHeaders` table updated inside the window, leaving out archived chats and unsent drafts. A chat is working when its status is generating (or its header still marks an unfinished run) and it was written in the last 10 minutes. It needs you when Cursor's own blocking-pending-actions flag is set, held for up to 2 hours. Anything else is idle. Model, context tokens (newer chats only) and the activity line come from the chat and its last message, and subagent chats show as children. Working and needs you were worked out from Cursor's bundled code and haven't been seen live yet. The activity pulse starts empty when muster starts.

Grok Build is read from `<grok home>/sessions/<encoded folder>/<session id>/`: `summary.json`, `signals.json` and `updates.jsonl`. Grok home is `GROK_HOME`, else `~/.grok`. A session is working when the agent wrote anything after its last `turn_completed` update and its files changed in the last 10 minutes, otherwise idle. Older Grok CLI versions don't write `turn_completed`, so their sessions read as working until that 10 minute cutoff. It never shows needs you, because Grok doesn't save a pending prompt anywhere. Title, branch, model, context tokens and window, activity and subagent sessions as children all come from those files. The format was taken from the session writer in xAI's open-source [grok-build](https://github.com/xai-org/grok-build) repo and hasn't been checked against a real session yet.

The activity line ("Bash: dotnet test", "Edit: Program.cs") is the latest tool call, or a snippet of the latest assistant text. It can contain full command lines.

## Links between sessions

Each session lists the subagents or child threads it started, one level deep (a grandchild is filed under the top session), active ones first, at most 24. Claude Code subagents come from the session's `subagents` folder: a subagent works while its parent's Agent call is still open, or, for a background subagent, while its meta file doesn't say `finished` and its transcript was written in the last 10 minutes. Codex child threads are rollouts with a `parent_thread_id`, named by their agent nickname and role. opencode children are sessions with a parent id. Antigravity children are subagent conversations, with a name and a state but no activity or start time. Cursor children are subagent chats with a parent chat id. Grok Build children are subagent sessions.

## For scripts and agents

`muster ls --json` prints the roster as one JSON object, the same shape the dashboard reads from `GET /api/roster`. `GET /api/events` streams it as server-sent events on every change. `muster skill` prints a skill file that teaches an agent the commands and the JSON shape:

```sh
mkdir -p ~/.claude/skills/muster
muster skill > ~/.claude/skills/muster/SKILL.md
```

`muster wait` blocks until a session needs you and prints it with the command that reopens it, so a script can ping you when you aren't looking at the dashboard:

```sh
muster wait --timeout 2h && notify-send "an agent needs you"
muster wait --for done --session 0b1c2d3e    # that one session finished its turn
```

It exits 0 on a match and 5 on a timeout. Each session in the JSON carries a `resume_command` such as `claude --resume <id>` (null for Antigravity and Cursor, which have none); run it from the session's folder. The roster's `sources` list says per agent whether its folder was found and whether the last scan worked.

The full command, flag and output spec is in [docs/specs/cli.md](docs/specs/cli.md).

## Limits

- No auth. On the default 127.0.0.1 only your own machine can connect. `--host 0.0.0.0` exposes your session titles, folders and the command lines your agents run to your network, and muster warns when you do it.
- Requests addressed to a host name muster doesn't know are refused with 421, on every bind, so a web page can't read the roster through DNS rebinding. `localhost`, ip addresses and the machine's own host name work. Add any other name, like a tailnet or proxy name, with `--allow-host <name>`.
- Codex doesn't write a pending approval to its rollout file, so a Codex session waiting on you shows as working. The same goes for opencode permission prompts and for anything Grok Build is waiting on.
- The opencode reader was built from opencode's database schema and has not been checked against a live opencode session yet. Expect rough edges there.
- Cursor is the IDE only. Chats from the `cursor-agent` CLI, cloud background agents, and Cursor builds older than the `composerHeaders` table don't show. Its working and needs you states haven't been observed live.
- The Grok Build reader was built from xAI's source code, not from real session files. Grok Bot, the desktop app in `~/.grokbot`, is a different product and isn't read.
- With Antigravity, opencode or Cursor closed, rows still in their database's WAL aren't seen until the app runs again (see What it reads).
- The activity line and the trail (the last 8 of those lines per session) can hold the command lines your agents run, including any secret typed into one. Anyone who can open the dashboard can read it.
- States are as fresh as the files. An agent that crashes without writing anything stays in its last state until its process or file says otherwise.
- It sees the machine it runs on. Agents on another machine or in a container need their folders mounted and pointed at with the overrides above.

## Build and test

You need the .NET 10 SDK, and Node 22 with pnpm for the dashboard. On Windows, NativeAOT linking also needs the Visual Studio C++ build tools.

```sh
dotnet build.cs ci     # build the dashboard, publish the native exe, run the tests against it
```

Single steps are `web`, `restore`, `build`, `test`, `e2e` and `publish`. See [AGENTS.md](AGENTS.md) for the layout and rules, and [docs/decisions.md](docs/decisions.md) for why things are the way they are.

## Contributing and security

Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request. Report vulnerabilities privately, see [SECURITY.md](SECURITY.md). Licensed under the [MIT license](LICENSE).
