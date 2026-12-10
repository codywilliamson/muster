namespace Muster.Sessions.Claude;

// an Agent or Task tool_use in the parent transcript
public sealed record SubagentCall(string ToolUseId, string? Description);
