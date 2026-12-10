namespace Muster.Tests;

// reads server-sent events off a stream: comment lines are skipped, `data:` of each event is returned
sealed class SseReader(Stream stream)
{
    readonly StreamReader _reader = new(stream);

    public async Task<(string Event, string Data)> NextAsync(CancellationToken ct)
    {
        string? name = null;
        string? data = null;
        while (await _reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0)
            {
                if (data is not null)
                {
                    return (name ?? "message", data);
                }
                continue;
            }

            if (line.StartsWith("event: ", StringComparison.Ordinal))
            {
                name = line["event: ".Length..];
            }
            else if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                data = line["data: ".Length..];
            }
        }

        throw new EndOfStreamException("the event stream closed");
    }
}
