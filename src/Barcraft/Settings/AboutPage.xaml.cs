using System.Diagnostics;
using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Barcraft.Settings;

public sealed partial class AboutPage : Page
{
    PageContext? ctx;
    bool loading;

    public AboutPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ctx = (PageContext)e.Parameter;
        VersionText.Text = "Version " + Updater.CurrentVersion;
        SettingsFileCard.Description = SettingsStore.FilePath;
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        string exe = Environment.ProcessPath ?? "";
        AppIcon.Source = IconLoader.Get(exe, (int)Math.Round(64 * scale));

        loading = true;
        AutoUpdateSwitch.IsOn = ctx.App.Store.Current.CheckForUpdates;
        loading = false;
        ctx.App.Updates.Changed += ShowUpdateState;
        ShowUpdateState();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (ctx != null) ctx.App.Updates.Changed -= ShowUpdateState;
    }

    void ShowUpdateState()
    {
        if (ctx == null) return;
        Updater u = ctx.App.Updates;
        UpdateInfo? latest = u.Latest;
        bool busy = u.State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing;

        UpdateCard.Header = u.State switch
        {
            UpdateState.Checking => "Checking for updates…",
            UpdateState.Available or UpdateState.Downloading or UpdateState.Installing => $"Barcraft {latest?.Version} is available",
            UpdateState.Failed => "The update did not work",
            UpdateState.UpToDate => "Barcraft is up to date",
            _ => "Updates",
        };
        UpdateCard.Description = u.State switch
        {
            UpdateState.Failed => u.Error,
            UpdateState.UpToDate when latest == null => "No release has been published on GitHub yet." + Checked(u),
            UpdateState.UpToDate => $"Version {Updater.CurrentVersion} is the newest." + Checked(u),
            UpdateState.Idle => "Not checked yet.",
            _ => $"You have version {Updater.CurrentVersion}.",
        };
        UpdateRing.IsActive = busy;
        UpdateRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        CheckButton.IsEnabled = !busy;

        bool offer = latest != null && u.State is UpdateState.Available or UpdateState.Downloading or UpdateState.Installing;
        UpdatePanel.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
        if (!offer || latest == null) return;

        UpdateTitle.Text = u.IsSkipped
            ? $"What's new in Barcraft {latest.Version} (you skipped this version)"
            : $"What's new in Barcraft {latest.Version}";
        UpdateNotes.Text = string.IsNullOrWhiteSpace(latest.Notes) ? "No description." : latest.Notes.Trim();
        ReleaseLink.NavigateUri = Uri.TryCreate(latest.PageUrl, UriKind.Absolute, out Uri? page) ? page : null;
        ReleaseLink.Visibility = ReleaseLink.NavigateUri != null ? Visibility.Visible : Visibility.Collapsed;
        DownloadBar.Visibility = u.State is UpdateState.Downloading or UpdateState.Installing ? Visibility.Visible : Visibility.Collapsed;
        DownloadBar.IsIndeterminate = u.State == UpdateState.Installing;
        DownloadBar.Value = u.Progress;
        InstallButton.IsEnabled = !busy;
        InstallButton.Content = u.State switch
        {
            UpdateState.Downloading => "Downloading…",
            UpdateState.Installing => "Installing…",
            _ => "Update now",
        };
        SkipButton.IsEnabled = !busy && !u.IsSkipped;
    }

    static string Checked(Updater u) => u.LastChecked is DateTime t ? $" Checked at {t:t}." : "";

    async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (ctx != null) await ctx.App.Updates.CheckAsync(manual: true);
    }

    async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (ctx != null) await ctx.App.Updates.InstallAsync();
    }

    void OnSkip(object sender, RoutedEventArgs e) => ctx?.App.Updates.Skip();

    void OnAutoUpdate(object sender, RoutedEventArgs e)
    {
        if (loading || ctx == null) return;
        bool on = AutoUpdateSwitch.IsOn;
        ctx.App.Store.Update(s => s.CheckForUpdates = on);
    }

    void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.Folder}\"") { UseShellExecute = true });
        }
        catch { }
    }
}
