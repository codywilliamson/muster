namespace Muster.Sessions.Claude;

// finds projects/<slug>/<sessionId>.jsonl. the slug is the cwd with every non-alphanumeric char turned into a dash
public static class TranscriptLocator
{
    public static string? Find(string projectsDirectory, string sessionId, string cwd)
    {
        var fileName = sessionId + ".jsonl";
        try
        {
            var guess = Path.Combine(projectsDirectory, Slug(cwd), fileName);
            if (File.Exists(guess))
            {
                return guess;
            }

            // the cwd can drift from the folder the session started in, or the slug can be shortened
            foreach (var folder in Directory.EnumerateDirectories(projectsDirectory))
            {
                var candidate = Path.Combine(folder, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (ArgumentException)
        {
        }

        return null;
    }

    public static string Slug(string cwd) => string.Create(cwd.Length, cwd, static (span, text) =>
    {
        for (var i = 0; i < text.Length; i++)
        {
            span[i] = char.IsAsciiLetterOrDigit(text[i]) ? text[i] : '-';
        }
    });
}
