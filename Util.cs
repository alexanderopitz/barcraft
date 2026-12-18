// Helpers: icons, launching, window control, drawing, formatting
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Barcraft
{
    static class Util
    {
        // ---------- Colors ----------
        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Color WithAlpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        public static Color SystemAccent()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AccentColor");
                        if (v is int)
                        {
                            int abgr = (int)v;
                            return Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                        }
                    }
                }
            }
            catch { }
            return Color.FromArgb(0x00, 0x78, 0xD4);
        }

        // ---------- Drawing ----------
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void DrawWindowsLogo(Graphics g, Rectangle r, Color c)
        {
            int size = Math.Min(r.Width, r.Height);
            int gap = Math.Max(1, size / 8);
            int half = (size - gap) / 2;
            int x = r.X + (r.Width - size) / 2;
            int y = r.Y + (r.Height - size) / 2;
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillRectangle(b, x, y, half, half);
                g.FillRectangle(b, x + half + gap, y, half, half);
                g.FillRectangle(b, x, y + half + gap, half, half);
                g.FillRectangle(b, x + half + gap, y + half + gap, half, half);
            }
        }

        // ---------- Formatting ----------
        public static string FormatRate(double bytesPerSec, bool bits)
        {
            if (bytesPerSec < 0) return "–";
            double v = bits ? bytesPerSec * 8 : bytesPerSec;
            string u = bits ? "b" : "B";
            double k = v / 1024.0;
            if (k < 10) return k.ToString("0.0", CultureInfo.CurrentCulture) + "K" + u;
            if (k < 1000) return k.ToString("0", CultureInfo.CurrentCulture) + "K" + u;
            double m = k / 1024.0;
            if (m < 10) return m.ToString("0.0", CultureInfo.CurrentCulture) + "M" + u;
            if (m < 1000) return m.ToString("0", CultureInfo.CurrentCulture) + "M" + u;
            return (m / 1024.0).ToString("0.0", CultureInfo.CurrentCulture) + "G" + u;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "–";
            double g = bytes / 1024.0 / 1024.0 / 1024.0;
            if (g >= 10) return g.ToString("0", CultureInfo.CurrentCulture) + " GB";
            if (g >= 1) return g.ToString("0.0", CultureInfo.CurrentCulture) + " GB";
            return (bytes / 1024.0 / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " MB";
        }

        // ---------- Icons ----------
        static readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>();

        public static void ClearIconCache()
        {
            foreach (Bitmap b in iconCache.Values) if (b != null) b.Dispose();
            iconCache.Clear();
        }

        public static Bitmap IconToBitmap(IntPtr hIcon, int size)
        {
            using (Icon ic = Icon.FromHandle(hIcon))
            using (Bitmap src = ic.ToBitmap())
                return Resize(src, size);
        }

        public static Bitmap Resize(Image src, int size)
        {
            Bitmap dst = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, size, size));
            }
            return dst;
        }

        static Bitmap ShellIcon(string path, int size)
        {
            try
            {
                Native.SHFILEINFO info = new Native.SHFILEINFO();
                IntPtr r = Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(Native.SHFILEINFO)),
                    Native.SHGFI_ICON | Native.SHGFI_LARGEICON);
                if (r == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
                try { return IconToBitmap(info.hIcon, size); }
                finally { Native.DestroyIcon(info.hIcon); }
            }
            catch { return null; }
        }

        /// <summary>Icon for a file, folder, program or custom image file (cached, do not dispose).</summary>
        public static Bitmap IconFor(string pathOrCommand, int size)
        {
            if (string.IsNullOrEmpty(pathOrCommand)) return null;
            string key = pathOrCommand.ToLowerInvariant() + "|" + size;
            Bitmap cached;
            if (iconCache.TryGetValue(key, out cached)) return cached;

            Bitmap result = null;
            string path = FindPath(pathOrCommand);
            if (path != null)
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif")
                {
                    try { using (Image img = Image.FromFile(path)) result = Resize(img, size); } catch { }
                }
                if (result == null) result = ShellIcon(path, size);
            }
            iconCache[key] = result;
            return result;
        }

        public static Bitmap IconForItem(PinnedItem p, int size)
        {
            if (!string.IsNullOrEmpty(p.Icon))
            {
                Bitmap b = IconFor(p.Icon, size);
                if (b != null) return b;
            }
            if (p.Type == EntryType.Group) return null;
            return IconFor(p.Path, size);
        }

        public static Bitmap GetWindowIcon(IntPtr h, int size)
        {
            IntPtr icon = IntPtr.Zero;
            IntPtr result;
            int[] kinds = { Native.ICON_SMALL2, Native.ICON_SMALL, Native.ICON_BIG };
            if (size > 20) kinds = new int[] { Native.ICON_BIG, Native.ICON_SMALL2, Native.ICON_SMALL };
            foreach (int k in kinds)
            {
                if (Native.SendMessageTimeout(h, Native.WM_GETICON, (IntPtr)k, IntPtr.Zero,
                        Native.SMTO_ABORTIFHUNG, 100, out result) != IntPtr.Zero && result != IntPtr.Zero)
                {
                    icon = result;
                    break;
                }
            }
            if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, Native.GCLP_HICONSM);
            if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, Native.GCLP_HICON);
            if (icon != IntPtr.Zero)
            {
                try { return IconToBitmap(icon, size); } catch { }
            }
            string exe = GetProcessPath(h);
            if (exe == null) return null;
            Bitmap shared = IconFor(exe, size);
            return shared == null ? null : new Bitmap(shared);
        }

        public static string GetProcessPath(IntPtr h)
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return null;
            IntPtr hp = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hp == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int len = sb.Capacity;
                return Native.QueryFullProcessImageName(hp, 0, sb, ref len) ? sb.ToString() : null;
            }
            finally { Native.CloseHandle(hp); }
        }

        // ---------- Paths ----------
        public static string Expand(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
        }

        /// <summary>Finds a real file / folder (also via PATH), otherwise null.</summary>
        public static string FindPath(string pathOrCommand)
        {
            string p = Expand(pathOrCommand);
            if (p.Length == 0) return null;
            try
            {
                if (File.Exists(p) || Directory.Exists(p)) return p;
                if (p.Contains("://") || p.EndsWith(":")) return null;
                StringBuilder sb = new StringBuilder(520);
                if (Native.SearchPath(null, p, null, sb.Capacity, sb, IntPtr.Zero) > 0) return sb.ToString();
                if (Native.SearchPath(null, p, ".exe", sb.Capacity, sb, IntPtr.Zero) > 0) return sb.ToString();
            }
            catch { }
            return null;
        }

        static readonly Dictionary<string, string> exeCache = new Dictionary<string, string>();

        /// <summary>Which .exe does this entry start? (for "is running" detection; shortcuts are resolved)</summary>
        public static string ExeOf(string pathOrCommand)
        {
            if (string.IsNullOrEmpty(pathOrCommand)) return null;
            string cached;
            if (exeCache.TryGetValue(pathOrCommand, out cached)) return cached;
            string result = null;
            string p = FindPath(pathOrCommand);
            if (p != null)
            {
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".exe") result = p;
                else if (ext == ".lnk")
                {
                    string t = ResolveShortcut(p);
                    if (!string.IsNullOrEmpty(t) && t.ToLowerInvariant().EndsWith(".exe")) result = t;
                }
            }
            if (result != null) result = result.ToLowerInvariant();
            exeCache[pathOrCommand] = result;
            return result;
        }

        static string ResolveShortcut(string lnk)
        {
            object shell = null, sc = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return null;
                shell = Activator.CreateInstance(t);
                sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                return sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string;
            }
            catch { return null; }
            finally
            {
                if (sc != null) try { Marshal.ReleaseComObject(sc); } catch { }
                if (shell != null) try { Marshal.ReleaseComObject(shell); } catch { }
            }
        }

        // ---------- Launching ----------
        public static void Launch(string path, string args, bool asAdmin)
        {
            string file = Expand(path);
            if (file.Length == 0) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args ?? "");
                psi.UseShellExecute = true;
                if (asAdmin) psi.Verb = "runas";
                string dir = null;
                try { if (File.Exists(file)) dir = Path.GetDirectoryName(file); } catch { }
                if (dir != null) psi.WorkingDirectory = dir;
                Process.Start(psi);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) // UAC cancelled
                    MessageBox.Show("Could not be started:\n" + file + "\n\n" + ex.Message, "Barcraft");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not be started:\n" + file + "\n\n" + ex.Message, "Barcraft");
            }
        }

        public static void Launch(PinnedItem p, bool asAdmin)
        {
            Launch(p.Path, p.Arguments, asAdmin);
        }

        // ---------- Windows ----------
        public static void ActivateWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
            Native.SetForegroundWindow(h);
            if (Native.GetForegroundWindow() == h) return;

            IntPtr fg = Native.GetForegroundWindow();
            uint pid;
            uint fgThread = Native.GetWindowThreadProcessId(fg, out pid);
            uint myThread = Native.GetCurrentThreadId();
            if (fgThread != 0 && fgThread != myThread)
            {
                Native.AttachThreadInput(myThread, fgThread, true);
                Native.BringWindowToTop(h);
                Native.SetForegroundWindow(h);
                Native.AttachThreadInput(myThread, fgThread, false);
            }
        }

        public static void ToggleWindow(IntPtr h)
        {
            if (h == Native.GetForegroundWindow() && !Native.IsIconic(h))
                Native.ShowWindow(h, Native.SW_MINIMIZE);
            else
                ActivateWindow(h);
        }

        public static void CloseWindow(IntPtr h)
        {
            if (h != IntPtr.Zero) Native.PostMessage(h, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        // ---------- Questions ----------
        /// <summary>English question dialog. MessageBox takes its button texts (Yes/No/Cancel)
        /// from the Windows display language, so on a German Windows it would show "Ja/Nein".
        /// Returns Yes for the first button, No for the second (may be null), Cancel otherwise.</summary>
        public static DialogResult Ask(IWin32Window owner, string text, string title,
                                       string yesText, string noText, string cancelText)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.Font = SystemFonts.MessageBoxFont;
                f.AutoScaleMode = AutoScaleMode.Dpi;
                f.AutoScaleDimensions = new SizeF(96f, 96f);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                f.TopMost = owner == null; // without an owner it must not end up behind the bar
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.ShowInTaskbar = false;
                f.AutoSize = true;
                f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                f.Padding = new Padding(16);

                TableLayoutPanel t = new TableLayoutPanel();
                t.AutoSize = true;
                t.ColumnCount = 1;
                Label l = new Label();
                l.Text = text;
                l.AutoSize = true;
                l.MaximumSize = new Size(420, 0);
                l.Margin = new Padding(0, 0, 0, 16);
                t.Controls.Add(l);

                FlowLayoutPanel buttons = new FlowLayoutPanel();
                buttons.AutoSize = true;
                buttons.FlowDirection = FlowDirection.RightToLeft;
                buttons.Dock = DockStyle.Fill;
                Button cancel = DialogButton(cancelText, DialogResult.Cancel);
                buttons.Controls.Add(cancel);
                if (noText != null) buttons.Controls.Add(DialogButton(noText, DialogResult.No));
                Button yes = DialogButton(yesText, DialogResult.Yes);
                buttons.Controls.Add(yes);
                t.Controls.Add(buttons);

                f.Controls.Add(t);
                f.AcceptButton = yes;
                f.CancelButton = cancel;
                return f.ShowDialog(owner);
            }
        }

        static Button DialogButton(string text, DialogResult result)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.MinimumSize = new Size(88, 28);
            b.DialogResult = result;
            return b;
        }

        // ---------- Autostart ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Barcraft";

        public static bool AutostartEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        public static void SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }
    }
}
