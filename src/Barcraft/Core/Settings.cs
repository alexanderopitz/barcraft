using System.Text.Json;
using System.Text.Json.Serialization;

namespace Barcraft.Core;

public enum BarPosition { Bottom, Top }
public enum BarStyle { Docked, Floating }
public enum BarBackdrop { Acrylic, Mica, Solid }
public enum BarTheme { System, Light, Dark }
public enum ModuleZone { Left, Center, Right }
/// <summary>Supplement: Barcraft runs next to the Windows taskbar. Replace: the Windows taskbar is hidden.</summary>
public enum TaskbarMode { Supplement, Replace }
/// <summary>Never: always visible. Always: shows when the mouse reaches the edge. Smart: hides only while a window covers it.</summary>
public enum AutoHideMode { Never, Always, Smart }
/// <summary>Windows of one app on one button: never, always, or only when the bar runs out of space.</summary>
public enum WindowGrouping { Never, Always, WhenFull }

public sealed class ModuleSetting
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public ModuleZone Zone { get; set; }
}

public sealed class PinnedApp
{
    public string Name { get; set; } = "";
    /// <summary>A program, file, folder, URL or "shell:AppsFolder\&lt;AppID&gt;".</summary>
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    /// <summary>Set for a group: the apps in it (a group has no path of its own). Groups do not nest.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PinnedApp>? Items { get; set; }

    [JsonIgnore] public bool IsGroup => Items != null;

    public PinnedApp Copy() => new()
    {
        Name = Name,
        Path = Path,
        Arguments = Arguments,
        Items = Items?.Select(i => i.Copy()).ToList(),
    };

    /// <summary>This app, or every app in this group.</summary>
    public IEnumerable<PinnedApp> Apps() => Items ?? [this];
}

/// <summary>All settings. Stored as JSON in %LocalAppData%\Barcraft\settings.json.</summary>
public sealed class BarSettings
{
    public int Version { get; set; } = 1;

    /// <summary>"primary", "all", or the device name of one monitor (e.g. "\\.\DISPLAY2").</summary>
    public string Monitor { get; set; } = MonitorSetting.Primary;
    /// <summary>With bars on several monitors, each one lists only the windows on its own monitor.</summary>
    public bool OnlyWindowsOfThisMonitor { get; set; }

    public TaskbarMode TaskbarMode { get; set; } = TaskbarMode.Supplement;
    public AutoHideMode AutoHide { get; set; } = AutoHideMode.Never;
    /// <summary>Hide the bar while a game, video or presentation fills the screen.</summary>
    public bool HideOnFullscreen { get; set; } = true;
    public WindowGrouping WindowGrouping { get; set; } = WindowGrouping.WhenFull;
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>A release the user chose to skip, e.g. "2.1.0".</summary>
    public string SkippedVersion { get; set; } = "";

    public BarPosition Position { get; set; } = BarPosition.Bottom;
    public BarStyle Style { get; set; } = BarStyle.Floating;
    public BarBackdrop Backdrop { get; set; } = BarBackdrop.Acrylic;
    public BarTheme Theme { get; set; } = BarTheme.System;
    /// <summary>Height in pixels at 100 % scaling.</summary>
    public int Height { get; set; } = 48;
    /// <summary>Keep maximized windows from covering the bar.</summary>
    public bool ReserveSpace { get; set; } = true;

    public bool ShowWindowTitles { get; set; } = true;
    public bool ClockShowSeconds { get; set; }
    public bool ClockShowDate { get; set; } = true;

    public List<ModuleSetting> Modules { get; set; } = DefaultModules();
    public List<PinnedApp> Pinned { get; set; } = DefaultPinned();

    public static List<ModuleSetting> DefaultModules() =>
    [
        new() { Id = ModuleIds.Start, Zone = ModuleZone.Left },
        new() { Id = ModuleIds.Pinned, Zone = ModuleZone.Left },
        new() { Id = ModuleIds.Windows, Zone = ModuleZone.Left },
        new() { Id = ModuleIds.Media, Zone = ModuleZone.Right },
        new() { Id = ModuleIds.Cpu, Zone = ModuleZone.Right },
        new() { Id = ModuleIds.Memory, Zone = ModuleZone.Right },
        new() { Id = ModuleIds.Gpu, Zone = ModuleZone.Right, Enabled = false },
        new() { Id = ModuleIds.GpuMemory, Zone = ModuleZone.Right, Enabled = false },
        new() { Id = ModuleIds.Disk, Zone = ModuleZone.Right, Enabled = false },
        new() { Id = ModuleIds.Network, Zone = ModuleZone.Right, Enabled = false },
        new() { Id = ModuleIds.Battery, Zone = ModuleZone.Right },
        new() { Id = ModuleIds.Clock, Zone = ModuleZone.Right },
        new() { Id = ModuleIds.Desktop, Zone = ModuleZone.Right },
    ];

