using Barcraft.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using WinRT.Interop;

namespace Barcraft.Bar;

/// <summary>The bar: a borderless, always-on-top window docked to the edge of the primary monitor.</summary>
public sealed partial class BarWindow : Window
{
    readonly App app;
    readonly IntPtr hwnd;
    readonly OverlappedPresenter presenter;
    readonly ShellAppBar appBar;
    readonly BackdropController backdrop;
    readonly BarContext context;
    readonly List<BarModule> modules = [];
    string moduleLayout = "";
    bool closed;

    public IntPtr Handle => hwnd;
    /// <summary>Device name of the monitor this bar belongs to ("" = main monitor).</summary>
    public string Device { get; }
    /// <summary>The monitor the bar is on now.</summary>
    public IntPtr Monitor => Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);

    public BarWindow(App app, string device)
    {
        this.app = app;
        Device = device;
        InitializeComponent();
        hwnd = WindowNative.GetWindowHandle(this);
        context = new BarContext { App = app, Window = this };

        presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.Title = "Barcraft";

        // no taskbar button, no Alt+Tab entry
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, (ex | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW);
        // no window frame at all: a borderless WinUI window keeps a thin frame that Windows
        // draws in a light color, which shows up as a white line on a dark bar
        long style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE);
        Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, style & ~(Native.WS_BORDER | Native.WS_DLGFRAME | Native.WS_THICKFRAME));
        Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        // no Windows 11 window border
        uint none = Native.DWMWA_COLOR_NONE;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_BORDER_COLOR, ref none, sizeof(uint));

        backdrop = new BackdropController(this);
        appBar = new ShellAppBar(hwnd);
        appBar.PositionChanged += () => DispatcherQueue.TryEnqueue(UpdatePosition);
        appBar.DisplayChanged += () => DispatcherQueue.TryEnqueue(app.OnDisplayChanged);
        appBar.FullScreenChanged += fullScreen => DispatcherQueue.TryEnqueue(() => presenter.IsAlwaysOnTop = !fullScreen);

        Root.ActualThemeChanged += (_, _) => ApplyBackdrop();
        Closed += (_, _) => Shutdown();
        app.Store.Changed += ApplySettings;

        ApplySettings();
    }

    /// <summary>Monitors or scaling changed: reload icons at the new size and lay out again.</summary>
    public void RefreshForDisplay()
    {
        if (closed) return;
        IconLoader.ClearCache();
        moduleLayout = ""; // rebuild, so per-monitor window lists start fresh
        ApplySettings();
    }

    // ---------- settings ----------
    void ApplySettings()
    {
        if (closed) return;
        BarSettings s = app.Store.Current;
        context.Scale = Native.GetDpiForWindow(hwnd) / 96.0;

        Root.RequestedTheme = s.Theme switch
        {
            BarTheme.Light => ElementTheme.Light,
            BarTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ApplyBackdrop();

        bool floating = s.Style == BarStyle.Floating;
        int corner = floating ? Native.DWMWCP_ROUND : Native.DWMWCP_DONOTROUND;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        EdgeLine.Visibility = floating ? Visibility.Collapsed : Visibility.Visible;
        EdgeLine.VerticalAlignment = s.Position == BarPosition.Top ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Zones.Padding = floating ? new Thickness(6, 3, 6, 3) : new Thickness(8, 3, 8, 3);

        BuildModules(s);
        UpdatePosition();
    }

    void ApplyBackdrop()
    {
        BarSettings s = app.Store.Current;
        // whatever frame Windows still draws follows the bar's theme, never light on dark
        int dark = Root.ActualTheme == ElementTheme.Dark ? 1 : 0;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        bool ok = s.Backdrop != BarBackdrop.Solid && backdrop.Apply(s.Backdrop, Root.ActualTheme);
        SolidFill.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
    }

    void BuildModules(BarSettings s)
    {
        // rebuild only when the module list changed; otherwise just refresh them
        string layout = string.Join(";", s.Modules.Where(m => m.Enabled).Select(m => m.Id + ":" + m.Zone))
                        + "|" + s.Position + "|" + s.ShowWindowTitles + "|" + context.Scale + "|" + s.OnlyWindowsOfThisMonitor;
        if (layout == moduleLayout)
        {
            foreach (BarModule m in modules) m.Refresh();
            return;
        }
        moduleLayout = layout;
        foreach (BarModule m in modules) m.Dispose();
        modules.Clear();
        LeftZone.Children.Clear();
        CenterZone.Children.Clear();
        RightZone.Children.Clear();

        foreach (ModuleSetting ms in s.Modules.Where(m => m.Enabled))
        {
            BarModule? module = ms.Id switch
            {
                ModuleIds.Start => new StartModule(context),
                ModuleIds.Pinned => new PinnedModule(context),
                ModuleIds.Windows => new WindowsModule(context),
                ModuleIds.Media => new MediaModule(context),
                ModuleIds.Cpu => new StatModule(context, PercentStat.Cpu),
                ModuleIds.Memory => new StatModule(context, PercentStat.Memory),
                ModuleIds.Gpu => new StatModule(context, PercentStat.Gpu),
                ModuleIds.GpuMemory => new StatModule(context, PercentStat.GpuMemory),
                ModuleIds.Disk => new RateModule(context, network: false),
                ModuleIds.Network => new RateModule(context, network: true),
                ModuleIds.Battery => new BatteryModule(context),
                ModuleIds.Desktop => new DesktopModule(context),
                ModuleIds.Separator => new SeparatorModule(context),
                ModuleIds.Space => new SpaceModule(context),
                ModuleIds.Clock => new ClockModule(context),
                _ => null,
            };
            if (module == null) continue;
            modules.Add(module);
            StackPanel zone = ms.Zone switch { ModuleZone.Center => CenterZone, ModuleZone.Right => RightZone, _ => LeftZone };
            zone.Children.Add(module.View);
        }
    }

    // ---------- position ----------
    void UpdatePosition()
    {
        if (closed) return;
        BarSettings s = app.Store.Current;
        MonitorInfo? monitor = Monitors.Find(Device);
        if (monitor == null) return;

        // the scaling of the monitor the bar goes to (the window may still be on another one)
        double scale = Native.GetDpiForMonitor(monitor.Handle, Native.MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0
            ? dpi / 96.0
            : Native.GetDpiForWindow(hwnd) / 96.0;
        bool top = s.Position == BarPosition.Top;
        bool floating = s.Style == BarStyle.Floating;
        int height = (int)Math.Round(s.Height * scale);
        int margin = floating ? (int)Math.Round(8 * scale) : 0;

        Native.RECT area = appBar.Place(monitor.Bounds, top, height + margin, s.ReserveSpace);
        var rect = new RectInt32(
            area.Left + margin,
            top ? area.Top + margin : area.Top,
            area.Width - 2 * margin,
            height);
        AppWindow.MoveAndResize(rect);
        appBar.NotifyMoved();

        // moved to a monitor with other scaling
        double windowScale = Native.GetDpiForWindow(hwnd) / 96.0;
        if (Math.Abs(windowScale - context.Scale) > 0.001) ApplySettings();
    }

    // ---------- context menu ----------
    void Root_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        void Add(string text, string glyph, Action click)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        Add("Barcraft settings", "\uE713", () => app.ShowSettings());
        Add("Task Manager", "\uE9D9", Launcher.OpenTaskManager);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Exit Barcraft", "\uE7E8", app.ExitApp);
        menu.ShowAt(Root, e.GetPosition(Root));
        e.Handled = true;
    }

    // ---------- drop files to pin them ----------
    void Root_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Link;
        e.DragUIOverride.Caption = "Pin to Barcraft";
        DropHint.Visibility = Visibility.Visible;
        Root.DragLeave -= HideDropHint;
        Root.DragLeave += HideDropHint;
    }

    void HideDropHint(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    async void Root_Drop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        var added = new List<PinnedApp>();
        foreach (IStorageItem item in items)
        {
            if (string.IsNullOrEmpty(item.Path)) continue;
            string name = item is StorageFolder ? item.Name : Launcher.DisplayNameFor(item.Path);
            added.Add(new PinnedApp { Name = name, Path = item.Path });
        }
        if (added.Count > 0) app.Store.Update(s => s.Pinned.AddRange(added));
    }

    // ---------- shutdown ----------
    void Shutdown()
    {
        if (closed) return;
        closed = true;
        app.Store.Changed -= ApplySettings;
        foreach (BarModule m in modules) m.Dispose();
        modules.Clear();
        appBar.Dispose();
        backdrop.Dispose();
    }
}
