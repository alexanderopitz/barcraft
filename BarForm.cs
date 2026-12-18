// One bar on one monitor. Fully custom-drawn (window with per-pixel transparency)
// so that styles like Dock, Glass and rounded corners are possible.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Barcraft
{
    class Part
    {
        public int Width;
        public bool Flex;          // fills free space (window area, spacer)
        public bool IsWindows;     // the area for open windows
        public bool IsAnchor;      // invisible placeholder when "Open windows" is off
        public bool Hoverable = true;
        public int PinnedIndex = -1;
        public Rectangle Rect;
        public Action<Graphics, Rectangle, bool> Draw;
        public Action<MouseButtons, Rectangle> Click;
        public Func<string> Tip;
    }

    class BarForm : Form
    {
        readonly App app;
        public string DeviceName { get; private set; }
        Screen screen;
        AppConfig cfg;
        float scale = 1f;
        Font font, fontBold, fontSmall;
        int windowIconSize = 16;

        readonly int appBarMsg, taskbarCreatedMsg;
        bool appBarRegistered;
        Rectangle anchorArea;
        Rectangle barRect;

        List<Part> parts = new List<Part>();
        readonly Bitmap measureBitmap = new Bitmap(1, 1);
        Point mouse = new Point(-1, -1);
        int hoverIndex = -1;

        bool visibleState = true;
        DateTime leaveSince = DateTime.MinValue;
        int openMenus;
        bool closing;
        bool blurOn;
        Size regionSize = Size.Empty;
        float regionRadius = -1;

        // Dragging to reorder
        int pressIndex = -1;
        Point pressPoint;
        bool dragging;
        int dragFrom = -1, dropIndex = -1;
        bool dropInto;

        readonly ToolTip tip;
        readonly Timer tipTimer, behaviourTimer;

        public BarForm(App app, Screen s)
        {
            this.app = app;
            screen = s;
            DeviceName = s.DeviceName;
            cfg = app.Config;

            Text = "Barcraft";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AllowDrop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            Bounds = new Rectangle(s.Bounds.X, s.Bounds.Y, 10, 10);

            appBarMsg = Native.RegisterWindowMessage("Barcraft_AppBar");
            taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");

            tip = new ToolTip();
            tip.ShowAlways = true;
            tipTimer = new Timer();
            tipTimer.Interval = 450;
            tipTimer.Tick += delegate { tipTimer.Stop(); ShowTip(); };
            behaviourTimer = new Timer();
            behaviourTimer.Interval = 150;
            behaviourTimer.Tick += delegate { Behaviour(); };

            app.Tracker.Changed += Render;
            app.Stats.Updated += Render;
            app.Media.Changed += Render;
            app.Tick += Render;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        int S(double v) { return (int)Math.Round(v * scale); }
        int BarHeight { get { return Math.Max(16, S(cfg.Height)); } }
        bool AtTop { get { return cfg.Position == Edge.Top; } }
        int VPad { get { return Math.Max(2, BarHeight / 9); } }
        /// <summary>Gap between modules (setting "Spacing").</summary>
        int Gap { get { return S(cfg.Spacing); } }
        /// <summary>Inner horizontal padding of buttons, grows with the spacing.</summary>
        int Pad { get { return S(Math.Max(5, cfg.Spacing * 0.8)); } }
        int PinnedIconSize { get { return Math.Max(S(14), Math.Min(S(32), (int)(BarHeight * 0.55))); } }

        public static int WindowIconSize(AppConfig c)
        {
            float dpi = 1f;
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f; } catch { }
            return (int)Math.Round(Math.Min(32, Math.Max(16, c.Height * (c.ShowWindowTitles ? 0.45 : 0.52))) * dpi);
        }

        // ================== Applying settings ==================
        public void ApplyConfig(Screen s)
        {
            screen = s;
            cfg = app.Config;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;

            Font[] old = { font, fontBold, fontSmall };
            float px = cfg.FontSize * 96f / 72f * scale;
            font = new Font(cfg.FontName, px, FontStyle.Regular, GraphicsUnit.Pixel);
            fontBold = new Font(cfg.FontName, px, FontStyle.Bold, GraphicsUnit.Pixel);
            fontSmall = new Font(cfg.FontName, px * 0.82f, FontStyle.Regular, GraphicsUnit.Pixel);
            foreach (Font f in old) if (f != null) f.Dispose();
            windowIconSize = WindowIconSize(cfg);

            bool needReserve = cfg.ReserveSpace && cfg.AutoHide == AutoHide.Never;
            if (needReserve && !appBarRegistered) RegisterAppBar();
            else if (!needReserve && appBarRegistered) UnregisterAppBar();
            UpdateAnchor();

            if (cfg.Blur != blurOn)
            {
                Native.SetBlur(Handle, cfg.Blur);
                blurOn = cfg.Blur;
            }
            regionRadius = -1;
            behaviourTimer.Start();
            if (!visibleState) SetVisible(true);
            Render();
        }

        public void CloseBar()
        {
            closing = true;
            behaviourTimer.Stop();
            tipTimer.Stop();
            app.Tracker.Changed -= Render;
            app.Stats.Updated -= Render;
            app.Media.Changed -= Render;
            app.Tick -= Render;
            UnregisterAppBar();
            Close();
        }

        public void ReRegister()
        {
            appBarRegistered = false;
            if (cfg.ReserveSpace && cfg.AutoHide == AutoHide.Never) RegisterAppBar();
            UpdateAnchor();
            Render();
        }

        // ================== AppBar (reserving space) ==================
        Native.APPBARDATA NewAppBarData()
        {
            Native.APPBARDATA abd = new Native.APPBARDATA();
            abd.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.APPBARDATA));
            abd.hWnd = Handle;
            return abd;
        }

        void RegisterAppBar()
        {
            Native.APPBARDATA abd = NewAppBarData();
            abd.uCallbackMessage = appBarMsg;
            Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
            appBarRegistered = true;
        }

        void UnregisterAppBar()
        {
            if (!appBarRegistered || !IsHandleCreated) { appBarRegistered = false; return; }
            Native.APPBARDATA abd = NewAppBarData();
            Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
            appBarRegistered = false;
        }

        void UpdateAnchor()
        {
            int h = BarHeight + S(cfg.EdgeMargin);
            if (appBarRegistered)
            {
                Rectangle b = screen.Bounds;
                Native.APPBARDATA abd = NewAppBarData();
                abd.uEdge = AtTop ? Native.ABE_TOP : Native.ABE_BOTTOM;
                abd.rc.left = b.Left;
                abd.rc.right = b.Right;
                if (AtTop) { abd.rc.top = b.Top; abd.rc.bottom = b.Top + h; }
                else { abd.rc.bottom = b.Bottom; abd.rc.top = b.Bottom - h; }
                Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);
                if (AtTop) abd.rc.bottom = abd.rc.top + h;
                else abd.rc.top = abd.rc.bottom - h;
                Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
                anchorArea = abd.rc.ToRectangle();
            }
            else
            {
                Rectangle wa = screen.WorkingArea;
                anchorArea = AtTop
                    ? new Rectangle(wa.Left, wa.Top, wa.Width, h)
                    : new Rectangle(wa.Left, wa.Bottom - h, wa.Width, h);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (appBarRegistered && m.Msg == appBarMsg)
            {
                if (m.WParam.ToInt32() == Native.ABN_POSCHANGED)
                {
                    UpdateAnchor();
                    Render();
                }
                return;
            }
            if (m.Msg == taskbarCreatedMsg && taskbarCreatedMsg != 0)
            {
                BeginInvoke((MethodInvoker)delegate { app.OnExplorerRestarted(); });
            }
            base.WndProc(ref m);
        }

        // ================== Visibility: auto-hide, full screen ==================
        bool IsShellWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || h == Handle) return true;
            string c = WindowTracker.ClassOf(h);
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        bool IsFullscreenHere()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (IsShellWindow(fg) || Native.IsIconic(fg) || Native.IsZoomed(fg)) return false;
            Rectangle r = Native.GetWindowRectangle(fg);
            Rectangle b = screen.Bounds;
            return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
        }

        bool ForegroundCoversBar()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (IsShellWindow(fg) || Native.IsIconic(fg)) return false;
            int ex = Native.GetWindowLong(fg, Native.GWL_EXSTYLE);
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;
            return Native.GetWindowRectangle(fg).IntersectsWith(barRect);
        }

        void Behaviour()
        {
            if (closing || cfg == null) return;
            bool want;
            if (openMenus > 0 || dragging) want = true;
            else if (cfg.HideOnFullscreen && IsFullscreenHere()) want = false;
            else
            {
                bool auto = cfg.AutoHide == AutoHide.Always ||
                            (cfg.AutoHide == AutoHide.Smart && ForegroundCoversBar());
                if (!auto) want = true;
                else
                {
                    Point c = Cursor.Position;
                    Rectangle b = screen.Bounds;
                    bool atEdge = c.X >= b.Left && c.X < b.Right &&
                                  (AtTop ? c.Y <= b.Top + 1 : c.Y >= b.Bottom - 2);
                    Rectangle zone = barRect;
                    zone.Inflate(S(6), S(12));
                    if (atEdge || (visibleState && zone.Contains(c)))
                    {
                        want = true;
                        leaveSince = DateTime.MinValue;
                    }
                    else if (visibleState)
                    {
                        if (leaveSince == DateTime.MinValue) leaveSince = DateTime.Now;
                        want = (DateTime.Now - leaveSince).TotalMilliseconds < 600;
                    }
                    else want = false;
                }
            }
            SetVisible(want);
        }

        void SetVisible(bool v)
        {
            if (v == visibleState) return;
            visibleState = v;
            if (v)
            {
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                Render();
            }
            else
            {
                tip.Hide(this);
                Native.ShowWindow(Handle, Native.SW_HIDE);
            }
        }

        // ================== Drawing ==================
        public void Render()
        {
            if (closing || IsDisposed || !IsHandleCreated || cfg == null || font == null) return;

            int h = BarHeight;
            int barW;
            using (Graphics mg = Graphics.FromImage(measureBitmap))
            {
                mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DoLayout(mg, out barW);
            }
            int margin = S(cfg.EdgeMargin);
            int x = cfg.FullWidth && cfg.WidthPercent >= 100 ? anchorArea.Left + margin : anchorArea.Left + (anchorArea.Width - barW) / 2;
            int y = AtTop ? anchorArea.Top + margin : anchorArea.Bottom - margin - h;
            barRect = new Rectangle(x, y, barW, h);
            hoverIndex = mouse.X >= 0 ? HitIndex(mouse) : -1;
            if (!visibleState) return;

            using (Bitmap bmp = new Bitmap(barW, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                float radius = Math.Min(S(cfg.CornerRadius), h / 2f);
                int alpha = Math.Max(1, cfg.Opacity * 255 / 100);
                Util.FillRound(g, Util.WithAlpha(cfg.Background, alpha), new RectangleF(0, 0, barW, h), radius);
                if (cfg.BorderWidth > 0)
                {
                    float bw = Math.Max(1, S(cfg.BorderWidth));
                    using (GraphicsPath p = Util.RoundRect(new RectangleF(bw / 2, bw / 2, barW - bw, h - bw), Math.Max(0, radius - bw / 2)))
                    using (Pen pen = new Pen(Util.WithAlpha(cfg.BorderColor, 220), bw))
                        g.DrawPath(pen, p);
                }

                for (int i = 0; i < parts.Count; i++)
                {
                    Part p = parts[i];
                    if (p.Draw == null || p.Rect.Width <= 0) continue;
                    GraphicsState st = g.Save();
                    g.SetClip(p.Rect);
                    try { p.Draw(g, p.Rect, i == hoverIndex && !dragging); }
                    catch { }
                    g.Restore(st);
                }
                if (dragging) DrawDropIndicator(g);

                UpdateRegion(barW, h, radius);
                PushToScreen(bmp, x, y);
            }
        }

        void UpdateRegion(int w, int h, float radius)
        {
            bool want = blurOn && radius > 0.5f;
            Size size = new Size(w, h);
            float r = want ? radius : 0;
            if (size == regionSize && r == regionRadius) return;
            regionSize = size;
            regionRadius = r;
            if (want)
            {
                int d = (int)(radius * 2);
                Native.SetWindowRgn(Handle, Native.CreateRoundRectRgn(0, 0, w + 1, h + 1, d, d), true);
            }
            else Native.SetWindowRgn(Handle, IntPtr.Zero, true);
        }

        void PushToScreen(Bitmap bmp, int x, int y)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                oldBmp = Native.SelectObject(memDc, hBmp);
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.POINT dst = new Native.POINT(x, y);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = Native.AC_SRC_ALPHA;
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, oldBmp);
                    Native.DeleteObject(hBmp);
                }
                Native.DeleteDC(memDc);
            }
        }

        // ---------- Drawing helpers ----------
        int Measure(Graphics g, string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return (int)Math.Ceiling(g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic).Width) + 2;
        }

        void DrawText(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment align)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 2) return;
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.LineAlignment = StringAlignment.Center;
                sf.Alignment = align;
                g.DrawString(s, f, b, r, sf);
            }
        }

        Rectangle Inner(Rectangle r)
        {
            // small horizontal inset so neighbouring buttons don't touch
            int inset = Math.Min(S(2), r.Width / 8);
            return new Rectangle(r.X + inset, r.Y + VPad, r.Width - 2 * inset, r.Height - 2 * VPad);
        }

        void DrawButtonBack(Graphics g, Rectangle r, bool hover, bool active)
        {
            Rectangle b = Inner(r);
            float rad = Math.Min(S(8), b.Height / 2f);
            if (active) Util.FillRound(g, Util.WithAlpha(cfg.Accent, 55), b, rad);
            if (hover) Util.FillRound(g, Util.WithAlpha(cfg.Hover, 235), b, rad);
            if (active)
            {
                int w = Math.Max(S(10), b.Width / 3);
                int th = Math.Max(2, S(3));
                int yy = AtTop ? b.Bottom - th - S(1) : b.Top + S(1);
                Util.FillRound(g, cfg.Accent, new RectangleF(b.X + (b.Width - w) / 2f, yy, w, th), th / 2f);
            }
        }

        void DrawRunningDot(Graphics g, Rectangle r)
        {
            Rectangle b = Inner(r);
            int w = S(6), th = Math.Max(2, S(3));
            int yy = AtTop ? b.Bottom - th - S(1) : b.Top + S(1);
            Util.FillRound(g, Util.WithAlpha(cfg.Text, 150), new RectangleF(b.X + (b.Width - w) / 2f, yy, w, th), th / 2f);
        }

        void DrawLetterTile(Graphics g, Rectangle r, string name)
        {
            Util.FillRound(g, cfg.Accent, r, r.Width / 4f);
            string letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
            using (Font f = new Font(cfg.FontName, r.Height * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel))
                DrawText(g, letter, f, cfg.Background, r, StringAlignment.Center);
        }

        void DrawGroupTile(Graphics g, Rectangle r, PinnedItem group)
        {
            Util.FillRound(g, Util.WithAlpha(cfg.Hover, 255), r, r.Width / 4f);
            int pad = Math.Max(2, r.Width / 8);
            int cell = (r.Width - pad * 3) / 2;
            int n = 0;
            foreach (PinnedItem c in group.Items)
            {
                if (n >= 4) break;
                Rectangle cr = new Rectangle(r.X + pad + (n % 2) * (cell + pad), r.Y + pad + (n / 2) * (cell + pad), cell, cell);
                Bitmap ic = Util.IconForItem(c, cell);
                if (ic != null) g.DrawImage(ic, cr);
                else Util.FillRound(g, Util.WithAlpha(cfg.Accent, 200), cr, cell / 4f);
                n++;
            }
        }

        // ================== Layout ==================
        void DoLayout(Graphics g, out int barW)
        {
            List<List<Part>> mods = BuildModules(g);
            int pad = Math.Max(S(6), Gap), gap = Gap;
            int fixedW = 0;
            Part windowsPart = null;
            List<Part> spacers = new List<Part>();
            foreach (List<Part> mod in mods)
                foreach (Part p in mod)
                {
                    if (p.Flex)
                    {
                        if (p.IsWindows) windowsPart = p;
                        else spacers.Add(p);
                    }
                    else fixedW += p.Width;
                }
            int gaps = Math.Max(0, mods.Count - 1) * gap;
            int maxW = Math.Max(BarHeight, (anchorArea.Width - 2 * S(cfg.EdgeMargin)) * cfg.WidthPercent / 100);
            int avail = Math.Max(0, maxW - fixedW - gaps - 2 * pad);
            int windowsDesired = windowsPart != null ? WindowsDesiredWidth() : 0;

            List<Part> realSpacers = spacers.FindAll(delegate(Part p) { return !p.IsAnchor; });
            foreach (Part s in spacers) s.Width = 0;

            if (cfg.FullWidth)
            {
                barW = maxW;
                if (windowsPart != null)
                    windowsPart.Width = realSpacers.Count > 0 ? Math.Min(windowsDesired, avail) : avail;
                int rest = avail - (windowsPart != null ? windowsPart.Width : 0);
                List<Part> takers = realSpacers.Count > 0 ? realSpacers : (windowsPart == null ? spacers : new List<Part>());
                if (takers.Count > 0)
                    foreach (Part t in takers) t.Width = Math.Max(0, rest / takers.Count);
            }
            else
            {
                int spacerW = Math.Max(S(14), 2 * Gap);
                foreach (Part s in realSpacers) s.Width = spacerW;
                int spacersW = realSpacers.Count * spacerW;
                if (windowsPart != null)
                    windowsPart.Width = Math.Max(0, Math.Min(windowsDesired, avail - spacersW));
                barW = fixedW + gaps + 2 * pad + spacersW + (windowsPart != null ? windowsPart.Width : 0);
                barW = Math.Max(BarHeight, Math.Min(barW, maxW));
            }

            List<Part> flat = new List<Part>();
            int x = pad;
            for (int mi = 0; mi < mods.Count; mi++)
            {
                if (mi > 0) x += gap;
                foreach (Part p in mods[mi])
                {
                    p.Rect = new Rectangle(x, 0, p.Width, BarHeight);
                    if (p.IsWindows) flat.AddRange(ExpandWindows(g, p.Rect));
                    else flat.Add(p);
                    x += p.Width;
                }
            }
            parts = flat;
        }

        List<List<Part>> BuildModules(Graphics g)
        {
            List<List<Part>> mods = new List<List<Part>>();
            StatsSnapshot st = app.Stats.Latest;
            foreach (ModuleEntry m in cfg.Modules)
            {
                if (!m.Enabled)
                {
                    if (m.Id == "windows")
                    {
                        Part anchor = new Part();
                        anchor.Flex = true; anchor.IsAnchor = true; anchor.Hoverable = false;
                        mods.Add(new List<Part>(new Part[] { anchor }));
                    }
                    continue;
                }
                List<Part> p = null;
                switch (m.Id)
                {
                    case "start": p = StartParts(g); break;
                    case "pinned": p = PinnedParts(g); break;
                    case "windows":
                        Part w = new Part();
                        w.Flex = true; w.IsWindows = true; w.Hoverable = false;
                        p = new List<Part>(new Part[] { w });
                        break;
                    case "media": p = MediaParts(g); break;
                    case "cpu":
                        p = MetricPart(g, "CPU", "100%", "cpu",
                            st.Cpu < 0 ? "–" : ((int)Math.Round(st.Cpu)) + "%",
                            st.Cpu < 0 ? -1 : st.Cpu / 100.0,
                            "CPU usage: " + (st.Cpu < 0 ? "not available" : ((int)Math.Round(st.Cpu)) + " %"), 100);
                        break;
                    case "gpu":
                        p = MetricPart(g, "GPU", "100%", "gpu",
                            st.Gpu < 0 ? "–" : ((int)Math.Round(st.Gpu)) + "%",
                            st.Gpu < 0 ? -1 : st.Gpu / 100.0,
                            "GPU usage: " + (st.Gpu < 0 ? "not available" : ((int)Math.Round(st.Gpu)) + " %") +
                            (st.GpuName.Length > 0 ? "\n" + st.GpuName : ""), 100);
                        break;
                    case "gpumem":
                        p = MetricPart(g, "VRAM", "88,8G", "gpumem",
                            st.GpuMemUsed < 0 ? "–" : (st.GpuMemUsed / 1073741824.0).ToString("0.0", CultureInfo.CurrentCulture) + "G",
                            (st.GpuMemUsed < 0 || st.GpuMemTotal <= 0) ? -1 : (double)st.GpuMemUsed / st.GpuMemTotal,
                            "GPU memory: " + Util.FormatBytes(st.GpuMemUsed) +
                            (st.GpuMemTotal > 0 ? " of " + Util.FormatBytes(st.GpuMemTotal) : "") +
                            (st.GpuName.Length > 0 ? "\n" + st.GpuName : ""), 100);
                        break;
                    case "ram":
                        double ramFrac = st.RamTotal > 0 ? (double)st.RamUsed / st.RamTotal : -1;
                        p = MetricPart(g, "RAM", "100%", "ram",
                            ramFrac < 0 ? "–" : ((int)Math.Round(ramFrac * 100)) + "%", ramFrac,
                            "Memory: " + Util.FormatBytes(st.RamUsed) + " of " + Util.FormatBytes(st.RamTotal) + " in use", 100);
                        break;
                    case "disk":
                        p = MetricPart(g, "Disk", "R 999K W 999K", "diskr",
                            st.DiskRead < 0 ? "–" : "R " + Short(st.DiskRead, false) + " W " + Short(st.DiskWrite, false),
                            -2,
                            "Disk\nRead: " + Util.FormatRate(st.DiskRead, false) + "/s\nWrite: " + Util.FormatRate(st.DiskWrite, false) + "/s", 0);
                        break;
                    case "net":
                        p = MetricPart(g, "Net", "\u2193999K \u2191999K", "netin",
                            st.NetIn < 0 ? "–" : "\u2193" + Short(st.NetIn, cfg.NetworkInBits) + " \u2191" + Short(st.NetOut, cfg.NetworkInBits),
                            -2,
                            "Network\nReceived: " + Util.FormatRate(st.NetIn, cfg.NetworkInBits) + "/s\nSent: " + Util.FormatRate(st.NetOut, cfg.NetworkInBits) + "/s", 0);
                        break;
                    case "battery": p = BatteryParts(g, st); break;
                    case "clock": p = ClockParts(g); break;
                    case "desktop": p = DesktopParts(); break;
                    case "sep": p = SeparatorParts(); break;
                    case "spacer":
                        Part sp = new Part();
                        sp.Flex = true; sp.Hoverable = false;
                        p = new List<Part>(new Part[] { sp });
                        break;
                }
                if (p != null && p.Count > 0) mods.Add(p);
            }
            return mods;
        }

        static string Short(double bytesPerSec, bool bits)
        {
            string s = Util.FormatRate(bytesPerSec, bits);
            return s.EndsWith("B") ? s.Substring(0, s.Length - 1) : s;
        }

        // ---------- Start ----------
        List<Part> StartParts(Graphics g)
        {
            int icon = Math.Max(S(12), Math.Min(S(20), (int)(BarHeight * 0.42)));
            string text = cfg.StartText ?? "";
            Part p = new Part();
            p.Width = icon + 2 * Pad + S(6) + (text.Length > 0 ? Measure(g, text, fontBold) + S(6) : 0);
            p.Tip = delegate { return "Start (right-click: bar menu)"; };
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                int sx = text.Length > 0 ? r.X + Pad + S(3) : r.X + (r.Width - icon) / 2;
                Rectangle ir = new Rectangle(sx, r.Y + (r.Height - icon) / 2, icon, icon);
                Util.DrawWindowsLogo(gr, ir, cfg.Accent);
                if (text.Length > 0)
                    DrawText(gr, text, fontBold, cfg.Text, new RectangleF(ir.Right + S(6), r.Y, r.Right - ir.Right - S(6), r.Height), StringAlignment.Near);
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Left) Native.PressKeys(Native.VK_LWIN);
                else if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            return new List<Part>(new Part[] { p });
        }

        // ---------- Pinned ----------
        bool IsRunning(PinnedItem item)
        {
            if (item.Type == EntryType.Program)
            {
                string exe = Util.ExeOf(item.Path);
                return exe != null && app.Tracker.RunningExes.Contains(exe);
            }
            if (item.Type == EntryType.Group)
                foreach (PinnedItem c in item.Items) if (IsRunning(c)) return true;
            return false;
        }

        List<Part> PinnedParts(Graphics g)
        {
            List<Part> list = new List<Part>();
            int icon = PinnedIconSize;
            for (int i = 0; i < cfg.Pinned.Count; i++)
            {
                PinnedItem item = cfg.Pinned[i];
                int index = i;
                Part p = new Part();
                p.PinnedIndex = i;
                bool showText = cfg.ShowPinnedNames;
                p.Width = showText
                    ? icon + 2 * Pad + S(10) + Measure(g, item.Name, font)
                    : icon + 2 * Pad + S(6);
                p.Tip = delegate
                {
                    string t = item.Name;
                    if (item.Type == EntryType.Group) t += "  (group, " + item.Items.Count + " entries)";
                    else if (item.Type == EntryType.Folder) t += "  (folder)\n" + Util.Expand(item.Path);
                    else if (IsRunning(item)) t += "  (running)";
                    return t;
                };
                p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
                {
                    DrawButtonBack(gr, r, hover, false);
                    int ix = showText ? r.X + Pad + S(3) : r.X + (r.Width - icon) / 2;
                    Rectangle ir = new Rectangle(ix, r.Y + (r.Height - icon) / 2, icon, icon);
                    Bitmap bmp = Util.IconForItem(item, icon);
                    if (bmp != null) gr.DrawImage(bmp, ir);
                    else if (item.Type == EntryType.Group) DrawGroupTile(gr, ir, item);
                    else DrawLetterTile(gr, ir, item.Name);
                    if (showText)
                        DrawText(gr, item.Name, font, cfg.Text, new RectangleF(ir.Right + S(6), r.Y, r.Right - ir.Right - S(8), r.Height), StringAlignment.Near);
                    if (IsRunning(item)) DrawRunningDot(gr, r);
                };
                p.Click = delegate(MouseButtons b, Rectangle r) { OnPinnedClick(item, index, b, r); };
                list.Add(p);
            }
            return list;
        }

        void OnPinnedClick(PinnedItem item, int index, MouseButtons b, Rectangle r)
        {
            if (b == MouseButtons.Right)
            {
                ShowMenu(BuildPinnedMenu(item), r);
                return;
            }
            if (item.Type == EntryType.Group)
            {
                if (b == MouseButtons.Left) ShowMenu(BuildGroupMenu(item), r);
                return;
            }
            if (item.Type == EntryType.Folder)
            {
                if (b == MouseButtons.Left) ShowMenu(BuildFolderMenu(Util.Expand(item.Path)), r);
                else if (b == MouseButtons.Middle) Util.Launch(item.Path, "", false);
                return;
            }
            if (b == MouseButtons.Middle) { Util.Launch(item, false); return; }
            if (b != MouseButtons.Left) return;

            string exe = Util.ExeOf(item.Path);
            List<WindowInfo> wins = app.Tracker.WindowsOfExe(exe);
            if (cfg.PinnedActivatesRunning && wins.Count == 1) Util.ToggleWindow(wins[0].Handle);
            else if (cfg.PinnedActivatesRunning && wins.Count > 1) ShowMenu(BuildWindowListMenu(wins, item), r);
            else Util.Launch(item, false);
        }

        // ---------- Open windows ----------
        List<WindowInfo> VisibleWindows()
        {
            List<WindowInfo> all = app.Tracker.Windows;
            if (!cfg.OnlyWindowsOfThisMonitor) return new List<WindowInfo>(all);
            IntPtr mon = Native.MonitorOf(screen.Bounds);
            return all.FindAll(delegate(WindowInfo w) { return w.Monitor == mon; });
        }

        /// <summary>Width of one window button; icons-only mode gives each icon the same room as a pinned icon.</summary>
        int WindowSlotWidth { get { return cfg.ShowWindowTitles ? S(cfg.WindowButtonWidth) : IconSlotWidth; } }
        int IconSlotWidth { get { return windowIconSize + 2 * Pad + S(8); } }

        int WindowsDesiredWidth()
        {
            List<WindowInfo> wins = VisibleWindows();
            int n = cfg.Grouping == Grouping.Always ? GroupWindows(wins).Count : wins.Count;
            return n * WindowSlotWidth;
        }

        static List<List<WindowInfo>> GroupWindows(List<WindowInfo> wins)
        {
            List<List<WindowInfo>> groups = new List<List<WindowInfo>>();
            Dictionary<string, List<WindowInfo>> byKey = new Dictionary<string, List<WindowInfo>>();
            foreach (WindowInfo w in wins)
            {
                List<WindowInfo> l;
                if (!byKey.TryGetValue(w.GroupKey, out l))
                {
                    l = new List<WindowInfo>();
                    byKey[w.GroupKey] = l;
                    groups.Add(l);
                }
                l.Add(w);
            }
            return groups;
        }

        List<Part> ExpandWindows(Graphics g, Rectangle area)
        {
            List<Part> result = new List<Part>();
            if (area.Width <= 0) return result;
            List<WindowInfo> wins = VisibleWindows();
            if (wins.Count == 0) return result;

            int comfortable = cfg.ShowWindowTitles ? S(130) : IconSlotWidth;
            bool group = cfg.Grouping == Grouping.Always ||
                         (cfg.Grouping == Grouping.WhenFull && wins.Count * comfortable > area.Width);
            List<List<WindowInfo>> items;
            if (group) items = GroupWindows(wins);
            else
            {
                items = new List<List<WindowInfo>>();
                foreach (WindowInfo w in wins) items.Add(new List<WindowInfo>(new WindowInfo[] { w }));
            }

            int minW = cfg.ShowWindowTitles ? Math.Max(S(40), BarHeight) : Math.Max(S(30), windowIconSize + S(12));
            int n = items.Count;
            int w0 = Math.Min(WindowSlotWidth, area.Width / n);
            List<List<WindowInfo>> overflow = new List<List<WindowInfo>>();
            if (w0 < minW)
            {
                int fit = Math.Max(1, area.Width / minW - 1);
                for (int i = fit; i < items.Count; i++) overflow.Add(items[i]);
                items = items.GetRange(0, fit);
                w0 = minW;
            }

            int x = area.X;
            foreach (List<WindowInfo> it in items)
            {
                List<WindowInfo> list = it;
                Part p = new Part();
                p.Rect = new Rectangle(x, area.Y, w0 - S(2), area.Height);
                p.Draw = delegate(Graphics gr, Rectangle r, bool hover) { DrawWindowButton(gr, r, hover, list); };
                p.Click = delegate(MouseButtons b, Rectangle r) { OnWindowClick(list, b, r); };
                p.Tip = delegate
                {
                    if (list.Count == 1) return list[0].Title;
                    string t = list.Count + " windows:";
                    foreach (WindowInfo w in list) t += "\n• " + w.Title;
                    return t;
                };
                result.Add(p);
                x += w0;
            }

            if (overflow.Count > 0)
            {
                Part more = new Part();
                more.Rect = new Rectangle(x, area.Y, minW - S(2), area.Height);
                more.Tip = delegate { return "More windows"; };
                more.Draw = delegate(Graphics gr, Rectangle r, bool hover)
                {
                    DrawButtonBack(gr, r, hover, false);
                    DrawText(gr, "»", fontBold, cfg.Text, r, StringAlignment.Center);
                };
                more.Click = delegate(MouseButtons b, Rectangle r)
                {
                    List<WindowInfo> all = new List<WindowInfo>();
                    foreach (List<WindowInfo> l in overflow) all.AddRange(l);
                    ShowMenu(BuildWindowListMenu(all, null), r);
                };
                result.Add(more);
            }
            return result;
        }

        void DrawWindowButton(Graphics g, Rectangle r, bool hover, List<WindowInfo> list)
        {
            IntPtr fg = app.Tracker.Foreground;
            bool active = false, allMin = true;
            foreach (WindowInfo w in list)
            {
                if (w.Handle == fg && !w.Minimized) active = true;
                if (!w.Minimized) allMin = false;
            }
            DrawButtonBack(g, r, hover, active);

            WindowInfo first = list[0];
            int icon = windowIconSize;
            bool showTitle = cfg.ShowWindowTitles && r.Width > icon + S(48);
            int ix = showTitle ? r.X + Pad + S(3) : r.X + (r.Width - icon) / 2;
            Rectangle ir = new Rectangle(ix, r.Y + (r.Height - icon) / 2, icon, icon);
            if (first.Icon != null) g.DrawImage(first.Icon, ir);
            else DrawLetterTile(g, ir, first.Title);

            if (list.Count > 1)
            {
                string n = list.Count.ToString();
                int d = Math.Max(S(13), (int)(icon * 0.7));
                Rectangle badge = new Rectangle(ir.Right - d / 2, ir.Bottom - d + S(2), d, d);
                using (SolidBrush b = new SolidBrush(cfg.Accent)) g.FillEllipse(b, badge);
                using (Font f = new Font(cfg.FontName, d * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
                    DrawText(g, n, f, cfg.Background, badge, StringAlignment.Center);
            }

            if (showTitle)
            {
                string title = list.Count > 1 && first.Path != null
                    ? Path.GetFileNameWithoutExtension(first.Path)
                    : first.Title;
                Color c = allMin ? Util.WithAlpha(cfg.Text, 150) : cfg.Text;
                int tx = ir.Right + S(list.Count > 1 ? 12 : 8);
                DrawText(g, title, active ? fontBold : font, c, new RectangleF(tx, r.Y, r.Right - tx - Pad, r.Height), StringAlignment.Near);
            }
        }

        void OnWindowClick(List<WindowInfo> list, MouseButtons b, Rectangle r)
        {
            if (list.Count == 1)
            {
                WindowInfo w = list[0];
                if (b == MouseButtons.Left) Util.ToggleWindow(w.Handle);
                else if (b == MouseButtons.Middle) Util.CloseWindow(w.Handle);
                else if (b == MouseButtons.Right) ShowMenu(BuildWindowMenu(w), r);
            }
            else
            {
                if (b == MouseButtons.Middle && list[0].Path != null) Util.Launch(list[0].Path, "", false);
                else if (b == MouseButtons.Left || b == MouseButtons.Right) ShowMenu(BuildWindowListMenu(list, null), r);
            }
            app.Tracker.Refresh();
        }

        // ---------- Media ----------
        List<Part> MediaParts(Graphics g)
        {
            MediaInfo mi = app.Media.Info;
            if (!mi.Available && cfg.MediaHideWhenIdle) return null;
            List<Part> list = new List<Part>();
            bool twoLines = BarHeight >= S(30);
            int cover = (cfg.MediaCover && mi.Cover != null) ? BarHeight - 2 * VPad - S(2) : 0;

            string title = mi.Available ? mi.Title : "Nothing playing";
            string artist = mi.Available ? mi.Artist : "";
            string single = artist.Length > 0 ? artist + " – " + title : title;
            int textW = twoLines
                ? Math.Max(Measure(g, title, fontBold), Measure(g, artist, fontSmall))
                : Measure(g, single, font);
            textW = Math.Min(S(cfg.MediaWidth), textW);

            Part info = new Part();
            info.Width = Pad + (cover > 0 ? cover + S(10) : 0) + textW + Pad;
            info.Tip = delegate
            {
                if (!mi.Available) return "Nothing is playing right now";
                return title + (artist.Length > 0 ? "\n" + artist : "") +
                       (mi.Source.Length > 0 ? "\nSource: " + mi.Source : "") + "\nClick: show player";
            };
            info.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                int x = r.X + Pad;
                if (cover > 0 && mi.Cover != null)
                {
                    Rectangle cr = new Rectangle(x, r.Y + (r.Height - cover) / 2, cover, cover);
                    using (GraphicsPath clip = Util.RoundRect(cr, S(4)))
                    {
                        GraphicsState st = gr.Save();
                        gr.SetClip(clip, CombineMode.Intersect);
                        gr.DrawImage(mi.Cover, cr);
                        gr.Restore(st);
                    }
                    x += cover + S(10);
                }
                RectangleF tr = new RectangleF(x, r.Y, r.Right - x - S(4), r.Height);
                if (twoLines && artist.Length > 0)
                {
                    float hh = r.Height / 2f;
                    DrawText(gr, title, fontBold, cfg.Text, new RectangleF(tr.X, r.Y + hh * 0.18f, tr.Width, hh), StringAlignment.Near);
                    DrawText(gr, artist, fontSmall, Util.WithAlpha(cfg.Text, 170), new RectangleF(tr.X, r.Y + hh * 0.85f, tr.Width, hh), StringAlignment.Near);
                }
                else DrawText(gr, twoLines ? title : single, mi.Available ? fontBold : font, cfg.Text, tr, StringAlignment.Near);
            };
            info.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Left) app.Media.ShowSource();
                else if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            list.Add(info);

            int bw = Math.Max(S(28), BarHeight * 3 / 4);
            list.Add(MediaButton(bw, 0, "Previous"));
            list.Add(MediaButton(bw, 1, mi.Playing ? "Pause" : "Play"));
            list.Add(MediaButton(bw, 2, "Next"));
            return list;
        }

        Part MediaButton(int width, int which, string tipText)
        {
            Part p = new Part();
            p.Width = width;
            p.Tip = delegate { return tipText; };
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                float s = Math.Min(r.Width, r.Height) * 0.32f;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                using (SolidBrush b = new SolidBrush(cfg.Text))
                {
                    if (which == 1)
                    {
                        if (app.Media.Info.Playing)
                        {
                            float bw = s * 0.38f;
                            gr.FillRectangle(b, cx - s * 0.55f, cy - s * 0.75f, bw, s * 1.5f);
                            gr.FillRectangle(b, cx + s * 0.55f - bw, cy - s * 0.75f, bw, s * 1.5f);
                        }
                        else
                            gr.FillPolygon(b, new PointF[] { new PointF(cx - s * 0.55f, cy - s * 0.8f), new PointF(cx - s * 0.55f, cy + s * 0.8f), new PointF(cx + s * 0.8f, cy) });
                    }
                    else
                    {
                        float dir = which == 2 ? 1 : -1;
                        float tipX = cx + dir * s * 0.55f;
                        float baseX = cx - dir * s * 0.65f;
                        gr.FillPolygon(b, new PointF[] { new PointF(baseX, cy - s * 0.7f), new PointF(baseX, cy + s * 0.7f), new PointF(tipX, cy) });
                        float barW = s * 0.22f;
                        float barX = dir > 0 ? tipX : tipX - barW;
                        gr.FillRectangle(b, barX, cy - s * 0.7f, barW, s * 1.4f);
                    }
                }
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b != MouseButtons.Left) return;
                if (which == 0) app.Media.Previous();
                else if (which == 1) app.Media.PlayPause();
                else app.Media.Next();
            };
            return p;
        }

        // ---------- System monitors ----------
        // fraction: 0..1, -1 = not available, -2 = relative to history (for rates)
        List<Part> MetricPart(Graphics g, string label, string template, string histKey, string value,
                              double fraction, string tipText, double histMax)
        {
            bool twoLines = BarHeight >= S(30);
            Part p = new Part();
            int w = twoLines
                ? Math.Max(Measure(g, label, fontSmall), Math.Max(Measure(g, template, fontBold), Measure(g, value, fontBold)))
                : Measure(g, label + " " + template, font);
            p.Width = w + 2 * Pad + S(4);
            p.Tip = delegate { return tipText; };
            double[] hist = app.Stats.Latest.Hist(histKey);
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                Rectangle b = Inner(r);
                double max = histMax;
                if (max <= 0) { max = 1; foreach (double v in hist) if (v > max) max = v; }
                double frac = fraction;
                if (frac == -2) frac = hist.Length > 0 ? hist[hist.Length - 1] / max : -1;

                if (cfg.Display == DisplayStyle.Graph && hist.Length > 1)
                {
                    float gx = b.X + S(3), gw = b.Width - S(6), gb = b.Bottom - S(2), gh = b.Height * 0.62f;
                    PointF[] pts = new PointF[hist.Length + 2];
                    for (int i = 0; i < hist.Length; i++)
                        pts[i] = new PointF(gx + gw * i / (hist.Length - 1), gb - (float)(Math.Min(1, hist[i] / max) * gh));
                    pts[hist.Length] = new PointF(gx + gw, gb);
                    pts[hist.Length + 1] = new PointF(gx, gb);
                    using (SolidBrush br = new SolidBrush(Util.WithAlpha(cfg.Accent, 70))) gr.FillPolygon(br, pts);
                }

                Color valueColor = cfg.Text;
                if (frac >= 0.9 && histMax == 100) valueColor = Color.FromArgb(255, 120, 110);
                if (twoLines)
                {
                    float hh = b.Height / 2f;
                    DrawText(gr, label, fontSmall, Util.WithAlpha(cfg.Text, 165), new RectangleF(r.X, b.Y, r.Width, hh + S(1)), StringAlignment.Center);
                    DrawText(gr, value, fontBold, valueColor, new RectangleF(r.X, b.Y + hh - S(2), r.Width, hh), StringAlignment.Center);
                }
                else DrawText(gr, label + " " + value, font, valueColor, r, StringAlignment.Center);

                if (cfg.Display == DisplayStyle.Bar && frac >= 0)
                {
                    float bw = b.Width - S(10), bh = Math.Max(2, S(2));
                    float by = AtTop ? b.Bottom - bh : b.Top;
                    Util.FillRound(gr, Util.WithAlpha(cfg.Text, 45), new RectangleF(b.X + S(5), by, bw, bh), bh / 2);
                    Util.FillRound(gr, frac >= 0.9 && histMax == 100 ? Color.FromArgb(255, 120, 110) : cfg.Accent,
                        new RectangleF(b.X + S(5), by, (float)(bw * Math.Min(1, frac)), bh), bh / 2);
                }
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Left) Util.Launch("taskmgr.exe", "", false);
                else if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            return new List<Part>(new Part[] { p });
        }

        List<Part> BatteryParts(Graphics g, StatsSnapshot st)
        {
            if (!st.HasBattery || st.Battery < 0) return null;
            int pct = st.Battery;
            bool charging = st.Charging;
            string text = pct + "%";
            int iconW = S(20), iconH = S(10);
            Part p = new Part();
            p.Width = iconW + 2 * Pad + S(8) + Measure(g, "100%", font);
            p.Tip = delegate { return "Battery: " + pct + " %" + (charging ? " (plugged in)" : ""); };
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                Rectangle ir = new Rectangle(r.X + Pad, r.Y + (r.Height - iconH) / 2, iconW - S(3), iconH);
                using (Pen pen = new Pen(cfg.Text, Math.Max(1, S(1))))
                    gr.DrawRectangle(pen, ir);
                using (SolidBrush b = new SolidBrush(cfg.Text))
                    gr.FillRectangle(b, ir.Right + 1, ir.Y + ir.Height / 4, S(2), ir.Height / 2);
                Color fill = pct <= 20 && !charging ? Color.FromArgb(255, 110, 100) : (charging ? Color.FromArgb(120, 220, 120) : cfg.Text);
                int fw = (int)((ir.Width - S(3)) * Math.Min(100, pct) / 100.0);
                using (SolidBrush b = new SolidBrush(fill))
                    gr.FillRectangle(b, ir.X + S(2), ir.Y + S(2), Math.Max(1, fw), ir.Height - S(3));
                if (charging)
                {
                    float cx = ir.X + ir.Width / 2f, cy = ir.Y + ir.Height / 2f, s = ir.Height * 0.55f;
                    using (SolidBrush b = new SolidBrush(cfg.Background))
                        gr.FillPolygon(b, new PointF[] {
                            new PointF(cx + s * 0.2f, cy - s), new PointF(cx - s * 0.5f, cy + s * 0.1f), new PointF(cx, cy + s * 0.1f),
                            new PointF(cx - s * 0.2f, cy + s), new PointF(cx + s * 0.5f, cy - s * 0.1f), new PointF(cx, cy - s * 0.1f) });
                }
                DrawText(gr, text, font, cfg.Text, new RectangleF(r.X + Pad + iconW + S(4), r.Y, r.Width - Pad - iconW - S(4), r.Height), StringAlignment.Near);
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Left) Util.Launch("ms-settings:batterysaver", "", false);
                else if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            return new List<Part>(new Part[] { p });
        }

        // ---------- Clock ----------
        List<Part> ClockParts(Graphics g)
        {
            DateTime now = DateTime.Now;
            List<string> lines = new List<string>();
            try
            {
                foreach (string f in cfg.ClockFormat.Split('|'))
                    if (f.Trim().Length > 0) lines.Add(now.ToString(f.Trim(), CultureInfo.CurrentCulture));
            }
            catch { lines.Clear(); }
            if (lines.Count == 0) lines.Add(now.ToString("HH:mm"));
            if (lines.Count > 2) lines.RemoveRange(2, lines.Count - 2);
            bool two = lines.Count == 2 && BarHeight >= S(28);

            int w = 0;
            for (int i = 0; i < lines.Count; i++) w = Math.Max(w, Measure(g, lines[i], i == 0 ? font : fontSmall));
            if (!two && lines.Count == 2) w = Measure(g, lines[0] + "  " + lines[1], font);

            Part p = new Part();
            p.Width = w + 2 * Pad + S(6);
            p.Tip = delegate { return DateTime.Now.ToString("D", CultureInfo.CurrentCulture); };
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                DrawButtonBack(gr, r, hover, false);
                if (two)
                {
                    float hh = r.Height / 2f;
                    DrawText(gr, lines[0], font, cfg.Text, new RectangleF(r.X, r.Y + hh * 0.2f, r.Width, hh), StringAlignment.Center);
                    DrawText(gr, lines[1], fontSmall, Util.WithAlpha(cfg.Text, 190), new RectangleF(r.X, r.Y + hh * 0.85f, r.Width, hh), StringAlignment.Center);
                }
                else DrawText(gr, string.Join("  ", lines.ToArray()), font, cfg.Text, r, StringAlignment.Center);
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            return new List<Part>(new Part[] { p });
        }

        // ---------- Desktop, separator ----------
        List<Part> DesktopParts()
        {
            Part p = new Part();
            p.Width = S(12);
            p.Tip = delegate { return "Show desktop"; };
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                using (Pen pen = new Pen(Util.WithAlpha(cfg.Text, 60), Math.Max(1, S(1))))
                    gr.DrawLine(pen, r.X + 1, r.Y + r.Height / 4, r.X + 1, r.Bottom - r.Height / 4);
                if (hover) Util.FillRound(gr, Util.WithAlpha(cfg.Accent, 160), Inner(r), S(3));
            };
            p.Click = delegate(MouseButtons b, Rectangle r)
            {
                if (b == MouseButtons.Left) Native.PressKeys(Native.VK_LWIN, Native.VK_D);
                else if (b == MouseButtons.Right) ShowMenu(BuildMainMenu(), r);
            };
            return new List<Part>(new Part[] { p });
        }

        List<Part> SeparatorParts()
        {
            Part p = new Part();
            p.Width = Math.Max(S(5), S(9) - Gap / 2);
            p.Hoverable = false;
            p.Draw = delegate(Graphics gr, Rectangle r, bool hover)
            {
                using (Pen pen = new Pen(Util.WithAlpha(cfg.Text, 55), Math.Max(1, S(1))))
                    gr.DrawLine(pen, r.X + r.Width / 2, r.Y + r.Height * 0.3f, r.X + r.Width / 2, r.Bottom - r.Height * 0.3f);
            };
            return new List<Part>(new Part[] { p });
        }

        // ================== Mouse ==================
        int HitIndex(Point p)
        {
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].Hoverable && parts[i].Rect.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (pressIndex >= 0 && pressIndex < parts.Count && e.Button == MouseButtons.Left && !dragging &&
                parts[pressIndex].PinnedIndex >= 0 &&
                (Math.Abs(e.X - pressPoint.X) > S(6) || Math.Abs(e.Y - pressPoint.Y) > S(6)))
            {
                dragging = true;
                dragFrom = parts[pressIndex].PinnedIndex;
                tip.Hide(this);
            }
            if (dragging)
            {
                UpdateDropTarget(e.Location);
                Render();
                return;
            }
            int idx = HitIndex(mouse);
            if (idx != hoverIndex)
            {
                tip.Hide(this);
                tipTimer.Stop();
                if (idx >= 0) tipTimer.Start();
                Render();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (dragging) return;
            mouse = new Point(-1, -1);
            tipTimer.Stop();
            tip.Hide(this);
            Render();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressIndex = HitIndex(e.Location);
            pressPoint = e.Location;
            tipTimer.Stop();
            tip.Hide(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging)
            {
                dragging = false;
                int from = dragFrom, to = dropIndex;
                bool into = dropInto;
                dragFrom = -1; dropIndex = -1; pressIndex = -1;
                if (from >= 0 && to >= 0) app.MovePinned(from, to, into);
                Render();
                return;
            }
            int idx = HitIndex(e.Location);
            int pressed = pressIndex;
            pressIndex = -1;
            if (idx >= 0 && idx == pressed)
            {
                Part p = parts[idx];
                if (p.Click != null) p.Click(e.Button, p.Rect);
                else if (e.Button == MouseButtons.Right) ShowMenu(BuildMainMenu(), p.Rect);
            }
            else if (idx < 0 && e.Button == MouseButtons.Right)
            {
                ShowMenu(BuildMainMenu(), new Rectangle(e.X, 0, 1, Height));
            }
        }

        void ShowTip()
        {
            if (hoverIndex < 0 || hoverIndex >= parts.Count || dragging) return;
            Part p = parts[hoverIndex];
            if (p.Tip == null) return;
            string text = p.Tip();
            if (string.IsNullOrEmpty(text)) return;
            int lines = text.Split('\n').Length;
            int y = AtTop ? Height + S(4) : -(lines * S(17) + S(14));
            tip.Show(text, this, new Point(p.Rect.X, y), 6000);
        }

        // ---------- Reordering by dragging ----------
        void UpdateDropTarget(Point pt)
        {
            dropIndex = -1;
            dropInto = false;
            Part first = null, last = null;
            foreach (Part p in parts)
            {
                if (p.PinnedIndex < 0) continue;
                if (first == null) first = p;
                last = p;
                if (pt.X < p.Rect.Left || pt.X >= p.Rect.Right) continue;
                PinnedItem item = cfg.Pinned[p.PinnedIndex];
                int third = p.Rect.Width / 3;
                if (item.Type == EntryType.Group && p.PinnedIndex != dragFrom &&
                    pt.X >= p.Rect.Left + third && pt.X < p.Rect.Right - third)
                {
                    dropIndex = p.PinnedIndex;
                    dropInto = true;
                }
                else dropIndex = pt.X < p.Rect.Left + p.Rect.Width / 2 ? p.PinnedIndex : p.PinnedIndex + 1;
                return;
            }
            if (first == null) return;
            if (pt.X < first.Rect.Left) dropIndex = 0;
            else if (pt.X >= last.Rect.Right) dropIndex = cfg.Pinned.Count;
        }

        void DrawDropIndicator(Graphics g)
        {
            if (dropIndex < 0) return;
            foreach (Part p in parts)
            {
                if (p.PinnedIndex < 0) continue;
                if (dropInto && p.PinnedIndex == dropIndex)
                {
                    using (Pen pen = new Pen(cfg.Accent, Math.Max(2, S(2))))
                    using (GraphicsPath path = Util.RoundRect(Inner(p.Rect), S(6)))
                        g.DrawPath(pen, path);
                    return;
                }
                int x = -1;
                if (!dropInto && p.PinnedIndex == dropIndex) x = p.Rect.Left;
                else if (!dropInto && p.PinnedIndex == dropIndex - 1) x = p.Rect.Right;
                if (x >= 0)
                {
                    Rectangle b = Inner(p.Rect);
                    Util.FillRound(g, cfg.Accent, new RectangleF(x - S(1.5), b.Y, Math.Max(3, S(3)), b.Height), S(1.5));
                    return;
                }
            }
        }

        // ---------- Dragging files onto the bar from outside = pin ----------
        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            PinnedItem group = null;
            int idx = HitIndex(PointToClient(new Point(e.X, e.Y)));
            if (idx >= 0 && parts[idx].PinnedIndex >= 0)
            {
                PinnedItem item = cfg.Pinned[parts[idx].PinnedIndex];
                if (item.Type == EntryType.Group) group = item;
            }
            app.PinFiles(files, group);
        }

        // ================== Menus ==================
        void ShowMenu(ContextMenuStrip m, Rectangle partRect)
        {
            tipTimer.Stop();
            tip.Hide(this);
            openMenus++;
            m.Closed += delegate
            {
                openMenus = Math.Max(0, openMenus - 1);
                BeginInvoke((MethodInvoker)delegate { m.Dispose(); });
            };
            if (AtTop)
                m.Show(PointToScreen(new Point(partRect.Left, Height)), ToolStripDropDownDirection.BelowRight);
            else
                m.Show(PointToScreen(new Point(partRect.Left, 0)), ToolStripDropDownDirection.AboveRight);
        }

        static Image MenuIcon(Bitmap b)
        {
            return b == null ? null : new Bitmap(b);
        }

        ToolStripMenuItem Item(string text, Image img, EventHandler click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text, img);
            if (click != null) i.Click += click;
            return i;
        }

        ContextMenuStrip BuildMainMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add(Item("Settings…", null, delegate { app.ShowSettings(0); }));
            m.Items.Add(Item("Edit pinned programs and groups…", null, delegate { app.ShowSettings(2); }));
            m.Items.Add(Item("Pin a program…", null, delegate { PinViaDialog(null); }));
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem style = new ToolStripMenuItem("Style");
            foreach (Style s in new Style[] { Style.Bar, Style.Dock, Style.Glass, Style.Minimal })
            {
                Style chosen = s;
                ToolStripMenuItem it = Item(s.ToString(), null, delegate
                {
                    AppConfig.ApplyStyle(app.Config, chosen);
                    app.Save(app.Config);
                });
                it.Checked = cfg.Style == s;
                style.DropDownItems.Add(it);
            }
            m.Items.Add(style);

            ToolStripMenuItem theme = new ToolStripMenuItem("Color scheme");
            foreach (ColorSchemeDef f in AppConfig.ColorSchemes)
            {
                string name = f.Name;
                ToolStripMenuItem it = Item(name, null, delegate
                {
                    AppConfig.ApplyTheme(app.Config, name);
                    app.Save(app.Config);
                });
                it.Checked = cfg.ColorScheme == name;
                theme.DropDownItems.Add(it);
            }
            m.Items.Add(theme);

            ToolStripMenuItem hide = new ToolStripMenuItem("Auto-hide");
            foreach (AutoHide a in new AutoHide[] { AutoHide.Never, AutoHide.Always, AutoHide.Smart })
            {
                AutoHide chosen = a;
                ToolStripMenuItem it = Item(a.ToString(), null, delegate
                {
                    app.Config.AutoHide = chosen;
                    app.Save(app.Config);
                });
                it.Checked = cfg.AutoHide == a;
                hide.DropDownItems.Add(it);
            }
            m.Items.Add(hide);

            ToolStripMenuItem replace = Item("Replace Windows taskbar", null, delegate
            {
                app.Config.Mode = app.Config.Mode == TaskbarMode.Replace ? TaskbarMode.Supplement : TaskbarMode.Replace;
                app.Save(app.Config);
            });
            replace.Checked = cfg.Mode == TaskbarMode.Replace;
            m.Items.Add(replace);

            ToolStripMenuItem iconsOnly = Item("Open windows: icons only", null, delegate
            {
                app.Config.ShowWindowTitles = !app.Config.ShowWindowTitles;
                app.Save(app.Config);
            });
            iconsOnly.Checked = !cfg.ShowWindowTitles;
            m.Items.Add(iconsOnly);

            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Task Manager", null, delegate { Util.Launch("taskmgr.exe", "", false); }));
            m.Items.Add(Item("Check for updates…", null, delegate { Updater.Check(app, true); }));
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem version = new ToolStripMenuItem("Barcraft " + Updater.Version);
            version.Enabled = false;
            m.Items.Add(version);
            m.Items.Add(Item("Exit Barcraft", null, delegate { app.ExitApp(); }));
            return m;
        }

        void PinViaDialog(PinnedItem group)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Pin a program";
                dlg.Filter = "Programs and shortcuts|*.exe;*.lnk;*.bat;*.cmd;*.url|All files|*.*";
                dlg.DereferenceLinks = false;
                dlg.Multiselect = true;
                openMenus++;
                try
                {
                    if (dlg.ShowDialog() == DialogResult.OK) app.PinFiles(dlg.FileNames, group);
                }
                finally { openMenus = Math.Max(0, openMenus - 1); }
            }
        }

        ContextMenuStrip BuildPinnedMenu(PinnedItem item)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            if (item.Type == EntryType.Program)
            {
                m.Items.Add(Item("Start", null, delegate { Util.Launch(item, false); }));
                m.Items.Add(Item("Run as administrator", null, delegate { Util.Launch(item, true); }));
                List<WindowInfo> wins = app.Tracker.WindowsOfExe(Util.ExeOf(item.Path));
                if (wins.Count > 0)
                {
                    m.Items.Add(new ToolStripSeparator());
                    foreach (WindowInfo w in wins)
                    {
                        IntPtr h = w.Handle;
                        m.Items.Add(Item(Trim(w.Title), MenuIcon(w.Icon), delegate { Util.ActivateWindow(h); }));
                    }
                }
            }
            else if (item.Type == EntryType.Group)
            {
                m.Items.Add(Item("Open group", null, delegate { ShowMenu(BuildGroupMenu(item), RectOfPinned(item)); }));
                m.Items.Add(Item("Start all programs in the group", null, delegate
                {
                    foreach (PinnedItem c in item.Items) if (c.Type == EntryType.Program) Util.Launch(c, false);
                }));
                m.Items.Add(Item("Add program to group…", null, delegate { PinViaDialog(item); }));
            }
            else
            {
                m.Items.Add(Item("Open folder", null, delegate { Util.Launch(item.Path, "", false); }));
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Edit…", null, delegate { app.ShowSettings(2); }));
            m.Items.Add(Item("Unpin from bar", null, delegate { app.Unpin(item); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Settings…", null, delegate { app.ShowSettings(0); }));
            return m;
        }

        Rectangle RectOfPinned(PinnedItem item)
        {
            int idx = cfg.Pinned.IndexOf(item);
            foreach (Part p in parts) if (p.PinnedIndex == idx) return p.Rect;
            return new Rectangle(0, 0, 1, Height);
        }

        void AddPinnedItems(ToolStripItemCollection target, List<PinnedItem> items)
        {
            int icon = S(16);
            foreach (PinnedItem c in items)
            {
                PinnedItem child = c;
                if (child.Type == EntryType.Group)
                {
                    ToolStripMenuItem sub = new ToolStripMenuItem(child.Name, MenuIcon(Util.IconForItem(child, icon)));
                    AddPinnedItems(sub.DropDownItems, child.Items);
                    if (child.Items.Count == 0) sub.DropDownItems.Add(new ToolStripMenuItem("(empty)") { Enabled = false });
                    target.Add(sub);
                }
                else if (child.Type == EntryType.Folder)
                {
                    ToolStripMenuItem sub = new ToolStripMenuItem(child.Name, MenuIcon(Util.IconForItem(child, icon)));
                    AddLazyFolder(sub, Util.Expand(child.Path));
                    target.Add(sub);
                }
                else
                {
                    ToolStripMenuItem it = Item(child.Name, MenuIcon(Util.IconForItem(child, icon)), delegate
                    {
                        string exe = Util.ExeOf(child.Path);
                        List<WindowInfo> wins = app.Tracker.WindowsOfExe(exe);
                        if (cfg.PinnedActivatesRunning && wins.Count > 0) Util.ActivateWindow(wins[0].Handle);
                        else Util.Launch(child, false);
                    });
                    if (IsRunning(child)) it.Font = new Font(it.Font, FontStyle.Bold);
                    target.Add(it);
                }
            }
        }

        ContextMenuStrip BuildGroupMenu(PinnedItem group)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            AddPinnedItems(m.Items, group.Items);
            if (group.Items.Count == 0) m.Items.Add(new ToolStripMenuItem("(group is empty – drag files here)") { Enabled = false });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Add program…", null, delegate { PinViaDialog(group); }));
            m.Items.Add(Item("Edit group…", null, delegate { app.ShowSettings(2); }));
            return m;
        }

        ContextMenuStrip BuildFolderMenu(string dir)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            FillFolder(m.Items, dir);
            return m;
        }

        void AddLazyFolder(ToolStripMenuItem owner, string dir)
        {
            owner.DropDownItems.Add(new ToolStripMenuItem("…"));
            bool filled = false;
            owner.DropDownOpening += delegate
            {
                if (filled) return;
                filled = true;
                owner.DropDownItems.Clear();
                FillFolder(owner.DropDownItems, dir);
            };
        }

        void FillFolder(ToolStripItemCollection items, string dir)
        {
            int icon = S(16);
            items.Add(Item("Open folder", MenuIcon(Util.IconFor(dir, icon)), delegate { Util.Launch(dir, "", false); }));
            items.Add(new ToolStripSeparator());
            try
            {
                string[] dirs = Directory.GetDirectories(dir);
                string[] files = Directory.GetFiles(dir);
                Array.Sort(dirs, StringComparer.CurrentCultureIgnoreCase);
                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
                int count = 0;
                foreach (string d in dirs)
                {
                    if (++count > 150) break;
                    try { if ((File.GetAttributes(d) & FileAttributes.Hidden) != 0) continue; } catch { continue; }
                    ToolStripMenuItem sub = new ToolStripMenuItem(Path.GetFileName(d), MenuIcon(Util.IconFor(d, icon)));
                    AddLazyFolder(sub, d);
                    items.Add(sub);
                }
                foreach (string f in files)
                {
                    if (++count > 300) { items.Add(new ToolStripMenuItem("(more entries …)") { Enabled = false }); break; }
                    try { if ((File.GetAttributes(f) & FileAttributes.Hidden) != 0) continue; } catch { continue; }
                    string file = f;
                    string name = Path.GetExtension(f).ToLowerInvariant() == ".lnk" ? Path.GetFileNameWithoutExtension(f) : Path.GetFileName(f);
                    items.Add(Item(name, MenuIcon(Util.IconFor(f, icon)), delegate { Util.Launch(file, "", false); }));
                }
                if (dirs.Length == 0 && files.Length == 0) items.Add(new ToolStripMenuItem("(empty)") { Enabled = false });
            }
            catch (Exception ex)
            {
                items.Add(new ToolStripMenuItem("No access: " + ex.Message) { Enabled = false });
            }
        }

        static string Trim(string s)
        {
            if (s == null) return "";
            return s.Length > 70 ? s.Substring(0, 67) + "…" : s;
        }

        ContextMenuStrip BuildWindowMenu(WindowInfo w)
        {
            IntPtr h = w.Handle;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add(Item("Show", null, delegate { Util.ActivateWindow(h); }));
            m.Items.Add(Item("Minimize", null, delegate { Native.ShowWindow(h, Native.SW_MINIMIZE); }));
            m.Items.Add(Item("Maximize", null, delegate { Native.ShowWindow(h, Native.SW_MAXIMIZE); }));
            if (w.Path != null)
            {
                string path = w.Path;
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Item("Open new window", null, delegate { Util.Launch(path, "", false); }));
                m.Items.Add(Item("Pin to bar", null, delegate { app.PinFiles(new string[] { path }, null); }));
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Close window", null, delegate { Util.CloseWindow(h); }));
            return m;
        }

        ContextMenuStrip BuildWindowListMenu(List<WindowInfo> wins, PinnedItem launchItem)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            foreach (WindowInfo w in wins)
            {
                IntPtr h = w.Handle;
                ToolStripMenuItem it = Item(Trim(w.Title), MenuIcon(w.Icon), delegate { Util.ActivateWindow(h); });
                if (h == app.Tracker.Foreground) it.Font = new Font(it.Font, FontStyle.Bold);
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            string path = wins.Count > 0 ? wins[0].Path : null;
            if (launchItem != null)
                m.Items.Add(Item("Start new instance", null, delegate { Util.Launch(launchItem, false); }));
            else if (path != null)
            {
                m.Items.Add(Item("Open new window", null, delegate { Util.Launch(path, "", false); }));
                m.Items.Add(Item("Pin to bar", null, delegate { app.PinFiles(new string[] { path }, null); }));
            }
            m.Items.Add(Item("Close all", null, delegate { foreach (WindowInfo w in wins) Util.CloseWindow(w.Handle); }));
            return m;
        }
    }
}