    public static List<PinnedApp> DefaultPinned() =>
    [
        new() { Name = "File Explorer", Path = "explorer.exe" },
        new() { Name = "Settings", Path = "ms-settings:" },
    ];

    public BarSettings Clone() => JsonSerializer.Deserialize(JsonSerializer.Serialize(this, SettingsJson.Default.BarSettings), SettingsJson.Default.BarSettings)!;

    /// <summary>Fixes values from hand edits or older versions.</summary>
    public void Normalize()
    {
        Height = Math.Clamp(Height, 32, 80);
        if (string.IsNullOrWhiteSpace(Monitor)) Monitor = MonitorSetting.Primary;
        SkippedVersion ??= "";
        Modules ??= DefaultModules();
        Pinned ??= [];
        // drop unknown or duplicate modules (separators and spaces may repeat), add new ones
        // (disabled) so they show up in settings, right after the module they follow in the default order
        var seen = new HashSet<string>();
        Modules = Modules.Where(m => m != null && ModuleIds.All.Contains(m.Id) && (seen.Add(m.Id) || ModuleIds.IsRepeatable(m.Id))).ToList();
        for (int i = 0; i < ModuleIds.All.Length; i++)
        {
            string id = ModuleIds.All[i];
            if (seen.Contains(id) || ModuleIds.IsRepeatable(id)) continue; // separators and spaces are added by hand
            ModuleSetting? before = null;
            for (int j = i - 1; j >= 0 && before == null; j--)
                before = Modules.FirstOrDefault(m => m.Id == ModuleIds.All[j]);
            var added = new ModuleSetting { Id = id, Enabled = false, Zone = before?.Zone ?? ModuleZone.Right };
            Modules.Insert(before == null ? 0 : Modules.IndexOf(before) + 1, added);
            seen.Add(id);
        }
        // apps need a path; groups keep only real apps (no groups inside groups)
        Pinned = Pinned.Where(p => p != null && (p.IsGroup || !string.IsNullOrWhiteSpace(p.Path))).ToList();
        foreach (PinnedApp g in Pinned.Where(p => p.IsGroup))
        {
            g.Items = g.Items!.Where(i => i != null && !i.IsGroup && !string.IsNullOrWhiteSpace(i.Path)).ToList();
            if (string.IsNullOrWhiteSpace(g.Name)) g.Name = "Group";
        }
    }
}

public static class ModuleIds
{
    public const string Start = "start", Pinned = "pinned", Windows = "windows", Media = "media",
        Cpu = "cpu", Memory = "memory", Gpu = "gpu", GpuMemory = "gpumem", Disk = "disk", Network = "network",
        Battery = "battery", Clock = "clock", Desktop = "desktop", Separator = "separator", Space = "space";
    public static readonly string[] All = [Start, Pinned, Windows, Media, Cpu, Memory, Gpu, GpuMemory, Disk, Network, Battery, Clock, Desktop, Separator, Space];

    /// <summary>Modules that may be on the bar more than once.</summary>
    public static bool IsRepeatable(string id) => id is Separator or Space;

    /// <summary>The measurements the enabled modules need.</summary>
    public static StatKinds StatsNeeded(IEnumerable<ModuleSetting> modules)
    {
        StatKinds k = StatKinds.None;
        foreach (ModuleSetting m in modules.Where(m => m.Enabled))
            k |= m.Id switch
            {
                Gpu => StatKinds.Gpu,
                GpuMemory => StatKinds.GpuMemory,
                Disk => StatKinds.Disk,
                Network => StatKinds.Network,
                _ => StatKinds.None,
            };
        return k;
    }

