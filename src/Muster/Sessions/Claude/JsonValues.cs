using System.Text.Json;

namespace Muster.Sessions.Claude;

// tolerant value readers: a wrong token type gives null instead of throwing, and children are skipped
static class JsonValues
{
    public static string? Text(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        reader.Skip();
        return null;
    }

    public static long? Long(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var value))
        {
            return value;
        }

        reader.Skip();
        return null;
    }

    public static bool Flag(ref Utf8JsonReader reader)
    {
        var isTrue = reader.TokenType == JsonTokenType.True;
        reader.Skip();
        return isTrue;
    }

    // claude writes huge sentinel values for "never", which fall outside the valid range and become null
    public static DateTimeOffset? EpochMillis(long? millis)
    {
        if (millis is not { } value || value <= 0)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(value);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
