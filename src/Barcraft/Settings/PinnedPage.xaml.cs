using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Barcraft.Settings;

public sealed partial class PinnedPage : Page
{
    PageContext? ctx;
    readonly ObservableCollection<PinnedItem> items = [];
    bool loading;

    public PinnedPage()
    {
        InitializeComponent();
        List.ItemsSource = items;
        items.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Add) Save(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ctx = (PageContext)e.Parameter;
        ctx.App.Store.Changed += Reload; // e.g. pinned from the bar while this page is open
        Reload();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (ctx != null) ctx.App.Store.Changed -= Reload;
    }

    void Reload()
    {
        if (ctx == null || saving) return;
        loading = true;
        items.Clear();
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        foreach (PinnedApp p in ctx.App.Store.Current.Pinned)
            items.Add(new PinnedItem(p, IconLoader.ForTarget(p.Path, (int)Math.Round(32 * scale)), Save, Remove));
        loading = false;
    }

    bool saving;

    void Save()
    {
        if (loading || ctx == null) return;
        saving = true;
        try { ctx.App.Store.Update(s => s.Pinned = items.Select(i => i.ToPinned()).ToList()); }
        finally { saving = false; }
    }

    void Remove(PinnedItem item)
    {
        items.Remove(item);
        Save();
    }

    async void OnAddFile(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder, ViewMode = PickerViewMode.List };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(ctx!.Window));
        var files = await picker.PickMultipleFilesAsync();
        foreach (var f in files) Add(f.Path, Launcher.DisplayNameFor(f.Path));
    }

    async void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(ctx!.Window));
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) Add(folder.Path, folder.Name);
    }

    void Add(string path, string name)
    {
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        var p = new PinnedApp { Name = name, Path = path };
        items.Add(new PinnedItem(p, IconLoader.ForTarget(path, (int)Math.Round(32 * scale)), Save, Remove));
    }
}

public sealed class PinnedItem
{
    readonly PinnedApp app;
    readonly Action changed;
    readonly Action<PinnedItem> remove;

    public PinnedItem(PinnedApp app, ImageSource? icon, Action changed, Action<PinnedItem> remove)
    {
        this.app = new PinnedApp { Name = app.Name, Path = app.Path, Arguments = app.Arguments };
        Icon = icon;
        this.changed = changed;
        this.remove = remove;
    }

    public ImageSource? Icon { get; }
    public string Path => app.Path;

    public string Name
    {
        get => app.Name;
        set { if (app.Name == value) return; app.Name = value; changed(); }
    }

    public void Remove() => remove(this);
    public PinnedApp ToPinned() => new() { Name = app.Name, Path = app.Path, Arguments = app.Arguments };
}
