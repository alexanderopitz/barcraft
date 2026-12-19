using System.Globalization;
using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Barcraft.Bar;

// ============================================================================================
// Start
// ============================================================================================
public sealed class StartModule : BarModule
{
    readonly Button button;
    public override FrameworkElement View => button;

    public StartModule(BarContext c) : base(c)
    {
        // a Windows-style logo from four rounded tiles in the accent color
        var logo = new Grid { Width = 18, Height = 18, RowSpacing = 2, ColumnSpacing = 2 };
        logo.RowDefinitions.Add(new RowDefinition());
        logo.RowDefinitions.Add(new RowDefinition());
        logo.ColumnDefinitions.Add(new ColumnDefinition());
        logo.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 4; i++)
        {
            var tile = new Rectangle
            {
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
            };
            Grid.SetRow(tile, i / 2);
            Grid.SetColumn(tile, i % 2);
            logo.Children.Add(tile);
        }
        button = BarButton(logo, "Start");
        button.Padding = new Thickness(12, 0, 12, 0);
        button.Click += (_, _) => Launcher.OpenStartMenu();
    }
}

// ============================================================================================
// Pinned apps
// ============================================================================================
public sealed class PinnedModule : BarModule
{
    readonly StackPanel panel = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly List<(PinnedApp App, Button Button, Border Dot)> items = [];
    public override FrameworkElement View => panel;

    public PinnedModule(BarContext c) : base(c)
    {
        Context.Windows.Changed += UpdateRunning;
        Refresh();
    }

    public override void Refresh()
    {
        panel.Children.Clear();
        items.Clear();
        foreach (PinnedApp app in Context.Settings.Pinned)
        {
            var icon = new Image
            {
                Width = 24,
                Height = 24,
                Source = IconLoader.ForTarget(app.Path, Context.Pixels(24)),
            };
            var dot = new Border
            {
                Width = 6,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
                VerticalAlignment = Context.Settings.Position == BarPosition.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 1),
                Visibility = Visibility.Collapsed,
            };
            var grid = new Grid { Width = 32, VerticalAlignment = VerticalAlignment.Stretch };
            grid.Children.Add(new Viewbox { Child = icon, Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center });
            grid.Children.Add(dot);

            var button = BarButton(grid, app.Name);
            button.Padding = new Thickness(4, 0, 4, 0);
            button.VerticalContentAlignment = VerticalAlignment.Stretch; // the dot sits at the edge
            button.Click += (_, _) => Open(app);
            OnMiddleClick(button, () => Launcher.Start(app.Path, app.Arguments));
            button.ContextFlyout = Menu(
                MenuItem("Open", "\uE8A7", () => Launcher.Start(app.Path, app.Arguments)),
                MenuItem("Run as administrator", "\uE7EF", () => Launcher.Start(app.Path, app.Arguments, asAdmin: true)),
                MenuItem("Open file location", "\uE838", () => Launcher.ShowInFolder(app.Path)),
                new MenuFlyoutSeparator(),
                MenuItem("Unpin from bar", "\uE77A", () => Context.App.Store.Update(s => s.Pinned.Remove(app))));
            panel.Children.Add(button);
            items.Add((app, button, dot));
        }
        UpdateRunning();
    }

    void Open(PinnedApp app)
    {
        // a running app is brought to the front instead of starting a second copy
        string? path = Launcher.ResolvePath(app.Path);
        TrackedWindow? w = path == null ? null : Context.Windows.Windows.FirstOrDefault(x => string.Equals(x.ProcessPath, path, StringComparison.OrdinalIgnoreCase));
        if (w != null) Context.Windows.Activate(w);
        else Launcher.Start(app.Path, app.Arguments);
    }

    void UpdateRunning()
    {
        foreach (var (app, _, dot) in items)
            dot.Visibility = Context.Windows.IsRunning(Launcher.ResolvePath(app.Path)) ? Visibility.Visible : Visibility.Collapsed;
    }

    public override void Dispose() => Context.Windows.Changed -= UpdateRunning;
}

// ============================================================================================
// Open windows
// ============================================================================================
public sealed class WindowsModule : BarModule
{
    readonly StackPanel panel = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Dictionary<IntPtr, WindowButton> buttons = [];
    public override FrameworkElement View => panel;

    sealed class WindowButton
    {
        public required Button Button { get; init; }
        public required Image Icon { get; init; }
        public required TextBlock Title { get; init; }
        public required Border Indicator { get; init; }
        public required TrackedWindow Window { get; set; }
    }

    public WindowsModule(BarContext c) : base(c)
    {
        Context.Windows.Changed += Update;
        Update();
    }

    public override void Refresh()
    {
        panel.Children.Clear();
        buttons.Clear();
        Update();
    }

