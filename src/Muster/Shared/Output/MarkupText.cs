namespace Muster.Shared.Output;

public static class MarkupText
{
    // in XenoAtom markup `[` and `]` are doubled, so user text goes through this before it is embedded
    public static string Escape(string text) =>
        text.Replace("[", "[[", StringComparison.Ordinal).Replace("]", "]]", StringComparison.Ordinal);
}
