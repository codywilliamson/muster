# Decisions

Newest first. Each entry says what was decided, why, and the evidence. Superseded entries stay, marked as such.

## 2026-12-21: Windows desktop with Reactor and a shared session engine

Muster Desktop uses native WinUI controls through Microsoft.UI.Reactor preview 18. It starts a tray icon and polls the same in-process roster as the CLI. It opens no HTTP listener. Windows is the desktop target. The portable solution contains the CLI and shared library so Linux and macOS can still build the web dashboard without the Windows SDK. Windows CI also runs the desktop publish step.

The tray owns application lifetime. A user close hides the board. Quit disposes the tray icon before calling `ReactorApp.Exit()`. Login launch passes `--tray`, deferring window creation until the first activation. Only choosing Launch at login writes the per-user Run entry. A second launch signals the first instance to show its window.

With four synthetic Codex sessions on Windows x64, a NativeAOT preview exposed its first window handle in 151 ms. This measures the handle, not time to first paint. The tray-only process used 68 MiB of working set and 0.39% of one core over eight seconds before opening the board. The open board used about 118 MiB. These are single observations on a development machine. The 50 MiB target remains unmet. Removing the Windows App SDK umbrella package eliminated DirectML and ONNX Runtime from the published folder.

See [Reactor investigation notes](reactor.md) for the shutdown coverage gap.

## 2026-12-21: local dashboard updates and completed turns

Opening the dashboard on loopback now checks for a release. This supersedes the December 11 rule that only an explicit CLI command checks GitHub. The server caches successful checks for six hours. Installation requires confirmation in the page and uses the CLI's checksum and file swap code. A LAN bind disables the endpoint because the dashboard has no login. The server keeps running until the user restarts it, preserving the terminal that owns it.

`DashboardUpdateTests` checks the request boundary. The native `UpdateTests` exercises a disposable install against a local release server, including a mismatched version and a foreign origin.

Done records the browser user's decision about a single idle turn. Only the session key and state timestamp go into browser storage. A new turn can need attention again, so the dashboard discards the mark when that turn changes. The roster and agent files stay untouched. See the attention tests in `web/test/logic.test.ts`.

## 2026-12-12: install is a pair of one-line scripts, not winget or scoop

A fresh machine had no way in except downloading an archive by hand. `install.ps1` and `install.sh` at the repo root do it in one line (`irm .../install.ps1 | iex`, `curl -fsSL .../install.sh | sh`) and leave upgrades to `muster update`. Package managers need a manifest repo or a review queue per release and lag behind the tag; the scripts read the same release assets `publish.yml` already uploads, so they ship the moment a release does.

