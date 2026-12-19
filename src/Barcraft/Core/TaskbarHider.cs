using System.Runtime.InteropServices;

namespace Barcraft.Core;

/// <summary>
/// Hides the Windows taskbar (all monitors) while Barcraft replaces it, and gives it back.
/// <para>
/// The taskbar is set to auto-hide (so it leaves no empty strip) and its windows are hidden.
/// Auto-hide is a lasting Windows setting, so the original state is also written to a file:
/// if Barcraft is killed or crashes, the next start or "Barcraft.exe --restore" puts it back.
/// </para>
/// </summary>
public sealed class TaskbarHider
{
    static string StateFile => Path.Combine(SettingsStore.Folder, "taskbar.state");

    bool hidden;
    int? originalState;

    /// <summary>True while the Windows taskbar is hidden by Barcraft.</summary>
    public bool IsHidden => hidden;

    /// <summary>At start: an earlier run that ended without restoring leaves its saved state here.</summary>
    public void LoadSaved()
    {
        if (ReadSavedState() is int s)
        {
            originalState = s;
            hidden = true; // so that "keep the taskbar" restores it
        }
    }

    public void Apply(bool hide)
    {
        if (hide) Hide();
        else Restore();
    }

    void Hide()
    {
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return; // Explorer is not running (yet)
        if (originalState == null)
        {
            originalState = GetState(tray);
            try
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                File.WriteAllText(StateFile, originalState.Value.ToString());
            }
            catch { /* without the file only a normal exit restores the taskbar */ }
        }
        SetState(tray, originalState.Value | Native.ABS_AUTOHIDE);
        foreach (IntPtr w in TrayWindows()) Native.ShowWindow(w, Native.SW_HIDE);
        hidden = true;
    }

    /// <summary>Windows shows the taskbar again now and then (e.g. with the Windows key): hide it again.</summary>
    public void KeepHidden()
    {
        if (!hidden || originalState == null) return;
        foreach (IntPtr w in TrayWindows())
            if (Native.IsWindowVisible(w)) Native.ShowWindow(w, Native.SW_HIDE);
    }

    /// <summary>After Explorer restarts the taskbar is new and visible: hide it again.</summary>
    public void Reapply()
    {
        if (!hidden) return;
        Hide();
    }

    /// <summary>Shows the Windows taskbar with its original setting. Safe to call any time.</summary>
    public void Restore()
    {
        if (!hidden) return;
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && originalState is int s) SetState(tray, s);
        foreach (IntPtr w in TrayWindows()) Native.ShowWindow(w, Native.SW_SHOW);
        hidden = false;
        originalState = null;
        try { File.Delete(StateFile); } catch { }
    }

    /// <summary>"Barcraft.exe --restore": show the taskbar again, even without a saved state.</summary>
    public static void EmergencyRestore()
    {
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && ReadSavedState() is int s) SetState(tray, s);
        foreach (IntPtr w in TrayWindows()) Native.ShowWindow(w, Native.SW_SHOW);
        try { File.Delete(StateFile); } catch { }
    }

    static int? ReadSavedState()
    {
        try
        {
            return File.Exists(StateFile) && int.TryParse(File.ReadAllText(StateFile).Trim(), out int s) ? s : null;
        }
        catch { return null; }
    }

    static List<IntPtr> TrayWindows()
    {
        var list = new List<IntPtr>();
        IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);
        Native.EnumWindows((h, _) =>
        {
            if (Native.GetClassNameOf(h) == "Shell_SecondaryTrayWnd") list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static Native.APPBARDATA Data(IntPtr tray) => new() { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = tray };

    static int GetState(IntPtr tray)
    {
        var abd = Data(tray);
        return (int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref abd);
    }

    static void SetState(IntPtr tray, int state)
    {
        var abd = Data(tray);
        abd.lParam = (IntPtr)state;
        Native.SHAppBarMessage(Native.ABM_SETSTATE, ref abd);
    }
}
