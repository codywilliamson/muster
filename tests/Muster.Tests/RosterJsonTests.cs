using System.Text.Json;
using System.Text.Json.Nodes;
using Muster.Sessions;
using Muster.Shared.Json;

namespace Muster.Tests;

// web/mock/roster.json is the wire contract the frontend is built against
public class RosterJsonTests
{
    static string Mock() => File.ReadAllText(RepoFiles.Path("web/mock/roster.json"));

    [Test]
    public async Task The_mock_round_trips_through_the_wire_context_unchanged()
    {
        var roster = JsonSerializer.Deserialize(Mock(), RosterJson.Wire.Roster)!;

        var written = RosterJson.Serialize(roster);

        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(written), JsonNode.Parse(Mock()))).IsTrue();
    }

    [Test]
    public async Task A_roster_serializes_to_the_mock_field_names()
    {
        using var mock = JsonDocument.Parse(Mock());
        var child = new ChildSession("k", "child", SessionState.Working, null, null);
        var roster = new Roster(Sessions.T0, [new SourceStatus(AgentKind.Claude, SourceHealth.Ok, 1, 0)], [Sessions.Make("a", SessionState.NeedsYou) with { Branch = null, Activity = null, Children = [child] }]);

        using var written = JsonDocument.Parse(RosterJson.Serialize(roster));

        await Assert.That(Names(written.RootElement)).IsEquivalentTo(Names(mock.RootElement));
        var session = written.RootElement.GetProperty("sessions")[0];
        await Assert.That(Names(session)).IsEquivalentTo(Names(mock.RootElement.GetProperty("sessions")[0]));
        await Assert.That(session.GetProperty("branch").ValueKind).IsEqualTo(JsonValueKind.Null);
        var mockChild = mock.RootElement.GetProperty("sessions")[0].GetProperty("children")[0];
        var writtenChild = session.GetProperty("children")[0];
        await Assert.That(Names(writtenChild)).IsEquivalentTo(Names(mockChild));
        await Assert.That(writtenChild.GetProperty("state").GetString()).IsEqualTo("working");
        await Assert.That(writtenChild.GetProperty("started_at").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task Resume_command_sits_right_after_entrypoint_and_sources_before_sessions()
    {
        var roster = new Roster(Sessions.T0, [new SourceStatus(AgentKind.Cursor, SourceHealth.Absent, 0, 0)], [Sessions.Make("abc", agent: AgentKind.Codex)]);

        var written = RosterJson.Serialize(roster);

        await Assert.That(written).Contains("""
            "entrypoint":"cli","resume_command":"codex resume abc","stale":false,"pulse":[
            """.Trim());
        await Assert.That(written).StartsWith("""
            {"generated_at":"2026-12-09T15:00:00Z","sources":[{"agent":"cursor","status":"absent","sessions":0,"skipped":0}],"sessions":[{"id":"abc"
            """.Trim());
    }

    [Test]
    public async Task A_stale_session_writes_stale_true_after_resume_command()
    {
        var roster = new Roster(Sessions.T0, [], [Sessions.Make("abc", SessionState.Idle, agent: AgentKind.Grok) with { Stale = true }]);

        await Assert.That(RosterJson.Serialize(roster)).Contains("""
            "resume_command":"grok --resume abc","stale":true,"pulse":[
            """.Trim());
    }

    [Test]
    public async Task A_degraded_source_writes_its_status_and_skipped_count()
    {
        var roster = new Roster(Sessions.T0, [new SourceStatus(AgentKind.Codex, SourceHealth.Degraded, 4, 2)], []);

        await Assert.That(RosterJson.Serialize(roster)).Contains("""
            "sources":[{"agent":"codex","status":"degraded","sessions":4,"skipped":2}]
            """.Trim());
    }

    [Test]
    public async Task The_mock_trail_survives_the_round_trip_step_for_step_and_stays_the_last_field()
    {
        using var mock = JsonDocument.Parse(Mock());
        var roster = JsonSerializer.Deserialize(Mock(), RosterJson.Wire.Roster)!;

        using var written = JsonDocument.Parse(RosterJson.Serialize(roster));

        var steps = 0;
        foreach (var (mockSession, session) in mock.RootElement.GetProperty("sessions").EnumerateArray().Zip(written.RootElement.GetProperty("sessions").EnumerateArray()))
        {
            await Assert.That(Names(session)).IsEquivalentTo(Names(mockSession), TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(Names(session)[^2..]).IsEquivalentTo(["children", "trail"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(SameArray(session.GetProperty("trail"), mockSession.GetProperty("trail"))).IsTrue();
            steps += session.GetProperty("trail").GetArrayLength();
        }

        await Assert.That(steps).IsGreaterThan(0);
        await Assert.That(roster.Sessions.All(s => s.Trail.Count <= ActivityTrail.MAX_STEPS)).IsTrue();
        await Assert.That(roster.Sessions.All(s => s.Trail.SequenceEqual(s.Trail.OrderBy(step => step.At)))).IsTrue();
    }

    [Test]
    public async Task A_trail_serializes_oldest_first_as_at_and_text()
    {
        TrailStep[] trail = [new(Sessions.T0.AddMinutes(-2), "Read: a.cs"), new(Sessions.T0.AddMinutes(-1), "Bash: dotnet test")];
        var roster = new Roster(Sessions.T0, [], [Sessions.Make("a") with { Trail = trail }, Sessions.Make("b")]);

        var written = RosterJson.Serialize(roster);

        await Assert.That(written).Contains("""
            "children":[],"trail":[{"at":"2026-12-09T14:58:00Z","text":"Read: a.cs"},{"at":"2026-12-09T14:59:00Z","text":"Bash: dotnet test"}]}
            """.Trim());
        await Assert.That(written).EndsWith("""
            "children":[],"trail":[]}]}
            """.Trim());
    }

    [Test]
    public async Task The_mock_lists_every_agent_as_a_source_in_enum_order()
    {
        var roster = JsonSerializer.Deserialize(Mock(), RosterJson.Wire.Roster)!;

        await Assert.That(roster.Sources.Select(s => s.Agent)).IsEquivalentTo(Enum.GetValues<AgentKind>(), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        foreach (var source in roster.Sources)
        {
            await Assert.That(source.Sessions).IsEqualTo(roster.Sessions.Count(s => s.Agent == source.Agent));
        }
    }

    [Test]
    public async Task Every_mock_session_carries_a_children_array()
    {
        using var mock = JsonDocument.Parse(Mock());

        foreach (var session in mock.RootElement.GetProperty("sessions").EnumerateArray())
        {
            await Assert.That(session.GetProperty("children").ValueKind).IsEqualTo(JsonValueKind.Array);
        }
    }

    [Test]
    public async Task Enums_are_snake_strings_and_times_are_utc_seconds()
    {
        var since = new DateTimeOffset(2026, 12, 9, 10, 4, 5, 678, TimeSpan.FromHours(-5));
        var roster = new Roster(Sessions.T0, [], [Sessions.Make("a", SessionState.NeedsYou, agent: AgentKind.Codex) with { StateSince = since }]);

        var session = JsonDocument.Parse(RosterJson.Serialize(roster)).RootElement.GetProperty("sessions")[0];

        await Assert.That(session.GetProperty("state").GetString()).IsEqualTo("needs_you");
        await Assert.That(session.GetProperty("agent").GetString()).IsEqualTo("codex");
        await Assert.That(session.GetProperty("state_since").GetString()).IsEqualTo("2026-12-09T15:04:05Z");
    }

    [Test]
    public async Task Paths_keep_their_backslashes_readable()
    {
        var roster = new Roster(Sessions.T0, [], [Sessions.Make("a") with { Cwd = @"C:\src\it's here" }]);

        await Assert.That(RosterJson.Serialize(roster)).Contains("""
            "cwd":"C:\\src\\it's here"
            """);
    }

    // arrays compare in order
    static bool SameArray(JsonElement a, JsonElement b) => JsonNode.DeepEquals(JsonNode.Parse(a.GetRawText()), JsonNode.Parse(b.GetRawText()));

    static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name)];
}
