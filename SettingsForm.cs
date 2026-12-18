// Settings window: Quick start (style, colors, monitor …), Modules, Pinned, All settings.
// Every change shows up on the bar immediately; "Cancel" restores the previous state.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Barcraft
{
    class SettingsForm : Form
    {
        readonly App app;
        readonly AppConfig original;
        AppConfig work;
        bool loading, saved;

        TabControl tabs;
        PropertyGrid grid;
        ListView modList;
        TreeView tree;
        ImageList treeImages;
        ComboBox cbMonitor, cbPosition, cbMode, cbAuto;
        CheckBox chkAutostart, chkReserve, chkIconsOnly;
        NumericUpDown numSpacing;
        FlowLayoutPanel styleButtons, themeButtons;

        public SettingsForm(App app, int tab)
        {
            this.app = app;
            original = app.Config.Clone();
            work = app.Config.Clone();
            work.Autostart = Util.AutostartEnabled();

            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = SystemFonts.MessageBoxFont;
            Text = "Barcraft – Settings";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 620);
            MinimumSize = new Size(700, 520);
            ShowInTaskbar = true;

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.TabPages.Add(BuildQuickTab());
            tabs.TabPages.Add(BuildModulesTab());
            tabs.TabPages.Add(BuildPinnedTab());
            tabs.TabPages.Add(BuildGridTab());
            Controls.Add(tabs);
            Controls.Add(BuildBottom());

            ResumeLayout(false);
            PerformLayout();

            LoadAll();
            SelectTab(tab);
        }

        public void SelectTab(int tab)
        {
            if (tab >= 0 && tab < tabs.TabPages.Count) tabs.SelectedIndex = tab;
        }

        void Preview()
        {
            if (loading) return;
            app.ApplyConfig(work);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (!saved) app.ApplyConfig(original);
            if (treeImages != null) treeImages.Dispose();
        }

        // =============== bottom: Save / Cancel ===============
        Control BuildBottom()
        {
            FlowLayoutPanel p = new FlowLayoutPanel();
            p.Dock = DockStyle.Bottom;
            p.FlowDirection = FlowDirection.RightToLeft;
            p.AutoSize = true;
            p.Padding = new Padding(8);

            Button save = new Button();
            save.Text = "Save";
            save.AutoSize = true;
            save.Click += delegate
            {
                saved = true;
                app.Save(work);
                Close();
            };
            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.AutoSize = true;
            cancel.Click += delegate { Close(); };
            Button reset = new Button();
            reset.Text = "Restore defaults…";
            reset.AutoSize = true;
            reset.Click += delegate { ResetDefaults(); };
            Button json = new Button();
            json.Text = "Open settings file";
            json.AutoSize = true;
            json.Click += delegate
            {
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + app.ConfigPath + "\""); } catch { }
            };
            Label hint = new Label();
            hint.Text = "Changes show up on the bar immediately.";
            hint.AutoSize = true;
            hint.Padding = new Padding(0, 7, 20, 0);
            hint.ForeColor = SystemColors.GrayText;

            p.Controls.Add(save);
            p.Controls.Add(cancel);
            p.Controls.Add(reset);
            p.Controls.Add(json);
            p.Controls.Add(hint);
            AcceptButton = save;
            CancelButton = cancel;
            return p;
        }

        void ResetDefaults()
        {
            DialogResult r = Util.Ask(this, "Reset all settings to defaults?", "Restore defaults",
                "Reset everything", "Keep pinned items", "Cancel");
            if (r == DialogResult.Cancel) return;
            List<PinnedItem> keep = work.Pinned;
            work = new AppConfig();
            if (r == DialogResult.No) work.Pinned = keep;
            LoadAll();
            Preview();
        }

        void LoadAll()
        {
            loading = true;
            grid.SelectedObject = work;
            LoadQuick();
            LoadModules(-1);
            LoadTree(null);
            loading = false;
        }

        static TabPage Page(string title)
        {
            TabPage t = new TabPage(title);
            t.Padding = new Padding(10);
            t.UseVisualStyleBackColor = true;
            return t;
        }

        static Label Caption(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 10f, FontStyle.Bold);
            l.Margin = new Padding(0, 10, 0, 4);
            return l;
        }

        // =============== Tab 1: Quick start ===============
        TabPage BuildQuickTab()
        {
            TabPage page = Page("Quick start");
            FlowLayoutPanel col = new FlowLayoutPanel();
            col.Dock = DockStyle.Fill;
            col.FlowDirection = FlowDirection.TopDown;
            col.WrapContents = false;
            col.AutoScroll = true;

            col.Controls.Add(Caption("Style preset"));
            styleButtons = new FlowLayoutPanel();
            styleButtons.AutoSize = true;
            styleButtons.WrapContents = true;
            styleButtons.MaximumSize = new Size(780, 0);
            AddStyleButton(Style.Bar, "Bar", "classic, full width");
            AddStyleButton(Style.Dock, "Dock", "floating, rounded, centered");
            AddStyleButton(Style.Glass, "Glass", "translucent with blur");
            AddStyleButton(Style.Minimal, "Minimal", "slim, no background");
            col.Controls.Add(styleButtons);

            col.Controls.Add(Caption("Color scheme"));
            themeButtons = new FlowLayoutPanel();
            themeButtons.AutoSize = true;
            themeButtons.WrapContents = true;
            themeButtons.MaximumSize = new Size(780, 0);
            foreach (ColorSchemeDef f in AppConfig.ColorSchemes) AddThemeButton(f);
            col.Controls.Add(themeButtons);

            col.Controls.Add(Caption("Placement and behavior"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.AutoSize = true;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            cbMonitor = Combo(MonitorConverter.MonitorChoices().ToArray());
            cbMonitor.SelectedIndexChanged += delegate
            {
                if (loading || cbMonitor.SelectedItem == null) return;
                work.Monitor = (string)cbMonitor.SelectedItem;
                Changed();
            };
            AddRow(t, "Monitor:", cbMonitor);

            cbPosition = Combo(new object[] { "Top", "Bottom" });
            cbPosition.SelectedIndexChanged += delegate
            {
                if (loading) return;
                work.Position = cbPosition.SelectedIndex == 1 ? Edge.Bottom : Edge.Top;
                Changed();
            };
            AddRow(t, "Position:", cbPosition);

            cbMode = Combo(new object[] { "Supplement (Windows taskbar stays)", "Replace (hide Windows taskbar)" });
            cbMode.SelectedIndexChanged += delegate
            {
                if (loading) return;
                work.Mode = cbMode.SelectedIndex == 1 ? TaskbarMode.Replace : TaskbarMode.Supplement;
                Changed();
            };
            AddRow(t, "Windows taskbar:", cbMode);

            cbAuto = Combo(new object[] { "Never", "Always (appears at the screen edge)", "Smart (only when a window covers it)" });
            cbAuto.SelectedIndexChanged += delegate
            {
                if (loading) return;
                work.AutoHide = (AutoHide)cbAuto.SelectedIndex;
                Changed();
            };
            AddRow(t, "Auto-hide:", cbAuto);

            chkReserve = new CheckBox();
            chkReserve.Text = "Reserve space (maximized windows leave the bar uncovered)";
            chkReserve.AutoSize = true;
            chkReserve.CheckedChanged += delegate
            {
                if (loading) return;
                work.ReserveSpace = chkReserve.Checked;
                Changed();
            };
            AddRow(t, "", chkReserve);

            chkAutostart = new CheckBox();
            chkAutostart.Text = "Start with Windows";
            chkAutostart.AutoSize = true;
            chkAutostart.CheckedChanged += delegate
            {
                if (loading) return;
                work.Autostart = chkAutostart.Checked;
                Changed();
            };
            AddRow(t, "", chkAutostart);
            col.Controls.Add(t);

            col.Controls.Add(Caption("Look"));
            TableLayoutPanel t2 = new TableLayoutPanel();
            t2.AutoSize = true;
            t2.ColumnCount = 2;
            t2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            chkIconsOnly = new CheckBox();
            chkIconsOnly.Text = "Show open programs as icons only (no window titles)";
            chkIconsOnly.AutoSize = true;
            chkIconsOnly.CheckedChanged += delegate
            {
                if (loading) return;
                work.ShowWindowTitles = !chkIconsOnly.Checked;
                Changed();
            };
            AddRow(t2, "Open windows:", chkIconsOnly);

            numSpacing = new NumericUpDown();
            numSpacing.Minimum = 0;
            numSpacing.Maximum = 40;
            numSpacing.Width = 80;
            numSpacing.ValueChanged += delegate
            {
                if (loading) return;
                work.Spacing = (int)numSpacing.Value;
                work.Style = Style.Custom;
                Changed();
            };
            Label spHint = new Label();
            spHint.Text = "px   (small = compact, large = airy)";
            spHint.AutoSize = true;
            spHint.Margin = new Padding(6, 6, 0, 0);
            FlowLayoutPanel spRow = new FlowLayoutPanel();
            spRow.AutoSize = true;
            spRow.WrapContents = false;
            spRow.Controls.Add(numSpacing);
            spRow.Controls.Add(spHint);
            AddRow(t2, "Spacing:", spRow);
            col.Controls.Add(t2);

            Label mon = new Label();
            mon.AutoSize = true;
            mon.ForeColor = SystemColors.GrayText;
            mon.Margin = new Padding(0, 8, 0, 0);
            string text = "Detected screens:";
            for (int i = 0; i < Screen.AllScreens.Length; i++) text += "\n   " + MonitorConverter.Describe(i);
            text += "\n\nMore fine-tuning (height, corners, font, clock format, grouping, monitors …) under \"All settings\".";
            mon.Text = text;
            col.Controls.Add(mon);

            page.Controls.Add(col);
            return page;
        }

        static ComboBox Combo(object[] items)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Width = 380;
            c.Items.AddRange(items);
            return c;
        }

        static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 6, 10, 6);
            t.Controls.Add(l);
            c.Margin = new Padding(0, 3, 0, 3);
            t.Controls.Add(c);
        }

        void AddStyleButton(Style s, string title, string desc)
        {
            Button b = new Button();
            b.Text = title + "\n" + desc;
            b.Size = new Size(180, 58);
            b.Tag = s;
            b.Click += delegate
            {
                AppConfig.ApplyStyle(work, s);
                Changed();
            };
            styleButtons.Controls.Add(b);
        }

        void AddThemeButton(ColorSchemeDef f)
        {
            Button b = new Button();
            b.Text = f.Name;
            b.Size = new Size(140, 40);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = AppConfig.Hex(f.Background, Color.Black);
            b.ForeColor = AppConfig.Hex(f.Text, Color.White);
            b.FlatAppearance.BorderColor = f.Accent.Length > 0 ? AppConfig.Hex(f.Accent, Color.Gray) : Util.SystemAccent();
            b.FlatAppearance.BorderSize = 3;
            b.Tag = f.Name;
            string name = f.Name;
            b.Click += delegate
            {
                AppConfig.ApplyTheme(work, name);
                Changed();
            };
            themeButtons.Controls.Add(b);
        }

        void LoadQuick()
        {
            bool was = loading;
            loading = true;
            int mi = cbMonitor.Items.IndexOf(work.Monitor);
            cbMonitor.SelectedIndex = mi >= 0 ? mi : 0;
            cbPosition.SelectedIndex = work.Position == Edge.Bottom ? 1 : 0;
            cbMode.SelectedIndex = work.Mode == TaskbarMode.Replace ? 1 : 0;
            cbAuto.SelectedIndex = (int)work.AutoHide;
            chkReserve.Checked = work.ReserveSpace;
            chkAutostart.Checked = work.Autostart;
            chkIconsOnly.Checked = !work.ShowWindowTitles;
            numSpacing.Value = Math.Max(0, Math.Min(40, work.Spacing));
            foreach (Control c in styleButtons.Controls)
                c.Font = new Font(Font, (Style)c.Tag == work.Style ? FontStyle.Bold : FontStyle.Regular);
            foreach (Control c in themeButtons.Controls)
                c.Font = new Font(Font, (string)c.Tag == work.ColorScheme ? FontStyle.Bold | FontStyle.Underline : FontStyle.Regular);
            loading = was;
        }

        /// <summary>After a change: refresh all views and apply live.</summary>
        void Changed()
        {
            if (loading) return;
            Preview();
            loading = true;
            grid.Refresh();
            LoadQuick();
            loading = false;
        }

        // =============== Tab 2: Modules ===============
        TabPage BuildModulesTab()
        {
            TabPage page = Page("Modules");
            Label hint = new Label();
            hint.Dock = DockStyle.Top;
            hint.Height = 44;
            hint.Text = "Checked = visible. The order of the list is the order on the bar (left → right).\n" +
                        "Use \"Flexible space\" to push modules to the right or to the center.";

            modList = new ListView();
            modList.Dock = DockStyle.Fill;
            modList.View = View.Details;
            modList.CheckBoxes = true;
            modList.FullRowSelect = true;
            modList.HideSelection = false;
            modList.MultiSelect = false;
            modList.HeaderStyle = ColumnHeaderStyle.None;
            modList.Columns.Add("Module", 420);
            modList.ItemChecked += delegate(object s, ItemCheckedEventArgs e)
            {
                if (loading) return;
                ModuleEntry m = e.Item.Tag as ModuleEntry;
                if (m == null) return;
                m.Enabled = e.Item.Checked;
                Preview();
            };

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Right;
            buttons.FlowDirection = FlowDirection.TopDown;
            buttons.Width = 200;
            buttons.Padding = new Padding(8, 0, 0, 0);
            buttons.Controls.Add(SideButton("▲  Move up", delegate { MoveModule(-1); }));
            buttons.Controls.Add(SideButton("▼  Move down", delegate { MoveModule(1); }));
            buttons.Controls.Add(SideButton("Insert flexible space", delegate { InsertModule("spacer"); }));
            buttons.Controls.Add(SideButton("Insert separator", delegate { InsertModule("sep"); }));
            buttons.Controls.Add(SideButton("Remove space / separator", delegate { RemoveModule(); }));

            page.Controls.Add(modList);
            page.Controls.Add(buttons);
            page.Controls.Add(hint);
            return page;
        }

        static Button SideButton(string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = 185;
            b.Height = 32;
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Click += click;
            return b;
        }

        void LoadModules(int select)
        {
            bool was = loading;
            loading = true;
            modList.BeginUpdate();
            modList.Items.Clear();
            foreach (ModuleEntry m in work.Modules)
            {
                ListViewItem it = new ListViewItem(AppConfig.ModuleName(m.Id));
                it.Checked = m.Enabled;
                it.Tag = m;
                modList.Items.Add(it);
            }
            modList.EndUpdate();
            if (select >= 0 && select < modList.Items.Count)
            {
                modList.Items[select].Selected = true;
                modList.Items[select].EnsureVisible();
            }
            loading = was;
        }

        int SelectedModule()
        {
            return modList.SelectedIndices.Count > 0 ? modList.SelectedIndices[0] : -1;
        }

        void MoveModule(int dir)
        {
            int i = SelectedModule();
            int j = i + dir;
            if (i < 0 || j < 0 || j >= work.Modules.Count) return;
            ModuleEntry m = work.Modules[i];
            work.Modules.RemoveAt(i);
            work.Modules.Insert(j, m);
            LoadModules(j);
            Preview();
        }

        void InsertModule(string id)
        {
            int i = SelectedModule();
            int at = i < 0 ? work.Modules.Count : i + 1;
            work.Modules.Insert(at, new ModuleEntry(id, true));
            LoadModules(at);
            Preview();
        }

        void RemoveModule()
        {
            int i = SelectedModule();
            if (i < 0) return;
            string id = work.Modules[i].Id;
            if (id != "spacer" && id != "sep")
            {
                MessageBox.Show(this, "Regular modules are hidden by unchecking them.", "Modules");
                return;
            }
            work.Modules.RemoveAt(i);
            LoadModules(Math.Min(i, work.Modules.Count - 1));
            Preview();
        }

        // =============== Tab 3: Pinned ===============
        TabPage BuildPinnedTab()
        {
            TabPage page = Page("Pinned");
            Label hint = new Label();
            hint.Dock = DockStyle.Top;
            hint.Height = 58;
            hint.Text = "Programs, your own groups and folders. Drag with the mouse to reorder – drop onto a group to put something into it.\n" +
                        "Group = your own folder of programs (opens a menu). Folder = shows the contents of a real folder.\n" +
                        "Tip: you can also drag files straight onto the bar.";

            int icon = (int)Math.Round(16 * ScreenDpi() / 96f);
            treeImages = new ImageList();
            treeImages.ColorDepth = ColorDepth.Depth32Bit;
            treeImages.ImageSize = new Size(icon, icon);

            tree = new TreeView();
            tree.Dock = DockStyle.Fill;
            tree.HideSelection = false;
            tree.AllowDrop = true;
            tree.LabelEdit = true;
            tree.ImageList = treeImages;
            tree.ItemHeight = Math.Max(tree.ItemHeight, icon + 6);
            tree.ItemDrag += delegate(object s, ItemDragEventArgs e) { DoDragDrop(e.Item, DragDropEffects.Move); };
            tree.DragEnter += delegate(object s, DragEventArgs e) { e.Effect = DragDropEffects.Move; };
            tree.DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(typeof(TreeNode)) ? DragDropEffects.Move : DragDropEffects.None;
                TreeNode over = tree.GetNodeAt(tree.PointToClient(new Point(e.X, e.Y)));
                if (over != null) tree.SelectedNode = over;
            };
            tree.DragDrop += TreeDragDrop;
            tree.AfterLabelEdit += delegate(object s, NodeLabelEditEventArgs e)
            {
                if (e.Label == null || e.Label.Trim().Length == 0) { e.CancelEdit = true; return; }
                PinnedItem p = e.Node.Tag as PinnedItem;
                if (p == null) return;
                p.Name = e.Label.Trim();
                e.CancelEdit = true; // we set the text ourselves (with type suffix)
                BeginInvoke((MethodInvoker)delegate { LoadTree(p); Preview(); });
            };
            tree.NodeMouseDoubleClick += delegate(object s, TreeNodeMouseClickEventArgs e) { EditSelected(); };

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Right;
            buttons.FlowDirection = FlowDirection.TopDown;
            buttons.Width = 200;
            buttons.Padding = new Padding(8, 0, 0, 0);
            buttons.Controls.Add(SideButton("Add program…", delegate { AddProgram(); }));
            buttons.Controls.Add(SideButton("Link folder…", delegate { AddFolder(); }));
            buttons.Controls.Add(SideButton("New group", delegate { AddGroup(); }));
            buttons.Controls.Add(SideButton("Edit…", delegate { EditSelected(); }));
            buttons.Controls.Add(SideButton("Rename", delegate { if (tree.SelectedNode != null) tree.SelectedNode.BeginEdit(); }));
            buttons.Controls.Add(SideButton("Remove", delegate { RemoveSelected(); }));
            buttons.Controls.Add(SideButton("▲  Move up", delegate { MoveSelected(-1); }));
            buttons.Controls.Add(SideButton("▼  Move down", delegate { MoveSelected(1); }));
            buttons.Controls.Add(SideButton("Take out of group", delegate { MoveOutOfGroup(); }));

            page.Controls.Add(tree);
            page.Controls.Add(buttons);
            page.Controls.Add(hint);
            return page;
        }

        float ScreenDpi()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX; } catch { return 96f; }
        }

        void LoadTree(PinnedItem select)
        {
            tree.BeginUpdate();
            tree.Nodes.Clear();
            treeImages.Images.Clear();
            TreeNode sel = null;
            AddNodes(tree.Nodes, work.Pinned, select, ref sel);
            tree.ExpandAll();
            tree.EndUpdate();
            if (sel != null) tree.SelectedNode = sel;
        }

        void AddNodes(TreeNodeCollection nodes, List<PinnedItem> items, PinnedItem select, ref TreeNode sel)
        {
            foreach (PinnedItem p in items)
            {
                string suffix = p.Type == EntryType.Group ? "   [group]" : p.Type == EntryType.Folder ? "   [folder]" : "";
                TreeNode n = new TreeNode(p.Name + suffix);
                n.Tag = p;
                int img = AddTreeImage(p);
                n.ImageIndex = img;
                n.SelectedImageIndex = img;
                nodes.Add(n);
                if (p == select) sel = n;
                if (p.Type == EntryType.Group) AddNodes(n.Nodes, p.Items, select, ref sel);
            }
        }

        int AddTreeImage(PinnedItem p)
        {
            int size = treeImages.ImageSize.Width;
            Bitmap ic = Util.IconForItem(p, size);
            Bitmap b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (ic != null) g.DrawImage(ic, 0, 0, size, size);
                else
                {
                    Color c = p.Type == EntryType.Group ? Color.FromArgb(240, 190, 70) : Color.FromArgb(90, 140, 230);
                    Util.FillRound(g, c, new RectangleF(1, 2, size - 2, size - 4), size / 5f);
                }
            }
            treeImages.Images.Add(b);
            return treeImages.Images.Count - 1;
        }

        PinnedItem SelectedItem()
        {
            return tree.SelectedNode == null ? null : tree.SelectedNode.Tag as PinnedItem;
        }

        List<PinnedItem> ParentList(PinnedItem item)
        {
            return FindList(work.Pinned, item);
        }

        static List<PinnedItem> FindList(List<PinnedItem> list, PinnedItem item)
        {
            if (list.Contains(item)) return list;
            foreach (PinnedItem p in list)
            {
                List<PinnedItem> r = FindList(p.Items, item);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>Where does a new entry go? Into the selected group, otherwise after the selected entry.</summary>
        void InsertNew(PinnedItem item)
        {
            PinnedItem sel = SelectedItem();
            if (sel != null && sel.Type == EntryType.Group) sel.Items.Add(item);
            else if (sel != null)
            {
                List<PinnedItem> l = ParentList(sel);
                l.Insert(l.IndexOf(sel) + 1, item);
            }
            else work.Pinned.Add(item);
            LoadTree(item);
            Preview();
        }

        void AddProgram()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Choose a program, shortcut or file";
                dlg.Filter = "Programs and shortcuts|*.exe;*.lnk;*.bat;*.cmd;*.url|All files|*.*";
                dlg.DereferenceLinks = false;
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in dlg.FileNames)
                    InsertNew(PinnedItem.Program(Path.GetFileNameWithoutExtension(f), f));
            }
        }

        void AddFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Folder whose contents should appear as a menu on the bar";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                PinnedItem p = new PinnedItem();
                p.Type = EntryType.Folder;
                p.Path = dlg.SelectedPath;
                p.Name = Path.GetFileName(dlg.SelectedPath.TrimEnd('\\'));
                if (p.Name.Length == 0) p.Name = dlg.SelectedPath;
                InsertNew(p);
            }
        }

        void AddGroup()
        {
            PinnedItem g = new PinnedItem();
            g.Type = EntryType.Group;
            g.Name = "New group";
            PinnedItem sel = SelectedItem();
            if (sel != null && sel.Type == EntryType.Group)
            {
                // new group next to (not inside) the selected group
                List<PinnedItem> l = ParentList(sel);
                l.Insert(l.IndexOf(sel) + 1, g);
                LoadTree(g);
                Preview();
            }
            else InsertNew(g);
            if (tree.SelectedNode != null) tree.SelectedNode.BeginEdit();
        }

        void RemoveSelected()
        {
            PinnedItem sel = SelectedItem();
            if (sel == null) return;
            if (sel.Type == EntryType.Group && sel.Items.Count > 0 &&
                Util.Ask(this, "Remove group \"" + sel.Name + "\" with " + sel.Items.Count + " entries?",
                    "Remove", "Remove", null, "Cancel") != DialogResult.Yes) return;
            List<PinnedItem> l = ParentList(sel);
            int i = l.IndexOf(sel);
            l.Remove(sel);
            LoadTree(l.Count > 0 ? l[Math.Min(i, l.Count - 1)] : null);
            Preview();
        }

        void MoveSelected(int dir)
        {
            PinnedItem sel = SelectedItem();
            if (sel == null) return;
            List<PinnedItem> l = ParentList(sel);
            int i = l.IndexOf(sel), j = i + dir;
            if (j < 0 || j >= l.Count) return;
            l.RemoveAt(i);
            l.Insert(j, sel);
            LoadTree(sel);
            Preview();
        }

        void MoveOutOfGroup()
        {
            PinnedItem sel = SelectedItem();
            if (sel == null) return;
            List<PinnedItem> l = ParentList(sel);
            if (l == work.Pinned) return;
            PinnedItem group = FindOwner(work.Pinned, l);
            List<PinnedItem> outer = group == null ? work.Pinned : ParentList(group);
            l.Remove(sel);
            outer.Insert(outer.IndexOf(group) + 1, sel);
            LoadTree(sel);
            Preview();
        }

        static PinnedItem FindOwner(List<PinnedItem> list, List<PinnedItem> inner)
        {
            foreach (PinnedItem p in list)
            {
                if (p.Items == inner) return p;
                PinnedItem r = FindOwner(p.Items, inner);
                if (r != null) return r;
            }
            return null;
        }

        static bool Contains(PinnedItem parent, PinnedItem item)
        {
            foreach (PinnedItem c in parent.Items)
                if (c == item || Contains(c, item)) return true;
            return false;
        }

        void TreeDragDrop(object sender, DragEventArgs e)
        {
            TreeNode dragged = e.Data.GetData(typeof(TreeNode)) as TreeNode;
            if (dragged == null) return;
            PinnedItem item = dragged.Tag as PinnedItem;
            TreeNode targetNode = tree.GetNodeAt(tree.PointToClient(new Point(e.X, e.Y)));
            PinnedItem target = targetNode == null ? null : targetNode.Tag as PinnedItem;
            if (item == null || item == target) return;
            if (target != null && Contains(item, target)) return; // not into itself

            List<PinnedItem> from = ParentList(item);
            from.Remove(item);
            if (target == null) work.Pinned.Add(item);
            else if (target.Type == EntryType.Group) target.Items.Add(item);
            else
            {
                List<PinnedItem> to = ParentList(target);
                to.Insert(to.IndexOf(target), item);
            }
            LoadTree(item);
            Preview();
        }

        void EditSelected()
        {
            PinnedItem sel = SelectedItem();
            if (sel == null) return;
            string n = sel.Name, pf = sel.Path, ar = sel.Arguments, sy = sel.Icon;
            EntryType ty = sel.Type;
            using (Form dlg = new Form())
            {
                dlg.Text = "Edit entry";
                dlg.AutoScaleMode = AutoScaleMode.Dpi;
                dlg.AutoScaleDimensions = new SizeF(96f, 96f);
                dlg.Font = SystemFonts.MessageBoxFont;
                dlg.ClientSize = new Size(520, 340);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                PropertyGrid pg = new PropertyGrid();
                pg.Dock = DockStyle.Fill;
                pg.ToolbarVisible = false;
                pg.PropertySort = PropertySort.NoSort;
                pg.SelectedObject = sel;
                FlowLayoutPanel bp = new FlowLayoutPanel();
                bp.Dock = DockStyle.Bottom;
                bp.FlowDirection = FlowDirection.RightToLeft;
                bp.AutoSize = true;
                bp.Padding = new Padding(6);
                Button ok = new Button();
                ok.Text = "OK";
                ok.DialogResult = DialogResult.OK;
                Button cancel = new Button();
                cancel.Text = "Cancel";
                cancel.DialogResult = DialogResult.Cancel;
                bp.Controls.Add(ok);
                bp.Controls.Add(cancel);
                dlg.Controls.Add(pg);
                dlg.Controls.Add(bp);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    sel.Name = n; sel.Path = pf; sel.Arguments = ar; sel.Icon = sy; sel.Type = ty;
                    return;
                }
            }
            Util.ClearIconCache();
            LoadTree(sel);
            Preview();
        }

        // =============== Tab 4: All settings ===============
        TabPage BuildGridTab()
        {
            TabPage page = Page("All settings");
            grid = new PropertyGrid();
            grid.Dock = DockStyle.Fill;
            grid.PropertySort = PropertySort.Categorized;
            grid.ToolbarVisible = false;
            grid.PropertyValueChanged += delegate(object s, PropertyValueChangedEventArgs e)
            {
                string name = e.ChangedItem.PropertyDescriptor != null ? e.ChangedItem.PropertyDescriptor.Name : "";
                switch (name)
                {
                    case "Style": AppConfig.ApplyStyle(work, work.Style); break;
                    case "ColorScheme": AppConfig.ApplyTheme(work, work.ColorScheme); break;
                    case "Background":
                    case "Text":
                    case "Accent":
                    case "Hover":
                    case "BorderColor":
                        work.ColorScheme = "Custom"; break;
                    case "Height":
                    case "FullWidth":
                    case "WidthPercent":
                    case "Spacing":
                    case "CornerRadius":
                    case "EdgeMargin":
                    case "Opacity":
                    case "Blur":
                    case "BorderWidth":
                        work.Style = Style.Custom; break;
                }
                Changed();
            };
            page.Controls.Add(grid);
            return page;
        }
    }
}
