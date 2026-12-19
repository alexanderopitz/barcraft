using System.Runtime.InteropServices;
using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Barcraft.Bar;

/// <summary>Menus like the Windows taskbar's: the Start button's (Win+X) and an app's jump list.</summary>
public static class AppMenus
{
    public static MenuFlyoutItem Item(string text, string glyph, Action click)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => click();
        return item;
    }

    // ---------- Start button: the same entries as Win+X ----------
    public static MenuFlyout StartMenu()
    {
        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        void Add(string text, string glyph, Action click) => menu.Items.Add(Item(text, glyph, click));
        void Open(string target) => Launcher.Start(target);
        void Separator() => menu.Items.Add(new MenuFlyoutSeparator());

        Add("Installed apps", "\uE71D", () => Open("ms-settings:appsfeatures"));
        if (HasBattery()) Add("Mobility Center", "\uE8EA", () => Open("mblctr.exe"));
        Add("Power Options", "\uE945", () => Open("ms-settings:powersleep"));
        Add("Event Viewer", "\uE7BA", () => Open("eventvwr.msc"));
        Add("System", "\uE770", () => Open("ms-settings:about"));
        Add("Device Manager", "\uE772", () => Open("devmgmt.msc"));
        Add("Network Connections", "\uE839", () => Open("ms-settings:network"));
        Add("Disk Management", "\uEDA2", () => Open("diskmgmt.msc"));
        Add("Computer Management", "\uE7F4", () => Open("compmgmt.msc"));
        Separator();
        // Windows Terminal where it is installed, otherwise PowerShell
        string terminal = Launcher.ResolvePath("wt.exe") != null ? "wt.exe" : "powershell.exe";
        Add("Terminal", "\uE756", () => Launcher.Start(terminal));
        Add("Terminal (Admin)", "\uE7EF", () => Launcher.Start(terminal, asAdmin: true));
        Separator();
        Add("Task Manager", "\uE9D9", Launcher.OpenTaskManager);
        Add("Settings", "\uE713", () => Open("ms-settings:"));
        Add("File Explorer", "\uEC50", () => Open("explorer.exe"));
        Add("Search", "\uE721", () => Native.PressKeys(Native.VK_LWIN, Native.VK_S));
        Add("Run", "\uE7C5", () => Native.PressKeys(Native.VK_LWIN, Native.VK_R));
        Separator();
        var power = new MenuFlyoutSubItem { Text = "Shut down or sign out", Icon = new FontIcon { Glyph = "\uE7E8" } };
        power.Items.Add(Item("Sign out", "\uF3B1", () => Launcher.Start("shutdown.exe", "/l")));
        power.Items.Add(Item("Sleep", "\uE708", () => SetSuspendState(false, false, false)));
        power.Items.Add(Item("Shut down", "\uE7E8", () => Launcher.Start("shutdown.exe", "/s /t 0")));
        power.Items.Add(Item("Restart", "\uE777", () => Launcher.Start("shutdown.exe", "/r /t 0")));
        menu.Items.Add(power);
        Add("Desktop", "\uE7F8", Launcher.ShowDesktop);
        return menu;
    }

    static bool HasBattery() => Native.GetSystemPowerStatus(out Native.SYSTEM_POWER_STATUS s) && (s.BatteryFlag & 128) == 0;

    [DllImport("powrprof.dll")]
    static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    // ---------- jump list: recent files and folders of an app ----------
    /// <summary>
    /// Puts the app's recent items at the top of <paramref name="menu"/>, replacing the ones put
    /// there last time (the list is read fresh every time the menu opens).
    /// </summary>
    public static void FillRecent(MenuFlyout menu, string? appId, string? exePath, int iconPixels)
    {
        while (menu.Items.Count > 0 && menu.Items[0].Tag as string == RecentTag) menu.Items.RemoveAt(0);

        List<RecentItem> recent = JumpList.Recent(appId, exePath, 8);
        if (recent.Count == 0) return;
        var added = new List<MenuFlyoutItemBase>
        {
            new MenuFlyoutItem { Text = "Recent", IsEnabled = false, Tag = RecentTag },
        };
        foreach (RecentItem r in recent)
        {
            var item = new MenuFlyoutItem
            {
                Text = r.Name,
                Tag = RecentTag,
                Icon = new ImageIcon { Source = IconLoader.ForTarget(r.Path, iconPixels) },
            };
            ToolTipService.SetToolTip(item, r.Path);
            item.Click += (_, _) => OpenRecent(r, exePath);
            added.Add(item);
        }
        added.Add(new MenuFlyoutSeparator { Tag = RecentTag });
        for (int i = 0; i < added.Count; i++) menu.Items.Insert(i, added[i]);
    }

    const string RecentTag = "barcraft-recent";

    /// <summary>Opens a recent file with the app it belongs to, like the taskbar does; folders in Explorer.</summary>
    static void OpenRecent(RecentItem r, string? exePath)
    {
        bool ownProgram = r.IsFileSystem && exePath != null && File.Exists(exePath)
            && !Path.GetFileName(exePath).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(exePath).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
        if (ownProgram) Launcher.Start(exePath!, "\"" + r.Path + "\"");
        else Launcher.Start(r.Path);
    }

    /// <summary>What starts the app again: its Store/app ID when it has one, otherwise the program.</summary>
    public static string? LaunchTarget(TrackedWindow w) =>
        w.AppId != null && (w.ProcessPath == null || w.ProcessPath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            ? @"shell:AppsFolder\" + w.AppId
            : w.ProcessPath;
}
