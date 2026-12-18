// Settings: classes, presets (styles / color schemes), loading and saving as JSON
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace Barcraft
{
    public enum TaskbarMode { Supplement, Replace }
    public enum Edge { Top, Bottom }
    public enum AutoHide { Never, Always, Smart }
    public enum Style { Bar, Dock, Glass, Minimal, Custom }
    public enum Grouping { Never, Always, WhenFull }
    public enum DisplayStyle { Text, Bar, Graph }
    public enum EntryType { Program, Group, Folder }

    public class ModuleEntry
    {
        public string Id { get; set; }
        public bool Enabled { get; set; }
        public ModuleEntry() { Id = ""; Enabled = true; }
        public ModuleEntry(string id, bool enabled) { Id = id; Enabled = enabled; }
    }

    public class PinnedItem
    {
        [Category("Entry"), DisplayName("Name")]
        public string Name { get; set; }

        [Category("Entry"), DisplayName("Type"),
         Description("Program: starts a file, a command or a web address. Group: your own folder of entries. Folder: shows the contents of a real folder as a menu.")]
        public EntryType Type { get; set; }

        [Category("Entry"), DisplayName("Path"),
         Description("Program, shortcut, file, folder, command (e.g. notepad.exe) or web address."),
         Editor(typeof(FileNameEditor), typeof(UITypeEditor))]
        public string Path { get; set; }

        [Category("Entry"), DisplayName("Arguments"), Description("Optional start parameters.")]
        public string Arguments { get; set; }

        [Category("Entry"), DisplayName("Custom icon"),
         Description("Optional: .ico, .exe, .dll or image file to use as the icon."),
         Editor(typeof(FileNameEditor), typeof(UITypeEditor))]
        public string Icon { get; set; }

        [Browsable(false)]
        public List<PinnedItem> Items { get; set; }

        public PinnedItem()
        {
            Name = ""; Path = ""; Arguments = ""; Icon = "";
            Type = EntryType.Program;
            Items = new List<PinnedItem>();
        }

        public static PinnedItem Program(string name, string path)
        {
            PinnedItem p = new PinnedItem();
            p.Name = name; p.Path = path; p.Type = EntryType.Program;
            return p;
        }

        public override string ToString() { return Name; }
    }

    public class ColorSchemeDef
    {
        public string Name, Background, Text, Accent, Hover, Border;
        public ColorSchemeDef(string n, string bg, string fg, string ac, string hv, string br)
        { Name = n; Background = bg; Text = fg; Accent = ac; Hover = hv; Border = br; }
    }

    public class AppConfig
    {
        public static readonly string[] ModuleIds =
            { "start", "pinned", "windows", "media", "sep", "cpu", "gpu", "gpumem", "ram", "disk", "net", "battery", "clock", "desktop" };

        public static string ModuleName(string id)
        {
            switch (id)
            {
                case "start": return "Start button";
                case "pinned": return "Pinned programs, groups and folders";
                case "windows": return "Open windows";
                case "media": return "Media (Spotify, YouTube Music, …)";
                case "cpu": return "CPU usage";
                case "gpu": return "GPU usage";
                case "gpumem": return "GPU memory";
                case "ram": return "Memory (RAM)";
                case "disk": return "Disk read / write";
                case "net": return "Network in / out";
                case "battery": return "Battery";
                case "clock": return "Clock and date";
                case "desktop": return "Show desktop";
                case "spacer": return "— Flexible space —";
                case "sep": return "— Separator —";
            }
            return id;
        }

        public static readonly ColorSchemeDef[] ColorSchemes =
        {
            new ColorSchemeDef("Dark", "#1E1E2E", "#CDD6F4", "#89B4FA", "#313244", "#45475A"),
            new ColorSchemeDef("Light", "#F3F3F3", "#1B1B1B", "#0067C0", "#E2E2E2", "#C8C8C8"),
            new ColorSchemeDef("Nord", "#2E3440", "#ECEFF4", "#88C0D0", "#3B4252", "#4C566A"),
            new ColorSchemeDef("Midnight", "#0B0F19", "#E6E6E6", "#7C5CFF", "#1A2033", "#2A3050"),
            new ColorSchemeDef("Forest", "#1B2420", "#DDE8DD", "#7FC97F", "#26332D", "#35463D"),
            new ColorSchemeDef("Sunset", "#2B1B24", "#FBE7E0", "#FF8A5B", "#3D2630", "#553442"),
            new ColorSchemeDef("Windows accent", "#202020", "#FFFFFF", "", "#2D2D2D", "#3A3A3A")
        };

        // ---------- 1 General ----------
        [Category("1  General"), DisplayName("Windows taskbar"),
         Description("Supplement: the normal Windows taskbar stays. Replace: it is hidden and shown again when this program exits.")]
        public TaskbarMode Mode { get; set; }

        [Category("1  General"), DisplayName("Monitor"), TypeConverter(typeof(MonitorConverter)),
         Description("Which screen the bar appears on: Primary, All or a specific monitor.")]
        public string Monitor { get; set; }

        [Category("1  General"), DisplayName("Position"), Description("Top or bottom edge of the screen.")]
        public Edge Position { get; set; }

        [Category("1  General"), DisplayName("Auto-hide"),
         Description("Never: always visible. Always: appears when the mouse reaches the screen edge. Smart: hides only when a window covers the bar.")]
        public AutoHide AutoHide { get; set; }

        [Category("1  General"), DisplayName("Hide for full-screen apps"),
         Description("Games, full-screen videos etc.: the bar disappears while the full-screen app is in the foreground.")]
        public bool HideOnFullscreen { get; set; }

        [Category("1  General"), DisplayName("Reserve space"),
         Description("Maximized windows leave the bar uncovered (only when 'Auto-hide' = Never).")]
        public bool ReserveSpace { get; set; }

        [Category("1  General"), DisplayName("Start with Windows")]
        public bool Autostart { get; set; }

        [Category("1  General"), DisplayName("Check for updates"),
         Description("Looks for a new version on GitHub shortly after start and every 6 hours, and asks before installing.")]
        public bool CheckForUpdates { get; set; }

        /// <summary>Version the user chose "Skip this version" for.</summary>
        [Browsable(false)] public string SkippedVersion { get; set; }

        // ---------- 2 Style ----------
        [Category("2  Style and size"), DisplayName("Style preset"),
         Description("Bar, Dock (floating, rounded), Glass (translucent with blur) or Minimal. Changing a single value switches to 'Custom'.")]
        public Style Style { get; set; }

        [Category("2  Style and size"), DisplayName("Height"), Description("In pixels at 100 % scaling (20–120).")]
        public int Height { get; set; }

        [Category("2  Style and size"), DisplayName("Full width"), Description("Off = the bar is only as wide as its content, centered (Dock).")]
        public bool FullWidth { get; set; }

        [Category("2  Style and size"), DisplayName("Width (%)"),
         Description("Maximum width in percent of the screen (10–100). With 'Full width' the bar is exactly this wide, centered.")]
        public int WidthPercent { get; set; }

        [Category("2  Style and size"), DisplayName("Spacing"),
         Description("Space between modules and inside buttons in pixels (0–40). Small = compact, large = airy.")]
        public int Spacing { get; set; }

        [Category("2  Style and size"), DisplayName("Corner radius")]
        public int CornerRadius { get; set; }

        [Category("2  Style and size"), DisplayName("Distance from edge")]
        public int EdgeMargin { get; set; }

        [Category("2  Style and size"), DisplayName("Background opacity"), Description("0–100 %. Text and icons always stay fully visible.")]
        public int Opacity { get; set; }

        [Category("2  Style and size"), DisplayName("Blur (glass)"), Description("Blurs whatever is behind the bar. Looks different depending on the Windows version.")]
        public bool Blur { get; set; }

        [Category("2  Style and size"), DisplayName("Border width")]
        public int BorderWidth { get; set; }

        // ---------- 3 Colors ----------
        [Category("3  Colors"), DisplayName("Color scheme"), TypeConverter(typeof(ThemeConverter)),
         Description("Sets all colors at once. The individual colors below can be adjusted afterwards.")]
        public string ColorScheme { get; set; }

        [Browsable(false)] public string BackgroundHex { get; set; }
        [Browsable(false)] public string TextHex { get; set; }
        [Browsable(false)] public string AccentHex { get; set; }
        [Browsable(false)] public string HoverHex { get; set; }
        [Browsable(false)] public string BorderHex { get; set; }

        [ScriptIgnore, Category("3  Colors"), DisplayName("Background")]
        public Color Background { get { return Hex(BackgroundHex, Color.Black); } set { BackgroundHex = ToHex(value); } }
        [ScriptIgnore, Category("3  Colors"), DisplayName("Text")]
        public Color Text { get { return Hex(TextHex, Color.White); } set { TextHex = ToHex(value); } }
        [ScriptIgnore, Category("3  Colors"), DisplayName("Accent")]
        public Color Accent { get { return Hex(AccentHex, Color.DodgerBlue); } set { AccentHex = ToHex(value); } }
        [ScriptIgnore, Category("3  Colors"), DisplayName("Hover (mouse over)")]
        public Color Hover { get { return Hex(HoverHex, Color.DimGray); } set { HoverHex = ToHex(value); } }
        [ScriptIgnore, Category("3  Colors"), DisplayName("Border")]
        public Color BorderColor { get { return Hex(BorderHex, Color.Gray); } set { BorderHex = ToHex(value); } }

        // ---------- 4 Font ----------
        [Category("4  Font"), DisplayName("Font"), TypeConverter(typeof(FontNameConverter))]
        public string FontName { get; set; }

        [Category("4  Font"), DisplayName("Font size")]
        public float FontSize { get; set; }

        // ---------- 5 Windows ----------
        [Category("5  Windows and programs"), DisplayName("Group windows"),
         Description("Combine windows of the same program into one button: Never, Always or only when space runs out.")]
        public Grouping Grouping { get; set; }

        [Category("5  Windows and programs"), DisplayName("Show window titles"),
         Description("Off = open programs are shown as icons only (more compact, like the Windows 11 taskbar).")]
        public bool ShowWindowTitles { get; set; }

        [Category("5  Windows and programs"), DisplayName("Max. width of a window button")]
        public int WindowButtonWidth { get; set; }

        [Category("5  Windows and programs"), DisplayName("Only windows of this monitor"),
         Description("With several bars, each one shows only the windows on its own screen.")]
        public bool OnlyWindowsOfThisMonitor { get; set; }

        [Category("5  Windows and programs"), DisplayName("Show pinned names")]
        public bool ShowPinnedNames { get; set; }

        [Category("5  Windows and programs"), DisplayName("Clicking a running program brings its window"),
         Description("On: clicking a pinned program that is already running brings its window to the front (middle click always starts a new one).")]
        public bool PinnedActivatesRunning { get; set; }

        [Category("5  Windows and programs"), DisplayName("Start button text")]
        public string StartText { get; set; }

        // ---------- 6 System monitors ----------
        [Category("6  System monitors"), DisplayName("Display"), Description("Text, text with bar, or text with history graph.")]
        public DisplayStyle Display { get; set; }

        [Category("6  System monitors"), DisplayName("Update interval (ms)")]
        public int Interval { get; set; }

        [Category("6  System monitors"), DisplayName("Network in bit/s"), Description("Off = byte/s.")]
        public bool NetworkInBits { get; set; }

        // ---------- 7 Media ----------
        [Category("7  Media"), DisplayName("Show album cover")]
        public bool MediaCover { get; set; }

        [Category("7  Media"), DisplayName("Max. width for title")]
        public int MediaWidth { get; set; }

        [Category("7  Media"), DisplayName("Hide when nothing is playing")]
        public bool MediaHideWhenIdle { get; set; }

        // ---------- 8 Clock ----------
        [Category("8  Clock"), DisplayName("Format"),
         Description(".NET date format. | starts a second line. Examples: HH:mm|dd.MM.yyyy   or   ddd dd.MM. HH:mm:ss")]
        public string ClockFormat { get; set; }

        // ---------- internal ----------
        [Browsable(false)] public List<ModuleEntry> Modules { get; set; }
        [Browsable(false)] public List<PinnedItem> Pinned { get; set; }

        public AppConfig()
        {
            Mode = TaskbarMode.Supplement;
            Monitor = "Primary";
            Position = Edge.Top;
            AutoHide = AutoHide.Never;
            HideOnFullscreen = true;
            ReserveSpace = true;
            Autostart = false;
            CheckForUpdates = true;
            SkippedVersion = "";
            FontName = "Segoe UI";
            FontSize = 9f;
            Grouping = Grouping.WhenFull;
            ShowWindowTitles = true;
            WindowButtonWidth = 180;
            OnlyWindowsOfThisMonitor = false;
            ShowPinnedNames = false;
            PinnedActivatesRunning = true;
            StartText = "";
            Display = DisplayStyle.Bar;
            Interval = 1000;
            NetworkInBits = false;
            MediaCover = true;
            MediaWidth = 200;
            MediaHideWhenIdle = true;
            ClockFormat = "HH:mm|dd.MM.yyyy";
            ApplyStyle(this, Style.Bar);
            ApplyTheme(this, "Dark");
            Modules = DefaultModules();
            Pinned = DefaultPinned();
        }

        static List<ModuleEntry> DefaultModules()
        {
            // Separators split the bar into calm groups: launch | windows + media | monitors | clock
            string[] ids = { "start", "pinned", "sep", "windows", "media", "sep", "cpu", "gpu", "gpumem",
                             "ram", "disk", "net", "sep", "battery", "clock", "desktop" };
            List<ModuleEntry> l = new List<ModuleEntry>();
            foreach (string id in ids) l.Add(new ModuleEntry(id, true));
            return l;
        }

        static List<PinnedItem> DefaultPinned()
        {
            List<PinnedItem> l = new List<PinnedItem>();
            l.Add(PinnedItem.Program("Explorer", "explorer.exe"));
            l.Add(PinnedItem.Program("Notepad", "notepad.exe"));
            l.Add(PinnedItem.Program("Calculator", "calc.exe"));

            PinnedItem tools = new PinnedItem();
            tools.Name = "Tools";
            tools.Type = EntryType.Group;
            tools.Items.Add(PinnedItem.Program("Command Prompt", "cmd.exe"));
            tools.Items.Add(PinnedItem.Program("Task Manager", "taskmgr.exe"));
            tools.Items.Add(PinnedItem.Program("Control Panel", "control.exe"));
            tools.Items.Add(PinnedItem.Program("Settings", "ms-settings:"));
            l.Add(tools);

            PinnedItem dl = new PinnedItem();
            dl.Name = "Downloads";
            dl.Type = EntryType.Folder;
            dl.Path = @"%USERPROFILE%\Downloads";
            l.Add(dl);
            return l;
        }

        public static void ApplyStyle(AppConfig c, Style s)
        {
            c.Style = s;
            if (s != Style.Custom) c.WidthPercent = 100;
            switch (s)
            {
                case Style.Bar:
                    c.FullWidth = true; c.CornerRadius = 0; c.EdgeMargin = 0; c.Opacity = 96;
                    c.Blur = false; c.Height = 44; c.BorderWidth = 0; c.Spacing = 10; break;
                case Style.Dock:
                    c.FullWidth = false; c.CornerRadius = 16; c.EdgeMargin = 8; c.Opacity = 92;
                    c.Blur = false; c.Height = 54; c.BorderWidth = 1; c.Spacing = 12; break;
                case Style.Glass:
                    c.FullWidth = true; c.CornerRadius = 0; c.EdgeMargin = 0; c.Opacity = 45;
                    c.Blur = true; c.Height = 44; c.BorderWidth = 0; c.Spacing = 10; break;
                case Style.Minimal:
                    c.FullWidth = true; c.CornerRadius = 0; c.EdgeMargin = 0; c.Opacity = 0;
                    c.Blur = false; c.Height = 34; c.BorderWidth = 0; c.Spacing = 6; break;
            }
        }

        public static void ApplyTheme(AppConfig c, string name)
        {
            foreach (ColorSchemeDef f in ColorSchemes)
            {
                if (f.Name != name) continue;
                c.ColorScheme = f.Name;
                c.BackgroundHex = f.Background;
                c.TextHex = f.Text;
                c.AccentHex = f.Accent.Length > 0 ? f.Accent : ToHex(Util.SystemAccent());
                c.HoverHex = f.Hover;
                c.BorderHex = f.Border;
                return;
            }
        }

        public bool IsModuleActive(string id)
        {
            foreach (ModuleEntry m in Modules) if (m.Id == id && m.Enabled) return true;
            return false;
        }

        public void Normalize()
        {
            if (SkippedVersion == null) SkippedVersion = "";
            Height = Clamp(Height, 20, 120);
            WidthPercent = Clamp(WidthPercent, 10, 100);
            Spacing = Clamp(Spacing, 0, 40);
            CornerRadius = Clamp(CornerRadius, 0, 40);
            EdgeMargin = Clamp(EdgeMargin, 0, 60);
            Opacity = Clamp(Opacity, 0, 100);
            BorderWidth = Clamp(BorderWidth, 0, 4);
            WindowButtonWidth = Clamp(WindowButtonWidth, 40, 600);
            Interval = Clamp(Interval, 250, 10000);
            MediaWidth = Clamp(MediaWidth, 60, 600);
            if (FontSize < 6f || FontSize > 30f) FontSize = 9f;
            if (string.IsNullOrEmpty(FontName)) FontName = "Segoe UI";
            if (string.IsNullOrEmpty(Monitor)) Monitor = "Primary";
            if (string.IsNullOrEmpty(ClockFormat)) ClockFormat = "HH:mm";
            if (StartText == null) StartText = "";
            if (ColorScheme == null) ColorScheme = "Custom";
            if (Modules == null) Modules = DefaultModules();
            if (Pinned == null) Pinned = new List<PinnedItem>();
            // Modules missing from an older file are appended at the end (disabled)
            foreach (string id in ModuleIds)
            {
                bool found = false;
                foreach (ModuleEntry m in Modules) if (m.Id == id) { found = true; break; }
                if (!found && id != "sep") Modules.Add(new ModuleEntry(id, false));
            }
            FixPinned(Pinned);
        }

        static void FixPinned(List<PinnedItem> list)
        {
            foreach (PinnedItem p in list)
            {
                if (p.Name == null) p.Name = "";
                if (p.Path == null) p.Path = "";
                if (p.Arguments == null) p.Arguments = "";
                if (p.Icon == null) p.Icon = "";
                if (p.Items == null) p.Items = new List<PinnedItem>();
                FixPinned(p.Items);
            }
        }

        static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }

        public static Color Hex(string s, Color def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            try { return ColorTranslator.FromHtml(s); } catch { return def; }
        }

        public static string ToHex(Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        // ---------- Load / save ----------
        public static AppConfig Load(string path)
        {
            AppConfig c = null;
            // First start: use the commented default configuration as the starting point
            string standard = Path.Combine(Path.GetDirectoryName(path), "barcraft.default.json");
            if (!File.Exists(path) && File.Exists(standard))
            {
                try { File.Copy(standard, path); } catch { }
            }
            if (File.Exists(path))
            {
                string json = StripComments(File.ReadAllText(path, Encoding.UTF8));
                JavaScriptSerializer ser = new JavaScriptSerializer();
                c = ser.Deserialize<AppConfig>(json);
            }
            if (c == null)
            {
                c = new AppConfig();
                Save(c, path);
            }
            c.Normalize();
            return c;
        }

        public static void Save(AppConfig c, string path)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            // Store choices as names ("Replace" instead of 1) so the file stays readable
            Dictionary<string, object> tree = ser.Deserialize<Dictionary<string, object>>(ser.Serialize(c));
            EnumsAsNames(c, tree);
            File.WriteAllText(path, Pretty(ser.Serialize(tree)), new UTF8Encoding(true));
        }

        static void EnumsAsNames(object obj, Dictionary<string, object> d)
        {
            if (obj == null || d == null) return;
            foreach (System.Reflection.PropertyInfo p in obj.GetType().GetProperties())
            {
                if (!d.ContainsKey(p.Name) || p.GetIndexParameters().Length > 0) continue;
                object v = p.GetValue(obj, null);
                if (p.PropertyType.IsEnum) d[p.Name] = v.ToString();
                else if (v is System.Collections.IList && d[p.Name] is System.Collections.IList)
                {
                    System.Collections.IList src = (System.Collections.IList)v;
                    System.Collections.IList dst = (System.Collections.IList)d[p.Name];
                    for (int i = 0; i < src.Count && i < dst.Count; i++)
                        EnumsAsNames(src[i], dst[i] as Dictionary<string, object>);
                }
            }
        }

        public AppConfig Clone()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            AppConfig c = ser.Deserialize<AppConfig>(ser.Serialize(this));
            c.Normalize();
            return c;
        }

        /// <summary>Removes // and /* */ comments (outside of strings) so the commented
        /// default configuration can be loaded directly.</summary>
        public static string StripComments(string json)
        {
            StringBuilder sb = new StringBuilder(json.Length);
            bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr)
                {
                    sb.Append(ch);
                    if (ch == '\\' && i + 1 < json.Length) { i++; sb.Append(json[i]); }
                    else if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '"') { inStr = true; sb.Append(ch); continue; }
                if (ch == '/' && i + 1 < json.Length && json[i + 1] == '/')
                {
                    while (i < json.Length && json[i] != '\n') i++;
                    sb.Append('\n');
                    continue;
                }
                if (ch == '/' && i + 1 < json.Length && json[i + 1] == '*')
                {
                    int end = json.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? json.Length : end + 1;
                    continue;
                }
                sb.Append(ch);
            }
            return sb.ToString();
        }

        static string Pretty(string json)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0;
            bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr)
                {
                    sb.Append(ch);
                    if (ch == '\\' && i + 1 < json.Length) { i++; sb.Append(json[i]); }
                    else if (ch == '"') inStr = false;
                    continue;
                }
                switch (ch)
                {
                    case '"': inStr = true; sb.Append(ch); break;
                    case '{':
                    case '[':
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        {
                            sb.Append(ch).Append(json[i + 1]);
                            i++;
                            break;
                        }
                        sb.Append(ch); indent++; NewLine(sb, indent); break;
                    case '}':
                    case ']':
                        indent--; NewLine(sb, indent); sb.Append(ch); break;
                    case ',': sb.Append(ch); NewLine(sb, indent); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        static void NewLine(StringBuilder sb, int indent)
        {
            sb.Append("\r\n");
            for (int i = 0; i < indent; i++) sb.Append("  ");
        }
    }

    // ---------- Choice lists for the settings window ----------
    public class MonitorConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) { return true; }
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            return new StandardValuesCollection(MonitorChoices());
        }

        public static List<string> MonitorChoices()
        {
            List<string> l = new List<string>();
            l.Add("Primary");
            l.Add("All");
            for (int i = 0; i < Screen.AllScreens.Length; i++) l.Add("Monitor " + (i + 1));
            return l;
        }

        public static string Describe(int index)
        {
            Screen s = Screen.AllScreens[index];
            return "Monitor " + (index + 1) + ": " + s.Bounds.Width + " × " + s.Bounds.Height +
                   (s.Primary ? " (primary)" : "") + " at " + s.Bounds.X + "/" + s.Bounds.Y;
        }
    }

    public class ThemeConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) { return true; }
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            List<string> l = new List<string>();
            foreach (ColorSchemeDef f in AppConfig.ColorSchemes) l.Add(f.Name);
            l.Add("Custom");
            return new StandardValuesCollection(l);
        }
    }

    public class FontNameConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) { return false; }
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            List<string> l = new List<string>();
            using (InstalledFontCollection fonts = new InstalledFontCollection())
                foreach (FontFamily f in fonts.Families) l.Add(f.Name);
            return new StandardValuesCollection(l);
        }
    }
}
