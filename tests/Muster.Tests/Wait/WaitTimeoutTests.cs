using Muster.Features.Wait;
using Muster.Shared;

namespace Muster.Tests.Wait;

public class WaitTimeoutTests
{
    [Test]
    [Arguments("30s", 30)]
    [Arguments("1s", 1)]
    [Arguments("10m", 600)]
    [Arguments("2h", 7200)]
    [Arguments("999999h", 3_599_996_400L)]
    public async Task A_number_and_a_unit_parse(string text, long seconds)
    {
        await Assert.That(WaitTimeout.TryParse(text, out var timeout)).IsTrue();
        await Assert.That(timeout).IsEqualTo(TimeSpan.FromSeconds(seconds));
    }

    [Test]
    [Arguments("")]
    [Arguments("s")]
    [Arguments("30")]
    [Arguments("0s")]
    [Arguments("-5s")]
    [Arguments("+5s")]
    [Arguments("1.5h")]
    [Arguments("5 m")]
    [Arguments("5d")]
    [Arguments("5ms")]
    [Arguments("5S")]
    [Arguments("m5")]
    [Arguments("1234567s")]
    public async Task Anything_else_does_not(string text)
    {
        await Assert.That(WaitTimeout.TryParse(text, out _)).IsFalse();
    }

    [Test]
    public async Task No_flag_means_no_timeout()
    {
        await Assert.That(WaitTimeout.Parse(null)).IsNull();
    }

    [Test]
    public async Task A_bad_value_is_a_usage_error_that_names_it()
    {
        var error = Assert.Throws<MusterException>(() => WaitTimeout.Parse("soon"));

        await Assert.That(error.ExitCode).IsEqualTo(ExitCode.Usage);
        await Assert.That(error.Message).Contains("'soon'");
        await Assert.That(error.Hint).IsEqualTo("try: muster wait --timeout 10m");
    }

    [Test]
    [Arguments(null, WaitTarget.NeedsYou)]
    [Arguments("needs-you", WaitTarget.NeedsYou)]
    [Arguments("done", WaitTarget.Done)]
    [Arguments("any", WaitTarget.Any)]
    public async Task The_for_flag_parses(string? text, WaitTarget expected)
    {
        await Assert.That(WaitTargets.Parse(text)).IsEqualTo(expected);
    }

    [Test]
    public async Task An_unknown_for_value_is_a_usage_error()
    {
        var error = Assert.Throws<MusterException>(() => WaitTargets.Parse("needs_you"));

        await Assert.That(error.ExitCode).IsEqualTo(ExitCode.Usage);
        await Assert.That(error.Message).Contains("'needs_you'");
    }
}
