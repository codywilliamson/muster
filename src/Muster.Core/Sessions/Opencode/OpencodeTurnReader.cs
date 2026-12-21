using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Opencode;

// bounded queries for one session: the newest messages, the newest parts of the newest reply, and recent part times
static class OpencodeTurnReader
{
    public const int MESSAGE_LOOKBACK = 20;
    const int PART_LOOKBACK = 8;
    const string ROLE_ASSISTANT = "assistant";
    const string TOOL_QUESTION = "question";
    const string STATUS_RUNNING = "running";
    const string STATUS_PENDING = "pending";

    // messages are the session's newest, newest first, from ReadMessages
    public static OpencodeTurn ReadTurn(SqliteConnection connection, OpencodeSessionRow session, IReadOnlyList<OpencodeMessage> messages)
    {
        if (messages.Count == 0)
        {
            return OpencodeTurn.Empty(session.UpdatedMs);
        }

        var latest = messages[0];
        var inProgress = latest.Role != ROLE_ASSISTANT || latest.CompletedMs is null;
        var latestAssistant = messages.FirstOrDefault(m => m.Role == ROLE_ASSISTANT);
        var parts = latest.Role == ROLE_ASSISTANT ? ReadParts(connection, latest.Id) : [];
        var activity = parts.FirstOrDefault(p => p.Activity is not null)?.Activity;
        var asksQuestion = inProgress && parts.Any(p =>
            p is { Kind: OpencodePartKind.Tool, Tool: TOOL_QUESTION, Status: STATUS_RUNNING or STATUS_PENDING });
        var touched = Math.Max(Math.Max(session.UpdatedMs, latest.UpdatedMs), parts.Count == 0 ? 0 : parts.Max(p => p.UpdatedMs));
        return new OpencodeTurn(
            inProgress,
            asksQuestion,
            inProgress ? latest.CreatedMs : null,
            latest.CompletedMs,
            touched,
            latestAssistant?.Model,
            messages.FirstOrDefault(m => m.Role == ROLE_ASSISTANT && m.ContextTokens is not null)?.ContextTokens,
            activity);
    }

    public static List<long> ReadPartTimes(SqliteConnection connection, string sessionId, long fromMs)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT time_created FROM part WHERE session_id = $session AND time_created >= $from";
        command.Parameters.AddWithValue("$session", sessionId);
        command.Parameters.AddWithValue("$from", fromMs);
        var times = new List<long>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            times.Add(reader.GetInt64(0));
        }

        return times;
    }

    public static List<OpencodeMessage> ReadMessages(SqliteConnection connection, string sessionId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, time_created, time_updated, data FROM message
            WHERE session_id = $session ORDER BY time_created DESC, id DESC LIMIT $limit
            """;
        command.Parameters.AddWithValue("$session", sessionId);
        command.Parameters.AddWithValue("$limit", MESSAGE_LOOKBACK);
        var messages = new List<OpencodeMessage>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (OpencodeMessageJson.Parse(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetString(3)) is { } message)
            {
                messages.Add(message);
            }
        }

        return messages;
    }

    static List<OpencodePart> ReadParts(SqliteConnection connection, string messageId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT time_updated, data FROM part WHERE message_id = $message ORDER BY id DESC LIMIT $limit";
        command.Parameters.AddWithValue("$message", messageId);
        command.Parameters.AddWithValue("$limit", PART_LOOKBACK);
        var parts = new List<OpencodePart>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            parts.Add(OpencodePartJson.Parse(reader.GetInt64(0), reader.GetString(1)));
        }

        return parts;
    }
}
