using System.Globalization;

namespace Muster.Sessions.Cursor;

// a composer's newest bubbles as its activity and trail. each step is the same line Activity would show for that bubble
static class CursorTrail
{
    public sealed record Read(string? Activity, IReadOnlyList<TrailStep> Steps);

    // bubbles are the stored values oldest first, null where a key was missing. a bubble with no createdAt of its own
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

            var at = document is null ? null : CreatedAt(CursorJson.String(document.RootElement, "createdAt"));
            if ((at ?? (newest ? DateTimeOffset.FromUnixTimeMilliseconds(updatedMs) : null)) is { } stamp)
            {
                trail.Add(stamp, text);
            }
        }

        return new Read(activity, trail.Steps);
    }

    static DateTimeOffset? CreatedAt(string? iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
            ? at
            : null;
}
