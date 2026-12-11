namespace Muster.Sessions.Claude;

// what the transcript says so far, folded line by line. main chain only: sidechain lines are ignored
public sealed class TranscriptState
{
    const string SYNTHETIC_MODEL = "<synthetic>";
    const string USER = "user";
    const string ASSISTANT = "assistant";
    // what git reports outside a repo and on a detached head: not a branch name
    const string DETACHED_HEAD = "HEAD";
    static readonly TimeSpan PulseSpan = TimeSpan.FromMinutes(SessionSnapshot.PULSE_MINUTES);

    readonly List<DateTimeOffset> _eventTimes = [];
    // tool_use id -> the call's description
    readonly Dictionary<string, string?> _pendingSubagents = new(StringComparer.Ordinal);
    readonly ActivityTrail _trail = new();
    string? _customTitle;
    string? _lastPrompt;
    string? _activity;
    bool _activityIsTool;

    public string? Branch { get; private set; }
    public string? Model { get; private set; }
    public long? ContextTokens { get; private set; }
    public DateTimeOffset? LastLineAt { get; private set; }
    // tool_use blocks named Agent/Task still waiting for their tool_result, by tool_use id.
    // a background subagent's call returns at once, so it is never in here
    public IReadOnlyDictionary<string, string?> PendingSubagents => _pendingSubagents;

    public string? CustomTitle => _customTitle;

    // the newest user prompt, raw: the title fallback
    public string? LastPrompt => _lastPrompt;

    // the tool calls read so far, newest last. text stays out: claude narrates before nearly every call and would fill it.
    // history, so a new prompt or an idle turn leaves it alone
    public IReadOnlyList<TrailStep> Trail => _trail.Steps;

    // an idle session only shows text: a tool call left over from a finished turn says nothing useful
    public string? ActivityFor(SessionState state) => state == SessionState.Idle && _activityIsTool ? null : _activity;

    public void Apply(ParsedLine line, DateTimeOffset now)
    {
        if (line.IsSidechain)
        {
            return;
        }

        if (line.Timestamp is { } at)
        {
            if (LastLineAt is null || at > LastLineAt)
            {
                LastLineAt = at;
            }

            if (line.Type is USER or ASSISTANT && now - at < PulseSpan)
            {
                _eventTimes.Add(at);
            }
        }

        if (line.HasGitBranch)
        {
            Branch = string.IsNullOrWhiteSpace(line.GitBranch) || line.GitBranch == DETACHED_HEAD ? null : line.GitBranch;
        }

        switch (line.Type)
        {
            case "custom-title" when !string.IsNullOrWhiteSpace(line.CustomTitle):
                _customTitle = line.CustomTitle;
                break;
            case "last-prompt" when !string.IsNullOrWhiteSpace(line.LastPrompt):
                _lastPrompt = line.LastPrompt;
                break;
            case ASSISTANT:
                ApplyAssistant(line);
                break;
            case USER:
                ApplyUser(line);
                break;
        }
    }

    // transcript events per minute, PULSE_MINUTES buckets oldest first, the last one ending at now
    public IReadOnlyList<int> Pulse(DateTimeOffset now)
    {
        var buckets = new int[SessionSnapshot.PULSE_MINUTES];
        _eventTimes.RemoveAll(at => now - at >= PulseSpan);
        foreach (var at in _eventTimes)
        {
            var minutesAgo = at > now ? 0 : (int)(now - at).TotalMinutes;
            buckets[SessionSnapshot.PULSE_MINUTES - 1 - minutesAgo]++;
        }

        return buckets;
    }

    void ApplyAssistant(ParsedLine line)
    {
        if (line.Model is { Length: > 0 } model && model != SYNTHETIC_MODEL)
        {
            Model = model;
            if (line.ContextTokens is { } tokens)
            {
                ContextTokens = tokens;
            }
        }

        if (line.ToolActivity is not null)
        {
            _activity = line.ToolActivity;
            _activityIsTool = true;
            AddToTrail(line);
        }
        else if (!string.IsNullOrWhiteSpace(line.Text))
        {
            _activity = DisplayText.Clean(line.Text, SessionSnapshot.ACTIVITY_MAX_LENGTH);
            _activityIsTool = false;
        }

        foreach (var call in line.SubagentCalls)
        {
            _pendingSubagents[call.ToolUseId] = call.Description;
        }
    }

    // a call with no timestamp can't be placed, so it is left out
    void AddToTrail(ParsedLine line)
    {
        if (line.Timestamp is not { } at)
        {
            return;
        }

        foreach (var call in line.ToolActivities)
        {
            _trail.Add(at, call);
        }
    }

    void ApplyUser(ParsedLine line)
    {
        foreach (var id in line.ToolResultIds)
        {
            _pendingSubagents.Remove(id);
        }

        var isPrompt = !line.IsMeta && line.ToolResultIds.Count == 0 && !string.IsNullOrWhiteSpace(line.Text);
        if (!isPrompt)
        {
            return;
        }

        // a new prompt starts a new turn: what ran before is done or was interrupted
        _activity = null;
        _activityIsTool = false;
        _pendingSubagents.Clear();
        // harness-injected text such as <command-name> is not what the person asked
        if (!line.Text!.TrimStart().StartsWith('<'))
        {
            _lastPrompt = line.Text;
        }
    }
}
