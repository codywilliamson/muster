namespace Muster.Sessions;

// one thing a session did: a tool call or a short message, as the Activity line read at that moment
public sealed record TrailStep(DateTimeOffset At, string Text);