    public static string DisplayName(string id) => id switch
    {
        Start => "Start",
        Pinned => "Pinned apps",
        Windows => "Open windows",
        Media => "Media",
        Cpu => "CPU",
        Memory => "Memory",
        Gpu => "GPU",
        GpuMemory => "GPU memory (VRAM)",
        Disk => "Disk (read / write)",
        Network => "Network (receive / send)",
        Battery => "Battery (only on devices with one)",
        Clock => "Clock",
        Desktop => "Show desktop",
        Separator => "Separator",
        Space => "Space",
        _ => id,
    };

    public static string Glyph(string id) => id switch
    {
        Start => "\uE782",
        Pinned => "\uE718",
        Windows => "\uE737",
        Media => "\uE8D6",
        Cpu => "\uE950",
        Memory => "\uE964",
        Gpu => "\uE7F4",
        GpuMemory => "\uE7F4",
        Disk => "\uEDA2",
        Network => "\uE968",
        Battery => "\uE859",
        Clock => "\uE823",
        Desktop => "\uE7F8",
        Separator => "\uE738",
        Space => "\uE75D",
        _ => "\uE74C",
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(BarSettings))]
internal partial class SettingsJson : JsonSerializerContext { }

/// <summary>Loads and saves the settings and tells the app when they change.</summary>
public sealed class SettingsStore
{
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Barcraft");
    public static string FilePath { get; } = Path.Combine(Folder, "settings.json");

    public BarSettings Current { get; private set; } = new();
    public bool IsFirstRun { get; private set; }
    public string? LoadError { get; private set; }

    /// <summary>Raised on the UI thread after any change (from the settings window or a hand edit).</summary>
    public event Action? Changed;

    FileSystemWatcher? watcher;
    DateTime lastOwnWrite;
    readonly Microsoft.UI.Dispatching.DispatcherQueue dispatcher;
    Microsoft.UI.Dispatching.DispatcherQueueTimer? saveTimer, reloadTimer;

    public SettingsStore(Microsoft.UI.Dispatching.DispatcherQueue dispatcher)
    {
        this.dispatcher = dispatcher;
    }

    public void Load()
    {
        IsFirstRun = !File.Exists(FilePath);
        Current = Read() ?? new BarSettings();
        Current.Normalize();
        if (IsFirstRun) SaveNow();
        Watch();
    }

    BarSettings? Read()
    {
        if (!File.Exists(FilePath)) return null;
        try
        {
            LoadError = null;
            return JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJson.Default.BarSettings);
        }
        catch (Exception e)
        {
            LoadError = e.Message;
            return null;
        }
    }

    /// <summary>Changes the settings, applies them right away and saves them shortly after.</summary>
    public void Update(Action<BarSettings> change)
    {
        change(Current);
        Current.Normalize();
        Changed?.Invoke();
        saveTimer ??= CreateTimer(TimeSpan.FromMilliseconds(400), SaveNow);
        saveTimer.Stop();
        saveTimer.Start();
    }

    public void Reset()
    {
        Current = new BarSettings();
        Current.Normalize();
        Changed?.Invoke();
        SaveNow();
    }

    public void SaveNow()
    {
        saveTimer?.Stop();
        try
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, SettingsJson.Default.BarSettings));
            lastOwnWrite = DateTime.UtcNow;
            File.Move(tmp, FilePath, true);
        }
        catch { /* settings stay in memory; the next save tries again */ }
    }

    void Watch()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            watcher = new FileSystemWatcher(Folder, "settings.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            FileSystemEventHandler onChange = (_, _) => dispatcher.TryEnqueue(() =>
            {
                if ((DateTime.UtcNow - lastOwnWrite).TotalSeconds < 1.5) return;
                reloadTimer ??= CreateTimer(TimeSpan.FromMilliseconds(300), ReloadFromDisk);
                reloadTimer.Stop();
                reloadTimer.Start();
            });
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Renamed += (s, e) => onChange(s, e);
            watcher.EnableRaisingEvents = true;
        }
        catch { }
    }

    void ReloadFromDisk()
    {
        BarSettings? s = Read();
        if (s == null) return; // keep the current settings while the file is broken
        s.Normalize();
        Current = s;
        Changed?.Invoke();
    }

    Microsoft.UI.Dispatching.DispatcherQueueTimer CreateTimer(TimeSpan interval, Action tick)
    {
        var t = dispatcher.CreateTimer();
        t.Interval = interval;
        t.IsRepeating = false;
        t.Tick += (_, _) => tick();
        return t;
    }
}
