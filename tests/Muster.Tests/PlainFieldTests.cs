using Muster.Shared.Output;

namespace Muster.Tests;

public class PlainFieldTests
{
    [Test]
    [Arguments("relay", "relay")]
    [Arguments("fix/relay-reconnect", "fix/relay-reconnect")]
    [Arguments("My Project", "\"My Project\"")]
    [Arguments("", "\"\"")]
    [Arguments("-", "\"-\"")]
    [Arguments("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [Arguments(@"C:\src", @"""C:\\src""")]
    [Arguments("two\nlines\tand\ra bell\u0007", @"""two\nlines\tand\ra bell\u0007""")]
    [Arguments("café", "café")]
    public async Task Quotes_only_what_would_break_the_field_layout(string value, string expected)
    {
        await Assert.That(PlainField.Format(value)).IsEqualTo(expected);
    }

    [Test]
    public async Task Missing_values_are_a_bare_dash()
    {
        await Assert.That(PlainField.Format(null)).IsEqualTo("-");
    }

    [Test]
    public async Task A_session_line_keeps_seven_fields_with_spaces_in_the_project()
    {
        var session = Sessions.Make("s1", project: "My Project") with { Activity = "Bash: dotnet test", Branch = null };

        var line = SessionLines.Session(session, Sessions.T0);

        await Assert.That(line).IsEqualTo("session working claude \"My Project\" - 1m \"Bash: dotnet test\"");
    }
}
