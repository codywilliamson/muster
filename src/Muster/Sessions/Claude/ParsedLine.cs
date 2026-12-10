namespace Muster.Sessions.Claude;

// what one transcript line says, before it is folded into TranscriptState. only fields muster reads
public sealed class ParsedLine
{
    public string? Type { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
    public bool IsSidechain { get; set; }
    public bool IsMeta { get; set; }
    public string? GitBranch { get; set; }
    // the line carried a gitBranch field at all, even an empty one
    public bool HasGitBranch { get; set; }
    public string? CustomTitle { get; set; }
    public string? LastPrompt { get; set; }
    public string? Model { get; set; }
    public long? ContextTokens { get; set; }
    // assistant: the newest text block. user: the text of the prompt
    public string? Text { get; set; }
    // "Bash: dotnet test", set when the line holds a tool_use
    public string? ToolActivity { get; set; }
    public List<SubagentCall> SubagentCalls { get; } = [];
    public List<string> ToolResultIds { get; } = [];
}
