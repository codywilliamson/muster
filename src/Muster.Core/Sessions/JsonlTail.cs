using System.Buffers;

namespace Muster.Sessions;

// follows one append-only jsonl file. each ReadNew hands back the complete lines added since the last call
public sealed class JsonlTail(string path, long maxInitialBytes = JsonlTail.DEFAULT_MAX_INITIAL_BYTES)
{
    public const long DEFAULT_MAX_INITIAL_BYTES = 4 * 1024 * 1024;
    // a line longer than this is dropped and reading resumes after its newline
    public const int MAX_LINE_BYTES = 64 * 1024 * 1024;
    const byte NEWLINE = (byte)'\n';
    const byte CARRIAGE_RETURN = (byte)'\r';
    const int READ_BUFFER_BYTES = 64 * 1024;
    // a buffer grown past this by one huge line is let go once the line is done
    const int RETAINED_PARTIAL_BYTES = 1024 * 1024;

    long _offset = -1;
    ArrayBufferWriter<byte> _partial = new();
    // inside a line that went over MAX_LINE_BYTES, dropping bytes until its newline
    bool _dropping;

    public string Path { get; } = path;

    // returns how many lines were delivered. a missing or locked file delivers none and is retried next call
    public int ReadNew(Action<ReadOnlySpan<byte>> onLine)
    {
        try
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var skipFirstLine = false;
            if (_offset < 0)
            {
                // first read of a big file starts near the end and drops the line it landed inside
                _offset = Math.Max(0, stream.Length - maxInitialBytes);
                skipFirstLine = _offset > 0;
            }
            else if (stream.Length < _offset)
            {
                // truncated or replaced, start over
                _offset = 0;
                ResetPartial();
            }

            if (stream.Length == _offset)
            {
                return 0;
            }

            stream.Seek(_offset, SeekOrigin.Begin);
            var delivered = 0;
            var buffer = new byte[READ_BUFFER_BYTES];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                _offset += read;
                var chunk = buffer.AsSpan(0, read);
                while (true)
                {
                    var end = chunk.IndexOf(NEWLINE);
                    if (end < 0)
                    {
                        Append(chunk);
                        break;
                    }

                    var segment = chunk[..end];
                    chunk = chunk[(end + 1)..];
                    // a line wholly inside this chunk is handed over without a copy
                    var whole = _partial.WrittenCount == 0 && !_dropping;
                    var keep = whole || Append(segment);
                    if (keep && !skipFirstLine)
                    {
                        var line = (whole ? segment : _partial.WrittenSpan).TrimEnd(CARRIAGE_RETURN);
                        if (!line.IsEmpty)
                        {
                            onLine(line);
                            delivered++;
                        }
                    }

                    skipFirstLine = false;
                    ResetPartial();
                }
            }

            return delivered;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // adds bytes to the current line, or starts dropping it once it passes the cap. false while dropping
    bool Append(ReadOnlySpan<byte> bytes)
    {
        if (_dropping)
        {
            return false;
        }

        if (_partial.WrittenCount + bytes.Length > MAX_LINE_BYTES)
        {
            _dropping = true;
            _partial = new ArrayBufferWriter<byte>();
            return false;
        }

        _partial.Write(bytes);
        return true;
    }

    void ResetPartial()
    {
        _dropping = false;
        if (_partial.Capacity > RETAINED_PARTIAL_BYTES)
        {
            _partial = new ArrayBufferWriter<byte>();
        }
        else
        {
            _partial.ResetWrittenCount();
        }
    }
}
