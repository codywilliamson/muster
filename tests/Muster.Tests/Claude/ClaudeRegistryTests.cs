using Muster.Sessions;

namespace Muster.Tests.Claude;

public class ClaudeRegistryTests
{
    [Test]
    [Arguments("busy", SessionState.Working)]
    [Arguments("shell", SessionState.Working)]
    [Arguments("waiting", SessionState.NeedsYou)]
    [Arguments("idle", SessionState.Idle)]
    [Arguments("some-future-status", SessionState.Idle)]
    public async Task Status_maps_to_state(string status, SessionState expected)
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, status);

        var session = fx.ScanOne();

        await Assert.That(session.State).IsEqualTo(expected);
        await Assert.That(session.Pid).IsEqualTo(100);
        await Assert.That(session.Stale).IsFalse();
        await Assert.That(session.Agent).IsEqualTo(AgentKind.Claude);
        await Assert.That(session.Entrypoint).IsEqualTo("cli");
        await Assert.That(session.Project).IsEqualTo("demo-app");
        await Assert.That(session.StateSince).IsEqualTo(ClaudeFixture.Now.AddSeconds(-30));
    }

    [Test]
    public async Task Dead_pid_is_filtered()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy", alive: false);
        fx.Registry(101, "idle", sessionId: "11111111-aaaa-bbbb-cccc-000000000002");

        var sessions = fx.Source().Scan(ClaudeFixture.Now).Sessions;

        await Assert.That(sessions.Count).IsEqualTo(1);
        await Assert.That(sessions[0].Pid).IsEqualTo(101);
    }

    [Test]
    public async Task Probe_is_given_the_registry_start_time()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");

        fx.ScanOne();

        await Assert.That(fx.ProbedStarts[100]).IsEqualTo(ClaudeFixture.Now.AddHours(-1));
    }

    [Test]
    public async Task Broken_registry_file_drops_only_that_session()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        using var other = new ClaudeFixture();
        File.WriteAllText(Path.Combine(fx.Root, "sessions", "101.json"), "{\"pid\":101,\"sessionId\":\"x");
        File.WriteAllText(Path.Combine(fx.Root, "sessions", "102.json"), "not json at all");
        File.WriteAllText(Path.Combine(fx.Root, "sessions", "103.json"), "{\"pid\":103}");
        fx.AlivePids.UnionWith([101, 102, 103]);

        var sessions = fx.Source().Scan(ClaudeFixture.Now).Sessions;

        await Assert.That(sessions.Count).IsEqualTo(1);
        await Assert.That(sessions[0].Pid).IsEqualTo(100);
    }

    [Test]
    public async Task Registry_change_is_picked_up_on_the_next_scan()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().State).IsEqualTo(SessionState.Working);

        // a longer value changes the length, so the change shows even when the mtime tick is the same
        fx.Registry(100, "waiting");

        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().State).IsEqualTo(SessionState.NeedsYou);
    }

    [Test]
    public async Task Removed_registry_file_removes_the_session()
    {
        using var fx = new ClaudeFixture();
        var path = fx.Registry(100, "busy");
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Count).IsEqualTo(1);

        File.Delete(path);

        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Missing_sessions_folder_gives_no_sessions()
    {
        using var fx = new ClaudeFixture();

        await Assert.That(fx.Source().Scan(ClaudeFixture.Now).Sessions.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Session_without_a_transcript_still_shows()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy", name: "Fix the thing");

        var session = fx.ScanOne();

        await Assert.That(session.Title).IsEqualTo("Fix the thing");
        await Assert.That(session.Model).IsNull();
        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.Pulse.Sum()).IsEqualTo(0);
    }
}
