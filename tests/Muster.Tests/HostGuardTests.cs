using Microsoft.AspNetCore.Http;
using Muster.Features.Serve;

namespace Muster.Tests;

public class HostGuardTests
{
    static readonly HostGuard Guard = HostGuard.For("mybox", ["mybox.tailnet.ts.net"]);

    [Test]
    [Arguments("localhost:4590", true)]
    [Arguments("LOCALHOST", true)]
    [Arguments("127.0.0.1:4590", true)]
    [Arguments("192.168.1.20:4590", true)]
    [Arguments("[::1]:4590", true)]
    [Arguments("[fe80::1]:4590", true)]
    [Arguments("mybox:4590", true)]
    [Arguments("MyBox", true)]
    [Arguments("mybox.tailnet.ts.net:4590", true)]
    [Arguments("evil.example:4590", false)]
    [Arguments("127.0.0.1.evil.example", false)]
    [Arguments("mybox.evil.example", false)]
    [Arguments("localhost.evil.example", false)]
    [Arguments("[not-an-ip]", false)]
    [Arguments("", false)]
    public async Task Only_local_names_ip_literals_and_allowed_names_pass(string host, bool allowed)
    {
        await Assert.That(Guard.Allows(new HostString(host))).IsEqualTo(allowed);
    }

    [Test]
    public async Task An_empty_machine_name_allows_nothing_extra()
    {
        var guard = HostGuard.For("", []);

        await Assert.That(guard.Allows(new HostString(""))).IsFalse();
        await Assert.That(guard.Allows(new HostString("localhost"))).IsTrue();
    }
}