    void Update()
    {
        var windows = Context.Windows.Windows;
        var alive = windows.Select(w => w.Handle).ToHashSet();
        foreach (IntPtr gone in buttons.Keys.Where(h => !alive.Contains(h)).ToList())
        {
            panel.Children.Remove(buttons[gone].Button);
            buttons.Remove(gone);
        }

        for (int i = 0; i < windows.Count; i++)
        {
            TrackedWindow w = windows[i];
            if (!buttons.TryGetValue(w.Handle, out WindowButton? wb))
            {
                wb = Create(w);
                buttons[w.Handle] = wb;
            }
            wb.Window = w;
            int index = panel.Children.IndexOf(wb.Button);
            if (index != i)
            {
                if (index >= 0) panel.Children.RemoveAt(index);
                panel.Children.Insert(Math.Min(i, panel.Children.Count), wb.Button);
            }
            UpdateLook(wb);
        }
    }

    WindowButton Create(TrackedWindow w)
    {
        bool titles = Context.Settings.ShowWindowTitles;
        var icon = new Image
        {
            Width = 20,
            Height = 20,
            Source = w.IconSource != null ? IconLoader.Get(w.IconSource, Context.Pixels(20)) : null,
        };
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
        content.Children.Add(icon);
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
        var wb = new WindowButton { Button = button, Icon = icon, Title = title, Indicator = indicator, Window = w };
        button.Click += (_, _) => Context.Windows.Activate(wb.Window);
        OnMiddleClick(button, () => WindowTracker.Close(wb.Window));

        var pin = MenuItem("Pin to bar", "\uE718", () => PinWindow(wb.Window));
        var flyout = Menu(pin, new MenuFlyoutSeparator(), MenuItem("Close window", "\uE8BB", () => WindowTracker.Close(wb.Window)));
        flyout.Opening += (_, _) => pin.IsEnabled = CanPin(wb.Window);
        button.ContextFlyout = flyout;
        return wb;
    }

    void UpdateLook(WindowButton wb)
    {
        TrackedWindow w = wb.Window;
        bool active = w.Handle == Context.Windows.Foreground && !w.Minimized;
        wb.Title.Text = w.Title;
        ToolTipService.SetToolTip(wb.Button, w.Title);
        wb.Icon.Opacity = w.Minimized ? 0.55 : 1.0;
        wb.Button.Background = active
            ? (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"]
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        wb.Indicator.Width = active ? 16 : 6;
        wb.Indicator.Background = (Brush)Application.Current.Resources[active ? "AccentFillColorDefaultBrush" : "TextFillColorTertiaryBrush"];
    }

    bool CanPin(TrackedWindow w)
    {
        string? target = PinTarget(w);
        return target != null && !Context.Settings.Pinned.Any(p => string.Equals(Launcher.ResolvePath(p.Path) ?? p.Path, target, StringComparison.OrdinalIgnoreCase));
    }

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

    public override void Dispose() => Context.Windows.Changed -= Update;
}

// ============================================================================================
// Media
// ============================================================================================
public sealed class MediaModule : BarModule
{
    readonly StackPanel root = new() { Orientation = Orientation.Horizontal, Spacing = 2, Visibility = Visibility.Collapsed };
    readonly Border cover;
    readonly TextBlock title, artist;
    readonly FontIcon playIcon;
    public override FrameworkElement View => root;

