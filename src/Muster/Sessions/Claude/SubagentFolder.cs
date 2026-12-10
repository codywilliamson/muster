namespace Muster.Sessions.Claude;

// a live session's subagents, from projects/<slug>/<session>/subagents/agent-<id>.meta.json and .jsonl.
// one bounded listing per scan; grandchildren (spawnDepth 2) sit in the same folder, so they are flat already.
// the workflows/ subfolder is not read
public sealed class SubagentFolder
{
    const string SUBAGENTS_FOLDER = "subagents";
    const string FILE_PREFIX = "agent-";
    const string META_SUFFIX = ".meta.json";
    const string TRANSCRIPT_SUFFIX = ".jsonl";
    // about 3 files per subagent, so this covers several hundred
    const int MAX_LISTED_FILES = 2000;

    readonly Dictionary<string, SubagentTracker> _trackers = new(StringComparer.Ordinal);

    // pending: the parent's open Agent/Task calls, only passed while the parent isn't idle
    public ChildList Scan(string? parentTranscript, IReadOnlyDictionary<string, string?> pending, DateTimeOffset now)
    {
        var files = List(parentTranscript);
        var candidates = new List<(ChildSession Child, DateTimeOffset Recency)>();
        var claimedCalls = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, (meta, transcript)) in files)
        {
            if (!_trackers.TryGetValue(id, out var tracker))
            {
                _trackers[id] = tracker = new SubagentTracker(meta.FullName, Path.Combine(meta.DirectoryName!, FILE_PREFIX + id + TRANSCRIPT_SUFFIX));
            }

            tracker.Refresh(meta, transcript);
            if (tracker.Meta is not { } parsed)
            {
                continue;
            }

            var callOpen = parsed.ToolUseId is { } call && pending.ContainsKey(call);
            if (parsed.ToolUseId is { } claimed)
            {
                claimedCalls.Add(claimed);
            }

            var state = SubagentState.Of(parsed, tracker.WrittenAt, callOpen, now);
            candidates.Add((new ChildSession(id, DisplayText.Title(parsed.Description ?? parsed.AgentType), state, null, null), tracker.WrittenAt));
        }

        foreach (var gone in _trackers.Keys.Where(id => !files.ContainsKey(id)).ToList())
        {
            _trackers.Remove(gone);
        }

        // an open call with no files yet: just launched, or a claude version without the subagents folder
        foreach (var (call, description) in pending)
        {
            if (!claimedCalls.Contains(call))
            {
                candidates.Add((new ChildSession(call, DisplayText.Title(description), SessionState.Working, null, null), now));
            }
        }

        var list = ChildList.From(candidates);
        return list with { Children = [.. list.Children.Select(child => Enrich(child, files))] };
    }

    // start time and activity cost a file read each, so only children that made the cut get them
    ChildSession Enrich(ChildSession child, Dictionary<string, (FileInfo Meta, FileInfo? Transcript)> files)
    {
        if (!_trackers.TryGetValue(child.Id, out var tracker))
        {
            return child;
        }

        tracker.ReadStart();
        if (child.State != SessionState.Working)
        {
            return child with { StartedAt = tracker.StartedAt };
        }

        tracker.FollowActivity(files[child.Id].Transcript);
        return child with { StartedAt = tracker.StartedAt, Activity = tracker.Activity };
    }

    // agent id -> its meta and transcript. a subagent without a meta file isn't listed
    static Dictionary<string, (FileInfo Meta, FileInfo? Transcript)> List(string? parentTranscript)
    {
        var metas = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        var transcripts = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        if (parentTranscript is not null)
        {
            try
            {
                var folder = new DirectoryInfo(Path.Combine(Path.ChangeExtension(parentTranscript, null), SUBAGENTS_FOLDER));
                if (folder.Exists)
                {
                    foreach (var file in folder.EnumerateFiles(FILE_PREFIX + "*").Take(MAX_LISTED_FILES))
                    {
                        Sort(file, metas, transcripts);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return metas.ToDictionary(m => m.Key, m => (m.Value, transcripts.GetValueOrDefault(m.Key)), StringComparer.Ordinal);
    }

    static void Sort(FileInfo file, Dictionary<string, FileInfo> metas, Dictionary<string, FileInfo> transcripts)
    {
        var name = file.Name;
        if (name.EndsWith(META_SUFFIX, StringComparison.Ordinal))
        {
            metas[name[FILE_PREFIX.Length..^META_SUFFIX.Length]] = file;
        }
        else if (name.EndsWith(TRANSCRIPT_SUFFIX, StringComparison.Ordinal))
        {
            transcripts[name[FILE_PREFIX.Length..^TRANSCRIPT_SUFFIX.Length]] = file;
        }
    }
}
