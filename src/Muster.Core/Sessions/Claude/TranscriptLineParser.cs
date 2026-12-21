using System.Text.Json;

namespace Muster.Sessions.Claude;

// streams one transcript line with Utf8JsonReader and keeps only what muster reads.
// a truncated or malformed line returns null and nothing from it is applied
public static class TranscriptLineParser
{
    public static ParsedLine? Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            return ParseCore(json);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    static ParsedLine? ParseCore(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        var line = new ParsedLine();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var key = reader.GetString();
            reader.Read();
            switch (key)
            {
                case "type": line.Type = JsonValues.Text(ref reader); break;
                case "timestamp": line.Timestamp = ReadTimestamp(ref reader); break;
                case "isSidechain": line.IsSidechain = JsonValues.Flag(ref reader); break;
                case "isMeta": line.IsMeta = JsonValues.Flag(ref reader); break;
                case "gitBranch": line.GitBranch = JsonValues.Text(ref reader); line.HasGitBranch = true; break;
                case "customTitle": line.CustomTitle = JsonValues.Text(ref reader); break;
                case "lastPrompt": line.LastPrompt = JsonValues.Text(ref reader); break;
                case "message": MessageReader.Read(ref reader, line); break;
                default: reader.Skip(); break;
            }
        }

        return line;
    }

    static DateTimeOffset? ReadTimestamp(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String && reader.TryGetDateTimeOffset(out var value))
        {
            return value;
        }

        reader.Skip();
        return null;
    }
}
