using Muster.Sessions;
using Muster.Shared.Json;
using Muster.Shared.Output;

namespace Muster.Features.List;

static class ListWriters
{
    public static IResultWriter<Roster> For(OutputMode mode, TimeProvider clock) => mode switch
    {
        OutputMode.Json => new ListJsonWriter(),
        OutputMode.Pretty => new ListPrettyWriter(clock),
        _ => new ListPlainWriter(clock),
    };
}

sealed class ListJsonWriter : IResultWriter<Roster>
{
    public void Write(Roster result, TimeSpan elapsed) => Console.Out.WriteLine(RosterJson.Serialize(result));
}

// `sessions <n>`, then `session <state> <agent> <project> <branch|-> <age> <activity|->`,
// each followed by its `child <state> <age|-> <title> <activity|->` lines.
// free text goes through PlainField, so a space in a folder name can't shift the fields
sealed class ListPlainWriter(TimeProvider clock) : IResultWriter<Roster>
{
    public void Write(Roster result, TimeSpan elapsed)
    {
        var now = clock.GetUtcNow();
        Console.Out.WriteLine($"sessions {result.Sessions.Count}");
        foreach (var s in result.Sessions)
        {
            Console.Out.WriteLine(Line(s, now));
            foreach (var child in s.Children)
            {
                Console.Out.WriteLine(ChildLine(child, now));
            }
        }
    }

    public static string Line(SessionSnapshot s, DateTimeOffset now) =>
        $"session {StateNames.Wire(s.State)} {StateNames.Wire(s.Agent)} {PlainField.Format(s.Project)} {PlainField.Format(s.Branch)} {Durations.Short(now - s.StateSince)} {PlainField.Format(s.Activity)}";

    // age is since the child started, - when the agent doesn't record it
    public static string ChildLine(ChildSession c, DateTimeOffset now) =>
        $"child {StateNames.Wire(c.State)} {(c.StartedAt is { } at ? Durations.Short(now - at) : "-")} {PlainField.Format(c.Title)} {PlainField.Format(c.Activity)}";
}
