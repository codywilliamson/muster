using System.Text.Json;

namespace Muster.Sessions.Codex;

// session_index.jsonl maps a thread id to the name the user or codex gave it. the file is small, so it is re-read whole when it changes
sealed class CodexSessionIndex(string path)
{
    Dictionary<string, string> _names = [];
    long _seenLength = -1;
    DateTime _seenWriteUtc;

    public string? NameOf(string id)
    {
        Refresh();
        return _names.GetValueOrDefault(id);
    }

    void Refresh()
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                _names.Clear();
                _seenLength = -1;
                return;
            }

            if (info.Length == _seenLength && info.LastWriteTimeUtc == _seenWriteUtc)
            {
                return;
            }

            // the stamp is only kept once a load succeeds, so a failed read is retried next scan
            _names = Load();
            _seenLength = info.Length;
            _seenWriteUtc = info.LastWriteTimeUtc;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    Dictionary<string, string> Load()
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var names = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var id = CodexJson.String(doc.RootElement, "id");
                var name = CodexJson.String(doc.RootElement, "thread_name");
                if (id is not null && !string.IsNullOrWhiteSpace(name))
                {
                    names[id] = name;
                }
            }
            catch (JsonException)
            {
            }
        }

        return names;
    }
}
