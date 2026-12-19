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
            items.Add(new ModuleItem(m.Id, m.Enabled, m.Zone, Save));
        loading = false;
    }

    bool loading;

    void Save()
    {
        if (loading || ctx == null || items.Count != ctx.App.Store.Current.Modules.Count) return;
        ctx.App.Store.Update(s => s.Modules = items.Select(i => new ModuleSetting { Id = i.Id, Enabled = i.Enabled, Zone = (ModuleZone)i.ZoneIndex }).ToList());
    }
}

public sealed class ModuleItem : INotifyPropertyChanged
{
    readonly Action changed;
    bool enabled;
    int zoneIndex;

    public ModuleItem(string id, bool enabled, ModuleZone zone, Action changed)
    {
        Id = id;
        this.enabled = enabled;
        zoneIndex = (int)zone;
        this.changed = changed;
    }

    public string Id { get; }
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
