namespace Muster.Sessions.Codex;

static class CodexTitle
{
    // thread name from the index wins, else the first words of the first real prompt, else ""
    public static string Pick(string? indexName, string? firstUserText) =>
        DisplayText.Title(!string.IsNullOrWhiteSpace(indexName) ? indexName : firstUserText);
}
