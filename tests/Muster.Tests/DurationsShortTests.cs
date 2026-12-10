using Muster.Shared.Output;

namespace Muster.Tests;

public class DurationsShortTests
{
    [Test]
    [Arguments(-5, "0s")]
    [Arguments(45, "45s")]
    [Arguments(12 * 60, "12m")]
    [Arguments(3 * 3600, "3h")]
    [Arguments(5 * 86400, "5d")]
    public async Task Short_fits_one_narrow_column(int seconds, string expected)
    {
        await Assert.That(Durations.Short(TimeSpan.FromSeconds(seconds))).IsEqualTo(expected);
    }
}
