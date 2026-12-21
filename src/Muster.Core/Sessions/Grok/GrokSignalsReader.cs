namespace Muster.Sessions.Grok;

// signals.json: grok's per-session counters. only the context size and window are used
static class GrokSignalsReader
{
    public static void Read(string path, GrokSessionState state)
    {
        using var doc = GrokJson.ReadObjectFile(path);
        if (doc is null)
        {
            return;
        }

        state.ContextTokens = Positive(GrokJson.Long(doc.RootElement, "contextTokensUsed")) ?? state.ContextTokens;
        state.ContextWindow = Positive(GrokJson.Long(doc.RootElement, "contextWindowTokens")) ?? state.ContextWindow;
    }

    // grok defaults both to 0 before the first turn, which means unknown here
    static long? Positive(long? value) => value > 0 ? value : null;
}
