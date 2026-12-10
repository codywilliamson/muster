namespace Muster.Sessions.Grok;

// summary.json: identity, title, model and branch. grok rewrites it atomically, so a read is all or nothing
static class GrokSummaryReader
{
    // grok's own is_hidden() treats every kind starting with this as a subagent
    public const string SUBAGENT_KIND_PREFIX = "subagent";

    // false when the file is missing or has no session id, which leaves the state untouched
    public static bool Read(string path, GrokSessionState state)
    {
        using var doc = GrokJson.ReadObjectFile(path);
        if (doc is null || !GrokJson.TryObject(doc.RootElement, "info", out var info))
        {
            return false;
        }

        var id = GrokJson.String(info, "id");
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        var root = doc.RootElement;
        state.Id = id;
        state.Cwd = GrokJson.String(info, "cwd") ?? "";
        state.ParentId = NullIfEmpty(GrokJson.String(root, "parent_session_id"));
        state.SessionKind = NullIfEmpty(GrokJson.String(root, "session_kind"));
        state.Branch = NullIfEmpty(GrokJson.String(root, "head_branch"));
        state.Model = NullIfEmpty(GrokJson.String(root, "current_model_id"));
        state.Title = NullIfEmpty(GrokJson.String(root, "generated_title")) ?? NullIfEmpty(GrokJson.String(root, "session_summary"));
        state.MessageCount = GrokJson.Long(root, "num_messages") ?? 0;
        state.StartedAt = GrokJson.Time(root, "created_at");
        return true;
    }

    static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
