using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;

namespace Barcraft.Settings;

public sealed partial class GeneralPage : Page
{
    PageContext? ctx;
    bool loading;

    public GeneralPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ctx = (PageContext)e.Parameter;
        WelcomeBar.IsOpen = ctx.Welcome;
        if (ctx.App.Store.LoadError is string err)
        {
            ErrorBar.Message = $"Barcraft uses its defaults until the file is fixed. {err}";
            ErrorBar.IsOpen = true;
        }
        Load();
    }

    void Load()
    {
        loading = true;
        BarSettings s = ctx!.App.Store.Current;
        LoadMonitors(s.Monitor);
        OwnWindowsSwitch.IsOn = s.OnlyWindowsOfThisMonitor;
        StyleBox.SelectedIndex = (int)s.Style;
        PositionBox.SelectedIndex = (int)s.Position;
        BackdropBox.SelectedIndex = (int)s.Backdrop;
        ThemeBox.SelectedIndex = (int)s.Theme;
        HeightSlider.Value = s.Height;
        HeightText.Text = s.Height.ToString();
        TaskbarBox.SelectedIndex = (int)s.TaskbarMode;
        AutoHideBox.SelectedIndex = (int)s.AutoHide;
        ReserveSwitch.IsOn = s.ReserveSpace;
        UpdateReserveCard(s.AutoHide);
        TitlesSwitch.IsOn = s.ShowWindowTitles;
        GroupingBox.SelectedIndex = (int)s.WindowGrouping;
        FullscreenSwitch.IsOn = s.HideOnFullscreen;
        SecondsSwitch.IsOn = s.ClockShowSeconds;
        DateSwitch.IsOn = s.ClockShowDate;
        AutostartSwitch.IsOn = Autostart.IsEnabled;
        loading = false;
    }

    void OnChanged(object sender, RoutedEventArgs e)
    {
        if (loading || ctx == null) return;
        ctx.App.Store.Update(s =>
        {
            if (MonitorBox.SelectedIndex >= 0 && MonitorBox.SelectedIndex < monitorValues.Count)
                s.Monitor = monitorValues[MonitorBox.SelectedIndex];
            s.OnlyWindowsOfThisMonitor = OwnWindowsSwitch.IsOn;
            s.Style = (BarStyle)Math.Max(0, StyleBox.SelectedIndex);
            s.Position = (BarPosition)Math.Max(0, PositionBox.SelectedIndex);
            s.Backdrop = (BarBackdrop)Math.Max(0, BackdropBox.SelectedIndex);
            s.Theme = (BarTheme)Math.Max(0, ThemeBox.SelectedIndex);
            s.TaskbarMode = (TaskbarMode)Math.Max(0, TaskbarBox.SelectedIndex);
            s.AutoHide = (AutoHideMode)Math.Max(0, AutoHideBox.SelectedIndex);
            s.ReserveSpace = ReserveSwitch.IsOn;
            s.ShowWindowTitles = TitlesSwitch.IsOn;
            s.WindowGrouping = (WindowGrouping)Math.Max(0, GroupingBox.SelectedIndex);
            s.HideOnFullscreen = FullscreenSwitch.IsOn;
            s.ClockShowSeconds = SecondsSwitch.IsOn;
            s.ClockShowDate = DateSwitch.IsOn;
        });
        UpdateReserveCard((AutoHideMode)Math.Max(0, AutoHideBox.SelectedIndex));
    }

    /// <summary>A bar that hides itself never keeps space free, so the switch does nothing then.</summary>
    void UpdateReserveCard(AutoHideMode autoHide) => ReserveCard.IsEnabled = autoHide == AutoHideMode.Never;

    /// <summary>The setting value behind each entry of the monitor list.</summary>
    readonly List<string> monitorValues = [];

    void LoadMonitors(string current)
    {
        List<MonitorInfo> all = Monitors.All();
        monitorValues.Clear();
        MonitorBox.Items.Clear();
        void Add(string label, string value)
        {
            MonitorBox.Items.Add(label);
            monitorValues.Add(value);
        }
        Add("Main monitor", MonitorSetting.Primary);
        Add("All monitors", MonitorSetting.All);
        foreach (MonitorInfo m in all) Add(m.Label, m.Device);
        // a monitor that was chosen before but is not connected now stays selectable
        if (current != MonitorSetting.Primary && current != MonitorSetting.All
            && !all.Any(m => string.Equals(m.Device, current, StringComparison.OrdinalIgnoreCase)))
            Add($"{current.TrimStart('\\', '.')} (not connected, main monitor is used)", current);

        int index = monitorValues.FindIndex(v => string.Equals(v, current, StringComparison.OrdinalIgnoreCase));
        MonitorBox.SelectedIndex = index < 0 ? 0 : index;
        // the window list option only matters with more than one monitor
        OwnWindowsCard.Visibility = all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnHeightChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (HeightText != null) HeightText.Text = ((int)e.NewValue).ToString();
        if (loading || ctx == null) return;
        ctx.App.Store.Update(s => s.Height = (int)e.NewValue);
    }

    void OnAutostartToggled(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Autostart.IsEnabled = AutostartSwitch.IsOn;
    }

    async void OnReset(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Restore defaults?",
            Content = "All settings and pinned apps go back to how Barcraft started.",
            PrimaryButtonText = "Restore defaults",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        ctx!.App.Store.Reset();
        Load();
    }
}
