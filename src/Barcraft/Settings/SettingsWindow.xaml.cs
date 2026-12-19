using Barcraft.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using WinRT.Interop;

namespace Barcraft.Settings;

/// <summary>Settings app. Every change applies to the bar at once and is saved automatically.</summary>
public sealed partial class SettingsWindow : Window
{
    readonly App app;
    readonly bool welcome;

    public SettingsWindow(App app, bool welcome)
    {
        this.app = app;
        this.welcome = welcome;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "Barcraft.ico");
        if (File.Exists(icon))
        {
            AppWindow.SetIcon(icon);
            TitleIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(icon));
        }

        // a comfortable size, centered on the screen the window opens on
        double scale = Native.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        int w = (int)(980 * scale), h = (int)(720 * scale);
        DisplayArea area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        AppWindow.MoveAndResize(new RectInt32(
            area.WorkArea.X + (area.WorkArea.Width - w) / 2,
            area.WorkArea.Y + (area.WorkArea.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(640 * scale);
            p.PreferredMinimumHeight = (int)(480 * scale);
        }

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized) p.Restore();
        Native.SetForegroundWindow(WindowNative.GetWindowHandle(this));
    }

    /// <summary>Switches to a page by its tag ("general", "modules", "pinned", "about").</summary>
    public void ShowPage(string tag)
    {
        var item = Nav.MenuItems.Concat(Nav.FooterMenuItems).OfType<NavigationViewItem>()
            .FirstOrDefault(i => i.Tag as string == tag);
        if (item != null) Nav.SelectedItem = item;
    }

    void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        Type page = (item.Tag as string) switch
        {
            "modules" => typeof(ModulesPage),
            "pinned" => typeof(PinnedPage),
            "about" => typeof(AboutPage),
            _ => typeof(GeneralPage),
        };
        var param = new PageContext(app, this, welcome && page == typeof(GeneralPage));
        ContentFrame.Navigate(page, param, new EntranceNavigationTransitionInfo());
    }
}

/// <summary>Passed to every settings page.</summary>
public sealed record PageContext(App App, SettingsWindow Window, bool Welcome);
