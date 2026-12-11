using Muster.Sessions;

namespace Muster.Shared.Output;

public static class StateGlyph
{
    // markup for the dot in front of a pretty row
    public static string Markup(SessionState state) => state switch
    {
        SessionState.NeedsYou => "[bold yellow]●[/]",
        SessionState.Working => "[green]●[/]",
        _ => "[dim]○[/]",
    };
}
