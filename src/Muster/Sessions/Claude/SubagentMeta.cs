using System.Text.Json;

namespace Muster.Sessions.Claude;

// projects/<slug>/<session>/subagents/agent-<id>.meta.json, written when the subagent starts and again when it ends.
// Finished only exists in newer claude versions; older files never say they are done
public sealed record SubagentMeta(string? Description, string? AgentType, string? ToolUseId, bool Finished, bool StoppedByUser, bool Foreground)
{
    const string FOREGROUND_SHAPE = "foreground";

    // null when the bytes aren't a json object
    public static SubagentMeta? Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            string? description = null, agentType = null, toolUseId = null, shape = null;
            bool finished = false, stopped = false;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var key = reader.GetString();
                reader.Read();
                switch (key)
                {
                    case "description": description = JsonValues.Text(ref reader); break;
                    case "agentType": agentType = JsonValues.Text(ref reader); break;
                    case "toolUseId": toolUseId = JsonValues.Text(ref reader); break;
                    case "requestShape": shape = JsonValues.Text(ref reader); break;
                    case "finished": finished = JsonValues.Flag(ref reader); break;
                    case "stoppedByUser": stopped = JsonValues.Flag(ref reader); break;
                    default: reader.Skip(); break;
                }
            }

            return new SubagentMeta(description, agentType, toolUseId, finished, stopped, shape == FOREGROUND_SHAPE);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
