using System.Text.Json;

namespace Muster.Sessions.Cursor;

// small helpers over JsonElement: a missing or mistyped field is just null
static class CursorJson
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

    public static bool True(JsonElement element, params string[] names) =>
        Path(element, names) is { ValueKind: JsonValueKind.True };

    // first element of an array, or null
    public static JsonElement? First(JsonElement? array) =>
        array is { ValueKind: JsonValueKind.Array } items && items.GetArrayLength() > 0 ? items[0] : null;

    // null when the text is not a json object
    public static JsonDocument? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
