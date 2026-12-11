using Muster.Sessions;
using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexScanTests
{
    static CodexSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Missing_codex_directory_gives_an_empty_list()
    {
        using var dir = TempDir.Create();

        await Assert.That(new CodexSessionSource(Path.Combine(dir.Path, "nope"), WINDOW).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Files_outside_the_active_window_are_not_listed()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "fresh").Touch(Ago(60));
        new RolloutFile(dir, Ago(3600), "stale").Touch(Ago(TimeSpan.FromHours(7)));

        var ids = Source(dir).Scan(NOW).Sessions.Select(s => s.Id).ToList();

        await Assert.That(ids).IsEquivalentTo(["fresh"]);
    }

    [Test]
    public async Task Date_folders_older_than_the_window_are_never_opened()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, NOW - TimeSpan.FromDays(20), "ancient").Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Session_started_before_midnight_stays_listed_after_it()
    {
        using var dir = TempDir.Create();
        var beforeMidnight = new DateTimeOffset(2026, 3, 9, 23, 50, 0, TimeSpan.Zero);
        var justAfter = new DateTimeOffset(2026, 3, 10, 0, 5, 0, TimeSpan.Zero);
        new RolloutFile(dir, beforeMidnight, "late").TaskStarted(beforeMidnight.AddMinutes(1)).Touch(justAfter.AddMinutes(-1));
        var source = Source(dir);

        await Assert.That(source.Scan(beforeMidnight.AddMinutes(5)).Sessions.Select(s => s.Id)).IsEquivalentTo(["late"]);

        new RolloutFile(dir, justAfter, "early").Touch(justAfter);
        var ids = source.Scan(justAfter.AddMinutes(1)).Sessions.Select(s => s.Id).ToList();

        await Assert.That(ids).IsEquivalentTo(["early", "late"]);
    }

    [Test]
    [Arguments(14)]
    [Arguments(-12)]
    public async Task Session_is_found_when_the_local_date_differs_from_utc(int offsetHours)
    {
        using var dir = TempDir.Create();
        // started 11:55 utc on the 10th: the 11th in a +14 zone, the 9th in a -12 zone
        new RolloutFile(dir, Ago(300), "s1", localOffset: TimeSpan.FromHours(offsetHours)).Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["s1"]);
    }

    [Test]
    public async Task Rollout_without_a_session_meta_is_dropped()
    {
        using var dir = TempDir.Create();
        dir.Write("sessions/2026/03/10/rollout-2026-03-10T11-00-00-x.jsonl", "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n");

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Garbage_lines_and_a_truncated_tail_drop_only_themselves()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1")
            .Raw("not json at all")
            .Raw("[1,2,3]")
            .Raw("{\"timestamp\":42,\"type\":[],\"payload\":7}")
            .Raw("{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\",\"model_context_window\":\"big\"}}")
            .TurnContext(Ago(100), "model-a")
            .Raw("{\"timestamp\":\"2026-03-10T11:59:50Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_comp", newline: false)
            .Touch(Ago(20));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Model).IsEqualTo("model-a");
        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.ContextWindow).IsNull();
    }

    [Test]
    public async Task Appended_lines_are_picked_up_on_the_next_scan()
    {
        using var dir = TempDir.Create();
        var file = new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(100)).Touch(Ago(100));
        var source = Source(dir);

        await Assert.That(source.Scan(Ago(90)).Sessions.Single().State).IsEqualTo(SessionState.Working);

        file.Raw("{\"timestamp\":\"2026-03-10T11:59:00.000Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_comp", newline: false).Touch(Ago(60));
        await Assert.That(source.Scan(Ago(55)).Sessions.Single().State).IsEqualTo(SessionState.Working);

        file.Raw("lete\",\"last_agent_message\":\"done\"}}").Touch(Ago(50));
        var after = source.Scan(Ago(45)).Sessions.Single();

        await Assert.That(after.State).IsEqualTo(SessionState.Idle);
        await Assert.That(after.Activity).IsEqualTo("done");
    }

    [Test]
    public async Task Untouched_file_gives_the_same_answer_without_rereading()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(100)).FunctionCall(Ago(90), "shell", """{"command":["ls"]}""").Touch(Ago(90));
        var source = Source(dir);

        var first = source.Scan(Ago(80)).Sessions.Single();
        var second = source.Scan(Ago(70)).Sessions.Single();

        await Assert.That(second.Activity).IsEqualTo(first.Activity);
        await Assert.That(second.State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task File_deleted_between_scans_just_disappears()
    {
        using var dir = TempDir.Create();
        var file = new RolloutFile(dir, Ago(300), "s1").Touch(Ago(30));
        new RolloutFile(dir, Ago(300), "s2").Touch(Ago(30));
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Sessions).Count().IsEqualTo(2);

        File.Delete(file.FullPath);

        await Assert.That(source.Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["s2"]);
    }

    [Test]
    public async Task Sessions_are_ordered_newest_activity_first()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(900), "older").Touch(Ago(600));
        new RolloutFile(dir, Ago(900), "newer").Touch(Ago(60));

        await Assert.That(string.Join(",", Source(dir).Scan(NOW).Sessions.Select(s => s.Id))).IsEqualTo("newer,older");
    }
}
