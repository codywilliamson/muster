using System.Data.Common;
using System.Globalization;

namespace Muster.Sessions.Antigravity;

// turns conversation_summaries rows into records. columns are looked up by name so a renamed or dropped
// column only blanks that field; a row without an id or a usable last_modified_time is skipped
static class AntigravityRowReader
{
    // go writes time.Time{} as year 1 for "never"
    const int FIRST_REAL_YEAR = 2000;

    // Skipped is the rows dropped for lacking an id or time, each one a conversation that is not listed
    public static AntigravityRows ReadAll(DbDataReader reader)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            columns[reader.GetName(i)] = i;
        }

        var rows = new List<AntigravitySummary>();
        var skipped = 0;
        while (reader.Read())
        {
            var id = Text(reader, columns, "conversation_id");
            var lastModified = Time(reader, columns, "last_modified_time");
            if (id.Length == 0 || lastModified is null)
            {
                skipped++;
                continue;
            }

            rows.Add(new AntigravitySummary(
                Id: id,
                Title: Text(reader, columns, "title"),
                Preview: Text(reader, columns, "preview"),
                AgentName: Text(reader, columns, "agent_name"),
                ParentId: Text(reader, columns, "parent_conversation_id"),
                Status: Text(reader, columns, "status"),
                Source: Text(reader, columns, "source"),
                Killed: Number(reader, columns, "killed") != 0,
                StepCount: (int)Math.Clamp(Number(reader, columns, "step_count"), 0, int.MaxValue),
                LastModifiedAt: lastModified.Value,
                LastUserInputAt: Time(reader, columns, "last_user_input_time"),
                Cwd: AntigravityWorkspace.CwdFrom(Text(reader, columns, "workspace_uris"))));
        }

        return new AntigravityRows(rows, skipped);
    }

    static object? Value(DbDataReader reader, Dictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out var i) && !reader.IsDBNull(i) ? reader.GetValue(i) : null;

    static string Text(DbDataReader reader, Dictionary<string, int> columns, string name) =>
        Value(reader, columns, name) as string ?? "";

    static long Number(DbDataReader reader, Dictionary<string, int> columns, string name) => Value(reader, columns, name) switch
    {
        long l => l,
        double d => (long)d,
        string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
        string s when bool.TryParse(s, out var flag) => flag ? 1 : 0,
        _ => 0,
    };

    static DateTimeOffset? Time(DbDataReader reader, Dictionary<string, int> columns, string name)
    {
        if (Value(reader, columns, name) is not string text
            || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return null;
        }

        return parsed.Year < FIRST_REAL_YEAR ? null : parsed.ToUniversalTime();
    }
}
