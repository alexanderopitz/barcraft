// Collects the open windows (shared by all bars)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace Barcraft
{
    class WindowInfo
    {
        public IntPtr Handle;
        public string Title = "";
        public string Path;          // .exe of the process (may be null)
        public Bitmap Icon;
        public int IconTries;
        public bool Minimized;
        public IntPtr Monitor;

        public string GroupKey
        {
            get
            {
                if (string.IsNullOrEmpty(Path)) return "hwnd:" + Handle.ToInt64();
                string p = Path.ToLowerInvariant();
                // Store apps all run in the same host process -> do not group them
                if (p.EndsWith("applicationframehost.exe")) return "hwnd:" + Handle.ToInt64();
                return p;
            }
        }
    }

    class WindowTracker
    {
        public List<WindowInfo> Windows = new List<WindowInfo>();
        public IntPtr Foreground;
        public HashSet<string> RunningExes = new HashSet<string>();
        public event Action Changed;

        readonly Dictionary<IntPtr, WindowInfo> map = new Dictionary<IntPtr, WindowInfo>();
        readonly Native.EnumWindowsProc enumProc;
        List<IntPtr> enumResult;
        string lastSignature = "";
        int iconSize = 16;

        public WindowTracker()
        {
            enumProc = EnumCallback;
        }

        public void SetIconSize(int size)
        {
            if (size == iconSize) return;
            iconSize = size;
            foreach (WindowInfo w in Windows)
            {
                if (w.Icon != null) w.Icon.Dispose();
                w.Icon = null;
                w.IconTries = 0;
            }
            lastSignature = "";
        }

        bool EnumCallback(IntPtr h, IntPtr lParam)
        {
            if (IsTaskWindow(h)) enumResult.Add(h);
            return true;
        }

        static bool IsTaskWindow(IntPtr h)
        {
            if (!Native.IsWindowVisible(h)) return false;
            if (Native.GetWindowTextLength(h) == 0) return false;

            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            bool appWindow = (ex & Native.WS_EX_APPWINDOW) != 0;
            if (!appWindow)
            {
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;
                if ((ex & Native.WS_EX_NOACTIVATE) != 0) return false;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
            }

            try
            {
                int cloaked;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                    return false;
            }
            catch { }

            string c = ClassOf(h);
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")
                return false;
            return true;
        }

        public static string ClassOf(IntPtr h)
        {
            StringBuilder cls = new StringBuilder(256);
            Native.GetClassName(h, cls, cls.Capacity);
            return cls.ToString();
        }

        static string TitleOf(IntPtr h)
        {
            int len = Native.GetWindowTextLength(h);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 1);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public void Refresh()
        {
            enumResult = new List<IntPtr>();
            Native.EnumWindows(enumProc, IntPtr.Zero);
            HashSet<IntPtr> current = new HashSet<IntPtr>(enumResult);

            // Remove closed windows
            for (int i = Windows.Count - 1; i >= 0; i--)
            {
                WindowInfo w = Windows[i];
                if (current.Contains(w.Handle)) continue;
                if (w.Icon != null) w.Icon.Dispose();
                map.Remove(w.Handle);
                Windows.RemoveAt(i);
            }

            // Append new windows at the end (oldest first)
            for (int i = enumResult.Count - 1; i >= 0; i--)
            {
                IntPtr h = enumResult[i];
                if (map.ContainsKey(h)) continue;
                WindowInfo w = new WindowInfo();
                w.Handle = h;
                w.Path = Util.GetProcessPath(h);
                map[h] = w;
                Windows.Add(w);
            }

            Foreground = Native.GetForegroundWindow();
            RunningExes = new HashSet<string>();
            StringBuilder sig = new StringBuilder();
            sig.Append(Foreground.ToInt64()).Append(';');
            foreach (WindowInfo w in Windows)
            {
                w.Title = TitleOf(w.Handle);
                w.Minimized = Native.IsIconic(w.Handle);
                w.Monitor = Native.MonitorFromWindow(w.Handle, Native.MONITOR_DEFAULTTONEAREST);
                if (w.Icon == null && w.IconTries < 5)
                {
                    w.IconTries++;
                    w.Icon = Util.GetWindowIcon(w.Handle, iconSize);
                }
                if (w.Path != null) RunningExes.Add(w.Path.ToLowerInvariant());
                sig.Append(w.Handle.ToInt64()).Append('|').Append(w.Title).Append('|')
                   .Append(w.Minimized ? 1 : 0).Append('|').Append(w.Monitor.ToInt64())
                   .Append('|').Append(w.Icon != null ? 1 : 0).Append(';');
            }

            string s = sig.ToString();
            if (s != lastSignature)
            {
                lastSignature = s;
                Action h = Changed;
                if (h != null) h();
            }
        }

        public List<WindowInfo> WindowsOfExe(string exeLower)
        {
            List<WindowInfo> l = new List<WindowInfo>();
            if (exeLower == null) return l;
            foreach (WindowInfo w in Windows)
                if (w.Path != null && w.Path.ToLowerInvariant() == exeLower) l.Add(w);
            return l;
        }
    }
}
