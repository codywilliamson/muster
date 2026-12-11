using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Opencode;

// one bounded query for a session's newest tool calls, over the parts of the messages the turn read already listed.
// sqlite filters on the part type, so at most MAX_STEPS rows are parsed here however long the replies are
static class OpencodeTrailReader
{
    const string ROLE_ASSISTANT = "assistant";
    const string TOOL_TYPE = "tool";
    // year 9999 in unix ms, the most FromUnixTimeMilliseconds takes
    const long MAX_UNIX_MS = 253_402_300_799_999;

    // messages are newest first, as OpencodeTurnReader.ReadMessages returns them. a failed query only loses the trail
    public static IReadOnlyList<TrailStep> Read(SqliteConnection connection, IReadOnlyList<OpencodeMessage> messages)
    {
        try
        {
            using var command = connection.CreateCommand();
            var names = new List<string>();
            foreach (var message in messages)
            {
                if (message.Role == ROLE_ASSISTANT)
                {
                    var name = $"$m{names.Count}";
                    names.Add(name);
                    command.Parameters.AddWithValue(name, message.Id);
                }
            }

            if (names.Count == 0)
            {
                return [];
            }

            // the case keeps json_extract away from a row that isn't json, which would fail the whole query
            command.CommandText = $"""
                SELECT time_created, data FROM part
                WHERE message_id IN ({string.Join(',', names)})
                AND CASE WHEN json_valid(data) THEN json_extract(data, '$.type') END = $type
                ORDER BY id DESC LIMIT $limit
                """;
            command.Parameters.AddWithValue("$type", TOOL_TYPE);
            command.Parameters.AddWithValue("$limit", ActivityTrail.MAX_STEPS);
            var newestFirst = new List<TrailStep>(ActivityTrail.MAX_STEPS);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var createdMs = reader.GetInt64(0);
                // a time outside what DateTimeOffset takes would throw out of the scan
                if (createdMs is >= 0 and <= MAX_UNIX_MS && OpencodePartJson.Parse(createdMs, reader.GetString(1)).Activity is { } text)
                {
                    newestFirst.Add(new TrailStep(DateTimeOffset.FromUnixTimeMilliseconds(createdMs), text));
                }
            }

            return OldestFirst(newestFirst);
        }
        catch (SqliteException error) when (!OpencodeDatabase.IsTransient(error))
        {
            return [];
        }
    }

    static IReadOnlyList<TrailStep> OldestFirst(List<TrailStep> newestFirst)
    {
        var trail = new ActivityTrail();
        for (var i = newestFirst.Count - 1; i >= 0; i--)
        {
            trail.Add(newestFirst[i].At, newestFirst[i].Text);
        }

        return trail.Steps;
    }
}
