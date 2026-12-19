using Barcraft.Bar;
using Barcraft.Core;
using Barcraft.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Barcraft;

/// <summary>Owns the shared services, the bar and the settings window.</summary>
public partial class App : Application
{
    public static App? Instance { get; private set; }

    public DispatcherQueue Dispatcher { get; }
    public SettingsStore Store { get; }
    public WindowTracker Windows { get; }
    public SystemStats Stats { get; }
    public MediaService Media { get; }

    BarWindow? bar;
    SettingsWindow? settings;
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
        Store.Changed += () => Stats.Wanted = ModuleIds.StatsNeeded(Store.Current.Modules);
        Stats.Start();
        Media.Start();

        bar = new BarWindow(this);
        bar.Activate();

        if (Store.IsFirstRun || args.Contains("--settings")) ShowSettings(welcome: Store.IsFirstRun);
        else if (Store.LoadError != null) ShowSettings();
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
        Store.SaveNow();
        settings?.Close();
        bar?.Close();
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
