namespace Muster.Sessions;

// the last few activity lines of one session, oldest first. sources feed it as they read
public sealed class ActivityTrail
{
    public const int MAX_STEPS = 8;

    readonly List<TrailStep> _steps = [];

    public IReadOnlyList<TrailStep> Steps => [.. _steps];

    // text went through DisplayText already. a repeat of the newest step only moves its time
    public void Add(DateTimeOffset at, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        if (_steps.Count > 0 && _steps[^1].Text == text)
        {
            _steps[^1] = new TrailStep(at, text);
            return;
        }
        if (_steps.Count == MAX_STEPS)
        {
            _steps.RemoveAt(0);
        }
        _steps.Add(new TrailStep(at, text));
    }

    public void Clear() => _steps.Clear();
}
