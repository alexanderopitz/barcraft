using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Barcraft.Bar;

/// <summary>
/// The open windows. Windows of one app can share a button (a group): never, always, or only when
/// the bar runs out of space. A group's button shows how many windows it holds and opens a menu.
/// </summary>
public sealed class WindowsModule : BarModule
{
    // estimated room one ungrouped window button takes, for "group when full"
    const double ButtonWithTitle = 190, ButtonIconOnly = 46;

    readonly StackPanel panel = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Dictionary<string, Entry> entries = [];
    Grid? zones; // the bar's zone grid, whose column size tells how much room there is
    public override FrameworkElement View => panel;

    /// <summary>One button: a single window, or a group of windows of one app.</summary>
    sealed class Entry
    {
        public required Button Button { get; init; }
        public required Image Icon { get; init; }
        public required TextBlock Title { get; init; }
        public required Border Indicator { get; init; }
        public required Border Badge { get; init; }
        public required TextBlock BadgeText { get; init; }
        public required bool IsGroup { get; init; }
        public List<TrackedWindow> Windows { get; set; } = [];
        public TrackedWindow First => Windows[0];
    }

    public WindowsModule(BarContext c) : base(c)
    {
        Context.Windows.Changed += Update;
        panel.Loaded += (_, _) => WatchRoom();
        Update();
    }

    public override void Refresh()
    {
        panel.Children.Clear();
        entries.Clear();
        Update();
    }

    // ---------- room on the bar ----------
    void WatchRoom()
    {
        if (zones != null) return;
        zones = (panel.Parent as FrameworkElement)?.Parent as Grid;
        if (zones != null) zones.SizeChanged += OnRoomChanged;
    }

    void OnRoomChanged(object sender, SizeChangedEventArgs e)
    {
        if (Context.Settings.WindowGrouping == WindowGrouping.WhenFull) Update();
    }

    /// <summary>Room for window buttons: the width of this zone's column, less the other modules in it.</summary>
    double AvailableWidth()
    {
        if (panel.Parent is not FrameworkElement zone || zones == null) return double.PositiveInfinity;
        int column = Grid.GetColumn(zone);
        if (column >= zones.ColumnDefinitions.Count) return double.PositiveInfinity;
        double columnWidth = zones.ColumnDefinitions[column].ActualWidth;
        if (columnWidth <= 0) return double.PositiveInfinity; // not laid out yet
        return columnWidth - (zone.ActualWidth - panel.ActualWidth);
    }

    bool ShouldGroup(int windowCount) => Context.Settings.WindowGrouping switch
    {
        WindowGrouping.Always => true,
        WindowGrouping.WhenFull => windowCount * (Context.Settings.ShowWindowTitles ? ButtonWithTitle : ButtonIconOnly) > AvailableWidth(),
        _ => false,
    };

    /// <summary>Windows that belong to the same app: same app ID (Store apps, PWAs) or same program.</summary>
    static string AppKey(TrackedWindow w) => (w.AppId ?? w.ProcessPath ?? w.Handle.ToString()).ToLowerInvariant();

    // ---------- building ----------
    void Update()
    {
        var windows = Context.Windows.Windows;
        // with bars on several monitors, each can list only the windows on its own monitor
        if (Context.Settings.OnlyWindowsOfThisMonitor && Context.App.Bars.Count > 1)
        {
            IntPtr monitor = Context.Window.Monitor;
            windows = windows.Where(w => w.Monitor == monitor).ToList();
        }

        // what goes on which button, in the order the windows came
        bool group = ShouldGroup(windows.Count);
        var perApp = windows.GroupBy(AppKey).ToDictionary(g => g.Key, g => g.Count());
        var wanted = new List<(string Key, bool IsGroup, List<TrackedWindow> Windows)>();
        var groups = new Dictionary<string, List<TrackedWindow>>();
        foreach (TrackedWindow w in windows)
        {
            string app = AppKey(w);
            if (group && perApp[app] > 1)
            {
                if (!groups.TryGetValue(app, out var list))
                {
                    groups[app] = list = [];
                    wanted.Add(("g:" + app, true, list));
                }
                list.Add(w);
            }
            else wanted.Add(("w:" + w.Handle, false, [w]));
        }

        var keep = wanted.Select(x => x.Key).ToHashSet();
        foreach (string gone in entries.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            panel.Children.Remove(entries[gone].Button);
            entries.Remove(gone);
        }

        for (int i = 0; i < wanted.Count; i++)
        {
            var (key, isGroup, list) = wanted[i];
            if (!entries.TryGetValue(key, out Entry? entry))
            {
                entry = Create(list[0], isGroup);
                entries[key] = entry;
            }
            entry.Windows = list;
            int index = panel.Children.IndexOf(entry.Button);
            if (index != i)
            {
                if (index >= 0) panel.Children.RemoveAt(index);
                panel.Children.Insert(Math.Min(i, panel.Children.Count), entry.Button);
            }
            UpdateLook(entry);
        }
    }

