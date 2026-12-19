using Barcraft.Bar;
using Barcraft.Core;
using Barcraft.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Barcraft;

/// <summary>Owns the shared services, the bars (one per chosen monitor) and the settings window.</summary>
public partial class App : Application
{
    public static App? Instance { get; private set; }

    public DispatcherQueue Dispatcher { get; }
    public SettingsStore Store { get; }
    public WindowTracker Windows { get; }
    public SystemStats Stats { get; }
    public MediaService Media { get; }

    /// <summary>The bars that are open now, one per monitor.</summary>
    public IReadOnlyList<BarWindow> Bars => bars;

    readonly List<BarWindow> bars = [];
    SettingsWindow? settings;
    DispatcherQueueTimer? displayTimer;
    string barLayout = "";
    bool exiting;
    readonly string[] args;

    public App(string[] args)
    {
        this.args = args;
        Instance = this;
        InitializeComponent();
        Dispatcher = DispatcherQueue.GetForCurrentThread();
        Store = new SettingsStore(Dispatcher);
        Windows = new WindowTracker(Dispatcher);
        Stats = new SystemStats(Dispatcher);
        Media = new MediaService(Dispatcher);
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs e)
    {
        Store.Load();
        if (Store.IsFirstRun) Autostart.IsEnabled = true;
        else Autostart.Repair();

        Windows.Start();
        Stats.Wanted = ModuleIds.StatsNeeded(Store.Current.Modules);
        Stats.Start();
        Media.Start();

        // subscribed before any bar, so bars are added or removed before they apply new settings
        Store.Changed += () =>
        {
            Stats.Wanted = ModuleIds.StatsNeeded(Store.Current.Modules);
            SyncBars();
        };
        SyncBars();

        if (Store.IsFirstRun || args.Contains("--settings")) ShowSettings(welcome: Store.IsFirstRun);
        else if (Store.LoadError != null) ShowSettings();
    }

    /// <summary>Opens a bar on each monitor the settings ask for and closes the others.</summary>
    void SyncBars()
    {
        if (exiting) return;
        List<MonitorInfo> targets = Monitors.ForSetting(Store.Current.Monitor);
        string layout = string.Join(";", targets.Select(m => m.Device));
        if (layout == barLayout && bars.Count > 0) return;
        barLayout = layout;

        // open the new bars first: closing the last window would end the app
        foreach (MonitorInfo m in targets.Where(m => !bars.Any(b => b.Device.Equals(m.Device, StringComparison.OrdinalIgnoreCase))))
        {
            var bar = new BarWindow(this, m.Device);
            bars.Add(bar);
            bar.Activate();
        }
        foreach (BarWindow old in bars.Where(b => !targets.Any(m => m.Device.Equals(b.Device, StringComparison.OrdinalIgnoreCase))).ToList())
        {
            bars.Remove(old);
            old.Close();
        }
        if (targets.Count == 0 && bars.Count == 0)
        {
            // no monitor reported (e.g. while the display wakes up): keep one bar on the main screen
            var bar = new BarWindow(this, "");
            bars.Add(bar);
            bar.Activate();
        }
    }

    /// <summary>A monitor was plugged in or out, or the layout changed: check again shortly.</summary>
    public void OnDisplayChanged()
    {
        if (displayTimer == null)
        {
            displayTimer = Dispatcher.CreateTimer();
            displayTimer.Interval = TimeSpan.FromMilliseconds(600);
            displayTimer.IsRepeating = false;
            displayTimer.Tick += (_, _) =>
            {
                barLayout = ""; // monitor handles may have changed even if the names did not
                SyncBars();
                foreach (BarWindow b in bars) b.RefreshForDisplay();
            };
        }
        displayTimer.Stop();
        displayTimer.Start();
    }

    public void RunOnUi(Action<App> action) => Dispatcher.TryEnqueue(() => action(this));

    public void ShowSettings(bool welcome = false)
    {
        if (settings == null)
        {
            settings = new SettingsWindow(this, welcome);
            settings.Closed += (_, _) => settings = null;
        }
        settings.Activate();
        settings.BringToFront();
    }

    public void ExitApp()
    {
        exiting = true;
        Store.SaveNow();
        settings?.Close();
        foreach (BarWindow b in bars.ToList()) b.Close();
        bars.Clear();
        Windows.Dispose();
        Stats.Dispose();
        Exit();
    }

    void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // keep the bar running and leave a note for troubleshooting
        try
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            File.AppendAllText(Path.Combine(SettingsStore.Folder, "error.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {e.Exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
        e.Handled = true;
    }
}
