using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Muster.Sessions;

namespace Muster.Shared.Json;

// the wire contract shared by ls --json, /api/roster and the sse stream. web/mock/roster.json is its sample.
// nulls stay in so the frontend sees every field, enums are snake_case strings, times are utc seconds
[JsonSerializable(typeof(Roster))]
[JsonSerializable(typeof(WaitLine))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    Converters =
    [
        typeof(SnakeEnumConverter<AgentKind>), typeof(SnakeEnumConverter<SessionState>), typeof(SnakeEnumConverter<SourceHealth>),
        typeof(SnakeEnumConverter<WaitReason>), typeof(UtcSecondsConverter),
    ])]
public partial class RosterJson : JsonSerializerContext
{
    // not embedded in html, so the relaxed encoder keeps paths and quotes readable
    public static RosterJson Wire { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters =
        {
            new SnakeEnumConverter<AgentKind>(), new SnakeEnumConverter<SessionState>(), new SnakeEnumConverter<SourceHealth>(),
            new SnakeEnumConverter<WaitReason>(), new UtcSecondsConverter(),
        },
    });

    public static string Serialize(Roster roster) => JsonSerializer.Serialize(roster, Wire.Roster);

    public static string Serialize(WaitLine line) => JsonSerializer.Serialize(line, Wire.WaitLine);

    public static byte[] SerializeUtf8(Roster roster) => JsonSerializer.SerializeToUtf8Bytes(roster, Wire.Roster);
}

public sealed class SnakeEnumConverter<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false)
    where T : struct, Enum;
