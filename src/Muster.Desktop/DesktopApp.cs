using Microsoft.UI.Dispatching;
using Microsoft.UI.Reactor;
using Microsoft.UI.Windowing;
using Muster.Sessions;
using Windows.ApplicationModel.DataTransfer;

namespace Muster.Desktop;

internal sealed class DesktopApp(SessionRoster roster, TimeProvider clock) : IDisposable
{
    readonly SessionAttention _attention = new();
    readonly CancellationTokenSource _stop = new();
    ReactorWindow? _window;
    TrayHost? _tray;
    GlobalShortcut? _shortcut;
    RegisteredWaitHandle? _activation;
    Task? _poll;
    Action<DesktopModel>? _render;
    (int Needs, int Move, int Working)? _counts;
    string _feedback = "";
    DateTimeOffset _feedbackUntil;
    DateTimeOffset _lastRender;

    public void Start(EventWaitHandle activate, bool background)
    {
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _tray = new TrayHost(Show, Quit);
        _shortcut = new GlobalShortcut(Show);
        _activation = ThreadPool.RegisterWaitForSingleObject(activate,
            (_, _) => dispatcher.TryEnqueue(Show), null, Timeout.Infinite, false);
        if (!background)
        {
            Show();
        }
        _poll = Task.Run(() => PollAsync(dispatcher, _stop.Token));
    }

    async Task PollAsync(DispatcherQueue dispatcher, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(SessionRoster.POLL_INTERVAL, clock);
        try
        {
            do
            {
                var changed = roster.Poll();
                var snapshot = roster.Current;
                if (!dispatcher.TryEnqueue(() => Refresh(snapshot, changed)))
                {
                    break;
                }
            }
            while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }

    void Refresh(Roster snapshot, bool changed)
    {
        if (_tray is null)
        {
            return;
        }
        var now = clock.GetUtcNow();
        if (changed)
        {
            _attention.Reconcile(snapshot.Sessions);
            _tray.Observe(snapshot.Sessions);
        }
        var needs = 0;
        var move = 0;
        var working = 0;
        foreach (var session in snapshot.Sessions)
        {
            switch (_attention.Bay(session, now))
            {
                case SessionBay.NeedsYou: needs++; break;
                case SessionBay.YourMove: move++; break;
                case SessionBay.Working: working++; break;
            }
        }
        if (_counts != (needs, move, working))
        {
            _counts = (needs, move, working);
            _tray.Update(needs, move, working);
            changed = true;
        }
        if (_feedback.Length > 0 && now >= _feedbackUntil)
        {
            _feedback = "";
            changed = true;
        }
        if (_window?.IsVisible == true && (changed || now - _lastRender >= TimeSpan.FromSeconds(10)))
        {
            _lastRender = now;
            _render?.Invoke(Model(snapshot));
        }
    }

    DesktopModel Model(Roster snapshot) => new(snapshot, clock.GetUtcNow(), _attention, ToggleDone, Copy, _feedback);

    void ToggleDone(SessionSnapshot session)
    {
        _attention.ToggleDone(session);
        Refresh(roster.Current, true);
    }

    void Copy(string text)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(text);
            Clipboard.SetContent(data);
            Clipboard.Flush();
            _feedback = "Copied";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            _feedback = "Clipboard unavailable";
        }
        _feedbackUntil = clock.GetUtcNow().AddSeconds(2);
        _render?.Invoke(Model(roster.Current));
    }

    void Show()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }
        if (_window is null)
        {
            var spec = new WindowSpec
            {
                Title = "Muster", Width = 1080, Height = 760, MinWidth = 760, MinHeight = 420,
                Icon = WindowIcon.FromPath(Path.Combine(AppContext.BaseDirectory, "Assets", "muster.ico"))
            };
            _window = ReactorApp.OpenWindow(spec, context =>
            {
                var (model, setModel) = context.UseState(Model(roster.Current));
                _render = next => setModel(next);
                return SessionBoard.Render(model);
            });
            _window.Closing += (_, e) =>
            {
                if (e.Reason == WindowCloseReason.UserClosed && _tray is not null)
                {
                    e.Cancel = true;
                    _window.Hide();
                }
            };
            return;
        }
        _render?.Invoke(Model(roster.Current));
        if (_window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        _window.Show();
        _window.Activate();
    }

    void Quit()
    {
        _activation?.Unregister(null);
        _stop.Cancel();
        _tray?.Dispose();
        _tray = null;
        ReactorApp.Exit();
    }

    public void Dispose()
    {
        _activation?.Unregister(null);
        _stop.Cancel();
        _poll?.GetAwaiter().GetResult();
        _shortcut?.Dispose();
        _stop.Dispose();
    }
}
