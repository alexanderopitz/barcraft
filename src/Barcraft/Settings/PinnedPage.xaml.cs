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
    bool loading, saving;

    public PinnedPage()
    {
        InitializeComponent();
        List.ItemsSource = items;
        // a drag reorders by removing and inserting: save once the row is back in the list
        items.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Add) Save(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ctx = (PageContext)e.Parameter;
        ctx.App.Store.Changed += Reload; // e.g. pinned or moved on the bar while this page is open
        Reload();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (ctx != null) ctx.App.Store.Changed -= Reload;
    }

    int IconSize(double dip) => (int)Math.Round(dip * (XamlRoot?.RasterizationScale ?? 1.0));

    void Reload()
    {
        if (ctx == null || saving) return;
        loading = true;
        items.Clear();
        foreach (PinnedApp p in ctx.App.Store.Current.Pinned) items.Add(NewItem(p));
        loading = false;
    }

    PinnedItem NewItem(PinnedApp p) => new(p, this);

    internal ImageSource? Icon(string path, double size) => IconLoader.ForTarget(path, IconSize(size));

    internal void Save()
    {
        if (loading || ctx == null) return;
        saving = true;
        try { ctx.App.Store.Update(s => s.Pinned = items.Select(i => i.ToPinned()).ToList()); }
        finally { saving = false; }
    }

    /// <summary>Saves a change to the structure (groups) and shows the result.</summary>
    void SaveAndReload()
    {
        Save();
        Reload();
    }

    // ---------- actions of the rows ----------
    internal void Remove(PinnedItem item)
    {
        int at = items.IndexOf(item);
        if (at < 0) return;
        loading = true;
        items.RemoveAt(at);
        // removing a group keeps its apps on the bar, where the group was
        if (item.IsGroup)
            foreach (PinnedApp app in Enumerable.Reverse(item.ToPinned().Items!)) items.Insert(at, NewItem(app));
        loading = false;
        SaveAndReload();
    }

    internal void MoveToGroup(PinnedItem item, PinnedItem group)
    {
        group.AddApp(item.ToPinned());
        loading = true;
        items.Remove(item);
        loading = false;
        SaveAndReload();
    }

    internal void TakeOutOfGroup(PinnedItem group, int index)
    {
        PinnedApp? app = group.TakeApp(index);
        if (app == null) return;
        loading = true;
        items.Insert(items.IndexOf(group) + 1, NewItem(app));
        loading = false;
        SaveAndReload();
    }

    internal IEnumerable<PinnedItem> Groups => items.Where(i => i.IsGroup);

    // ---------- buttons ----------
    async void OnAddFile(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder, ViewMode = PickerViewMode.List };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(ctx!.Window));
        var files = await picker.PickMultipleFilesAsync();
        foreach (var f in files) items.Add(NewItem(new PinnedApp { Name = Launcher.DisplayNameFor(f.Path), Path = f.Path }));
    }

    async void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(ctx!.Window));
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) items.Add(NewItem(new PinnedApp { Name = folder.Name, Path = folder.Path }));
    }

    void OnAddGroup(object sender, RoutedEventArgs e)
    {
        var item = NewItem(new PinnedApp { Name = "New group", Items = [] });
        items.Add(item);
        List.ScrollIntoView(item);
    }
}

/// <summary>One row: an app, or a group with its apps shown as chips.</summary>
public sealed class PinnedItem
{
    readonly PinnedApp app;
    readonly PinnedPage page;

    public PinnedItem(PinnedApp source, PinnedPage page)
    {
        app = source.Copy();
        this.page = page;
        Icon = app.IsGroup ? null : page.Icon(app.Path, 32);
        Members = app.IsGroup
            ? app.Items!.Select((a, i) => new GroupMember(a.Name, page.Icon(a.Path, 16), () => page.TakeOutOfGroup(this, i))).ToList()
            : [];
    }

    public bool IsGroup => app.IsGroup;
    public bool IsApp => !app.IsGroup;
    public ImageSource? Icon { get; }
    public List<GroupMember> Members { get; }
    public bool HasNoMembers => IsGroup && Members.Count == 0;

    public string Subtitle => app.IsGroup
        ? Members.Count == 0 ? "Empty group" : $"Group · {Members.Count} {(Members.Count == 1 ? "app" : "apps")}"
        : app.Path;

    public string RemoveTip => IsGroup ? "Remove group (its apps stay pinned)" : "Remove";

    public string Name
    {
        get => app.Name;
        set { if (app.Name == value) return; app.Name = value; page.Save(); }
    }

    public void Remove() => page.Remove(this);

    /// <summary>"Move to group" menu, built when it is opened so it lists the current groups.</summary>
    public void ShowMoveMenu(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        foreach (PinnedItem group in page.Groups)
        {
            var entry = new MenuFlyoutItem { Text = group.Name, Icon = new FontIcon { Glyph = "\uE8B7" } };
            entry.Click += (_, _) => page.MoveToGroup(this, group);
            menu.Items.Add(entry);
        }
        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuFlyoutItem { Text = "No groups yet: add one with New group", IsEnabled = false });
        menu.ShowAt((FrameworkElement)sender);
    }

    internal void AddApp(PinnedApp a) => app.Items!.Add(a);

    internal PinnedApp? TakeApp(int index)
    {
        if (app.Items == null || index < 0 || index >= app.Items.Count) return null;
        PinnedApp a = app.Items[index];
        app.Items.RemoveAt(index);
        return a;
    }

    public PinnedApp ToPinned() => app.Copy();
}

/// <summary>An app inside a group, shown as a chip with a button to take it out.</summary>
public sealed class GroupMember(string name, ImageSource? icon, Action takeOut)
{
    public string Name { get; } = name;
    public ImageSource? Icon { get; } = icon;
    public void TakeOut() => takeOut();
}
