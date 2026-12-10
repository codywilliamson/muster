using Muster.Sessions;
using Muster.Shared.Output;
using XenoAtom.Terminal;

namespace Muster.Features.List;

// pretty ls under a session: one line per active child, then a dim "+N finished" for the idle ones
static class ListChildLines
{
    const string BRANCH = "  └ ";
    const string GAP = "  ";
    // the title gets at most this share of the line, the rest is activity
    const int TITLE_MAX = 40;
    // narrower than this, activity is left off
    const int ACTIVITY_MIN = 8;

    public static void Write(IReadOnlyList<ChildSession> children, int width)
    {
        // branch, glyph and a space
        var text = width - BRANCH.Length - 2;
        foreach (var child in children.Where(c => c.State != SessionState.Idle))
        {
            var title = TextFit.KeepStart(child.Title, Math.Min(TITLE_MAX, text));
            var room = text - title.Length - GAP.Length;
            var activity = child.Activity is { Length: > 0 } a && room >= ACTIVITY_MIN
                ? $"{GAP}[dim]{MarkupText.Escape(TextFit.KeepStart(a, room))}[/]"
                : "";
            ListPrettyWriter.Line($"[dim]{BRANCH}[/]{ListPrettyWriter.Glyph(child.State)} {MarkupText.Escape(title)}{activity}");
        }

        var finished = children.Count(c => c.State == SessionState.Idle);
        if (finished > 0)
        {
            ListPrettyWriter.Line($"[dim]{BRANCH}+{finished} finished[/]");
        }
    }
}
