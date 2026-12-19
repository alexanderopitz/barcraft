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
        StyleBox.SelectedIndex = (int)s.Style;
        PositionBox.SelectedIndex = (int)s.Position;
        BackdropBox.SelectedIndex = (int)s.Backdrop;
        ThemeBox.SelectedIndex = (int)s.Theme;
        HeightSlider.Value = s.Height;
        HeightText.Text = s.Height.ToString();
        ReserveSwitch.IsOn = s.ReserveSpace;
        TitlesSwitch.IsOn = s.ShowWindowTitles;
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
            s.Style = (BarStyle)Math.Max(0, StyleBox.SelectedIndex);
            s.Position = (BarPosition)Math.Max(0, PositionBox.SelectedIndex);
            s.Backdrop = (BarBackdrop)Math.Max(0, BackdropBox.SelectedIndex);
            s.Theme = (BarTheme)Math.Max(0, ThemeBox.SelectedIndex);
            s.ReserveSpace = ReserveSwitch.IsOn;
            s.ShowWindowTitles = TitlesSwitch.IsOn;
            s.ClockShowSeconds = SecondsSwitch.IsOn;
            s.ClockShowDate = DateSwitch.IsOn;
        });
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
