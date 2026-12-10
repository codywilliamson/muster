namespace Muster.Tests;

// the owner-running probes a sqlite source takes, fixed so a test never depends on what runs on the machine
static class Owner
{
    public static readonly Func<bool> RUNNING = () => true;
    public static readonly Func<bool> CLOSED = () => false;
}
