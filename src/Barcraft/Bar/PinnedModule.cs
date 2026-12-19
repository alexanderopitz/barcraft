using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Barcraft.Bar;

/// <summary>
/// Pinned apps and groups. Drag an item along the bar to move it; drop an app onto a group to put
/// it in there. A group opens a menu with its apps.
/// </summary>
public sealed class PinnedModule : BarModule
{
    const double DragThreshold = 6;

    readonly StackPanel panel = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 2,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), // also catches the pointer between items
    };
    readonly List<Item> items = [];
    public override FrameworkElement View => panel;

    sealed class Item
    {
        public required PinnedApp App { get; init; }
        public required Button Button { get; init; }
        public required Border Dot { get; init; }
        public TranslateTransform Shift { get; } = new();
        public double Left, Width; // measured when a drag starts
    }

    // dragging
    Item? pressed;
    Point pressPoint;
    bool dragging;
    int dropIndex;
    Item? dropGroup;

    public PinnedModule(BarContext c) : base(c)
    {
        Context.Windows.Changed += UpdateRunning;
        panel.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnPointerMoved), true);
        panel.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnPointerReleased), true);
        panel.PointerCaptureLost += (_, _) => { if (dragging) EndDrag(commit: false); };
        Refresh();
    }

    // ---------- building ----------
    public override void Refresh()
    {
        if (dragging) EndDrag(commit: false);
        pressed = null;
        panel.Children.Clear();
        items.Clear();
        foreach (PinnedApp app in Context.Settings.Pinned)
        {
            FrameworkElement icon = app.IsGroup ? GroupIcon(app) : AppIcon(app.Path, 24);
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
            grid.Children.Add(icon);
            grid.Children.Add(dot);

            string tip = app.IsGroup ? $"{app.Name} ({app.Items!.Count} {(app.Items.Count == 1 ? "app" : "apps")})" : app.Name;
            var button = BarButton(grid, tip);
            button.Padding = new Thickness(4, 0, 4, 0);
            button.VerticalContentAlignment = VerticalAlignment.Stretch; // the dot sits at the edge
            var item = new Item { App = app, Button = button, Dot = dot };
            button.RenderTransform = item.Shift;
            button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) => OnPointerPressed(item, e)), true);

            if (app.IsGroup)
            {
                button.Click += (_, _) => ShowGroup(item);
                button.ContextFlyout = Menu(
                    MenuItem("Open group", "\uE8B7", () => ShowGroup(item)),
                    MenuItem("Ungroup", "\uF168", () => Ungroup(app)),
                    new MenuFlyoutSeparator(),
                    MenuItem("Edit groups in settings", "\uE713", () => Context.App.ShowSettings()));
            }
            else
            {
                button.Click += (_, _) => Open(app);
                OnMiddleClick(button, () => Launcher.Start(app.Path, app.Arguments));
                button.ContextFlyout = AppMenu(app);
            }
            panel.Children.Add(button);
            items.Add(item);
        }
        UpdateRunning();
    }

    FrameworkElement AppIcon(string path, double size) => new Viewbox
    {
        Width = size,
        Height = size,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new Image { Width = size, Height = size, Source = IconLoader.ForTarget(path, Context.Pixels(size)) },
    };

    /// <summary>Up to four small app icons on a tile, like a folder of apps.</summary>
    FrameworkElement GroupIcon(PinnedApp group)
    {
        var tile = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
            Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
            BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
        };
        List<PinnedApp> apps = group.Items!.Take(4).ToList();
        if (apps.Count == 0)
        {
            tile.Child = new FontIcon { Glyph = "\uE8B7", FontSize = 14 };
            return tile;
        }
        var grid = new Grid { RowSpacing = 1, ColumnSpacing = 1 };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < apps.Count; i++)
        {
            var img = new Image { Source = IconLoader.ForTarget(apps[i].Path, Context.Pixels(10)), Width = 10, Height = 10 };
            Grid.SetRow(img, i / 2);
            Grid.SetColumn(img, i % 2);
            grid.Children.Add(img);
        }
        tile.Child = grid;
        return tile;
    }

    MenuFlyout AppMenu(PinnedApp app)
    {
        var menu = Menu(
            MenuItem("Open", "\uE8A7", () => Launcher.Start(app.Path, app.Arguments)),
            MenuItem("Run as administrator", "\uE7EF", () => Launcher.Start(app.Path, app.Arguments, asAdmin: true)),
            MenuItem("Open file location", "\uE838", () => Launcher.ShowInFolder(app.Path)));

        var move = new MenuFlyoutSubItem { Text = "Move to group", Icon = new FontIcon { Glyph = "\uE8B7" } };
        foreach (PinnedApp group in Context.Settings.Pinned.Where(p => p.IsGroup))
            move.Items.Add(MenuItem(group.Name, "\uE8B7", () => Context.App.Store.Update(s =>
            {
                s.Pinned.Remove(app);
                group.Items!.Add(app);
            })));
        if (move.Items.Count > 0) move.Items.Add(new MenuFlyoutSeparator());
        move.Items.Add(MenuItem("New group", "\uE710", () => Context.App.Store.Update(s =>
        {
            int at = s.Pinned.IndexOf(app);
            if (at < 0) return;
            s.Pinned[at] = new PinnedApp { Name = "New group", Items = [app] };
        })));

        menu.Items.Add(move);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Unpin from bar", "\uE77A", () => Context.App.Store.Update(s => s.Pinned.Remove(app))));
        // like the taskbar: recent files of the app on top, read fresh each time
        const string appsFolder = @"shell:AppsFolder\";
        string? appId = app.Path.StartsWith(appsFolder, StringComparison.OrdinalIgnoreCase) ? app.Path[appsFolder.Length..] : null;
        menu.Opening += (_, _) =>
        {
            string? exe = Launcher.ResolvePath(app.Path);
            if (exe != null && !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = null;
            AppMenus.FillRecent(menu, appId, exe, Context.Pixels(16));
        };
        return menu;
    }

    // ---------- opening ----------
    void Open(PinnedApp app)
    {
        // a running app is brought to the front instead of starting a second copy
        string? path = Launcher.ResolvePath(app.Path);
        TrackedWindow? w = path == null ? null : Context.Windows.Windows.FirstOrDefault(x => string.Equals(x.ProcessPath, path, StringComparison.OrdinalIgnoreCase));
        if (w != null) Context.Windows.Activate(w);
        else Launcher.Start(app.Path, app.Arguments);
    }

    void ShowGroup(Item item)
    {
        PinnedApp group = item.App;
        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        foreach (PinnedApp app in group.Items!)
        {
            var entry = new MenuFlyoutItem
            {
                Text = app.Name,
                Icon = new ImageIcon { Source = IconLoader.ForTarget(app.Path, Context.Pixels(16)) },
            };
            entry.Click += (_, _) => Open(app);
            menu.Items.Add(entry);
        }
        if (group.Items.Count == 0)
            menu.Items.Add(new MenuFlyoutItem { Text = "Empty group: drag apps onto it", IsEnabled = false });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Edit groups in settings", "\uE713", () => Context.App.ShowSettings()));
        menu.ShowAt(item.Button);
    }

    void Ungroup(PinnedApp group) => Context.App.Store.Update(s =>
    {
        int at = s.Pinned.IndexOf(group);
        if (at < 0) return;
        s.Pinned.RemoveAt(at);
        s.Pinned.InsertRange(at, group.Items!);
    });

    void UpdateRunning()
    {
        foreach (Item item in items)
        {
            bool running = item.App.Apps().Any(a => Context.Windows.IsRunning(Launcher.ResolvePath(a.Path)));
            item.Dot.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ---------- dragging ----------
    void OnPointerPressed(Item item, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(panel);
        if (!point.Properties.IsLeftButtonPressed) return;
        pressed = item;
        pressPoint = point.Position;
    }

    void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (pressed == null) return;
        var point = e.GetCurrentPoint(panel);
        if (!point.Properties.IsLeftButtonPressed)
        {
            if (dragging) EndDrag(commit: true);
            pressed = null;
            return;
        }
        if (!dragging)
        {
            if (Math.Abs(point.Position.X - pressPoint.X) < DragThreshold) return;
            StartDrag(e.Pointer);
        }
        UpdateDrag(point.Position.X);
    }

    void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (dragging) EndDrag(commit: true);
        pressed = null;
    }

    void StartDrag(Microsoft.UI.Xaml.Input.Pointer pointer)
    {
        dragging = true;
        Context.Dragging = true;
        foreach (Item item in items)
        {
            item.Left = item.Button.TransformToVisual(panel).TransformPoint(new Point(0, 0)).X;
            item.Width = item.Button.ActualWidth;
        }
        pressed!.Button.Opacity = 0.75;
        Canvas.SetZIndex(pressed.Button, 1);
        ToolTipService.SetToolTip(pressed.Button, null);
        dropIndex = items.IndexOf(pressed);
        // taking the pointer away from the button also stops it from treating this as a click
        panel.CapturePointer(pointer);
    }

    void UpdateDrag(double x)
    {
        Item dragged = pressed!;
        int from = items.IndexOf(dragged);
        dragged.Shift.X = x - pressPoint.X;

        // over the middle of a group: drop into it
        dropGroup = null;
        if (!dragged.App.IsGroup)
            dropGroup = items.FirstOrDefault(i => i != dragged && i.App.IsGroup
                && x >= i.Left + i.Width * 0.25 && x <= i.Left + i.Width * 0.75);
        foreach (Item i in items.Where(i => i != dragged))
            i.Button.Background = i == dropGroup
                ? (Brush)Application.Current.Resources["SubtleFillColorTertiaryBrush"]
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        // otherwise: the new place, and the others make room for it
        double center = dragged.Left + dragged.Width / 2 + dragged.Shift.X;
        dropIndex = dropGroup != null ? from : items.Count(i => i != dragged && i.Left + i.Width / 2 < center);
        double step = dragged.Width + panel.Spacing;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] == dragged) continue;
            double shift = 0;
            if (from < dropIndex && i > from && i <= dropIndex) shift = -step;
            else if (dropIndex < from && i >= dropIndex && i < from) shift = step;
            items[i].Shift.X = shift;
        }
    }

    void EndDrag(bool commit)
    {
        Item? dragged = pressed;
        Item? group = dropGroup;
        int to = dropIndex;
        dragging = false;
        Context.Dragging = false;
        pressed = null;
        dropGroup = null;
        panel.ReleasePointerCaptures();
        foreach (Item i in items)
        {
            i.Shift.X = 0;
            i.Button.Opacity = 1;
            i.Button.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            Canvas.SetZIndex(i.Button, 0);
        }
        if (!commit || dragged == null) return;

        PinnedApp app = dragged.App;
        if (group != null)
        {
            Context.App.Store.Update(s =>
            {
                s.Pinned.Remove(app);
                group.App.Items!.Add(app);
            });
        }
        else if (to != items.IndexOf(dragged))
        {
            Context.App.Store.Update(s =>
            {
                if (!s.Pinned.Remove(app)) return;
                s.Pinned.Insert(Math.Clamp(to, 0, s.Pinned.Count), app);
            });
        }
        else ToolTipService.SetToolTip(dragged.Button, app.Name);
    }

    public override void Dispose() => Context.Windows.Changed -= UpdateRunning;
}
