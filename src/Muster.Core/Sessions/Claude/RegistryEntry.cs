namespace Muster.Sessions.Claude;

// one sessions/<pid>.json file, reduced to the fields muster uses
public sealed record RegistryEntry(
    int Pid,
    string SessionId,
    string Cwd,
    string? Name,
    string? Status,
    string? Entrypoint,
    DateTimeOffset? StartedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? StatusUpdatedAt);
