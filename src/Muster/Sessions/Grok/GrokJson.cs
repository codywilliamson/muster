using System.Text.Json;

namespace Muster.Sessions.Grok;

// tolerant json helpers: wrong kind or missing means null, never an exception
static class GrokJson
{
    // summary.json and signals.json are small; anything past this is not a file grok wrote
    const int MAX_FILE_BYTES = 1024 * 1024;

    // parses a whole small json file into an object document, or null for missing, locked, huge or broken
    public static JsonDocument? ReadObjectFile(string path)
    {
        TryReadObjectFile(path, out var document);
        return document;
    }

    // same read, but says whether a null document was a transient failure or a file that is not an object
    public static GrokFileRead TryReadObjectFile(string path, out JsonDocument? document)
    {
        document = null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MAX_FILE_BYTES)
            {
                return GrokFileRead.Broken;
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            document = ParseObject(bytes);
            return document is null ? GrokFileRead.Broken : GrokFileRead.Ok;
        }
        catch (IOException)
        {
            return GrokFileRead.Busy;
        }
        catch (UnauthorizedAccessException)
        {
            return GrokFileRead.Busy;
        }
    }

    public static JsonDocument? ParseObject(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            if (!JsonDocument.TryParseValue(ref reader, out var parsed) || parsed is null)
            {
                return null;
            }

            if (parsed.RootElement.ValueKind == JsonValueKind.Object)
            {
                return parsed;
            }

            parsed.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool TryObject(JsonElement parent, string name, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object
            && parent.TryGetProperty(name, out value)
            && value.ValueKind == JsonValueKind.Object;
    }

    public static string? String(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static long? Long(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : null;

    public static DateTimeOffset? Time(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.TryGetDateTimeOffset(out var time)
            ? time
            : null;
}
