using Muster.Shared.Json;
using Muster.Shared.Output;
using XenoAtom.Terminal;

namespace Muster.Features.Wait;

static class WaitWriters
{
    public static IResultWriter<WaitLine> For(OutputMode mode, TimeProvider clock) => mode switch
    {
        OutputMode.Json => new WaitJsonWriter(),
        OutputMode.Pretty => new WaitPrettyWriter(clock),
        _ => new WaitPlainWriter(clock),
    };

    public static string Wire(WaitReason reason) => reason == WaitReason.Done ? "done" : "needs_you";
}

sealed class WaitJsonWriter : IResultWriter<WaitLine>
{
    public void Write(WaitLine result, TimeSpan elapsed) => Console.Out.WriteLine(RosterJson.Serialize(result));
}

// `wait <reason>`, then the session and resume lines exactly as ls prints them
sealed class WaitPlainWriter(TimeProvider clock) : IResultWriter<WaitLine>
{
    public void Write(WaitLine result, TimeSpan elapsed)
    {
        Console.Out.WriteLine($"wait {WaitWriters.Wire(result.Reason)}");
        Console.Out.WriteLine(SessionLines.Session(result.Session, clock.GetUtcNow()));
        if (SessionLines.Resume(result.Session) is { } resume)
        {
            Console.Out.WriteLine(resume);
        }
    }
}

// one row like ls, then the command that gets the human back into the session
sealed class WaitPrettyWriter(TimeProvider clock) : IResultWriter<WaitLine>
{
    const string GAP = "  ";
    const string NO_BRANCH = "-";
    const string DONE = "done";

    public void Write(WaitLine result, TimeSpan elapsed)
    {
        var s = result.Session;
        var state = result.Reason == WaitReason.Done ? DONE : StateNames.Human(s.State);
        var age = Durations.Short(clock.GetUtcNow() - s.StateSince);
        var head = $"{state}{GAP}{s.Project}{GAP}{s.Branch ?? NO_BRANCH}{GAP}{StateNames.Wire(s.Agent)}{GAP}{age}";
        var room = Terminal.Size.Columns - head.Length - GAP.Length * 2 - 1;
        var text = TextFit.KeepStart(s.Activity is { Length: > 0 } activity ? activity : s.Title, Math.Max(room, 0));
        Terminal.WriteMarkupLine($"{StateGlyph.Markup(s.State)} {MarkupText.Escape(head)}{GAP}[dim]{MarkupText.Escape(text)}[/]");
        if (s.ResumeCommand is { } command)
        {
            Terminal.WriteMarkupLine($"{GAP}[cyan]{MarkupText.Escape(command)}[/]");
        }
    }
}
