namespace Muster.Sessions;

// one session's children as they go on the wire: active ones first, then the most recently written,
// cut to MAX_CHILDREN so a session with hundreds of finished subagents stays small
public sealed record ChildList(IReadOnlyList<ChildSession> Children, int Working)
{
    public const int MAX_CHILDREN = 24;

    public static readonly ChildList Empty = new([], 0);

    // recency is when the child last wrote anything. Working counts every working child, also ones past the cap
    public static ChildList From(IEnumerable<(ChildSession Child, DateTimeOffset Recency)> candidates)
    {
        var all = candidates.ToList();
        if (all.Count == 0)
        {
            return Empty;
        }

        var children = all
            .OrderBy(c => c.Child.State == SessionState.Idle ? 1 : 0)
            .ThenByDescending(c => c.Recency)
            .ThenBy(c => c.Child.Id, StringComparer.Ordinal)
            .Take(MAX_CHILDREN)
            .Select(c => c.Child)
            .ToList();
        return new ChildList(children, all.Count(c => c.Child.State == SessionState.Working));
    }
}
