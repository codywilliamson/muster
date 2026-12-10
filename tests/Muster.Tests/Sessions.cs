using Muster.Sessions;

namespace Muster.Tests;

// snapshot builder with every field filled, tests override what they care about
static class Sessions
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);

    public static SessionSnapshot Make(string id, SessionState state = SessionState.Working, int stateMinutesAgo = 1, AgentKind agent = AgentKind.Claude, string project = "demo") => new(
        Id: id,
        Agent: agent,
        Title: $"title {id}",
        Cwd: $"/src/{project}",
        Project: project,
        Branch: "main",
        Model: "model-x",
        State: state,
        StateSince: T0.AddMinutes(-stateMinutesAgo),
        StartedAt: T0.AddHours(-1),
        LastActivityAt: T0,
        Activity: "Bash: dotnet test",
        ContextTokens: 1000,
        ContextWindow: 200_000,
        Subagents: 0,
        Pid: 1234,
        Entrypoint: "cli",
        Pulse: [.. new int[SessionSnapshot.PULSE_MINUTES]],
        Children: []);
}
