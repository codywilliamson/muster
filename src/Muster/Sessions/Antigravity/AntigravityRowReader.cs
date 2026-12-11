using System.Data.Common;
using System.Globalization;

namespace Muster.Sessions.Antigravity;

// turns conversation_summaries rows into records. columns are looked up by name so a renamed or dropped
// column only blanks that field; a row without an id or a usable last_modified_time is not listed
static class AntigravityRowReader
{
    // go writes time.Time{} as year 1 for "never"
    const int FIRST_REAL_YEAR = 2000;

    // Skipped counts a row with no id or a time that is there but won't parse. a missing or "never" time is a conversation
    // that never ran: not listed, but not a loss either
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
            var timeKind = ReadTime(reader, columns, "last_modified_time", out var lastModified);
            if (id.Length == 0 || timeKind == TimeKind.Unparseable)
            {
                skipped++;
                continue;
            }

            if (timeKind == TimeKind.NeverRan)
            {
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
                LastModifiedAt: lastModified,
                LastUserInputAt: ReadTime(reader, columns, "last_user_input_time", out var lastInput) == TimeKind.Real ? lastInput : null,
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

    enum TimeKind { Real, NeverRan, Unparseable }

    // missing, blank and pre-2000 values are NeverRan, a value that is present and won't parse is Unparseable
    static TimeKind ReadTime(DbDataReader reader, Dictionary<string, int> columns, string name, out DateTimeOffset time)
    {
        time = default;
        var value = Value(reader, columns, name);
        if (value is null || value is string { Length: 0 })
        {
            return TimeKind.NeverRan;
        }

        if (value is not string text || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return TimeKind.Unparseable;
        }

        if (parsed.Year < FIRST_REAL_YEAR)
        {
            return TimeKind.NeverRan;
        }

        time = parsed.ToUniversalTime();
        return TimeKind.Real;
    }
}
