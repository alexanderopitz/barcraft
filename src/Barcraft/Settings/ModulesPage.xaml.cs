using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Barcraft.Core;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Barcraft.Settings;

public sealed partial class ModulesPage : Page
{
    PageContext? ctx;
    readonly ObservableCollection<ModuleItem> items = [];

    public ModulesPage()
    {
        InitializeComponent();
        List.ItemsSource = items;
        // a drag reorders by removing and inserting: save once the item is back in the list
        items.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Add) Save(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ctx = (PageContext)e.Parameter;
        loading = true;
        items.Clear();
        foreach (ModuleSetting m in ctx.App.Store.Current.Modules)
            items.Add(NewItem(m.Id, m.Enabled, m.Zone));
        loading = false;
    }

    bool loading;

    ModuleItem NewItem(string id, bool enabled, ModuleZone zone)
    {
        ModuleItem? item = null;
        item = new ModuleItem(id, enabled, zone, Save, () =>
        {
            items.Remove(item!);
            Commit();
        });
        return item;
    }

    void Save()
    {
        // while a row is dragged it is briefly missing from the list: wait until it is back
        if (ctx == null || items.Count != ctx.App.Store.Current.Modules.Count) return;
        Commit();
    }

    void Commit()
    {
        if (loading || ctx == null) return;
        ctx.App.Store.Update(s => s.Modules = items.Select(i => new ModuleSetting { Id = i.Id, Enabled = i.Enabled, Zone = (ModuleZone)i.ZoneIndex }).ToList());
    }

    void Add(string id)
    {
        loading = true; // the list's Add event must not save a half-built list
        ModuleItem item = NewItem(id, true, ModuleZone.Right);
        items.Add(item);
        loading = false;
        Commit();
        List.ScrollIntoView(item);
    }

    void AddSeparator_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => Add(ModuleIds.Separator);
    void AddSpace_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => Add(ModuleIds.Space);
}

public sealed class ModuleItem : INotifyPropertyChanged
{
    readonly Action changed, remove;
    bool enabled;
    int zoneIndex;

    public ModuleItem(string id, bool enabled, ModuleZone zone, Action changed, Action remove)
    {
        Id = id;
        this.enabled = enabled;
        zoneIndex = (int)zone;
        this.changed = changed;
        this.remove = remove;
    }

    public string Id { get; }
    /// <summary>Separators and spaces can be added several times, and removed again.</summary>
    public bool CanRemove => ModuleIds.IsRepeatable(Id);
    public void Remove() => remove();
    public string Name => ModuleIds.DisplayName(Id);
    public string Glyph => ModuleIds.Glyph(Id);

    public bool Enabled
    {
        get => enabled;
        set { if (enabled == value) return; enabled = value; Notify(); changed(); }
    }

    public int ZoneIndex
    {
        get => zoneIndex;
        set { if (value < 0 || zoneIndex == value) return; zoneIndex = value; Notify(); changed(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