- **User scope only.** Windows installs to `%LOCALAPPDATA%\Programs\muster` and edits the user Path (`SetEnvironmentVariable(..., 'User')`, only when missing). Linux and macOS install to `~/.local/share/muster` with a symlink in `~/.local/bin`; shell rc files are never edited, the script prints the `export PATH` line instead. No admin, no sudo.
- **Checksum is verified and fail-closed.** The `.sha256` comes from the same release as the archive, so it catches a bad or truncated download, not a compromised release (same limit as `update`; `gh attestation verify` covers that). The archive is unpacked in a temp folder and only moved into place after the hash and the presence of the exe check out.
- **An existing install is not touched** unless `MUSTER_FORCE` is set; the message points at `muster update`. `MUSTER_NO_PATH` exists so tests don't edit a real PATH.
- **The zip is extracted with `System.IO.Compression.ZipFile`**, not `Expand-Archive`: the Pscx module shadows `Expand-Archive` with a different signature, and it broke the first test run on this machine.
- **Symlink and `update`.** .NET resolves `Environment.ProcessPath` to the real file on Linux (`/proc/self/exe`) and macOS (realpath), so `update` through the `~/.local/bin/muster` symlink acts on `~/.local/share/muster`, the real install dir (from the runtime's behavior, not yet run on a machine that can execute the linux binary).

Evidence: PSScriptAnalyzer reports only `PSAvoidUsingWriteHost`; install.ps1 installed v1.6.1 from the live release into a scratch dir under pwsh 7.7 and Windows PowerShell 5.1, `muster --version` printed `1.6.1 (win-x64)`, `muster ls --plain` ran with every `MUSTER_*_DIR` on an empty dir, and a second run refused with the `muster update` hint. install.sh ran under WSL Ubuntu (download, sha256, symlink, second-run refusal), but the 1.6.1 linux binary needs glibc 2.43 and would not start there.

## 2026-12-11: `muster update` is the first network call, and only runs when asked

Updating meant downloading the archive and unpacking it by hand over the right files. `muster update` does it in one command. It is the only code in muster that opens a connection to anything but loopback, so the rules are narrow: it runs only on an explicit `muster update` (or `update --check`), never at startup, never in `serve`, `ls`, `wait` or `doctor`, and there is no background or periodic version check. A tool that only reads local files should not phone home on its own.

What it sends: one `GET https://api.github.com/repos/codywilliamson/muster/releases/latest` with `User-Agent: muster/<version>` and `Accept: application/vnd.github+json`, then (unless `--check` or already current) a `GET` of the archive and of its `.sha256` from the `browser_download_url` the release lists. No token, no cookies, no machine id, no paths, no session data. GitHub sees the IP and the muster version like any download. Only https to `api.github.com`, `github.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com` is accepted. Redirects are followed by hand, at most 5, and every hop is checked against the same rule. With `MUSTER_RELEASES_URL` set (the test seam) the rule becomes plain http to a loopback address and nothing else, redirects included, so tests can run a fake release server without TLS. Each fetch has a 5 minute whole-operation timeout and a byte cap (release json 1 MB, archive 64 MB, checksum 4 KB, 256 MB unpacked), and exceeding either fails closed. Archive entries are checked one by one: only plain files and folders, only inside the stage folder, no links.

The hash check is fail-closed (missing, malformed or mismatched means nothing is installed), but the `.sha256` comes from the same release as the archive, so it catches a bad download or a truncated cdn copy, not a compromised release. For that, `gh attestation verify` still applies and is not done by `update`.

The swap renames each existing file to `<name>.old` and moves the new one in, instead of overwriting. On Windows the running exe and the loaded `e_sqlite3.dll` can be renamed but not overwritten. The same order works on Linux and macOS. Every step is recorded so a failure renames everything back. Cleanup of leftovers matches exact names only (`muster`, `muster.exe`, `muster.pdb`, `e_sqlite3.dll`, `libe_sqlite3.so` and `.dylib`, each plus `.old` or `.old.<n>`) and stale `.muster-update-*` folders, and the swap clears the same for every file the archive holds, so a shared bin directory's other `.old` files are never touched. The sweep runs at the start of every `update` run, including up to date and `--check`, not only when a swap happens. If an old copy can't be deleted because an earlier `serve` still runs it, the current file is renamed to `<name>.old.<n>` instead. The staging folder is a hidden folder inside the install directory so the final moves are same-volume renames. `--check` exits 0 whether or not an update exists, because the spec's exit codes have no "found something" code and a script reads the `available` status instead.

Evidence: unit tests for version compare, asset names per runtime id, the url rule, hash verify (pass, mismatch, empty, malformed) and swap with rollback; e2e tests copy the published exe to a temp dir, serve a fake release (with a redirect) from loopback and run `update --yes`, `--check`, `--json`, a bad checksum and the agent-mode exit 2. A real run on win-x64 updated a build stamped 1.5.0 to 1.5.1 from the live GitHub API: `e_sqlite3.dll` sat next to the new exe and `muster ls --plain` ran.

## 2026-12-11: a quiet turn the agent still marks active is stale, and wait does not call it done

`muster wait --for done` fired on turns that were still running. `WaitWatch` counts "seen working, now idle" as done, and every source but Claude flips a working session to `idle` after `WORKING_STALE_AFTER` (10 quiet minutes), so one long tool call looked like a finish.

Evidence: the sources already parse the finish signal and discard it at the `State` assignment. Codex and Grok keep `TurnActive` (`state.TurnActive && !working`), opencode `OpencodeTurn.InProgress`, Antigravity a `Busy` run status. A turn that really ended has `TurnActive` false, so "ended and quiet" and "active and quiet" are different in the data.

- **`SessionSnapshot.Stale`.** True only when the agent's own data says the turn is active but it has been quiet past the cutoff. `State` stays `idle`, because `working` for a crashed turn is what the cutoff exists to prevent. Claude never sets it (its status is a live registry value). Antigravity `Unknown` status is not stale (its recency window is a guess, not an active-turn signal), nor is a killed conversation. An opencode question still waiting past the cutoff is `needs_you`, not stale.
- **Wait ignores stale.** A stale idle is not done and does not leave the seen-working set, so the real end later still fires `done` once. No new flag; `--timeout` bounds the wait.
- **Wire and dashboard.** `stale` is on every session, after `resume_command`; children are not snapshots and have none. A flip alone is a roster change (record equality). Plain output is unchanged: the `session` and `child` lines get no new field. The dashboard puts a stale session in standing by, not just finished, and says "quiet 14m, may still be running" in place of "idle 14m".
- **Cursor.** A composer whose run marker (`unfinishedRunAt`, header or composerData, or status `generating`) is still set but whose chat has been quiet past the cutoff is stale. An unmarked aborted composer is not (issue 15).

Evidence of the fix: `WaitWatchTests` (stale idle is not done, stale then real end is, done once per turn), a stale and a not-stale test per source next to the 11-minute tests, exact wire strings in `RosterJsonTests`, and the mock round trip with one stale session.

## 2026-12-11: a source reports degraded when it skipped files it could stat but not read

`sources[].status` was `failing` only when `Scan` threw, so a source that couldn't open or parse a file skipped it and said `ok`. `ok` with 0 sessions could mean an empty machine or a fully unreadable one, and the spec admitted it. This entry settles the contract; each source starts counting in a later change (all six return `Skipped: 0` for now).

- **`Scan` returns `ScanResult(Sessions, Skipped)`.** `ISessionSource.Scan` no longer returns a bare list, so a source can't forget to say what it skipped.
- **New status `degraded`.** Precedence in `SessionRoster.Statuses()`: `absent`, then `failing`, then `degraded` (the latest successful scan had `Skipped > 0`), then `ok`. A failing source's skipped count is not shown, because its scan didn't finish.
- **Count files, not lines.** A bad line inside a transcript is normal (half-written tail, a format we don't read) and would make every live session look degraded. A file muster could stat but not open or parse is the case where a whole session may be missing.
- **Transient locks don't count.** A file busy for a moment (a sqlite writer, a half-flushed rollout) is retried next poll and is not a reason to warn. Counting it would flap the status every few seconds.
- **Transient means a lock or a writer still going.** A busy, locked or cantopen sqlite code (5, 6, 14) or an `IOException` keeps the last good result and count. Only `SQLITE_CORRUPT` (11), `SQLITE_NOTADB` (26) and `UnauthorizedAccessException` count as a lost source (Cursor, Opencode and Antigravity alike). Any other sqlite error, such as a missing table from an older app build, reads as zero sessions and skipped 0. Antigravity rows with a missing or year-1 time are conversations that never ran, so only a row with no id or an unparseable time counts.
- **A 5 second grace window for half-written files.** A file written within `WriteGrace.WINDOW` (age from the scan's clock and the file's last write time) that is empty, truncated or lacks its identity (Claude registry file, Grok `summary.json` with no `info.id`, Codex rollout head with no `session_meta`) doesn't count yet. Past the window it counts as before, even if the file never changes again. Whitespace-only Claude registry files are empty, not malformed. A Claude registry directory that can't be listed for permission counts 1; an `IOException` there stays transient.
- **No reason text on the wire.** `skipped` is a number, always emitted. No error string, no path, same rule as `failing`. A reason would carry paths onto a dashboard that may be shown on a shared screen.
- **Plain output gets a new value, not a new field.** The `source` line kind now also prints for `degraded`; its fields are unchanged (`source <status> <agent> <sessions>`). Pretty adds `N unreadable`. A status or `skipped` change alone is a roster change.

Evidence: unit tests for precedence, recovery and change signals in `SourceStatusTests`, exact wire strings in `RosterJsonTests`, and the mock round trip with a degraded entry.

## 2026-12-10: one thing travels per change, and what you did yourself lands at once

An independent review and a design critique of the motion work below found no blockers and a list of faults. This entry records what changed and corrects two claims the entry below made that were not true.

- **Only the strip that changed travels far.** In the two-column bay grid, a strip arriving at the head of a bay pushed every other strip one cell along, so half of them flew diagonally across the bay and hid the one that changed. A displaced strip whose move would cross columns (`changesColumn`) now stays where it lands and settles from 12 px back along that move at 55% opacity over 220 ms (`dampedMove`, `nudge`). Straight vertical moves still glide. Seen on a contact sheet of the turn-done moment at 1280 wide: by about 120 ms the bay looks at rest and the changed strip is the one thing still moving. Left as is: for about 150 ms a strip settling into a new last row overlaps the bay below, which is still gliding down.
- **Turn done plays only after work.** The signal used to play on any entry into the `your_move` bay, including a session idle for 15 minutes dropping back over the freshness line when the server clock offset moved. `stateSignal(from, to)` gives `done` only from `working` or `needs_you`. Checked by moving the page clock back 20 minutes: two strips re-entered the bay and no ring played.
- **Needs you is one beat, drawn to be seen.** It was a 2 px amber ring on an amber-edged strip, twice, over 1400 ms. It is now a 3 px ink frame over a 34% amber wash on the whole strip, held 240 ms and then let go outward, 800 ms in all (`--dur-signal`). Ink against amber and against the ground is a luminance step, so it survives grayscale. Turn done takes 600 ms.
- **Search and filter are instant.** They ran the full reorder, so every keystroke hid returning strips behind a 130 ms arrive delay and faded copies of the ones leaving. `boardMotion` now separates a roster change (full choreography) from a change the user made (`instant`: nothing measured, no travel, no ghosts, returning strips fade up in 130 ms, counts written without a roll). A strip removed while still waiting out its arrive delay is dropped without a ghost, which was a flash.
- **The tally does not roll on first load.** The first counts are not a change.
- **Palette rows are kept, not rebuilt.** The list was rebuilt every second because its change signature included the ticking age, so a press held across a tick lost its click and the active option was a new element each second. `itemSignature` leaves the age out; a row whose signature is unchanged keeps its element and has its age rewritten in place. Checked: same elements two ticks later, and a press held 1.6 s still chose its row.
- **The palette keeps the keyboard.** The window key handler ignores everything but the chord while the palette is open, a press anywhere in the dialog leaves focus in the field, Enter and the arrows are ignored during IME composition, and `aria-expanded` is false while nothing matches. The field and the active row get real outlines in forced-colors mode, where the box-shadows that marked them are dropped.
- **Session commands are named after their session.** The target is read as the palette opens, by key or by button, and the action id carries the session key, so a command that had to retarget is a different row and does not keep the highlight.
- **Highlight ranges index the original text.** They were computed on the lowercased string, so a character whose lowercase is longer shifted every mark after it, and an emoji could be cut in half. Matching still runs on folded text; each range is carried back to whole code points of the original.
- **The root is not captured by the view transition.** Chromium does not hit-test a captured element while a transition runs, and `pointer-events: none` on the `::view-transition` pseudo-elements does not change that: with the root captured (the default), `elementFromPoint` returned `<html>` for the whole switch and a click on the rail was lost. `:root { view-transition-name: none }` leaves only the session you were on captured, the rail no longer needs a name of its own, and the new view fades in from script. Checked: a click on a rail button mid-switch reaches it. The view asked for is now tracked synchronously, so Back and Forward (which fire `popstate` and then `hashchange`) run one transition and two quick clicks push one history entry.
- **The away tag is on both views.** It only reached board strips, so on the Map the change was announced and never shown. Strips and map nodes share one tag (`render/news-tag.ts`); a view that was hidden when the tab came back shows its tags if it is shown within the tag's 8 seconds.
- **Corrected: "transform and opacity only" was not true.** The sparkline's once-a-minute walk animated an SVG group and is removed (it was decoration: the line is a reading). Three things do animate something else, and are kept on purpose: the drawer's grid row (layout, one strip, 340 ms, started by a click), the map's link paths (`transition: d`, so links follow nodes instead of jumping; paint, and only when the map's layout changed), and the located ring's `outline-offset`.
- **`.impeccable/design.json` is no longer tracked.** It was a generated copy of values that live in `tokens.css` and `DESIGN.md`, and it would drift.

Evidence, same method and machine as the entry below (headless Chrome, 1440x900, mock with 20 sessions), three runs:

| | before these fixes | after |
|---|---|---|
| main-thread task time over 10 idle seconds, median of 3 | 86.8 ms | 68.6 ms (70.5, 68.6, 55.6) |
| forced 20-session reorder at 4x CPU throttle, 12 warm runs: the frame that applies the roster, median | 145.8 ms | 128.5 ms |
| `app.js` unminified | 133.9 KB | 137.7 KB |
| `app.css` | 48.0 KB | 48.3 KB |

The idle and reorder numbers moved by less than their own run-to-run spread, so read them as "not worse". Checked in headless Chrome with motion on and reduced (53 assertions in a new script, plus the earlier 133-assertion round re-run with its search expectation changed to "no ghosts"): everything listed above, zero console errors. That earlier round fails the same two away-tag checks at 375 wide that it failed before, where the roster reaches the emulated page only after it comes back. Unchecked: Firefox and Safari; a real IME (the guard was exercised with synthetic `isComposing` and `keyCode 229` events); forced-colors rendering (the rule is there, no forced-colors browser was run); a screen reader; and whether the new needs-you flash reads from across a real desk, which was judged from a recording.

## 2026-12-10: the board moves only when something changed, on one set of motion tokens

The dashboard now animates, and the rule is narrow: something moves only because it changed, so the eye can land on the change without reading. A strip that changes bay travels there, the strips in between slide over, a new session fades in, a gone one fades out, and nothing else moves. If the tab is hidden nothing animates and the strips that changed bay are tagged `changed while away` for 8 seconds on return. With `prefers-reduced-motion` nothing travels and the same facts show as fades and rings that don't grow.

- **FLIP on the Web Animations API for the board, View Transitions only for Board/Map.** A view transition snapshots the page into images and lays them over it: strips would stop updating and stop taking clicks for the length of every reorder, a second roster mid-flight would skip the first transition, and each change would capture every named strip. FLIP animates the real strips with `transform`, so they stay live, a new roster can interrupt a flight from where the strip is, and only the strips that moved are touched. Switching views is the opposite case, one deliberate whole-page change, so it uses `document.startViewTransition` with the session you were on as the shared element, and falls back to a fade where the api is missing. (The entry above takes the root out of that transition.)
- **Measure only when the shape changed.** `boardShape` is a string of bay order plus the row count of each open drawer. `Board.render` reads boxes only when that string differs from last time, the board is shown and the tab is visible. A tick where nothing moved costs one string comparison. A strip whose session object is the same as last tick skips its update and only moves its clocks.
- **Transform and opacity, with three exceptions.** (Corrected by the entry above: this first said one exception and counted the sparkline's advance, which animated an SVG group and has since been removed.) Travel, arrive, leave, signals, rolling counts, the meter (now `scaleX`, it was `inline-size`) and the focus ring's flight animate only `transform` and `opacity`. The drawer is the exception the brief asked for: its grid row runs from `0fr` to `1fr`, which is layout on every frame for 340 ms, bounded to one strip and started by a click. The map's links transition the SVG `d` property and the located ring animates `outline-offset`; both repaint on the main thread.
- **State colors on strips no longer fade.** They used to transition over 300 ms, which repaints every changed strip on every frame. The travel and the signal carry the change now.
- **Strips hold their own layers for one reorder and release them together afterwards** (`.board.is-moving`, cleared after the travel plus the signal). Released one by one mid-flight, each release repainted under strips that were still moving.
- **`Element.moveBefore` is not used.** It keeps a moved node's focus and animations, but in Chromium a `data-bay` written just before the move was not restyled: strips kept the old bay's colors under the new bay's label. `insertBefore` plus putting focus back is the safe path.
- **One-shot signals differ by shape.** (The needs-you signal was redrawn in the entry above.) Needs you: a ring leaves the strip outward twice and the glyph knocks twice. Turn done: a ring closes inward once and the check settles. Direction and count, so they read in grayscale. The old `summon` keyframes animated `box-shadow` twice and are gone.
- **Tokens.** Durations, easings and distances are custom properties in `tokens.css` (`--dur-*`, `--ease-*`, `--shift-*`), read by CSS and, once, by `motion/tokens.ts` for the animations script starts. Reduced motion sets the three `--shift-*` distances to 0, so every token-driven slide becomes a fade without a second code path.
- **Command palette on `Ctrl+K` / `Cmd+K`.** A native `<dialog>` with a combobox over a listbox. It is the page's one modal, because typing needs the keyboard to itself. The chord is the only key that works while typing in a field. Matching is a small subsequence matcher (`palette/fuzzy.ts`); results are rebuilt inside the input event.
- **Not animated, on purpose:** text changing in place (titles, activity lines, ages), the sparkline's last bucket rising within a minute, strips reflowing on a window resize, whole map clusters arriving or leaving, the fleet band, and state colors. No skeleton on first load: on loopback the roster arrives before a skeleton could be seen, so the first board staggers in once instead.

Evidence, headless Chrome at 1440x900, the built dashboard against the mock with 20 sessions (`web/scripts/dev.ts --crowd 20 --still`), baseline and after run alternately three times each on the same machine:

| | before | after |
|---|---|---|
| main-thread task time over 10 idle seconds, median of 3 | 111.3 ms | 86.8 ms |
| of which script | 24.4 ms | 7.1 ms |
| of which layout | 14.3 ms | 13.2 ms |
| of which style | 3.4 ms | 3.8 ms |
| forced 20-session reorder at 4x CPU throttle, 12 warm runs: the frame that applies the roster, median | 180.6 ms | 145.8 ms |
| same, long tasks per reorder, median total | 185 ms | 149 ms |
| animation frames over 32 ms after that frame, of 480 | 7 | 4 |
| worst animation frame per run, median | 24.4 ms | 13.9 ms |
| worst animation frame in the first reorder after load, 3 runs | 153 to 160 ms | 56 to 77 ms |
| `app.js` unminified | 89.5 KB | 133.9 KB |
| `app.css` | 39.4 KB | 48.0 KB |

"No frame over 32 ms" is not met in two places and both are stated here rather than hidden. The frame that applies a 20-session roster costs about 146 ms at 4x throttle (it was 181 ms before any of this): it is the restyle, layout and paint of twenty re-inserted strips, and it is one frame before anything moves. After it, 10 of 12 warm runs had no frame over 14 ms, one peaked at 27.9 ms and one at 69.4 ms. Frame times come from a `requestAnimationFrame` probe, which forces a main-thread frame per refresh; the travel itself runs on the compositor and does not wait for those frames. The 44 KB of script is, in roughly equal halves, the palette (matcher, items, actions, dialog) and the motion code (flip, signals, drawer, roller, focus flight, view switch), plus their wiring in `main.ts`. No dependency was added.

Checked in a browser (headless Chrome, 1440 and 375 wide, both themes, reduced motion on and off, 133 assertions): reorder, enter, exit, drawer height, copy confirmation, the focus ring's flight, the palette by keyboard and by mouse, the view switch, search exits, the `?` panel, link drop and recovery, the away tag, no horizontal overflow, zero console errors. Unchecked: Firefox and Safari were not run (the view switch falls back to a fade where `startViewTransition` is missing, and that fallback was not exercised); no screen reader was run against the palette, only its roles and `aria-activedescendant` were asserted; the away tag passed at 1440 and was not confirmed at 375, where the unfocused emulated page received the roster only after it came back; and nothing was measured on a real GPU or a 60 Hz panel.

## 2026-12-10: each session carries a trail, filled from what the sources already read

`trail` is the last 8 `activity` lines of a session with the time of each, oldest first (`ActivityTrail`, `TrailStep`). Every step is the text the source's own activity formatter produced, so nothing reaches the wire that `activity` could not already carry, and there is no second formatter. It is history: a source that nulls `activity` on idle or on a new prompt leaves the trail alone. A step with no timestamp is left out, because it can't be placed.

What goes in differs per agent, on purpose:

| agent | steps | a cold start sees |
|---|---|---|
| Claude Code | tool calls only, every `tool_use` block of a main-chain line, at the line's timestamp | the last 4 MB of the transcript (`JsonlTail.DEFAULT_MAX_INITIAL_BYTES`) |
| Codex | every activity set: tool calls and replies, at the line's timestamp | the last 4 MB of the rollout |
| Grok Build | tool calls and each turn's `agent_result` | the last 4 MB of `updates.jsonl` |
| opencode | tool parts, at the part's `time_created` | the tool parts of the session's 20 newest messages (`MESSAGE_LOOKBACK`), read from the db, so the same on every start |
| Cursor | the chat's last 8 bubbles that carry a time (`createdAt`, or `timingInfo.clientStartTime`), plus the newest bubble at the chat's `lastUpdatedAt`. In a real store checked on 2026-12-10, 0 of 363 bubbles had `createdAt` and 26 had `timingInfo.clientStartTime`, so a bubble without a time takes the next known one (the chat's last update for the newest) and a Cursor step's time means "no later than" | the same, read from the store |
| Antigravity | none | - |

- Claude leaves reply text out. It narrates a sentence before nearly every call, so text would take half of 8 slots and say less than the call next to it. The turn's last text is still `activity` once the session is idle.
- Codex writes one reply three times (an `agent_message` event, a `message` response item, `task_complete.last_agent_message`). `ActivityTrail` folds a repeat of the newest step into it, so that is one step, at the last of the three times.
- Grok streams a reply as `agent_message_chunk` fragments. Each one sets `activity`, and 8 of them would be the whole trail, so only tool calls and the turn's result go in.
- The three jsonl sources get the cold start for free: the tracker's first `JsonlTail` read already folds every line of the last 4 MB, and the trail is fed in that same fold. No transcript is read twice and nothing is re-read to fill it. One `ActivityTrail` lives in each tracker's state and goes when the tracker is dropped.
- opencode adds one query per reloaded session (`OpencodeTrailReader`): parts whose `message_id` is one of the assistant messages the turn read already listed, filtered to `type = tool` by sqlite's json functions, `ORDER BY id DESC LIMIT 8`. It is bounded by those 20 messages however long the session is, and only 8 rows are parsed in muster. A session is reloaded only when its row changed or its turn is running, as before. A failed trail query loses the trail, not the session. Part ids are assumed to sort by creation, which the existing newest-parts query assumes too.
- Cursor already knew the bubble ids from `fullConversationHeadersOnly`. The single keyed lookup of the newest bubble became one keyed `IN` lookup of the newest 8, so the query count per chat is unchanged and `cursorDiskKV` is still never scanned. Bubbles that carry no `createdAt` leave a one-step trail.
- Antigravity's summary db has no step text (`activity` is always null), and no new file is opened for it.
- `RosterComparer` compares `Trail` step by step like `Pulse` and `Children`, so a trail change alone reaches the event stream and a fresh list with equal steps does not.
- `ls` plain and pretty output print nothing for it. Only `--json` and the api carry it.

Evidence: `ClaudeTrailTests`, `CodexTrailTests`, `GrokTrailTests`, `OpencodeTrailTests`, `CursorTrailTests` (more than 8 calls, a 5 MB line in front of the tail for the cold start, idle keeps the trail), `SessionRosterTests.A_trail_change_alone_counts_as_a_change` and `An_equal_trail_in_a_fresh_list_is_not_a_change`, the mock round trip in `RosterJsonTests`, `ListPlainTests.Ls_plain_prints_nothing_for_the_trail`, and the e2e `Ls_json_carries_the_trail_and_ls_plain_does_not_grow` on the native exe. `muster ls --json` on one Windows machine with 4 live Claude Code and 6 Antigravity sessions, 21 runs each, two rounds, wall time including process start: median 242 and 243 ms before, 240 and 247 ms after. Every Claude session there showed 8 steps in time order. Unchecked: no live Codex, opencode, Cursor or Grok Build session was on the machine, so their trails are only proven on synthetic fixtures.

## 2026-12-10: the trail opens in the strip's one drawer, with `.` as its key

Each session now carries `trail`, its last steps. The board shows it in the drawer a strip already had for its subagents, not in a second one: the drawer holds a trail section, then a subagents section, each named in the gutter under the state block, and a section with nothing in it is left out. There is one open state per session. Two buttons lead to it, each on the line it expands: `trail` at the end of the activity line and the existing `+N sub` on the crew line, and both report the same `aria-expanded`. Two independent disclosures were the other option. They would have meant two states and two keys per strip to answer one question, what is this session up to.

Steps read newest first, because the drawer sits under the activity line and the newest step is that same line: the list continues it backwards in time. The newest step is marked live only while the session is working and its activity line still equals that step, so a session that has gone back to thinking shows no live step. There is no stuck colour. A live step whose age reads `6m ago` is the signal, and it ticks with the board's clock.

Open drawers are a set of `agent:id` keys held by the board, not a flag inside each strip, so one survives the one-second re-render, roster events, and a search or agent filter that removes the strip for a while. A session whose trail and children both go empty drops out of the set.

The key is `.`. Every letter is a quick-navigation key in NVDA and JAWS browse mode (`t` is next table), and `/` and `'` are Firefox's quick find. Screen reader users get the real button either way. On the map the key does nothing, since a focused node's card already shows its last three steps.

The `trail` button is the one change to the board at rest, so the board screenshots were retaken. Clicks inside the drawer no longer copy the folder path, so step text can be selected.

Evidence: `web/test/trail.test.ts` (parser defaults, malformed steps, the cap of 8, `formatAgo`, ordering, the live step, the map's three, the key). In headless Chrome against the mock, every strip measured the same size before and after the change at 1440, 1024 and 375 px wide (100 px tall on desktop, 179.2 to 186 px at 375); opening one grew only that strip (100 to 184.6 px for three steps) and moved nothing above or beside it; no horizontal overflow, no console messages and no request off the page's origin in either theme. Against the moving mock a drawer stayed open for 13 s of roster events while its newest row followed the activity line.

## 2026-12-10: `muster wait` polls in its own process and exits 5 on a timeout

`wait` is how muster reaches someone who isn't looking at the dashboard: a script runs it and pings them when it returns. It builds the same `SessionRoster` as `serve` and polls it once a second in its own process. Asking a running server over `/api/events` was the other option, but then `wait` would only work while a server is up, on a port it has to be told about.

`needs-you` matches a session that already needs you when wait starts, since the point is that the human still has to act. `done` only counts a turn wait saw running (`WaitWatch` keeps the sessions it has seen working), so starting it next to a long-idle session doesn't return at once. A session that vanishes while working is not done: its agent was closed, nobody finished anything. A timeout is exit 5, a new code, not 1: a script has to tell "nothing happened yet" from "muster broke", and 3 already means ctrl+c.

Evidence: `WaitWatchTests`, `WaitTimeoutTests`, `WaitOutputTests`; on the native exe `WaitTests.Wait_exits_zero_within_three_seconds_of_a_session_starting_to_need_you` took 0.96 and 0.99 s from the registry file changing to the process exiting when the write landed just after a poll (the slow case the test aims for), and 0.12 to 0.66 s at other points in the poll cycle, against a 3 s budget. The latency is one poll interval at most, plus a scan.

## 2026-12-10: resume commands are built in one place and only from a plain id

Each session carries `resume_command`, worked out by `ResumeCommands.For(agent, id)` behind a computed property on `SessionSnapshot`, so no source knows about it. The id comes from a file name or a file's contents and ends up in a string a person pastes into a shell or a dashboard copies, so a command is only built when the id is 1 to 128 ASCII letters, digits, `-` and `_` and starts with a letter or digit. Anything else gives `null`. The leading-character rule is there because an id like `--some-flag` has no shell metacharacter in it and would still be read by the agent's CLI as a flag. Quoting the id was the other option; it differs per shell (sh, PowerShell, cmd), and every real id seen is a uuid or a `ses_` token, so refusing is simpler and loses nothing.

The commands, each checked on 2026-12-10:

| agent | command | checked against |
|---|---|---|
| Claude Code | `claude --resume <id>` | `claude --help` on 2.1.312: `-r, --resume [value]  Resume a conversation by session ID or name` |
| Codex | `codex resume <id>` | `codex resume --help` on codex-cli 0.164.0: `Usage: codex resume [OPTIONS] [SESSION_ID] [PROMPT]` |
| opencode | `opencode --session <id>` | `opencode --help` on 1.18.25: `-s, --session  session id to continue` |
| Grok Build | `grok --resume <id>` | xAI's [sessions doc](https://docs.grok.com/build/features/sessions), which shows `grok --resume <session-id>`. Not run: no Grok CLI on the machine. That muster's id (the session folder name) is the id Grok expects follows from the folder layout and is unchecked, like the rest of the Grok source. |
| Antigravity, Cursor | `null` | Neither has a command that reopens a chat by id. |

The command has no `cd` in it. Claude Code and Grok Build find a session from the folder it ran in, but a path can't be made safe for every shell the way an id can, so the folder stays in `cwd` and the docs say to run the command there.

`pulse` and `children` carry `JsonPropertyOrder(1)` so the computed property serializes right after `entrypoint`, where the mock has it.

Evidence: `ResumeCommandsTests`, `RosterJsonTests.Resume_command_sits_right_after_entrypoint_and_sources_before_sessions` and the mock round trip.

## 2026-12-10: sources carry a status and nothing else

The roster's `sources` list has one `{"agent","status","sessions"}` per agent. `SessionRoster` already counted failed polls per source for `FAILED_POLLS_BEFORE_DROP`; `failing` is that count being above zero, `absent` is the agent's directory not existing (checked each poll through a `Func<AgentKind, bool>` that `MachineRoster` wires from `AgentDirs`, so the sources themselves are untouched), and absent wins over failing. A status change alone counts as a roster change, so the event stream sends it.

No error text and no path go on the wire. An exception message from a file read holds the full path, with the user name in it, and the roster is served to whatever can reach the port. `muster doctor` runs locally and prints the paths.

`muster ls` in plain mode prints a `source` line only for a failing source, after the last session. An absent agent is the normal state of most machines and would add up to five lines to every run. New facts in plain output are new line kinds (`resume`, `source`), never new fields on `session` or `child` lines, so those stay byte-compatible.

Evidence: `SourceStatusTests`, `ListPlainTests.Ls_plain_puts_resume_after_the_children_and_failing_sources_last`, `PrettyOutputTests.Ls_names_a_failing_source_under_the_table`, and the e2e `Ls_json_lists_every_source_as_ok_on_a_fake_home`.

## 2026-12-10: the dashboard reaches you, and stays quiet until asked

Desktop notifications, a chime, search, keyboard moves, resume copy and an installable manifest were added to the dashboard. The rule for all of it: nothing new interrupts unless you turned it on.

- Notifications are off by default and the permission prompt only ever comes from a click on the bell. What to send is decided by a pure function (`web/src/notify.ts`, `planNotices`) that takes the roster before and after: one notice when a session enters needs you, and, as a separate opt-in, one when a turn goes from working to idle. It dedupes on session key + state + `state_since`, sends nothing for the first roster of a page load, and nothing while the tab is visible and focused. A change that was skipped (tab focused, alerts off) is still marked as handled, so it never fires late. Each notice uses a per-session `tag`, so a newer one replaces the older instead of stacking.
- Subagents that need you don't notify. Only top-level sessions do, to keep the count of popups equal to the count of strips that turned amber.
- The chime is two sine notes from WebAudio, so there is no audio file and no extra request. It is its own switch and works even where notifications are blocked. After a reload the browser keeps audio suspended until the first click or key press on the page.
- No service worker. Chromium installs a page from the manifest alone, and a worker would add an offline cache for a page that is useless without the live server. The cost: no notifications on Android Chrome, which only allows them from a worker.
- The manifest is `manifest.json`, not `.webmanifest`, because `DashboardAssets` already maps `.json` to `application/json` and has no entry for `.webmanifest`. The existing CSP (`default-src 'self'; img-src 'self' data:`) covers it: `manifest-src` falls back to `default-src`. No server change was needed.
- Search leaves the folder path out. A home folder name would match every session.
- The resume control in the map's detail card is a real button, reached with Tab from the node. The card's text rows stay `aria-hidden` because the node's accessible name already carries them.
- The context warning starts at 85% (`CONTEXT_PRESSURE_RATIO`). The meter still turns warm at 80% as before; at 85% the text itself changes to `context 91%`, bold, with a taller meter, so it reads without color.

Evidence: `web/test/reach.test.ts` (35 tests: transitions and dedupe, search, context threshold, parser defaults, key map, reader health). Headless Chrome 1440 and 375 wide, both schemes, driven over CDP against `pnpm serve`: keyboard flow, search with the agent filter on board and map, resume copy to the clipboard, the failing-reader chip, no console errors, every request same-origin, `Page.getInstallabilityErrors` empty. The notification flow was run in that same browser with a recording stand-in for `Notification`, because headless Chrome denies the permission. Not checked: a real OS notification and its click, the chime's sound, and Firefox and Safari.

## 2026-12-10: Grok Build is read from its source code, without real data

The Grok Build source follows the session writer in xAI's open-source [grok-build](https://github.com/xai-org/grok-build) repo: `<grok home>/sessions/<encoded cwd>/<session id>/` with `summary.json`, `signals.json` and `updates.jsonl`, grok home being `MUSTER_GROK_DIR`, else `GROK_HOME` (which Grok itself honors), else `~/.grok`. No machine available had a real Grok Build session, so the fixtures are written from that code, not copied from disk.

A session is working when anything was written after its last `turn_completed` update and its files changed in the last 10 minutes. Older CLI versions don't write `turn_completed`, so their sessions read as working until the 10 minute cutoff; that was preferred over never showing them as working. Grok doesn't persist a pending permission or question, so there is no needs you. Grok Bot (`~/.grokbot`) is a separate desktop product and is not read.

Evidence: the `Grok*Tests` suites on synthetic session dirs. Unchecked: a real session from a current Grok Build CLI.

## 2026-12-10: Cursor is read from the IDE's store only

The Cursor source reads `User/globalStorage/state.vscdb` under the Cursor app data dir (`%APPDATA%\Cursor`, `~/Library/Application Support/Cursor`, `~/.config/Cursor`) and `User/workspaceStorage/<id>/workspace.json` for folders. `~/.cursor` holds no chats, so it isn't read and there is one Cursor dir, `MUSTER_CURSOR_DIR`. The `cursor-agent` CLI keeps its chats elsewhere, cloud background agents live on Cursor's servers, and builds older than the `composerHeaders` table don't have the index the source queries; none of them are covered.

The db can be hundreds of MB, so the source never scans `cursorDiskKV`. It lists recent, unarchived, non-draft rows from the small indexed `composerHeaders` table and then reads exact keys (`composerData:<id>`, `bubbleId:<id>:<bubble>`). Working is the composer status `generating` (or the header's unfinished-run marker) with a write in the last 10 minutes. Needs you is Cursor's own `hasBlockingPendingActions`, held up to 2 hours. Both come from reading Cursor's bundled code and have not been observed live.

Evidence: the `Cursor*Tests` suites on a synthetic `state.vscdb` with the same tables.

## 2026-12-10: sqlite dbs open immutable unless their app is running

`ReadOnlySqlite.Open(path, ownerRunning)` uses a plain read-only open only when the app that writes the db is running and both `-wal` and `-shm` exist. Everything else opens with `immutable=1`, which takes no locks and touches no files. Before this, both sidecars existing was taken to mean the app had the db open. That was wrong: an app that exits without a final checkpoint leaves both behind, and a plain read-only open then runs WAL recovery and rewrites the `-shm`.

The trade-off: with the app closed, rows still in the WAL stay invisible until the app runs again and checkpoints. Missing a few rows from a closed app is fine, writing into its folder is not.

"Running" is `OwnerProcess`: a process-name match (`ProcessNames`, one listing of the process table, case-insensitive), cached for `OwnerProcess.CACHE_FOR` (3 s) so a busy db doesn't list processes every poll. Each source takes it as a `Func<bool>`, and `SessionSources.ForMachine` wires the real one. When the process table can't be read the answer is "not running", the side that never writes. The names, checked on one Windows machine:

- opencode: `opencode`. The bun shim and the binary it starts are both named `opencode.exe`; the npm package also launches a native `opencode` binary. `bun` and `node` are never matched, so another bun or node process can't make opencode look open.
- Antigravity: `Antigravity` (the Electron app) and `agy` (the CLI, one self-contained binary). The app's `language_server` is left out: it only ran as a child of `Antigravity.exe`, and Windsurf ships a server with the same name, which would read as Antigravity running.
- Cursor: `Cursor` (`Cursor.exe`, `Cursor` on macOS, `cursor` on Linux).

The cache widens one race: an app that quits inside the 3 s still reads as running for that long, and a live open there could do recovery on leftover sidecars. Without the cache the same race exists between the probe and the open, just shorter.

Evidence: the Cursor source, while being built, saw `state.vscdb-wal` and `-shm` left on disk with Cursor closed, and one plain read-only open changed the `-shm` hash and mtime. `ReadOnlySqliteTests` and `CursorReadOnlyTests` copy a db with rows only in its WAL plus both sidecars out from under a held writer (an exited app's leftovers) and check that a scan with the owner closed leaves every file's bytes and mtime unchanged and sees only the checkpointed rows, and that with the owner running the WAL rows show. With the old rule those tests fail on the changed `-shm`. `OwnerProcessTests` cover the cache and the name match.

## 2026-12-09: children are embedded in each session, not a separate edges list

The dashboard's map needs to know which sessions started which. Every link any of the four agents records is a parent starting a subagent or child thread, and muster shows nesting one level deep (a grandchild is filed under the top session through `ParentChain`). A tree that shallow is exactly a list per parent, so each session carries `children` and there is no top-level `edges` array. An edges list would make every consumer join ids back to sessions, and would carry child nodes that aren't sessions at all (children never appear as rows of their own). `subagents` stays, now meaning the working children, so older consumers keep their number.

Children are capped at `ChildList.MAX_CHILDREN` (24), active first then most recently written, because a long Claude session can hold hundreds of finished subagents and the roster is resent on every change.

Claude subagents come from `projects/<slug>/<session>/subagents/agent-<id>.meta.json` and `.jsonl`, listed once per scan only for registry-live sessions. The meta carries `description`, `agentType`, `toolUseId`, `requestShape` (`background` or `foreground`) and, in newer Claude versions, `finished: true` once the subagent ends. That flag is what makes background subagents visible: their Agent call returns a tool_result at once, so the old open-call count never saw them. A subagent is working when its meta isn't finished and either its parent call is still open or, for a background one, its transcript was written in the last 10 minutes. Grandchildren (`spawnDepth` 2, with `parentAgentId`) sit in the same folder, so they come out flat. The `subagents/workflows/` folder is not read.

Evidence: a read-only survey of one machine's `~/.claude/projects` found 842 meta files; 710 of the 752 with a `requestShape` were `background`. Of the 205 written since `finished` first appeared, 200 had it, the 3 written in the last few minutes (live subagents) didn't, and the other 2 had stopped writing weeks earlier (crashed or killed, which the 10 minute cutoff turns idle). Tests: `ClaudeSubagentTests`, `ChildListTests`, the per-source children tests, `SessionRosterTests.A_child_change_counts_as_a_change` and the mock round trip.

## 2026-12-09: the Host check runs on every bind (amends the next entry)

The first guard only ran on a loopback bind. A `0.0.0.0` or `::` bind still answers on 127.0.0.1, so a rebinding page could read the roster anyway, and that is exactly the bind where someone has already chosen to expose it. The guard now runs on every bind and allows `localhost`, any ip literal (a browser only sends one when the user typed it, so no other site can be behind it), the machine's own host name (`Dns.GetHostName()`, so `http://mybox:4590` works on a lan), and names passed with `--allow-host` for tailnet or proxy names. Everything else gets 421. Matching is exact, never a suffix, so `mybox.evil.example` is refused.

The same change added `Content-Security-Policy: default-src 'self'; img-src 'self' data:` (the favicon is a `data:` svg redrawn per state), `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer` on every response.

Evidence: `HostGuardTests`, `DashboardServerTests.A_foreign_host_header_is_refused_on_a_wildcard_bind_too` and the security header tests; on the native exe `curl -H "Host: evil.example"` returns 421 on both a loopback and a `--host 0.0.0.0` bind; the page loads in Edge with no CSP console errors.

## 2026-12-09: no auth, so loopback by default and a Host header check

The dashboard has no login. Adding one means a credential to store, which breaks "keeps no state on disk", and the people who want the page on their LAN can put it behind something that already does auth. So `serve` binds 127.0.0.1 by default and prints a warning on stderr for any other address.

Loopback alone isn't enough in a browser: a page on another site can rebind its own hostname to 127.0.0.1 and read `/api/roster`, which holds session titles and folder paths. On a loopback bind the server answers `421` to any `Host` that isn't `localhost`, `127.0.0.1` or `[::1]`, and it sends no CORS headers.

Evidence: `curl -H "Host: evil.example" 127.0.0.1:<port>/api/roster` returns 421 on the native exe; `LoopbackHostGuardTests` and `DashboardServerTests.A_foreign_host_header_is_refused_on_loopback` cover it.

## 2026-12-09: Kestrel for the dashboard server (supersedes "no hosting" in 2026-10-05)

The HTTP server is the product, so it uses ASP.NET Core Kestrel through `WebApplication.CreateEmptyBuilder` instead of a hand-rolled `HttpListener` or socket loop. A homemade server is where the durability bugs would live: half-closed connections, slow clients on the event stream, header parsing, shutdown with streams open. Kestrel already handles those.

The empty builder, not the slim one the plan named: `CreateSlimBuilder` loads `appsettings.json` and `ASPNETCORE_*` settings from the current directory, and muster often runs from inside some web project whose Kestrel config would then rebind it. The empty builder gets Kestrel core, routing core, no logging providers and a no-op host lifetime, so muster's own ctrl+c handling owns shutdown. Routes are plain `RequestDelegate`s, so no request delegate generator is needed for AOT. The framework reference drags in the IIS in-process shim (`aspnetcorev2_inprocess.dll`); a publish target drops it.

Evidence, NativeAOT win-x64, measured 2026-12-09:

| | before (stats sample) | with Kestrel |
|---|---|---|
| IL2xxx/IL3xxx warnings | 0 | 0 (also with Microsoft.Data.Sqlite added) |
| `muster.exe` size | 4.5 MB | 9.9 MB, plus 1.9 MB `e_sqlite3.dll` from the sqlite sources |
| working set, serving, one event stream open, real Claude and Codex scanning (5 live sessions), after 3 min | n/a | 29.7 MB (private 15.7 MB), 9 threads |
| CPU over 60 s in that state | n/a | 0.16% of one core (0.01% of 16) |
| `muster ls --json` wall time, 20 runs, real home | n/a | median 131 ms, min 101 ms |
| same on an empty home | n/a | median 65 ms |
| state change to an open event stream (`DashboardServerTests`, real Kestrel) | n/a | 856 ms |

Working set and CPU from PowerShell `Get-Process` (`WorkingSet64`, `TotalProcessorTime` delta over 60 s) with `curl -N /api/events` attached. Wall times from `Measure-Command`. The measurement build wired only the Claude and Codex sources; `SessionSources.ForMachine` now wires all four (Claude, Codex, Antigravity, opencode), and these numbers have not been re-measured with the SQLite sources polling.

## 2026-12-09: read-only polling, not hooks or file watchers

Muster finds out what agents are doing by reading the files they already write, about once a second, and never by installing anything into them.

Hooks (Claude Code's `Notification`/`Stop` hooks and the like) would be more immediate, but they mean editing each agent's settings, they only cover sessions started after the edit, every agent has a different mechanism, and a broken hook can get in the agent's way. Muster's promise is that it can't affect the agents at all.

`FileSystemWatcher` was the other option. It drops events under load and on network drives, behaves differently on each OS, and needs a fallback poll anyway. A 1 s poll that stats files and reads only appended bytes (`JsonlTail`) is simple and costs well under 1% CPU (see the Kestrel entry). Each source keeps its own state between scans, and `SessionRoster` keeps a source's last good result when a scan throws, so one broken agent never blanks the others. After `FAILED_POLLS_BEFORE_DROP` (30, about 30 s) failures in a row it drops that result, because staleness is computed inside `Scan` and a frozen snapshot would otherwise show working forever.

Evidence: `SessionRosterTests` (ordering, failing-source isolation, the drop after repeated failures, change detection), and the CPU figure above.

## 2026-12-09: the name

Muster, as in mustering the troops: a roll call of every agent in one place, which is the whole product. Short, a real word, and quick to type as the one command you run.

## 2026-12-09: community files, hardened workflows and a repo setup script

A scaffold ships LICENSE, SECURITY.md, CONTRIBUTING.md, CODE_OF_CONDUCT.md, issue forms, a PR template, CODEOWNERS, dependabot and a label set when `--oss` is on (the default). `--oss false` leaves only the README on top of the lean scaffold. The author and GitHub owner are template parameters so other people can scaffold without editing files.

Workflows follow the rules the OpenSSF Scorecard checks: read-only top-level permissions with job-level elevation, every action pinned to a full commit SHA, `persist-credentials: false`, and no expression interpolated into `run:` scripts. Release archives get a `.sha256` file and a build provenance attestation from `actions/attest-build-provenance`, so users can run `gh attestation verify`. The `ci` workflow ends in a gate job named `ci`, so the branch ruleset requires one stable check name instead of a three-entry OS matrix.

`eng/github-setup.cs` configures the repo through `gh` because those settings live outside git and are easy to forget. It is a file-based app with no packages, supports `--dry-run`, and reports `ok`, `changed` or `failed` per step.

Evidence: `actionlint` and `zizmor` report no findings on every generated variant of the template (checked when this was added), and `eng/github-setup.cs --dry-run` runs against a scaffold without touching GitHub.

## 2026-11-24: NuGet advisories are warnings locally, errors in CI

The SDK ships `Microsoft.DotNet.ILCompiler`, so an advisory on it (GHSA-p3jp-9v83-76w9 on 10.0.12, SDK 10.0.401) can't be fixed by bumping a package, only by updating the SDK. With `TreatWarningsAsErrors` it broke the template's post-create restore on any machine with that SDK. `Directory.Build.props` now keeps NU1901-NU1904 as warnings unless `CI=true`, so a scaffold restores and the advisory still shows, while CI (where setup-dotnet installs the latest patch) still fails on one.

Evidence: `dotnet new s3-cli` on SDK 10.0.401 restored with a NU1903 warning and `dotnet build.cs ci` passed; `CI=true dotnet restore` still failed with NU1903.

## 2026-10-05: NativeAOT with the XenoAtom stack ("no hosting" superseded by the Kestrel entry above)

The tool publishes as one NativeAOT binary and uses `XenoAtom.CommandLine` for parsing and `XenoAtom.Terminal` (+ `.UI` for the spinner and prompts) for output. All of them publish with zero IL2xxx/IL3xxx warnings, which matters because warnings are errors here. JSON is source-generated, and there is no hosting, DI container or logging framework, which keeps startup fast and the binary small.

Evidence: `dotnet build.cs ci` passes on the template's own CI, publishing the native exe and running the e2e suite against it.

## 2026-12-11: Cursor working comes from the run marker, not status (#15)

A running Cursor subagent was observed with composer status `aborted` or `none`, `unfinishedRunAt` set in the header and in composerData, no `lastUpdatedAt` anywhere, and a `conversationState` that grew over a minute (6013 to 6817 chars). Of 37 subagents in one store, none ever read `generating`. So the 2026-12-10 rule (status `generating`, recent write) was wrong for them.

Working is now: `unfinishedRunAt` in the header or composerData, or status `generating`; a stale status never hides the marker. Recency is `lastUpdatedAt`, else the later of `conversationCheckpointLastUpdatedAt` and the last scan that saw the `conversationState` length change, else `createdAt`. The first sighting only records the length and counts as no growth, so a restart (or a row re-entering the window) never makes a frozen run look fresh: it reads idle and stale until a later scan sees the conversation move. A marked row with no `lastUpdatedAt` is also kept in the window by that recency rather than by `createdAt`, and a parent waiting on a working subagent takes the subagent's recency. The `composerHeaders.recency` column the query filters on stays frozen at spawn for these rows (issue 15), so a marked run older than the scan window is still dropped by the SQL before the builder sees it; that is not widened here. The length comes from the value muster already reads, and its content is never parsed. Growth with no bubble list is one pulse event. A parent whose subagent is working counts it (`subagents` 1) and is not stale while it waits.

Still unknown: whether `unfinishedRunAt` clears when a subagent finishes normally, and whether a crash leaves it set. So a marked run whose conversation stops changing goes idle after `WORKING_STALE_AFTER` (10 minutes) measured from the last change, and such a run is flagged `Stale`. If the marker turns out to clear reliably, the cutoff for marked runs could be dropped.

Evidence: `CursorRunMarkerTests` on a fixture shaped like the observed row (15 minutes old, growing, idle once the marker clears, frozen run idle from last growth, parent plus child). 7 of its 12 cases fail with the old `Generating` rule. Checkpoint time is combined with growth by taking the later one, a deviation from a strict chain, so a frozen checkpoint cannot hide live growth.
