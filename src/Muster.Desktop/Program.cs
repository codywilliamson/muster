using Microsoft.UI.Reactor;
using Muster.Desktop;
using Muster.Shared;

using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Muster.Desktop.Activate", out var first);
if (!first)
{
    activate.Set();
    return;
}

var clock = TimeProvider.System;
var roster = MachineRoster.Create(Environment.GetEnvironmentVariable,
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), clock);
using var app = new DesktopApp(roster, clock);
ReactorApp.ShutdownPolicy = ShutdownPolicy.Explicit;
ReactorApp.Run(_ => app.Start(activate, args.Contains("--tray")));
