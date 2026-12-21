namespace Muster.Sessions.Grok;

// summary.json: identity, title, model and branch. grok rewrites it atomically, so a read is all or nothing
static class GrokSummaryReader
{
    // grok's own is_hidden() treats every kind starting with this as a subagent
    public const string SUBAGENT_KIND_PREFIX = "subagent";

    // anything but Ok leaves the state untouched. Broken is a file that parsed to no session, Busy a transient failure
    public static GrokFileRead Read(string path, GrokSessionState state)
    {
        var status = GrokJson.TryReadObjectFile(path, out var doc);
        using var _ = doc;
        if (status != GrokFileRead.Ok)
        {
            return status;
        }

        if (!GrokJson.TryObject(doc!.RootElement, "info", out var info) || string.IsNullOrEmpty(GrokJson.String(info, "id")))
        {
            return GrokFileRead.Broken;
        }

        var id = GrokJson.String(info, "id");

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
        return GrokFileRead.Ok;
    }

    static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
