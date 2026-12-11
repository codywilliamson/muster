namespace Muster.Sessions;

// one scan of one source. Skipped counts files it could stat but not read, never lines
public sealed record ScanResult(IReadOnlyList<SessionSnapshot> Sessions, int Skipped);
