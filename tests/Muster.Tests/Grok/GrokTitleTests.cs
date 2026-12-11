using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokTitleTests
{
    static GrokSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Generated_title_wins()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300), title: "Fix the flaky test", sessionSummary: "older summary")
            .UserMessage(Ago(100), "first prompt").Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Title).IsEqualTo("Fix the flaky test");
    }

    [Test]
    public async Task Session_summary_is_used_without_a_generated_title()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300), title: null, sessionSummary: "Refactor the parser").Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Title).IsEqualTo("Refactor the parser");
    }

    [Test]
    public async Task First_real_prompt_is_the_fallback_and_injected_blocks_are_skipped()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300), title: null)
            .UserMessage(Ago(120), "<system-reminder>ignore me</system-reminder>")
            .UserMessage(Ago(100), "  add a\nlogin page  ")
            .Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Title).IsEqualTo("add a login page");
    }

    [Test]
    public async Task Long_titles_and_control_characters_are_cleaned()
    {
        using var dir = TempDir.Create();
        var title = "Make\u001b[31m the dashboard " + string.Join(' ', Enumerable.Repeat("much", 30));
        new GrokSessionDir(dir, "s1").Summary(Ago(300), title: title).Touch(Ago(30));

        var shown = Source(dir).Scan(NOW).Sessions.Single().Title;

        await Assert.That(shown.Length).IsLessThanOrEqualTo(60);
        await Assert.That(shown).StartsWith("Make[31m the dashboard much");
        await Assert.That(shown).EndsWith("...");
    }

    [Test]
    public async Task Activity_is_one_line_and_capped()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(60), "go")
            .AgentMessage(Ago(30), "line one\nline two " + new string('x', 200))
            .Touch(Ago(30));

        var activity = Source(dir).Scan(NOW).Sessions.Single().Activity!;

        await Assert.That(activity.Length).IsEqualTo(80);
        await Assert.That(activity).StartsWith("line one line two");
        await Assert.That(activity).EndsWith("...");
    }

    [Test]
    [Arguments("read_file", """{"target_file":"src/app.cs","offset":3}""", "read_file: src/app.cs")]
    [Arguments("search_replace", """{"file_path":"web/main.ts","old_string":"a","new_string":"b"}""", "search_replace: web/main.ts")]
    [Arguments("grep", """{"pattern":"TODO","path":"src"}""", "grep: TODO")]
    [Arguments("list_dir", """{"target_directory":"docs"}""", "list_dir: docs")]
    [Arguments("web_search", """{"query":"tunit docs"}""", "web_search: tunit docs")]
    [Arguments("todo", """{"items":[1,2]}""", "todo")]
    [Arguments("weird", "\"just a string\"", "weird")]
    public async Task Tool_calls_read_as_name_and_main_argument(string name, string rawInput, string expected)
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(60), "go")
            .ToolCall(Ago(30), name, rawInput)
            .Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Activity).IsEqualTo(expected);
    }
}
