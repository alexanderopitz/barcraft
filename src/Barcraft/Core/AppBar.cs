using System.Runtime.InteropServices;

namespace Barcraft.Core;

/// <summary>
/// Registers a window as a Windows "app bar": maximized windows then stop at the bar instead of
/// covering it. Also forwards the shell's notifications (position changes, full-screen apps).
/// </summary>
public sealed class ShellAppBar : IDisposable
{
    readonly IntPtr hwnd;
    readonly uint callbackMessage;
    readonly uint taskbarCreatedMessage; // sent by Explorer when it (re)starts
    readonly Native.SubclassProc subclass; // kept alive while subclassed
    bool registered;

    /// <summary>Explorer restarted: the Windows taskbar is new and app bars must register again.</summary>
    public event Action? TaskbarCreated;
    /// <summary>Windows is signing out or shutting down (true), or that was cancelled (false).</summary>
    public event Action<bool>? SessionEnding;

    /// <summary>The shell wants the bar to recalculate its position.</summary>
    public event Action? PositionChanged;
    /// <summary>A full-screen app was opened (true) or closed (false) on the bar's monitor.</summary>
    public event Action<bool>? FullScreenChanged;
    /// <summary>Display layout or scaling changed.</summary>
    public event Action? DisplayChanged;

    public ShellAppBar(IntPtr hwnd)
    {
        this.hwnd = hwnd;
        callbackMessage = Native.RegisterWindowMessage("Barcraft.AppBarMessage");
        taskbarCreatedMessage = Native.RegisterWindowMessage("TaskbarCreated");
        subclass = WndProc;
        Native.SetWindowSubclass(hwnd, subclass, (IntPtr)1, IntPtr.Zero);
    }

    Native.APPBARDATA Data() => new()
    {
        cbSize = Marshal.SizeOf<Native.APPBARDATA>(),
        hWnd = hwnd,
        uCallbackMessage = callbackMessage,
    };

    /// <summary>Reserves <paramref name="thickness"/> pixels at the edge of the monitor and returns
    /// the rectangle the shell gives the bar. Without reserving, returns the edge rectangle.</summary>
    public Native.RECT Place(Native.RECT monitor, bool top, int thickness, bool reserve)
    {
        if (!reserve)
        {
            Unregister();
            return top
                ? new Native.RECT(monitor.Left, monitor.Top, monitor.Right, monitor.Top + thickness)
                : new Native.RECT(monitor.Left, monitor.Bottom - thickness, monitor.Right, monitor.Bottom);
        }

        var abd = Data();
        if (!registered)
        {
            Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
            registered = true;
        }
        abd.uEdge = top ? Native.ABE_TOP : Native.ABE_BOTTOM;
        abd.rc = monitor;
        if (top) abd.rc.Bottom = abd.rc.Top + thickness; else abd.rc.Top = abd.rc.Bottom - thickness;
        Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);
        // the shell may have moved the edge (e.g. above the Windows taskbar): keep our thickness
        if (top) abd.rc.Bottom = abd.rc.Top + thickness; else abd.rc.Top = abd.rc.Bottom - thickness;
        Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
        return abd.rc;
    }

    public void NotifyMoved()
    {
        if (!registered) return;
        var abd = Data();
        Native.SHAppBarMessage(Native.ABM_WINDOWPOSCHANGED, ref abd);
    }

    void Unregister()
    {
        if (!registered) return;
        var abd = Data();
        Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
        registered = false;
    }

    IntPtr WndProc(IntPtr h, uint msg, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr refData)
    {
        if (msg == Native.WM_NCCALCSIZE && wParam != IntPtr.Zero)
        {
            // WinUI insists on a dialog frame (WS_DLGFRAME) and puts it back whenever the style is
            // changed. Windows draws that 3 px frame light, a white line around a dark bar. With
            // the whole window as client area there is no frame left to draw, whatever the style.
            return IntPtr.Zero;
        }
        if (msg == callbackMessage && callbackMessage != 0)
        {
            switch ((int)wParam)
            {
                case Native.ABN_POSCHANGED: PositionChanged?.Invoke(); break;
                case Native.ABN_FULLSCREENAPP: FullScreenChanged?.Invoke(lParam != IntPtr.Zero); break;
            }
        }
        else if (msg is Native.WM_DISPLAYCHANGE or Native.WM_DPICHANGED)
        {
            DisplayChanged?.Invoke();
        }
        else if (msg == taskbarCreatedMessage && taskbarCreatedMessage != 0)
        {
            registered = false; // the new Explorer does not know us any more
            TaskbarCreated?.Invoke();
            PositionChanged?.Invoke();
        }
        else if (msg is Native.WM_QUERYENDSESSION or Native.WM_ENDSESSION)
        {
            // asked to end: true; the end was cancelled by some app: false
            SessionEnding?.Invoke(msg == Native.WM_QUERYENDSESSION || wParam != IntPtr.Zero);
        }
        else if (msg == Native.WM_SETTINGCHANGE)
        {
            PositionChanged?.Invoke(); // work area changes, e.g. when the Windows taskbar moves
        }
        return Native.DefSubclassProc(h, msg, wParam, lParam);
    }

    public void Dispose()
    {
        Unregister();
        Native.RemoveWindowSubclass(hwnd, subclass, (IntPtr)1);
    }
}
