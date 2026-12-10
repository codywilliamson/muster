namespace Muster.Sessions.Codex;

// the tail may start deep into a big file, so line 1 (session_meta) and the first prompt get their own bounded read
static class CodexRolloutHead
{
    const int HEAD_MAX_BYTES = 1024 * 1024;
    const byte NEWLINE = (byte)'\n';

    public static void Read(string path, CodexRolloutState state)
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
            while (state.Id is null || state.FirstUserText is null)
            {
                var end = rest.IndexOf(NEWLINE);
                // a line with no newline yet is still being written, or was cut by the byte cap
                if (end < 0)
                {
                    break;
                }

                var line = rest[..end].TrimEnd((byte)'\r');
                if (!line.IsEmpty)
                {
                    CodexLineReader.ReadIdentity(state, line);
                }

                rest = rest[(end + 1)..];
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
