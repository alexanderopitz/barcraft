using System.Runtime.InteropServices;

namespace Barcraft.Core;

/// <summary>One screen. <see cref="Device"/> (e.g. "\\.\DISPLAY2") identifies it across restarts.</summary>
public sealed record MonitorInfo(IntPtr Handle, string Device, Native.RECT Bounds, bool IsPrimary, int Number)
{
    /// <summary>"Monitor 2 · 2560 × 1440 (main)"</summary>
    public string Label => $"Monitor {Number} · {Bounds.Width} × {Bounds.Height}" + (IsPrimary ? " (main)" : "");
}

public static class Monitors
{
    /// <summary>All connected monitors, numbered from left to right.</summary>
    public static List<MonitorInfo> All()
    {
        var found = new List<(IntPtr Handle, Native.MONITORINFOEX Info)>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(h, ref info)) found.Add((h, info));
            return true;
        }, IntPtr.Zero);

        return found
            .OrderBy(m => m.Info.rcMonitor.Left).ThenBy(m => m.Info.rcMonitor.Top)
            .Select((m, i) => new MonitorInfo(m.Handle, m.Info.szDevice ?? "", m.Info.rcMonitor,
                (m.Info.dwFlags & Native.MONITORINFOF_PRIMARY) != 0, i + 1))
            .ToList();
    }

    /// <summary>The monitors a bar should be on for the "monitor" setting. Never empty.</summary>
    public static List<MonitorInfo> ForSetting(string setting)
    {
        List<MonitorInfo> all = All();
        if (all.Count == 0) return [];
        List<MonitorInfo> chosen = setting switch
        {
            MonitorSetting.All => all,
            MonitorSetting.Primary => all.Where(m => m.IsPrimary).Take(1).ToList(),
            _ => all.Where(m => string.Equals(m.Device, setting, StringComparison.OrdinalIgnoreCase)).ToList(),
        };
        // a monitor that is unplugged: fall back to the main one
        if (chosen.Count == 0) chosen = all.Where(m => m.IsPrimary).Take(1).ToList();
        if (chosen.Count == 0) chosen = [all[0]];
        return chosen;
    }

    /// <summary>The monitor with this device name now, or the main monitor.</summary>
    public static MonitorInfo? Find(string device)
    {
        List<MonitorInfo> all = All();
        return all.FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(m => m.IsPrimary)
            ?? all.FirstOrDefault();
    }
}

/// <summary>Values of <see cref="BarSettings.Monitor"/> besides a device name.</summary>
public static class MonitorSetting
{
    public const string Primary = "primary", All = "all";
}
