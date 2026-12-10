using System.Text.Json;

namespace Muster.Sessions.Opencode;

// small helpers over JsonElement: a missing or mistyped field is just null
static class OpencodeJson
{
    public static JsonElement? Path(JsonElement element, params string[] names)
    {
        var current = element;
        foreach (var name in names)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }

        return current;
    }

    public static string? String(JsonElement element, params string[] names) =>
        Path(element, names) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static long? Long(JsonElement element, params string[] names) =>
        Path(element, names) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    // null when the text is not json at all
    public static JsonDocument? Parse(string text)
    {
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
