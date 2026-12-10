using Muster.Sessions;

namespace Muster.Tests;

public class DisplayTextTests
{
    // a title or activity may reach a terminal, so it must never carry a byte that steers one
    public static bool IsSafe(string text) =>
        !text.Any(c => char.IsControl(c) || c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));

    [Test]
    [Arguments("\u001b[31mred\u001b[0m text", "[31mred[0m text")]
    [Arguments("bell\u0007 and nul\u0000 gone", "bell and nul gone")]
    [Arguments("c1\u009b31m csi", "c131m csi")]
    [Arguments("\u202Eevil\u202C name \u2066x\u2069", "evil name x")]
    [Arguments("  tabs\tand\r\nnewlines\u0085here  ", "tabs and newlines here")]
    [Arguments("", "")]
    public async Task Control_and_bidi_characters_are_stripped(string input, string expected)
    {
        var cleaned = DisplayText.Clean(input, 100);

        await Assert.That(cleaned).IsEqualTo(expected);
        await Assert.That(IsSafe(cleaned)).IsTrue();
    }

    [Test]
    public async Task Null_is_empty()
    {
        await Assert.That(DisplayText.Clean(null, 10)).IsEqualTo("");
        await Assert.That(DisplayText.Title(null)).IsEqualTo("");
    }

    [Test]
    public async Task Clean_cuts_to_the_exact_limit_with_an_ellipsis()
    {
        var cleaned = DisplayText.Clean(new string('a', 50), 20);

        await Assert.That(cleaned).IsEqualTo(new string('a', 17) + "...");
    }

    [Test]
    public async Task Title_cuts_on_a_word_boundary()
    {
        var title = DisplayText.Title(string.Join(' ', Enumerable.Repeat("word", 30)));

        await Assert.That(title.Length).IsLessThanOrEqualTo(DisplayText.TITLE_MAX_LENGTH);
        await Assert.That(title).EndsWith("word...");
    }

    [Test]
    public async Task Cut_never_splits_a_surrogate_pair()
    {
        var cleaned = DisplayText.Clean(new string('a', 16) + "\U0001F600\U0001F600\U0001F600", 20);

        await Assert.That(cleaned).IsEqualTo(new string('a', 16) + "...");
    }
}
