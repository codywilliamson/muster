using System.Text;
using Muster.Sessions;

namespace Muster.Tests;

public class JsonlTailTests
{
    const int MEGABYTE = 1024 * 1024;

    static JsonlTail TailOf(string path) => new(path, maxInitialBytes: long.MaxValue);

    static List<string> ReadAll(JsonlTail tail)
    {
        var lines = new List<string>();
        tail.ReadNew(line => lines.Add(Encoding.UTF8.GetString(line)));
        return lines;
    }

    [Test]
    public async Task Ten_megabyte_line_arrives_intact()
    {
        using var dir = TempDir.Create();
        var big = string.Concat(Enumerable.Range(0, 10 * MEGABYTE / 8).Select(i => (i % 10_000_000).ToString("D8")));
        var path = dir.Write("t.jsonl", "first\n" + big + "\nlast\n");

        var lines = ReadAll(TailOf(path));

        await Assert.That(lines.Count).IsEqualTo(3);
        await Assert.That(lines[0]).IsEqualTo("first");
        await Assert.That(lines[1] == big).IsTrue();
        await Assert.That(lines[2]).IsEqualTo("last");
    }

    [Test]
    public async Task Line_over_the_cap_is_skipped_and_the_next_line_still_arrives()
    {
        using var dir = TempDir.Create();
        var path = dir.Write("t.jsonl", "before\n");
        var tail = TailOf(path);
        await Assert.That(ReadAll(tail)).IsEquivalentTo(["before"]);

        // the huge line arrives with no newline yet, then gets finished on a later call
        using (var stream = new FileStream(path, FileMode.Append))
        {
            var block = new byte[MEGABYTE];
            Array.Fill(block, (byte)'x');
            for (var written = 0L; written <= JsonlTail.MAX_LINE_BYTES; written += block.Length)
            {
                stream.Write(block);
            }
        }

        await Assert.That(ReadAll(tail)).IsEmpty();

        File.AppendAllText(path, "xxx\nafter\n");

        await Assert.That(ReadAll(tail)).IsEquivalentTo(["after"]);
    }

    [Test]
    public async Task Partial_line_is_completed_on_a_later_call()
    {
        using var dir = TempDir.Create();
        var path = dir.Write("t.jsonl", "one\n{\"half\":");
        var tail = TailOf(path);

        await Assert.That(ReadAll(tail)).IsEquivalentTo(["one"]);

        File.AppendAllText(path, "true}\r\ntwo\n");

        await Assert.That(ReadAll(tail)).IsEquivalentTo(["{\"half\":true}", "two"]);
    }
}
