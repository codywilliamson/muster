# Muster agent guide

Muster is a NativeAOT .NET 10 tool that shows live coding-agent sessions (Claude Code, Codex, Antigravity, opencode, Cursor, Grok Build) on a local dashboard and in `muster ls`. It only reads the agents' files and keeps no state on disk. Read [docs/specs/cli.md](docs/specs/cli.md) before changing behavior and [docs/decisions.md](docs/decisions.md) before reopening a settled choice.

## Status

Commands: `serve` (the default, a Kestrel server with the embedded dashboard), `ls` (one scan, a result shape), `wait` (polls until a session needs you or finishes, a result shape) and `doctor` (agent dirs and a scan, a steps shape) and `update` (replaces the install with the latest release, a result shape; the only code that touches the network). The sources under `src/Muster.Core/Sessions/<Agent>/` each turn one agent's files into `SessionSnapshot`s; `SessionSources.ForMachine` is the one place that lists them.

## Layout

- `src/Muster/Cli/` has the command wiring and the single error boundary. `CliEnvironment.cs` is the only file that touches `Console` and `Environment`.
- `src/Muster/Features/<Command>/` is one vertical slice per command: `sealed class XCommand(RunContext run)` with `RunAsync(XOptions, CancellationToken)`.
- `src/Muster.Core/Sessions/` is the shared contract (`SessionSnapshot`, `ISessionSource`, `JsonlTail`), the sources, and `SessionRoster`, which polls every source once a second, sorts, and signals changes.
- `src/Muster/Shared/` holds only what two or more features use: output, json (`RosterJson` is the wire contract), `CliMachineRoster`.
- `src/Muster.Desktop/` is the Windows x64 Reactor app. It references `Muster.Core` directly. Build it with `dotnet build.cs desktop`. Windows CI publishes it separately from the cross-platform solution.
- `web/` is the dashboard frontend. `pnpm --dir web build` writes `web/dist`, which the exe embeds at build time. `web/mock/roster.json` is the sample of the roster JSON and a unit test round-trips it.
- `tests/Muster.Tests/` is TUnit: pure logic plus real-tool tests in temp dirs.
- `tests/Muster.E2E/` drives the published native exe and enforces the CLI spec.

## Agents are a first-class user

- Agent mode (`--agent`, or `CLAUDECODE` / `CODEX_*`) prints plain output, never prompts, and puts one summary line on stderr. Anything that would prompt exits 2 with a hint naming `--yes`.
- Every data command takes `--json`: one object per line, snake_case, sorted, relative paths. Errors are JSON on stderr in that mode.
- Hints are literal next commands (`try: muster serve --port 4591`).
- `skills/muster/SKILL.md` is the agent skill, embedded in the exe and printed by `muster skill`. Update it in the same change as any command, flag or JSON shape. An e2e test fails when a command in `--help` is missing from it.
- Spec: [docs/specs/cli.md](docs/specs/cli.md).

## Rules that came from spikes

- Never start a live widget (spinner, progress) when stdout is redirected. Frames leak into the output. Only `PrettyReporter` does live work, and it is only built on a terminal.
- Plain mode emits zero ESC bytes. The e2e suite checks it.
- Results go to stdout. Progress, warnings, errors and the agent footer go to stderr.
- Features never read `Console`, `Environment` or `DateTime.Now`. Take them from `CliEnvironment`.
- `XenoAtom.CommandLine` rejects root positionals once subcommands exist. Keep positionals on the commands.
- The parser reports bad args as exit 1. `MusterApp` maps that to 2, so only commands decide a real exit 1.
- All JSON goes through a source-generated `JsonSerializerContext` of records.
- Any new dependency must publish under NativeAOT with zero IL2xxx/IL3xxx warnings. Check before adding it.
- Sources never write under an agent's directory and never throw out of `Scan`. `Scan` returns a `ScanResult`: `Skipped` counts files it could stat but not read (files, not lines; a transient lock doesn't count), and a successful scan with `Skipped > 0` makes the source `degraded`. `SessionRoster` still catches, keeps that source's last good result for up to `FAILED_POLLS_BEFORE_DROP` failed polls in a row, then drops it.
- `MapFallback` without a pattern skips paths with a file extension. The asset route passes `/{**path}`.
- Tests only bind loopback. A wildcard bind (`IPAddress.Any`) makes Windows Firewall ask for permission on every new test exe path. The host guard takes no address, so a loopback test covers every bind.
- Tests never read the real agent dirs: `TestEnv` uses a home that doesn't exist and the e2e `FakeHome` sets every `MUSTER_*_DIR`.
- Lock files are on, except for the exe project: `PublishAot` adds a host-RID ILCompiler pack, so its lock file would differ per OS. Refresh the others after an SDK bump.

## Principles

- Every task has a runnable pass/fail check: a test, a build exit code, or the native exe. "Looks done" is not done.
- Evidence over assertion. Show the command and its output, and label guesses as guesses.
- KISS, SRP, YAGNI. Small files, one job each, sealed classes, primary constructors.
- One obvious way to do each thing. Follow the existing pattern.
- New decisions go in [docs/decisions.md](docs/decisions.md) with the evidence that settled them.
- Conventional commits, lowercase, one concern per commit.

## The loop

`dotnet build.cs <target>` runs every step: `web`, `restore`, `build`, `test`, `e2e`, `publish`, `desktop`, `ci`. `web` (pnpm install, build, typecheck and test in `web/`) runs first in `ci`; `publish` runs only install + build, and `test` runs the web typecheck and tests before the unit tests. The web steps skip with a note while `web/package.json` doesn't exist. A change is done when `dotnet build.cs ci` passes against the native exe, not just the JIT build. On Windows, NativeAOT linking needs the VS C++ build tools, and `build.cs` puts `vswhere.exe` on PATH for its child processes.

## Security rules

- Workflows keep `permissions: contents: read` at the top and elevate per job only. Never widen the top-level block, and never add `pull_request_target`.
- Every action is pinned to a full 40 char commit SHA with a `# vX.Y.Z` comment. Resolve the SHA from the tag with `gh api repos/<owner>/<repo>/git/ref/tags/<tag>` (follow annotated tags to the commit). Never type one from memory.
- No `${{ }}` expression inside a `run:` script. Pass it through `env:` and read the variable.
- Checkout steps set `persist-credentials: false`.
- Do not commit secrets, tokens or `.env` files. Bump pins deliberately and re-resolve the SHA, do not unpin.

## Issues and pull requests

- Issues labeled `agent-ready` have an exact repro and an acceptance check. Pick those first, and run the acceptance check before and after your change. If the check is missing or unclear, comment on the issue and add `needs-repro` instead of guessing.
- Reference the issue in the commit (`fix: keep codex sessions on a bad line (#12)`) and in the pull request.
- Fill in the pull request template. It asks for `dotnet build.cs ci`, tests, and spec and skill updates when output changes.
- Bug reports must carry the version (`muster --version`), OS, exact command and output. Ask for `--json` or `--plain` output when pasted text has escape codes.

## Repo setup

`dotnet run eng/github-setup.cs -- --dry-run` prints what it would change, and `dotnet run eng/github-setup.cs` applies it through the `gh` CLI: labels from `.github/labels.yml`, private vulnerability reporting, secret scanning with push protection, Dependabot alerts and security updates, and a ruleset on `main` that requires the `ci` check. It is idempotent, so run it again after editing the labels. It needs `gh` logged in with admin rights on the repo. Agents should only run it with `--dry-run` unless the owner asks.
