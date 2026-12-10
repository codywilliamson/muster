namespace Muster.Sessions;

// a subagent or child thread under a top-level session. nesting is one level: grandchildren are flattened in.
// Title and Activity went through DisplayText. Activity is null unless the child is working
public sealed record ChildSession(string Id, string Title, SessionState State, string? Activity, DateTimeOffset? StartedAt);
