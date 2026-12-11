using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexTitleTests
{
    static string TitleOf(TempDir dir) => new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single().Title;

    [Test]
    public async Task Index_name_wins()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").UserMessage(Ago(290), "fix the thing").Touch(Ago(30));
        dir.Write("session_index.jsonl", """
            {"id":"other","thread_name":"Not this one","updated_at":"2026-03-10T10:00:00Z"}
            {"id":"s1","thread_name":"Old name","updated_at":"2026-03-10T10:00:00Z"}
            {"id":"s1","thread_name":"Renamed thread","updated_at":"2026-03-10T11:00:00Z"}
            """ + "\n");

        await Assert.That(TitleOf(dir)).IsEqualTo("Renamed thread");
    }

    [Test]
    public async Task Index_that_failed_to_load_is_read_again_without_changing()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").UserMessage(Ago(290), "fix the thing").Touch(Ago(30));
        var index = dir.Write("session_index.jsonl", """{"id":"s1","thread_name":"Named thread"}""" + "\n");
        var source = new CodexSessionSource(dir.Path, WINDOW);

        using (new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(source.Scan(NOW).Sessions.Single().Title).IsEqualTo("fix the thing");
        }

        await Assert.That(source.Scan(NOW).Sessions.Single().Title).IsEqualTo("Named thread");
    }

    [Test]
    public async Task First_real_prompt_skips_injected_blocks()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1")
            .UserMessage(Ago(299), "# AGENTS.md instructions for /work/demo-app\n\nbe nice")
            .UserMessage(Ago(298), "<environment_context>\n  <cwd>/work/demo-app</cwd>\n</environment_context>")
            .UserMessage(Ago(297), "Add a retry to the\nupload   client please")
            .UserMessage(Ago(296), "second prompt is ignored")
            .Touch(Ago(30));

        await Assert.That(TitleOf(dir)).IsEqualTo("Add a retry to the upload client please");
    }

    [Test]
    public async Task Injected_part_inside_a_user_message_is_skipped()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1")
            .Response(Ago(299), """{"type":"message","role":"user","content":[{"type":"input_text","text":"<environment_context>x</environment_context>"},{"type":"input_text","text":"real prompt here"}]}""")
            .Touch(Ago(30));

        await Assert.That(TitleOf(dir)).IsEqualTo("real prompt here");
    }

    [Test]
    public async Task Long_prompt_is_cut_on_a_word_boundary()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").UserMessage(Ago(299), string.Join(' ', Enumerable.Repeat("refactoring", 20))).Touch(Ago(30));

        var title = TitleOf(dir);

        await Assert.That(title.Length).IsLessThanOrEqualTo(60);
        await Assert.That(title).EndsWith("refactoring...");
    }

    [Test]
    public async Task Title_and_activity_carry_no_terminal_control_characters()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").AssistantMessage(Ago(20), "done \u001b[31m\u202Ered").Touch(Ago(30));
        dir.Write("session_index.jsonl", """{"id":"s1","thread_name":"\u001b[1mbold\u001b[0m \u2066name"}""" + "\n");

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Title).IsEqualTo("[1mbold[0m name");
        await Assert.That(DisplayTextTests.IsSafe(session.Activity ?? "")).IsTrue();
    }

    [Test]
    public async Task Title_is_empty_when_nothing_is_known()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(200)).Touch(Ago(30));

        await Assert.That(TitleOf(dir)).IsEqualTo("");
    }

    [Test]
    public async Task Prompt_deep_in_a_big_file_is_found_by_the_head_read()
    {
        using var dir = TempDir.Create();
        var file = new RolloutFile(dir, Ago(300), "s1").UserMessage(Ago(299), "head prompt survives");
        var filler = new string('x', 100_000);
        for (var i = 0; i < 50; i++)
        {
            file.Response(Ago(200), $$"""{"type":"function_call_output","output":"{{filler}}"}""");
        }

        file.TaskStarted(Ago(100)).Touch(Ago(30));

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Title).IsEqualTo("head prompt survives");
        await Assert.That(session.State).IsEqualTo(Muster.Sessions.SessionState.Working);
    }
}
