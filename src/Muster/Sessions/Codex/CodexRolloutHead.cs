namespace Muster.Sessions.Codex;

// the tail may start deep into a big file, so line 1 (session_meta) and the first prompt get their own bounded read
static class CodexRolloutHead
{
    const int HEAD_MAX_BYTES = 1024 * 1024;
    const byte NEWLINE = (byte)'\n';

    // true when the file is unreadable, or has complete lines but none of them is a session_meta, and null when a
    // transient failure (a lock) means this read says nothing. an empty file or a half-written first line is a
    // writer still going, not a failure
    public static bool? Read(string path, CodexRolloutState state)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)Math.Min(stream.Length, HEAD_MAX_BYTES)];
            var filled = 0;
            int read;
            while (filled < buffer.Length && (read = stream.Read(buffer, filled, buffer.Length - filled)) > 0)
            {
                filled += read;
            }

            var rest = buffer.AsSpan(0, filled);
            var sawCompleteLine = false;
            while (state.Id is null || state.FirstUserText is null)
            {
                var end = rest.IndexOf(NEWLINE);
                // a line with no newline yet is still being written, or was cut by the byte cap
                if (end < 0)
                {
                    break;
                }

                sawCompleteLine = true;
                var line = rest[..end].TrimEnd((byte)'\r');
                if (!line.IsEmpty)
                {
                    CodexLineReader.ReadIdentity(state, line);
                }

                rest = rest[(end + 1)..];
            }

            return sawCompleteLine && state.Id is null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
