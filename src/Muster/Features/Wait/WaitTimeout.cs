using System.Globalization;
using Muster.Shared;

namespace Muster.Features.Wait;

// the --timeout value: a whole number and a unit, 30s, 10m or 2h
public static class WaitTimeout
{
    const int SECONDS_PER_MINUTE = 60;
    const int SECONDS_PER_HOUR = 3600;
    // keeps the biggest value far inside what a TimeSpan holds
    const int MAX_DIGITS = 6;

    public static TimeSpan? Parse(string? text)
    {
        if (text is null)
        {
            return null;
        }

        return TryParse(text, out var timeout)
            ? timeout
            : throw MusterException.Usage($"invalid timeout '{text}', use a number and s, m or h", $"try: {AppInfo.NAME} wait --timeout 10m");
    }

    public static bool TryParse(string text, out TimeSpan timeout)
    {
        timeout = default;
        if (text.Length < 2 || text.Length > MAX_DIGITS + 1
            || !int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count == 0)
        {
            return false;
        }

        var unitSeconds = text[^1] switch
        {
            's' => 1,
            'm' => SECONDS_PER_MINUTE,
            'h' => SECONDS_PER_HOUR,
            _ => 0,
        };
        timeout = TimeSpan.FromSeconds((long)count * unitSeconds);
        return unitSeconds != 0;
    }
}
