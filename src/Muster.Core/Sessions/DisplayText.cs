using System.Text;

namespace Muster.Sessions;

// every title and activity goes through here before it can reach a terminal or the dashboard:
// one line, no control or bidi characters, clipped with an ellipsis
static class DisplayText
{
    public const int TITLE_MAX_LENGTH = 60;
    const string ELLIPSIS = "...";
    const char ARABIC_LETTER_MARK = (char)0x061C;
    const char LEFT_TO_RIGHT_MARK = (char)0x200E;
    const char RIGHT_TO_LEFT_MARK = (char)0x200F;
    const char FIRST_EMBEDDING_OVERRIDE = (char)0x202A;
    const char LAST_EMBEDDING_OVERRIDE = (char)0x202E;
    const char FIRST_ISOLATE = (char)0x2066;
    const char LAST_ISOLATE = (char)0x2069;

    // cut hard at maxLength
    public static string Clean(string? text, int maxLength)
    {
        var line = OneLine(text, maxLength);
        return line.Length <= maxLength ? line : Cut(line, maxLength - ELLIPSIS.Length) + ELLIPSIS;
    }

    // cut on the last word that fits in TITLE_MAX_LENGTH
    public static string Title(string? text)
    {
        var line = OneLine(text, TITLE_MAX_LENGTH);
        if (line.Length <= TITLE_MAX_LENGTH)
        {
            return line;
        }

        var cut = Cut(line, TITLE_MAX_LENGTH - ELLIPSIS.Length);
        var lastSpace = cut.LastIndexOf(' ');
        return (lastSpace > 0 ? cut[..lastSpace] : cut) + ELLIPSIS;
    }

    // whitespace runs become one space, controls and bidi marks vanish. stops one past limit, enough to know it was cut
    static string OneLine(string? text, int limit)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var builder = new StringBuilder(Math.Min(text.Length, limit + 1));
        var pendingSpace = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.IsControl(ch) || IsBidiControl(ch))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(ch);
            if (builder.Length > limit)
            {
                break;
            }
        }

        return builder.ToString();
    }

    static bool IsBidiControl(char ch) => ch is ARABIC_LETTER_MARK or LEFT_TO_RIGHT_MARK or RIGHT_TO_LEFT_MARK
        or >= FIRST_EMBEDDING_OVERRIDE and <= LAST_EMBEDDING_OVERRIDE
        or >= FIRST_ISOLATE and <= LAST_ISOLATE;

    // never leaves half a surrogate pair at the end
    static string Cut(string line, int length)
    {
        if (char.IsHighSurrogate(line[length - 1]))
        {
            length--;
        }

        return line[..length].TrimEnd();
    }
}
