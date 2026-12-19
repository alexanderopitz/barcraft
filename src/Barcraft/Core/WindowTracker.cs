using Microsoft.UI.Dispatching;

namespace Barcraft.Core;

public sealed class TrackedWindow
{
    public IntPtr Handle { get; init; }
    public string Title { get; set; } = "";
    public string? ProcessPath { get; init; }
    public string? AppId { get; init; }
    public bool Minimized { get; set; }
    /// <summary>The monitor most of the window is on.</summary>
    public IntPtr Monitor { get; set; }

    /// <summary>What the shell should load the icon from: the app ID if the window has one
    /// (Store apps, PWAs), otherwise the program file.</summary>
    public string? IconSource => AppId != null ? @"shell:AppsFolder\" + AppId : ProcessPath;
}

/// <summary>
/// Keeps the list of open app windows up to date, like the Windows taskbar shows them.
/// Reacts to window events instead of polling, with a slow safety refresh.
/// </summary>
public sealed class WindowTracker : IDisposable
{
    readonly DispatcherQueue dispatcher;
    readonly DispatcherQueueTimer debounce, safety;
    readonly List<IntPtr> hooks = [];
    readonly Native.WinEventProc proc; // kept alive for the hooks
    readonly uint ownPid = Native.GetCurrentProcessId();

    public List<TrackedWindow> Windows { get; private set; } = [];
    /// <summary>The last foreground window that is not one of Barcraft's own.</summary>
    public IntPtr Foreground { get; private set; }
    public event Action? Changed;

    public WindowTracker(DispatcherQueue dispatcher)
    {
        this.dispatcher = dispatcher;
        proc = OnWinEvent;
        debounce = dispatcher.CreateTimer();
        debounce.Interval = TimeSpan.FromMilliseconds(80);
        debounce.IsRepeating = false;
        debounce.Tick += (_, _) => Refresh();
        safety = dispatcher.CreateTimer();
        safety.Interval = TimeSpan.FromSeconds(3);
        safety.Tick += (_, _) => Refresh();
    }

    public void Start()
    {
        uint[] events =
        [
            Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND,
            Native.EVENT_OBJECT_CREATE, Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_HIDE,
            Native.EVENT_OBJECT_NAMECHANGE, Native.EVENT_OBJECT_CLOAKED, Native.EVENT_OBJECT_UNCLOAKED,
            Native.EVENT_SYSTEM_MOVESIZEEND, // a window was dragged, maybe to another monitor
        ];
        foreach (uint e in events)
        {
            IntPtr h = Native.SetWinEventHook(e, e, IntPtr.Zero, proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            if (h != IntPtr.Zero) hooks.Add(h);
        }
        Foreground = Native.GetForegroundWindow();
        Refresh();
        safety.Start();
    }

    void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return; // only whole windows
        if (evt == Native.EVENT_SYSTEM_FOREGROUND) Foreground = hwnd;
        debounce.Stop();
        debounce.Start();
    }

    public void Refresh()
    {
        var old = Windows.ToDictionary(w => w.Handle);
        var list = new List<TrackedWindow>();
        Native.EnumWindows((h, _) =>
        {
            if (!IsTaskbarWindow(h)) return true;
            if (old.TryGetValue(h, out TrackedWindow? w))
            {
                w.Title = Native.GetWindowTitle(h);
                w.Minimized = Native.IsIconic(h);
                w.Monitor = Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST);
            }
            else
            {
                w = new TrackedWindow
                {
                    Handle = h,
                    Title = Native.GetWindowTitle(h),
                    ProcessPath = Native.GetProcessPath(h),
                    AppId = Native.GetWindowAppId(h),
                    Minimized = Native.IsIconic(h),
                    Monitor = Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST),
                };
            }
            list.Add(w);
            return true;
        }, IntPtr.Zero);

        // keep the order the windows were opened in: known ones first in their old order
        var oldOrder = Windows.Select(w => w.Handle).ToList();
        list = list.OrderBy(w => { int i = oldOrder.IndexOf(w.Handle); return i < 0 ? int.MaxValue : i; }).ToList();

        Windows = list;
        // only tell the bar when something it shows actually changed
        string signature = Foreground + ";" + string.Join(";", list.Select(w => $"{w.Handle}|{w.Title}|{w.Minimized}|{w.Monitor}"));
        if (signature == lastSignature) return;
        lastSignature = signature;
        Changed?.Invoke();
    }

    string lastSignature = "";

    bool IsTaskbarWindow(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.IsCloaked(h)) return false;
        long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        bool appWindow = (ex & Native.WS_EX_APPWINDOW) != 0;
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && !appWindow) return false;
        if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero && !appWindow) return false;
        if ((ex & Native.WS_EX_NOACTIVATE) != 0 && !appWindow) return false;
        if (Native.GetWindowTextLength(h) == 0) return false;
        Native.GetWindowThreadProcessId(h, out uint pid);
        if (pid == ownPid) return false;
        string cls = Native.GetClassNameOf(h);
        return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    public void Activate(TrackedWindow w)
    {
        if (!Native.IsWindow(w.Handle)) { Refresh(); return; }
        if (w.Handle == Foreground && !Native.IsIconic(w.Handle))
        {
            Native.ShowWindow(w.Handle, Native.SW_MINIMIZE);
        }
        else
        {
            if (Native.IsIconic(w.Handle)) Native.ShowWindow(w.Handle, Native.SW_RESTORE);
            Native.SetForegroundWindow(w.Handle);
            Foreground = w.Handle;
        }
        debounce.Stop();
        debounce.Start();
    }

    public static void Close(TrackedWindow w) => Native.PostMessage(w.Handle, Native.WM_SYSCOMMAND, (IntPtr)Native.SC_CLOSE, IntPtr.Zero);

    public bool IsRunning(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return Windows.Any(w => string.Equals(w.ProcessPath, path, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        safety.Stop();
        foreach (IntPtr h in hooks) Native.UnhookWinEvent(h);
        hooks.Clear();
    }
}
