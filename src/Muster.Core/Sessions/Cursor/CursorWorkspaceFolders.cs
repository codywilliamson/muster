namespace Muster.Sessions.Cursor;

// maps a workspace id (the workspaceStorage folder name) to the folder it was opened on, from its workspace.json.
// each id is read once, hit or miss: a workspace hash always names the same folder, and empty windows have none
sealed class CursorWorkspaceFolders(string workspaceStorage)
{
    const string WORKSPACE_FILE = "workspace.json";
    // a sane workspace.json is a few hundred bytes
    const long MAX_FILE_BYTES = 64 * 1024;

    readonly Dictionary<string, string?> _folders = [];

    public string? FolderOf(string? workspaceId)
    {
        if (string.IsNullOrEmpty(workspaceId) || workspaceId.IndexOfAny(['/', '\\', '.']) >= 0)
        {
            return null;
        }

        if (!_folders.TryGetValue(workspaceId, out var folder))
        {
            folder = Read(Path.Combine(workspaceStorage, workspaceId, WORKSPACE_FILE));
            _folders[workspaceId] = folder;
        }

        return folder;
    }

    static string? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MAX_FILE_BYTES)
            {
                return null;
            }

            using var document = CursorJson.Parse(File.ReadAllText(path));
            if (document is null)
            {
                return null;
            }

            if (CursorJson.String(document.RootElement, "folder") is { } folder)
            {
                return CursorUriPath.ToPath(folder);
            }

            // a multi-root .code-workspace file: its own folder stands in
            return CursorJson.String(document.RootElement, "workspace") is { } file && CursorUriPath.ToPath(file) is { } filePath
                ? CursorUriPath.Parent(filePath)
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
