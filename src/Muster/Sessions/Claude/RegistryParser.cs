using System.Text.Json;

namespace Muster.Sessions.Claude;

// reads one registry file with Utf8JsonReader. unknown fields are skipped, bad json gives null
public static class RegistryParser
{
    const string KIND_DAEMON = "daemon";
    const string KIND_DAEMON_WORKER = "daemon-worker";

    public static RegistryEntry? Parse(ReadOnlySpan<byte> json) => Parse(json, out _);

    // malformed is true when the bytes are not a json object at all, as opposed to a valid entry we choose to ignore
    public static RegistryEntry? Parse(ReadOnlySpan<byte> json, out bool malformed)
    {
        malformed = false;
        try
        {
            return ParseCore(json, out malformed);
        }
        catch (JsonException)
        {
            malformed = true;
            return null;
        }
        catch (InvalidOperationException)
        {
            malformed = true;
            return null;
        }
    }

    static bool IsBlank(ReadOnlySpan<byte> json)
    {
        foreach (var b in json)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    static RegistryEntry? ParseCore(ReadOnlySpan<byte> json, out bool malformed)
    {
        malformed = false;
        // an empty or whitespace-only file is a writer that has not got going yet
        if (IsBlank(json))
        {
            return null;
        }

        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            // anything else that is not an object is garbage
            malformed = true;
            return null;
        }

        long pid = 0;
        string? sessionId = null, cwd = null, name = null, status = null, entrypoint = null, kind = null;
        long? startedAt = null, updatedAt = null, statusUpdatedAt = null;
        var spare = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var key = reader.GetString();
            reader.Read();
            switch (key)
            {
                case "pid": pid = JsonValues.Long(ref reader) ?? 0; break;
                case "sessionId": sessionId = JsonValues.Text(ref reader); break;
                case "cwd": cwd = JsonValues.Text(ref reader); break;
                case "name": name = JsonValues.Text(ref reader); break;
                case "status": status = JsonValues.Text(ref reader); break;
                case "entrypoint": entrypoint = JsonValues.Text(ref reader); break;
                case "kind": kind = JsonValues.Text(ref reader); break;
                case "startedAt": startedAt = JsonValues.Long(ref reader); break;
                case "updatedAt": updatedAt = JsonValues.Long(ref reader); break;
                case "statusUpdatedAt": statusUpdatedAt = JsonValues.Long(ref reader); break;
                case "spare": spare = reader.TokenType == JsonTokenType.True; break;
                default: reader.Skip(); break;
            }
        }

        // spares are prewarmed idle processes and daemons are not a person's session
        if (pid <= 0 || string.IsNullOrEmpty(sessionId) || spare || kind is KIND_DAEMON or KIND_DAEMON_WORKER)
        {
            return null;
        }

        return new RegistryEntry(
            (int)pid,
            sessionId,
            cwd ?? "",
            string.IsNullOrWhiteSpace(name) ? null : name,
            status,
            entrypoint,
            JsonValues.EpochMillis(startedAt),
            JsonValues.EpochMillis(updatedAt),
            JsonValues.EpochMillis(statusUpdatedAt));
    }
}
