using Muster.Features.List;
using Muster.Sessions;

namespace Muster.Tests;

public class ListPlainTests
{
    [Test]
    public async Task A_child_line_has_state_age_title_and_activity()
    {
        var child = new ChildSession("k1", "scan the repo", SessionState.Working, "Grep: todo", Sessions.T0.AddMinutes(-3));

        await Assert.That(ListPlainWriter.ChildLine(child, Sessions.T0)).IsEqualTo("""child working 3m "scan the repo" "Grep: todo" """.TrimEnd());
    }

    [Test]
    public async Task A_child_with_no_start_or_activity_uses_bare_dashes()
    {
        var child = new ChildSession("k1", "", SessionState.Idle, null, null);

        await Assert.That(ListPlainWriter.ChildLine(child, Sessions.T0)).IsEqualTo("""child idle - "" -""");
    }
}
