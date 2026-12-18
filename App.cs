// Program start and central control (settings, one bar per monitor, shared services)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Barcraft
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // Always English: without this, a German Windows makes .NET show German texts
            // (settings grid, color picker), German day names and decimal commas.
            CultureInfo english = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.DefaultThreadCurrentCulture = english;
            CultureInfo.DefaultThreadCurrentUICulture = english;
            Thread.CurrentThread.CurrentCulture = english;
            Thread.CurrentThread.CurrentUICulture = english;

            // Files from before the rename to Barcraft keep working
            MoveOldFile("taskbar.json", "barcraft.json");
            MoveOldFile("taskbar.state", "barcraft.state");

            bool afterUpdate = false;
            foreach (string a in args)
            {
                string s = a.Trim().TrimStart('/', '-').ToLowerInvariant();
                if (s == "restore")
                {
                    // Emergency switch: show the Windows taskbar again and exit
                    TaskbarHider.EmergencyRestore();
                    return;
                }
                if (s == "updated") afterUpdate = true; // started by the updater
            }
            bool isNew;
            using (Mutex mutex = new Mutex(true, "Barcraft_SingleInstance", out isNew))
            {
                if (!isNew && afterUpdate)
                {
                    // The old version is still shutting down: wait for it
                    try { isNew = mutex.WaitOne(20000); }
                    catch (AbandonedMutexException) { isNew = true; }
                }
                if (!isNew)
                {
                    MessageBox.Show("Barcraft is already running.", "Barcraft",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                App app = null;
                AppDomain.CurrentDomain.UnhandledException += delegate { if (app != null) app.Hider.Restore(); };
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show("Unexpected error:\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace,
                        "Barcraft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                app = new App();
                Application.Run(app);
            }
        }

        /// <summary>Renames a file next to the .exe if only the old name exists.</summary>
        static void MoveOldFile(string oldName, string newName)
        {
            try
            {
                string o = Path.Combine(Application.StartupPath, oldName);
                string n = Path.Combine(Application.StartupPath, newName);
                if (File.Exists(o) && !File.Exists(n)) File.Move(o, n);
            }
            catch { }
        }
    }

    /// <summary>Hides the original Windows taskbar and shows it again.</summary>
    class TaskbarHider
    {
        bool hidden;
        bool haveOldState;
        int oldState;

        // The original state is also saved to a file. If the program is killed (Task Manager,
        // crash, power loss), the next start or "Barcraft.exe /restore" uses it to bring
        // the Windows taskbar back.
        static string StateFile { get { return Path.Combine(Application.StartupPath, "barcraft.state"); } }

        /// <summary>At startup: was the taskbar still hidden by an earlier run?</summary>
        public void LoadSaved()
        {
            try
            {
                if (!File.Exists(StateFile)) return;
                int s;
                if (int.TryParse(File.ReadAllText(StateFile).Trim(), out s))
                {
                    oldState = s;
                    haveOldState = true;
                    hidden = true; // so applying "Supplement" restores it
                }
            }
            catch { }
        }

        /// <summary>Emergency: show the taskbar, even without a saved state.</summary>
        public static void EmergencyRestore()
        {
            TaskbarHider h = new TaskbarHider();
            h.LoadSaved();
            IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero && h.haveOldState) SetState(main, h.oldState);
            foreach (IntPtr w in TrayWindows()) Native.ShowWindow(w, Native.SW_SHOW);
            try { File.Delete(StateFile); } catch { }
        }

        static List<IntPtr> TrayWindows()
        {
            List<IntPtr> l = new List<IntPtr>();
            IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) l.Add(main);
            Native.EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (WindowTracker.ClassOf(h) == "Shell_SecondaryTrayWnd") l.Add(h);
                return true;
            }, IntPtr.Zero);
            return l;
        }

        static void SetState(IntPtr tray, int state)
        {
            Native.APPBARDATA abd = new Native.APPBARDATA();
            abd.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.APPBARDATA));
            abd.hWnd = tray;
            abd.lParam = (IntPtr)state;
            Native.SHAppBarMessage(Native.ABM_SETSTATE, ref abd);
        }

        public void Apply(bool hide)
        {
            if (hide && !hidden)
            {
                IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
                if (main == IntPtr.Zero) return;
                Native.APPBARDATA abd = new Native.APPBARDATA();
                abd.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.APPBARDATA));
                abd.hWnd = main;
                if (!haveOldState)
                {
                    oldState = Native.SHAppBarMessage(Native.ABM_GETSTATE, ref abd).ToInt32();
                    haveOldState = true;
                }
                try { File.WriteAllText(StateFile, oldState.ToString()); } catch { }
                SetState(main, oldState | Native.ABS_AUTOHIDE); // no more empty space
                foreach (IntPtr h in TrayWindows()) Native.ShowWindow(h, Native.SW_HIDE);
                hidden = true;
            }
            else if (!hide && hidden)
            {
                Restore();
            }
        }

        public void KeepHidden()
        {
            if (!hidden) return;
            foreach (IntPtr h in TrayWindows())
                if (Native.IsWindowVisible(h)) Native.ShowWindow(h, Native.SW_HIDE);
        }

        /// <summary>Hide again after Explorer restarts.</summary>
        public void Reapply()
        {
            if (!hidden) return;
            hidden = false;
            Apply(true);
        }

        public void Restore()
        {
            if (!hidden) return;
            IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) SetState(main, oldState);
            foreach (IntPtr h in TrayWindows()) Native.ShowWindow(h, Native.SW_SHOW);
            hidden = false;
            haveOldState = false;
            try { File.Delete(StateFile); } catch { }
        }
    }

    class App : ApplicationContext
    {
        public AppConfig Config;
        public readonly string ConfigPath;
        public readonly WindowTracker Tracker = new WindowTracker();
        public readonly SystemStats Stats;
        public readonly MediaService Media;
        public readonly TaskbarHider Hider = new TaskbarHider();

        public event Action Tick;          // every second (clock)
        public event Action ConfigApplied;

        readonly Control invoker;
        readonly List<BarForm> bars = new List<BarForm>();
        readonly System.Windows.Forms.Timer windowTimer, secondTimer, reloadTimer;
        FileSystemWatcher watcher;
        DateTime ignoreWatcherUntil = DateTime.MinValue;
        SettingsForm settingsForm;
        bool exiting;

        public App()
        {
            invoker = new Control();
            invoker.CreateControl(); // provides the UI SynchronizationContext
            // An invisible control gets no window handle from CreateControl(); without one,
            // BeginInvoke from background threads fails. Reading Handle creates it.
            IntPtr handle = invoker.Handle;

            ConfigPath = Path.Combine(Application.StartupPath, "barcraft.json");
            try { Config = AppConfig.Load(ConfigPath); }
            catch (Exception ex)
            {
                MessageBox.Show("The settings could not be read (" + ex.Message +
                                ").\nDefault values are used.", "Barcraft");
                Config = new AppConfig();
            }

            Stats = new SystemStats();
            Media = new MediaService(this);

            windowTimer = new System.Windows.Forms.Timer();
            windowTimer.Interval = 400;
            windowTimer.Tick += delegate { Tracker.Refresh(); };

            secondTimer = new System.Windows.Forms.Timer();
            secondTimer.Interval = 1000;
            secondTimer.Tick += delegate
            {
                Hider.KeepHidden();
                Action h = Tick;
                if (h != null) h();
            };

            reloadTimer = new System.Windows.Forms.Timer();
            reloadTimer.Interval = 400;
            reloadTimer.Tick += delegate { reloadTimer.Stop(); ReloadFromDisk(); };

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            // Sign-out/shutdown: give the Windows taskbar back first
            SystemEvents.SessionEnding += delegate { Hider.Restore(); };
            Hider.LoadSaved();

            try
            {
                watcher = new FileSystemWatcher(Path.GetDirectoryName(ConfigPath), Path.GetFileName(ConfigPath));
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                watcher.SynchronizingObject = invoker;
                watcher.Changed += OnConfigFileChanged;
                watcher.Created += OnConfigFileChanged;
                watcher.EnableRaisingEvents = true;
            }
            catch { }

            Tracker.Refresh();
            ApplyConfig(Config);
            windowTimer.Start();
            secondTimer.Start();
            Updater.Start(this);
        }

        /// <summary>Runs code on the UI thread (e.g. after a background download).</summary>
        public void RunOnUi(MethodInvoker m)
        {
            if (exiting) return;
            try { invoker.BeginInvoke(m); } catch { }
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            invoker.BeginInvoke((MethodInvoker)delegate { ApplyConfig(Config); });
        }

        void OnConfigFileChanged(object sender, FileSystemEventArgs e)
        {
            if (DateTime.Now < ignoreWatcherUntil) return;
            if (settingsForm != null && !settingsForm.IsDisposed) return; // settings window is open
            reloadTimer.Stop();
            reloadTimer.Start();
        }

        void ReloadFromDisk()
        {
            try { ApplyConfig(AppConfig.Load(ConfigPath)); }
            catch (IOException) { reloadTimer.Start(); }
            catch (Exception ex) { MessageBox.Show("Error in barcraft.json:\n" + ex.Message, "Barcraft"); }
        }

        public void Save(AppConfig c)
        {
            ignoreWatcherUntil = DateTime.Now.AddSeconds(2);
            try { AppConfig.Save(c, ConfigPath); }
            catch (Exception ex) { MessageBox.Show("Saving failed:\n" + ex.Message, "Barcraft"); }
            if (Util.AutostartEnabled() != c.Autostart) Util.SetAutostart(c.Autostart);
            ApplyConfig(c);
        }

        /// <summary>Applies settings (also used for the live preview from the settings window).</summary>
        public void ApplyConfig(AppConfig c)
        {
            if (exiting) return;
            c.Normalize();
            Config = c;
            Util.ClearIconCache();
            Tracker.SetIconSize(BarForm.WindowIconSize(c));
            Stats.Configure(c);
            Media.Enabled = c.IsModuleActive("media");
            Hider.Apply(c.Mode == TaskbarMode.Replace);

            // Which monitors?
            List<Screen> targets = TargetScreens(c);
            for (int i = bars.Count - 1; i >= 0; i--)
            {
                bool keep = false;
                foreach (Screen s in targets) if (s.DeviceName == bars[i].DeviceName) keep = true;
                if (!keep)
                {
                    BarForm b = bars[i];
                    bars.RemoveAt(i);
                    b.CloseBar();
                }
            }
            foreach (Screen s in targets)
            {
                BarForm existing = null;
                foreach (BarForm b in bars) if (b.DeviceName == s.DeviceName) existing = b;
                if (existing != null) existing.ApplyConfig(s);
                else
                {
                    BarForm b = new BarForm(this, s);
                    bars.Add(b);
                    b.Show();
                    b.ApplyConfig(s);
                }
            }

            Action h = ConfigApplied;
            if (h != null) h();
        }

        static List<Screen> TargetScreens(AppConfig c)
        {
            List<Screen> l = new List<Screen>();
            Screen[] all = Screen.AllScreens;
            string m = c.Monitor.Trim();
            if (m == "All") l.AddRange(all);
            else if (m.StartsWith("Monitor "))
            {
                int n;
                if (int.TryParse(m.Substring(8), out n) && n >= 1 && n <= all.Length) l.Add(all[n - 1]);
            }
            if (l.Count == 0) l.Add(Screen.PrimaryScreen);
            return l;
        }

        DateTime lastExplorerRestart = DateTime.MinValue;

        public void OnExplorerRestarted()
        {
            if ((DateTime.Now - lastExplorerRestart).TotalSeconds < 3) return;
            lastExplorerRestart = DateTime.Now;
            Hider.Reapply();
            foreach (BarForm b in bars) b.ReRegister();
        }

        public void ShowSettings(int tab)
        {
            if (settingsForm == null || settingsForm.IsDisposed)
            {
                settingsForm = new SettingsForm(this, tab);
                settingsForm.Show();
            }
            else
            {
                settingsForm.SelectTab(tab);
                if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
                settingsForm.Activate();
            }
        }

        // ---------- Pinned entries (changed from the bar) ----------
        public void PinFiles(string[] files, PinnedItem intoGroup)
        {
            AppConfig c = Config;
            List<PinnedItem> target = intoGroup != null ? intoGroup.Items : c.Pinned;
            foreach (string f in files)
            {
                PinnedItem p = new PinnedItem();
                bool isDir = Directory.Exists(f);
                p.Type = isDir ? EntryType.Folder : EntryType.Program;
                p.Path = f;
                p.Name = isDir ? Path.GetFileName(f.TrimEnd('\\', '/')) : Path.GetFileNameWithoutExtension(f);
                if (string.IsNullOrEmpty(p.Name)) p.Name = f;
                target.Add(p);
            }
            Save(c);
        }

        public void Unpin(PinnedItem item)
        {
            RemoveFrom(Config.Pinned, item);
            Save(Config);
        }

        static bool RemoveFrom(List<PinnedItem> list, PinnedItem item)
        {
            if (list.Remove(item)) return true;
            foreach (PinnedItem p in list) if (RemoveFrom(p.Items, item)) return true;
            return false;
        }

        public void MovePinned(int from, int to, bool intoGroup)
        {
            List<PinnedItem> list = Config.Pinned;
            if (from < 0 || from >= list.Count) return;
            PinnedItem item = list[from];
            if (intoGroup)
            {
                if (to < 0 || to >= list.Count || to == from) return;
                PinnedItem group = list[to];
                if (group.Type != EntryType.Group) return;
                list.RemoveAt(from);
                group.Items.Add(item);
            }
            else
            {
                if (to > from) to--;
                if (to == from) return;
                list.RemoveAt(from);
                list.Insert(Math.Max(0, Math.Min(list.Count, to)), item);
            }
            Save(Config);
        }

        public void ExitApp()
        {
            if (exiting) return;
            exiting = true;
            windowTimer.Stop();
            secondTimer.Stop();
            Updater.Stop();
            Media.Enabled = false;
            Stats.Stop();
            if (watcher != null) watcher.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            foreach (BarForm b in bars) b.CloseBar();
            bars.Clear();
            Hider.Restore();
            ExitThread();
        }
    }
}
