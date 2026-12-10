namespace Muster.Sessions.Cursor;

// vscode folder uris to plain paths: file:///c%3A/work/app -> c:\work\app, remote uris keep their path
static class CursorUriPath
{
    const string SCHEME_SEPARATOR = "://";

    public static string? ToPath(string uri)
    {
        // scheme://authority/path. parsed by hand: System.Uri rejects some remote authorities (wsl+name)
        var schemeEnd = uri.IndexOf(SCHEME_SEPARATOR, StringComparison.Ordinal);
        if (schemeEnd <= 0)
        {
            return null;
        }

        var pathStart = uri.IndexOf('/', schemeEnd + SCHEME_SEPARATOR.Length);
        if (pathStart < 0)
        {
            return null;
        }

        var raw = uri[pathStart..];
        var query = raw.IndexOfAny(['?', '#']);
        var path = Uri.UnescapeDataString(query >= 0 ? raw[..query] : raw);
        if (path.Length >= 3 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':')
        {
            return path[1..].Replace('/', '\\');
        }

        return path.Length > 0 ? path : null;
    }

    public static string? Parent(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        return cut > 0 ? trimmed[..cut] : null;
    }

    // the leaf folder name, whatever the separator
    public static string Leaf(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}
