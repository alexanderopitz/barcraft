using System.Diagnostics;
using System.Reflection;
using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Barcraft.Settings;

public sealed partial class AboutPage : Page
{
    public AboutPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        string version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        int plus = version.IndexOf('+');
        VersionText.Text = "Version " + (plus > 0 ? version[..plus] : version);
        SettingsFileCard.Description = SettingsStore.FilePath;
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        string exe = Environment.ProcessPath ?? "";
        AppIcon.Source = IconLoader.Get(exe, (int)Math.Round(64 * scale));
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
