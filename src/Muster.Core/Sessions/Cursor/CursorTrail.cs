using System.Globalization;
using System.Text.Json;

namespace Muster.Sessions.Cursor;

// a composer's newest bubbles as its activity and trail. each step is the same line Activity would show for that bubble
static class CursorTrail
{
    // year 9999 in unix ms, the most FromUnixTimeMilliseconds takes
    const double MAX_UNIX_MS = 253_402_300_799_999;

    public sealed record Read(string? Activity, IReadOnlyList<TrailStep> Steps);

    // bubbles are the stored values oldest first, null where a key was missing. most real bubbles carry no time, so one
    // without takes the time of the next bubble that has one: it happened no later than that. the newest was written
    // at the composer's last update
    public static Read From(IReadOnlyList<string?> bubbles, long updatedMs)
    {
        var steps = new TrailStep[bubbles.Count];
        string? activity = null;
        var next = DateTimeOffset.FromUnixTimeMilliseconds(updatedMs);
        for (var i = bubbles.Count - 1; i >= 0; i--)
        {
            using var document = CursorJson.Parse(bubbles[i]);
            var text = document is null ? null : CursorActivityText.FromBubble(document.RootElement);
            if (i == bubbles.Count - 1)
            {
                activity = text;
            }

            // a time later than the bubble after it would put the trail out of order
            var own = document is null ? null : WrittenAt(document.RootElement);
            next = own is { } at && at <= next ? at : next;
            steps[i] = new TrailStep(next, text ?? "");
        }

        var trail = new ActivityTrail();
        foreach (var step in steps)
        {
            trail.Add(step.At, step.Text);
        }

        return new Read(activity, trail.Steps);
    }

    // real stores were seen with no createdAt at all, and timingInfo.clientStartTime (unix ms, a float) on some bubbles
    static DateTimeOffset? WrittenAt(JsonElement bubble) =>
        CursorJson.Path(bubble, "createdAt") switch
        {
            // cursor's headers store createdAt as unix ms, so a bubble may too
            { ValueKind: JsonValueKind.Number } ms => StartedAt(ms),
            { ValueKind: JsonValueKind.String } iso => CreatedAt(iso.GetString()),
            _ => null,
        } ?? StartedAt(CursorJson.Path(bubble, "timingInfo", "clientStartTime"));

    static DateTimeOffset? StartedAt(JsonElement? unixMs) =>
        unixMs is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var ms) && ms is > 0 and < MAX_UNIX_MS
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms)
            : null;

    static DateTimeOffset? CreatedAt(string? iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
            ? at
            : null;
}
