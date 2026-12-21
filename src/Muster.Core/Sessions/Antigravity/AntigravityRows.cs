namespace Muster.Sessions.Antigravity;

// what one read of conversation_summaries found: the listed rows and how many were dropped as unreadable
sealed record AntigravityRows(List<AntigravitySummary> Rows, int Skipped)
{
    public static readonly AntigravityRows Empty = new([], 0);
}
