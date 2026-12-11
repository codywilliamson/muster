using Muster.Shared;

namespace Muster.Features.Wait;

public enum WaitTarget
{
    NeedsYou,
    Done,
    Any,
}

public static class WaitTargets
{
    public const string NEEDS_YOU = "needs-you";
    public const string DONE = "done";
    public const string ANY = "any";

    // the --for value. missing means needs-you
    public static WaitTarget Parse(string? text) => text switch
    {
        null or NEEDS_YOU => WaitTarget.NeedsYou,
        DONE => WaitTarget.Done,
        ANY => WaitTarget.Any,
        _ => throw MusterException.Usage($"unknown --for '{text}', use {NEEDS_YOU}, {DONE} or {ANY}", $"try: {AppInfo.NAME} wait --for {NEEDS_YOU}"),
    };

    public static string Flag(WaitTarget target) => target switch
    {
        WaitTarget.Done => DONE,
        WaitTarget.Any => ANY,
        _ => NEEDS_YOU,
    };
}
