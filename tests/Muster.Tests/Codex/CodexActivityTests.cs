using Muster.Sessions;
using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexActivityTests
{
    static string? ActivityOf(Action<RolloutFile> write)
    {
        using var dir = TempDir.Create();
        var file = new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(200));
        write(file);
        file.Touch(Ago(10));
        return new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single().Activity;
    }

    [Test]
    public async Task Shell_array_shows_the_script_after_the_flag()
    {
        var activity = ActivityOf(f => f.FunctionCall(Ago(20), "shell", """{"command":["pwsh","-Command","dotnet test"]}"""));

        await Assert.That(activity).IsEqualTo("shell: dotnet test");
    }

    [Test]
    public async Task Plain_command_string_is_used_as_is()
    {
        var activity = ActivityOf(f => f.FunctionCall(Ago(20), "exec_command", """{"cmd":"git status --short"}"""));

        await Assert.That(activity).IsEqualTo("exec_command: git status --short");
    }

    [Test]
    public async Task Call_without_a_known_argument_shows_just_the_name()
    {
        var activity = ActivityOf(f => f.FunctionCall(Ago(20), "update_plan", """{"plan":[{"step":"x"}]}"""));

        await Assert.That(activity).IsEqualTo("update_plan");
    }

    [Test]
    public async Task Custom_exec_call_pulls_the_cmd_out_of_the_script()
    {
        var activity = ActivityOf(f => f.CustomCall(Ago(20), "exec", """text(await tools.exec_command({cmd:"rg -n \"retry\" src", workdir:"/w"}));"""));

        await Assert.That(activity).IsEqualTo("exec: rg -n \"retry\" src");
    }

    [Test]
    public async Task Patch_call_shows_the_touched_file()
    {
        var activity = ActivityOf(f => f.CustomCall(Ago(20), "apply_patch", "*** Begin Patch\n*** Update File: src/Upload.cs\n@@\n-a\n+b\n*** End Patch"));

        await Assert.That(activity).IsEqualTo("apply_patch: Update File: src/Upload.cs");
    }

    [Test]
    public async Task Long_activity_is_cut_to_the_limit_on_one_line()
    {
        var activity = ActivityOf(f => f.FunctionCall(Ago(20), "shell", $$"""{"command":["bash","-lc","{{new string('a', 200)}}\nsecond line"]}"""));

        await Assert.That(activity!.Length).IsEqualTo(SessionSnapshot.ACTIVITY_MAX_LENGTH);
        await Assert.That(activity).EndsWith("...");
        await Assert.That(activity).DoesNotContain("\n");
    }

    [Test]
    public async Task Newest_of_tool_call_and_agent_message_wins()
    {
        var activity = ActivityOf(f => f
            .FunctionCall(Ago(40), "shell", """{"command":["ls"]}""")
            .AssistantMessage(Ago(30), "Looking at the\nupload client now."));

        await Assert.That(activity).IsEqualTo("Looking at the upload client now.");
    }

    [Test]
    public async Task Reasoning_and_user_messages_do_not_change_activity()
    {
        var activity = ActivityOf(f => f
            .FunctionCall(Ago(40), "shell", """{"command":["ls"]}""")
            .Reasoning(Ago(30))
            .UserMessage(Ago(20), "keep going"));

        await Assert.That(activity).IsEqualTo("shell: ls");
    }

    [Test]
    public async Task Idle_session_with_no_closing_message_has_no_activity()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(200)).TaskComplete(Ago(100)).Touch(Ago(100));

        await Assert.That(new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single().Activity).IsNull();
    }
}
