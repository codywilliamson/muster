using System.Text.Json;

namespace Muster.Sessions.Claude;

// reads the "message" object of a user or assistant line into a ParsedLine
static class MessageReader
{
    public static void Read(ref Utf8JsonReader reader, ParsedLine line)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var key = reader.GetString();
            reader.Read();
            switch (key)
            {
                case "model": line.Model = JsonValues.Text(ref reader); break;
                case "usage": line.ContextTokens = ReadUsage(ref reader); break;
                case "content": ReadContent(ref reader, line); break;
                default: reader.Skip(); break;
            }
        }
    }

    // input + cache read + cache creation: everything the model saw this turn
    static long? ReadUsage(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return null;
        }

        long total = 0;
        var found = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var key = reader.GetString();
            reader.Read();
            if (key is "input_tokens" or "cache_read_input_tokens" or "cache_creation_input_tokens")
            {
                var value = JsonValues.Long(ref reader);
                if (value is not null)
                {
                    total += value.Value;
                    found = true;
                }
            }
            else
            {
                reader.Skip();
            }
        }

        return found ? total : null;
    }

    static void ReadContent(ref Utf8JsonReader reader, ParsedLine line)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            line.Text = reader.GetString();
            return;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return;
        }

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                ReadBlock(ref reader, line);
            }
            else
            {
                reader.Skip();
            }
        }
    }

    static void ReadBlock(ref Utf8JsonReader reader, ParsedLine line)
    {
        string? type = null, text = null, name = null, id = null, toolUseId = null;
        var inputs = new string?[ToolActivity.INPUT_KEYS.Length];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var key = reader.GetString();
            reader.Read();
            switch (key)
            {
                case "type": type = JsonValues.Text(ref reader); break;
                case "text": text = JsonValues.Text(ref reader); break;
                case "name": name = JsonValues.Text(ref reader); break;
                case "id": id = JsonValues.Text(ref reader); break;
                case "tool_use_id": toolUseId = JsonValues.Text(ref reader); break;
                case "input": ReadInput(ref reader, inputs); break;
                default: reader.Skip(); break;
            }
        }

        switch (type)
        {
            case "text" when !string.IsNullOrWhiteSpace(text):
                // the newest text block of an assistant line is the one on screen
                line.Text = text;
                break;
            case "tool_use" when name is not null:
                line.ToolActivities.Add(ToolActivity.Format(name, inputs));
                if (id is not null && ToolActivity.StartsSubagent(name))
                {
                    line.SubagentCalls.Add(new SubagentCall(id, inputs[ToolActivity.DESCRIPTION_INDEX]));
                }

                break;
            case "tool_result" when toolUseId is not null:
                line.ToolResultIds.Add(toolUseId);
                break;
        }
    }

    // only the handful of string fields ToolActivity can show are materialised
    static void ReadInput(ref Utf8JsonReader reader, string?[] inputs)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var index = Array.IndexOf(ToolActivity.INPUT_KEYS, reader.GetString());
            reader.Read();
            if (index >= 0 && reader.TokenType == JsonTokenType.String)
            {
                inputs[index] = reader.GetString();
            }
            else
            {
                reader.Skip();
            }
        }
    }
}
