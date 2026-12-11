using System.Globalization;
using System.Text;

namespace Muster.Features.List;

// one free-text field of a plain line. bare when it can't be mistaken for more than one field,
// otherwise double-quoted with backslash escapes like a json string. a missing value is a bare -
public static class PlainField
{
    const string NONE = "-";

    public static string Format(string? value)
    {
        if (value is null)
        {
            return NONE;
        }

        return NeedsQuotes(value) ? Quote(value) : value;
    }

    static bool NeedsQuotes(string value) =>
        value.Length == 0 || value == NONE || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\\');

    static string Quote(string value)
    {
        var quoted = new StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ when char.IsControl(c) => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }
        return quoted.Append('"').ToString();
    }
}
