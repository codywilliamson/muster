using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravityFieldTests
{
    [Test]
    [Arguments("""["file:///c:/work/demo-app"]""", @"C:\work\demo-app", "demo-app")]
    [Arguments("""["file:///c%3A/work/my%20app"]""", @"C:\work\my app", "my app")]
    [Arguments("""["file:///home/dev/demo-app/"]""", "/home/dev/demo-app/", "demo-app")]
    [Arguments("""["file:///work/first","file:///work/second"]""", "/work/first", "first")]
    [Arguments("""["https://example.test/x","file:///work/local"]""", "/work/local", "local")]
    [Arguments("""["file://server/share/x"]""", "", "antigravity")]
    [Arguments("[]", "", "antigravity")]
    [Arguments("", "", "antigravity")]
    [Arguments("not json", "", "antigravity")]
    [Arguments("""{"a":1}""", "", "antigravity")]
    public async Task Workspace_uri_becomes_cwd_and_project(string workspaces, string cwd, string project)
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(60), workspaces: workspaces);

        var session = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single();

        await Assert.That(session.Cwd).IsEqualTo(cwd);
        await Assert.That(session.Project).IsEqualTo(project);
    }

    [Test]
    [Arguments("Fix the flaky test", "Fix the flaky test", "", "Fix the flaky test")]
    [Arguments("", "add a\nhealth   check", "", "add a health check")]
    [Arguments("", "", "research", "research")]
    [Arguments("", "", "", "")]
    public async Task Title_falls_back_from_title_to_preview_to_agent_name(string title, string preview, string agent, string expected)
    {
        await Assert.That(AntigravityTitle.Pick(title, preview, agent)).IsEqualTo(expected);
    }

    [Test]
    public async Task Title_carries_no_terminal_control_characters()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(60), title: "\u001b[2Jwipe \u202Eevil\u0000");

        var session = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single();

        await Assert.That(session.Title).IsEqualTo("[2Jwipe evil");
    }

    [Test]
    public async Task Long_preview_is_cut_on_a_word_with_an_ellipsis()
    {
        var preview = string.Join(' ', Enumerable.Repeat("word", 30));

        var title = AntigravityTitle.Pick("", preview, "");

        await Assert.That(title.Length).IsLessThanOrEqualTo(60);
        await Assert.That(title).EndsWith("word...");
    }
}