    Entry Create(TrackedWindow w, bool isGroup)
    {
        bool titles = Context.Settings.ShowWindowTitles;
        var icon = new Image
        {
            Width = 20,
            Height = 20,
            Source = w.IconSource != null ? IconLoader.Get(w.IconSource, Context.Pixels(20)) : null,
        };
        // window count of a group, on the corner of the icon
        var badgeText = new TextBlock
        {
            FontSize = 9,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new Border
        {
            MinWidth = 13,
            Height = 13,
            Padding = new Thickness(3, 0, 3, 0),
            CornerRadius = new CornerRadius(6.5),
            Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -6, -4),
            Child = badgeText,
            Visibility = isGroup ? Visibility.Visible : Visibility.Collapsed,
        };
        var iconBox = new Grid { VerticalAlignment = VerticalAlignment.Center };
        iconBox.Children.Add(icon);
        iconBox.Children.Add(badge);

        var title = new TextBlock
        {
            MaxWidth = 150,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["BodyTextBlockStyle"],
            Visibility = titles ? Visibility.Visible : Visibility.Collapsed,
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(iconBox);
        content.Children.Add(title);

        bool top = Context.Settings.Position == BarPosition.Top;
        var indicator = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            Margin = new Thickness(0, 1, 0, 1),
        };
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Stretch, MinWidth = 32 };
        grid.Children.Add(content);
        grid.Children.Add(indicator);

        var button = BarButton(grid);
        button.Padding = new Thickness(titles ? 10 : 6, 0, titles ? 12 : 6, 0);
        button.VerticalContentAlignment = VerticalAlignment.Stretch; // the indicator sits at the edge
        var entry = new Entry
        {
            Button = button, Icon = icon, Title = title, Indicator = indicator,
            Badge = badge, BadgeText = badgeText, IsGroup = isGroup, Windows = [w],
        };

