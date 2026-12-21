using Muster.Sessions;

namespace Muster.Desktop;

internal sealed record DesktopModel(
    Roster Roster,
    DateTimeOffset Now,
    SessionAttention Attention,
    Action<SessionSnapshot> ToggleDone,
    Action<string> Copy,
    string Feedback)
{
    public SessionBay Bay(SessionSnapshot session) => Attention.Bay(session, Now);

    public Uri Logo(AgentKind agent) => new($"ms-appx:///Assets/agent-{agent.ToString().ToLowerInvariant()}.png");
}
