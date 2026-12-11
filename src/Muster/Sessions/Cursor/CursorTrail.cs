using System.Globalization;
using System.Text.Json;

namespace Muster.Sessions.Cursor;

// a composer's newest bubbles as its activity and trail. each step is the same line Activity would show for that bubble
static class CursorTrail
{
    // year 9999 in unix ms, the most FromUnixTimeMilliseconds takes
    const double MAX_UNIX_MS = 253_402_300_799_999;

    public sealed record Read(string? Activity, IReadOnlyList<TrailStep> Steps);

    // bubbles are the stored values oldest first, null where a key was missing. a bubble with no time of its own
    // can't be placed, except the newest: that one was written at the composer's last update
    public static Read From(IReadOnlyList<string?> bubbles, long updatedMs)
    {
        var trail = new ActivityTrail();
        string? activity = null;
        for (var i = 0; i < bubbles.Count; i++)
        {
            using var document = CursorJson.Parse(bubbles[i]);
            var text = document is null ? null : CursorActivityText.FromBubble(document.RootElement);
            var newest = i == bubbles.Count - 1;
            if (newest)
            {
                activity = text;
            }

            var at = document is null ? null : WrittenAt(document.RootElement);
            if ((at ?? (newest ? DateTimeOffset.FromUnixTimeMilliseconds(updatedMs) : null)) is { } stamp)
            {
                trail.Add(stamp, text);
            }
        }

        return new Read(activity, trail.Steps);
    }

    // real stores were seen with no createdAt at all, and timingInfo.clientStartTime (unix ms, a float) on some bubbles
    static DateTimeOffset? WrittenAt(JsonElement bubble) =>
        CreatedAt(CursorJson.String(bubble, "createdAt")) ?? StartedAt(CursorJson.Path(bubble, "timingInfo", "clientStartTime"));

    static DateTimeOffset? StartedAt(JsonElement? unixMs) =>
        unixMs is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var ms) && ms is > 0 and < MAX_UNIX_MS
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms)
            : null;

    static DateTimeOffset? CreatedAt(string? iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
            ? at
            : null;
}