        if (isGroup) button.Click += (_, _) => ShowGroup(entry);
        else
        {
            button.Click += (_, _) => Context.Windows.Activate(entry.First);
            OnMiddleClick(button, () => WindowTracker.Close(entry.First));
        }
        // built when it opens, so recent files and the pin state are current
        var flyout = new MenuFlyout { ShouldConstrainToRootBounds = false };
        flyout.Opening += (_, _) => FillMenu(flyout, entry);
        button.ContextFlyout = flyout;
        return entry;
    }

    /// <summary>
    /// Like the Windows taskbar: the app's recent files, then the app itself (starts a new
    /// window), pin or unpin, and close.
    /// </summary>
    void FillMenu(MenuFlyout menu, Entry entry)
    {
        menu.Items.Clear();
        TrackedWindow w = entry.First;

        string? launch = AppMenus.LaunchTarget(w);
        if (launch != null)
        {
            var app = new MenuFlyoutItem
            {
                Text = GroupName(w),
                Icon = w.IconSource != null ? new ImageIcon { Source = IconLoader.Get(w.IconSource, Context.Pixels(16)) } : null,
            };
            ToolTipService.SetToolTip(app, "Open a new window");
            app.Click += (_, _) => Launcher.Start(launch);
            menu.Items.Add(app);
        }

        string? target = PinTarget(w);
        if (target != null)
        {
            if (IsPinned(target)) menu.Items.Add(MenuItem("Unpin from bar", "\uE77A", () => Unpin(target)));
            else menu.Items.Add(MenuItem("Pin to bar", "\uE718", () => PinWindow(w)));
        }

        menu.Items.Add(entry.Windows.Count > 1
            ? MenuItem("Close all windows", "\uE8BB", () => entry.Windows.ToList().ForEach(WindowTracker.Close))
            : MenuItem("Close window", "\uE8BB", () => WindowTracker.Close(w)));

        AppMenus.FillRecent(menu, w.AppId, w.ProcessPath, Context.Pixels(16));
    }

    /// <summary>A group's menu: one entry per window; middle-click closes one.</summary>
    void ShowGroup(Entry entry)
    {
        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        foreach (TrackedWindow w in entry.Windows)
        {
            var item = new MenuFlyoutItem
            {
                Text = string.IsNullOrWhiteSpace(w.Title) ? "(untitled)" : w.Title,
                Icon = w.IconSource != null ? new ImageIcon { Source = IconLoader.Get(w.IconSource, Context.Pixels(16)) } : null,
            };
            if (w.Handle == Context.Windows.Foreground && !w.Minimized) item.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            item.Click += (_, _) => Context.Windows.Activate(w);
            item.PointerReleased += (_, e) =>
            {
                if (e.GetCurrentPoint(item).Properties.PointerUpdateKind != Microsoft.UI.Input.PointerUpdateKind.MiddleButtonReleased) return;
                WindowTracker.Close(w);
                menu.Hide();
            };
            menu.Items.Add(item);
        }
        menu.ShowAt(entry.Button);
    }

    void UpdateLook(Entry entry)
    {
        List<TrackedWindow> windows = entry.Windows;
        bool active = windows.Any(w => w.Handle == Context.Windows.Foreground && !w.Minimized);
        bool allMinimized = windows.All(w => w.Minimized);
        if (entry.IsGroup)
        {
            entry.Title.Text = GroupName(entry.First);
            entry.BadgeText.Text = windows.Count.ToString();
            ToolTipService.SetToolTip(entry.Button, string.Join("\n", windows.Select(w => w.Title)));
        }
        else
        {
            entry.Title.Text = entry.First.Title;
            ToolTipService.SetToolTip(entry.Button, entry.First.Title);
        }
        entry.Icon.Opacity = allMinimized ? 0.55 : 1.0;
        entry.Button.Background = active
            ? (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"]
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        entry.Indicator.Width = active ? 16 : entry.IsGroup ? 10 : 6;
        entry.Indicator.Background = (Brush)Application.Current.Resources[active ? "AccentFillColorDefaultBrush" : "TextFillColorTertiaryBrush"];
    }

    /// <summary>The app's name for a group button, e.g. "Microsoft Edge".</summary>
    static string GroupName(TrackedWindow w) =>
        w.ProcessPath != null && !w.ProcessPath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)
            ? Launcher.DisplayNameFor(w.ProcessPath)
            : w.Title;

    // ---------- pinning ----------
    static bool SameTarget(PinnedApp p, string target) =>
        string.Equals(Launcher.ResolvePath(p.Path) ?? p.Path, target, StringComparison.OrdinalIgnoreCase);

    bool IsPinned(string target) => Context.Settings.Pinned.SelectMany(p => p.Apps()).Any(p => SameTarget(p, target));

    /// <summary>Removes the app from the bar, also from inside a group.</summary>
    void Unpin(string target) => Context.App.Store.Update(s =>
    {
        s.Pinned.RemoveAll(p => !p.IsGroup && SameTarget(p, target));
        foreach (PinnedApp g in s.Pinned.Where(p => p.IsGroup)) g.Items!.RemoveAll(p => SameTarget(p, target));
    });

    static string? PinTarget(TrackedWindow w) =>
        w.AppId != null && (w.ProcessPath?.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ?? true)
            ? @"shell:AppsFolder\" + w.AppId
            : w.ProcessPath;

    void PinWindow(TrackedWindow w)
    {
        string? target = PinTarget(w);
        if (target == null) return;
        string name = target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ? w.Title : Launcher.DisplayNameFor(target);
        Context.App.Store.Update(s => s.Pinned.Add(new PinnedApp { Name = name, Path = target }));
    }

    public override void Dispose()
    {
        Context.Windows.Changed -= Update;
        if (zones != null) zones.SizeChanged -= OnRoomChanged;
    }
}
