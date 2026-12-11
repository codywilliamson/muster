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

// `sessions <n>`, then per session its `session` line, its `child` lines and a `resume` line when it has a command,
// then one `source` line per failing source. the line formats live in SessionLines
sealed class ListPlainWriter(TimeProvider clock) : IResultWriter<Roster>
{
    public void Write(Roster result, TimeSpan elapsed)
    {
        var now = clock.GetUtcNow();
        Console.Out.WriteLine($"sessions {result.Sessions.Count}");
        foreach (var s in result.Sessions)
        {
            Console.Out.WriteLine(SessionLines.Session(s, now));
            foreach (var child in s.Children)
            {
                Console.Out.WriteLine(SessionLines.Child(child, now));
            }

            if (SessionLines.Resume(s) is { } resume)
            {
                Console.Out.WriteLine(resume);
            }
        }

        // an absent agent is the normal case on most machines and doctor names those, so only a failing or degraded one is worth a line
        foreach (var source in result.Sources.Where(source => source.Status is SourceHealth.Failing or SourceHealth.Degraded))
        {
            Console.Out.WriteLine(SessionLines.Source(source));
        }
    }
}