    public MediaModule(BarContext c) : base(c)
    {
        cover = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(4),
            Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
        };
        title = new TextBlock { Style = (Style)Application.Current.Resources["BarValueTextStyle"], MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        artist = new TextBlock { Style = (Style)Application.Current.Resources["BarCaptionTextStyle"], MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(artist);
        var info = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        info.Children.Add(cover);
        info.Children.Add(text);
        var infoButton = BarButton(info);
        infoButton.Click += (_, _) => ShowPlayer();

        playIcon = new FontIcon { Glyph = "\uE768", FontSize = 14 };
        root.Children.Add(infoButton);
        root.Children.Add(IconButton("\uE892", "Previous", () => Context.App.Media.Previous()));
        root.Children.Add(IconButton(playIcon, "Play / pause", () => Context.App.Media.PlayPause()));
        root.Children.Add(IconButton("\uE893", "Next", () => Context.App.Media.Next()));

        Context.App.Media.Changed += Update;
        Update();
    }

    static Button IconButton(object glyphOrIcon, string tip, Action click)
    {
        object content = glyphOrIcon is string g ? new FontIcon { Glyph = g, FontSize = 14 } : glyphOrIcon;
        var b = new Button { Content = content, Style = (Style)Application.Current.Resources["BarIconButtonStyle"] };
        ToolTipService.SetToolTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    void Update()
    {
        var m = Context.App.Media;
        root.Visibility = m.HasSession ? Visibility.Visible : Visibility.Collapsed;
        title.Text = m.Title;
        artist.Text = m.Artist;
        artist.Visibility = string.IsNullOrEmpty(m.Artist) ? Visibility.Collapsed : Visibility.Visible;
        playIcon.Glyph = m.IsPlaying ? "\uE769" : "\uE768";
        cover.Child = m.Cover != null ? new Image { Source = m.Cover, Stretch = Stretch.UniformToFill } : new FontIcon { Glyph = "\uE8D6", FontSize = 14 };
    }

    void ShowPlayer()
    {
        // match the media source (e.g. "Spotify.exe", "MSEdge", "chrome") to an open window
        string? source = Context.App.Media.SourceAppId;
        if (string.IsNullOrEmpty(source)) return;
        string key = System.IO.Path.GetFileNameWithoutExtension(source.Split('!')[0]);
        TrackedWindow? w = Context.Windows.Windows.FirstOrDefault(x =>
            (x.ProcessPath != null && System.IO.Path.GetFileNameWithoutExtension(x.ProcessPath).Equals(key, StringComparison.OrdinalIgnoreCase))
            || (x.AppId != null && x.AppId.StartsWith(source.Split('!')[0], StringComparison.OrdinalIgnoreCase)));
        if (w != null) Context.Windows.Activate(w);
    }

    public override void Dispose() => Context.App.Media.Changed -= Update;
}

// ============================================================================================
// CPU and memory
// ============================================================================================
public sealed class StatModule : BarModule
{
    readonly bool memory;
    readonly Button button;
    readonly TextBlock value;
    readonly ProgressBar bar;
    public override FrameworkElement View => button;

    public StatModule(BarContext c, bool memory) : base(c)
    {
        this.memory = memory;
        var caption = new TextBlock { Text = memory ? "RAM" : "CPU", Style = (Style)Application.Current.Resources["BarCaptionTextStyle"], FontSize = 11 };
        value = new TextBlock { Style = (Style)Application.Current.Resources["BarValueTextStyle"], FontSize = 13, MinWidth = 34 };
        bar = new ProgressBar { Width = 34, Minimum = 0, Maximum = 100, MinHeight = 2, Height = 2 };
        var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(caption);
        stack.Children.Add(value);
        stack.Children.Add(bar);
        button = BarButton(stack);
        button.Click += (_, _) => Launcher.OpenTaskManager();
        Context.App.Stats.Updated += Update;
        Update();
    }

    void Update()
    {
        var s = Context.App.Stats;
        double pct = memory ? s.MemoryPercent : s.CpuPercent;
        value.Text = $"{Math.Round(pct):0} %";
        bar.Value = pct;
        ToolTipService.SetToolTip(button, memory
            ? $"Memory: {s.MemoryUsedGb:0.0} of {s.MemoryTotalGb:0.0} GB in use\nClick: Task Manager"
            : $"Processor: {pct:0} %\nClick: Task Manager");
    }

    public override void Dispose() => Context.App.Stats.Updated -= Update;
}

// ============================================================================================
// Clock
// ============================================================================================
public sealed class ClockModule : BarModule
{
    readonly Button button;
    readonly TextBlock time, date;
    readonly DispatcherTimer timer = new();
    public override FrameworkElement View => button;

    public ClockModule(BarContext c) : base(c)
    {
        time = new TextBlock { Style = (Style)Application.Current.Resources["BarValueTextStyle"], FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
        date = new TextBlock { Style = (Style)Application.Current.Resources["BarCaptionTextStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        var stack = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(time);
        stack.Children.Add(date);
        button = BarButton(stack);
        button.Padding = new Thickness(10, 0, 10, 0);
        button.Click += (_, _) => Launcher.OpenNotificationCenter();
        timer.Tick += (_, _) => Update();
        Refresh();
    }

    public override void Refresh()
    {
        date.Visibility = Context.Settings.ClockShowDate ? Visibility.Visible : Visibility.Collapsed;
        timer.Interval = TimeSpan.FromSeconds(Context.Settings.ClockShowSeconds ? 1 : 10);
        timer.Start();
        Update();
    }

    void Update()
    {
        DateTime now = DateTime.Now;
        var culture = CultureInfo.CurrentCulture;
        time.Text = now.ToString(Context.Settings.ClockShowSeconds ? culture.DateTimeFormat.LongTimePattern : culture.DateTimeFormat.ShortTimePattern, culture);
        date.Text = now.ToString(culture.DateTimeFormat.ShortDatePattern, culture);
        ToolTipService.SetToolTip(button, now.ToString("D", culture) + "\nClick: notifications and calendar");
    }

    public override void Dispose() => timer.Stop();
}
