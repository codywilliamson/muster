using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace Muster.Desktop;

// A thread-level hotkey needs a message queue on the thread that registers it.
internal sealed class GlobalShortcut : IDisposable
{
    const uint WM_HOTKEY = 0x0312;
    const uint WM_QUIT = 0x0012;
    const uint MOD_ALT = 0x0001;
    const uint MOD_CONTROL = 0x0002;
    const uint VK_M = 0x4D;
    const int HOTKEY_ID = 1;

    readonly DispatcherQueue dispatcher;
    readonly Action show;
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new(false);
    uint threadId;
    bool disposed;

    public GlobalShortcut(Action show)
    {
        this.show = show;
        dispatcher = DispatcherQueue.GetForCurrentThread();
        thread = new Thread(Run) { IsBackground = true, Name = "Muster shortcut" };
        thread.Start();
        ready.Wait();
    }

    void Run()
    {
        threadId = GetCurrentThreadId();
        // PeekMessage creates the thread queue before Dispose can post WM_QUIT.
        PeekMessageW(out _, 0, 0, 0, 0);
        var registered = RegisterHotKey(0, HOTKEY_ID, MOD_CONTROL | MOD_ALT, VK_M);
        ready.Set();
        try
        {
            while (GetMessageW(out var message, 0, 0, 0) > 0)
            {
                if (message.Id == WM_HOTKEY && message.WParam == HOTKEY_ID)
                {
                    dispatcher.TryEnqueue(() => show());
                }
            }
        }
        finally
        {
            if (registered)
            {
                UnregisterHotKey(0, HOTKEY_ID);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        PostThreadMessageW(threadId, WM_QUIT, 0, 0);
        thread.Join(TimeSpan.FromSeconds(1));
        ready.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PeekMessageW(out Message message, nint window, uint min, uint max, uint remove);

    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    static extern int GetMessageW(out Message message, nint window, uint min, uint max);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PostThreadMessageW(uint thread, uint message, nuint wParam, nint lParam);
}
