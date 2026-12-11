using Muster.Sessions;

namespace Muster.Shared.Output;

// the plain lines ls and wait share. free text goes through PlainField, so a space in a folder name can't shift the fields
public static class SessionLines
{
    const string NONE = "-";

    // session <state> <agent> <project> <branch|-> <age> <activity|->
    public static string Session(SessionSnapshot s, DateTimeOffset now) =>
        $"session {StateNames.Wire(s.State)} {StateNames.Wire(s.Agent)} {PlainField.Format(s.Project)} {PlainField.Format(s.Branch)} {Durations.Short(now - s.StateSince)} {PlainField.Format(s.Activity)}";

    // child <state> <age|-> <title> <activity|->. age is since the child started, - when the agent doesn't record it
    public static string Child(ChildSession c, DateTimeOffset now) =>
        $"child {StateNames.Wire(c.State)} {(c.StartedAt is { } at ? Durations.Short(now - at) : NONE)} {PlainField.Format(c.Title)} {PlainField.Format(c.Activity)}";

    // resume <command>, the command being the rest of the line. null when the session has none
    public static string? Resume(SessionSnapshot s) => s.ResumeCommand is { } command ? $"resume {command}" : null;

    // source <status> <agent> <sessions>, printed for failing and degraded sources only
    public static string Source(SourceStatus s) => $"source {StateNames.Wire(s.Status)} {StateNames.Wire(s.Agent)} {s.Sessions}";
}
