using Muster.E2E.Harness;

namespace Muster.Tests.Update;

public class UpdateCommandTests
{
    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task An_install_dir_that_cannot_be_written_is_a_clean_error_not_a_stack_trace()
    {
        using var dir = TempDir.Create();
        // a file where the install directory should be: nothing under it can be created
        var blocker = dir.Write("blocker", "i am a file");
        using var release = FakeRelease.Start("v99.0.0");

        var run = await UpdateInProcess.RunAsync(blocker, release);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Stderr).Contains("muster:");
        await Assert.That(run.Stderr).Contains("try:");
        await Assert.That(run.Stderr).DoesNotContain("   at ");
    }
}
