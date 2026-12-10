using System.Text.Json;

namespace Muster.Sessions.Antigravity;

// workspace_uris is a json array of file uris. the first one is the cwd, written the same way on any os
static class AntigravityWorkspace
{
    const string FILE_SCHEME = "file://";

    public static string CwdFrom(string workspaceUris)
    {
        if (string.IsNullOrWhiteSpace(workspaceUris))
        {
            return "";
        }

        try
        {
            using var doc = JsonDocument.Parse(workspaceUris);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return "";
            }

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && PathFromFileUri(item.GetString()!) is { Length: > 0 } path)
                {
                    return path;
                }
            }
        }
        catch (JsonException)
        {
        }

        return "";
    }

    public static string PathFromFileUri(string uri)
    {
        if (!uri.StartsWith(FILE_SCHEME, StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }

        // only local uris (empty authority) map to a path
        var rest = uri[FILE_SCHEME.Length..];
        if (!rest.StartsWith('/'))
        {
            return "";
        }

        string path;
        try
        {
            path = Uri.UnescapeDataString(rest);
        }
        catch (UriFormatException)
        {
            return "";
        }

        if (path.Length >= 3 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':')
        {
            // file:///c:/x is a windows drive path
            return char.ToUpperInvariant(path[1]) + path[2..].Replace('/', '\\');
        }

        return path;
    }
}
