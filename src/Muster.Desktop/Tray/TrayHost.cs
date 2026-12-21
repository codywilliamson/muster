using Microsoft.UI.Reactor;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Microsoft.Win32;
using Muster.Sessions;
using static Microsoft.UI.Reactor.Factories;

namespace Muster.Desktop;

// Owns the app-scoped Reactor tray icon. Create it on Reactor's UI thread.
internal sealed class TrayHost : IDisposable
{
    const string STARTUP_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly ReactorTrayIcon tray;
    readonly Action show;
    readonly Action quit;
    bool notifications;
    bool firstScan = true;
    bool registered;
    readonly HashSet<string> waiting = [];
    readonly DispatcherQueue dispatcher;

    public TrayHost(Action show, Action quit)
    {
        this.show = show;
        this.quit = quit;
        dispatcher = DispatcherQueue.GetForCurrentThread();
        tray = ReactorApp.OpenTrayIcon(Spec("muster.ico", 0, 0, 0));
        tray.Click += OnClick;
        tray.RightClick += OnRightClick;
    }

    static TrayIconSpec Spec(string icon, int needsYou, int yourMove, int working) => new(
        WindowIcon.FromPath(Path.Combine(AppContext.BaseDirectory, "Assets", icon)),
        $"Muster - {needsYou} need you, {yourMove} your move, {working} working",
        Key: WindowKey.Of("muster-tray"));

    public void Update(int needsYou, int yourMove, int working)
    {
        var icon = needsYou > 0 ? "needs.ico" : yourMove > 0 ? "move.ico" : working > 0 ? "working.ico" : "muster.ico";
        tray.Update(Spec(icon, needsYou, yourMove, working));
    }

    public void Observe(IReadOnlyList<SessionSnapshot> sessions)
    {
        var next = new HashSet<string>();
        foreach (var session in sessions)
        {
            if (session.State != SessionState.NeedsYou)
            {
                continue;
            }
            var key = $"{session.Agent}:{session.Id}:{session.StateSince.UtcTicks}";
            next.Add(key);
            if (!firstScan && notifications && !waiting.Contains(key))
            {
                Notify(session);
            }
        }
        waiting.Clear();
        waiting.UnionWith(next);
        firstScan = false;
    }

    void Notify(SessionSnapshot session)
    {
        try
        {
            if (!registered)
            {
                AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                AppNotificationManager.Default.Register();
                registered = true;
            }
            var note = new AppNotificationBuilder()
                .AddText($"{session.Agent} needs you")
                .AddText(session.Title)
                .BuildNotification();
            AppNotificationManager.Default.Show(note);
        }
        catch (Exception)
        {
            // unpackaged installs can lack notification identity
        }
    }

    void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        dispatcher.TryEnqueue(() => show());
    }

    void OnClick(object? sender, EventArgs e) => show();

    void OnRightClick(object? sender, EventArgs e) => ShowMenu();

    void ShowMenu() => tray.ShowFlyout(VStack(4,
        Button("Open Muster", () => { tray.HideFlyout(); show(); }),
        Button(StartupEnabled ? "Launch at login ✓" : "Launch at login", () => { SetStartup(!StartupEnabled); ShowMenu(); }),
        Button(notifications ? "Notifications ✓" : "Notifications", () => { notifications = !notifications; ShowMenu(); }),
        Button("Quit", () => { tray.HideFlyout(); quit(); })
    ).Padding(12));

    static bool StartupEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(STARTUP_KEY);
                return key?.GetValue("Muster") is string;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        }
    }

    static void SetStartup(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(STARTUP_KEY, writable: true);
            if (enabled)
            {
                key?.SetValue("Muster", $"\"{Environment.ProcessPath}\" --tray");
            }
            else
            {
                key?.DeleteValue("Muster", throwOnMissingValue: false);
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    public void Dispose()
    {
        if (registered)
        {
            AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
            try { AppNotificationManager.Default.Unregister(); }
            catch (Exception) { }
        }
        tray.Click -= OnClick;
        tray.RightClick -= OnRightClick;
        tray.Close();
    }
}
