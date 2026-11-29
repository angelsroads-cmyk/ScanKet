// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    public class MainForm : Form
    {
        readonly string startPath;
        readonly NeonButton bLang, bAdmin, bAbout, bFolder, bTheme;
        readonly NeonButton bBack, bFwd, bUp, bHome, bRefresh, bDelete, bDelInfo, bSum, bLess, bMore;
        string lastSnapFile;
        string selectedPath;   // drive picked in the list, scanned only by the Scan button or a double click
        NeonButton bScan, bMode, bMulti, bDiskMgmt, bServices, bEvents;
        TextBox searchBox;
        FileSearch lastSearch;   // snapshot saved after the last complete scan
        readonly NeonButton bPc, bCleanMgr, bApps, bMgmt, bBin;
        readonly NeonButton bHealth, bPerf, bClean, bOptimize, bDupes, bOld, bDiff;
        /// <summary>Accent of every themed control, re-read after a day/night switch.</summary>
        readonly List<KeyValuePair<Control, Func<Color>>> accents = new List<KeyValuePair<Control, Func<Color>>>();
        readonly bool isAdmin;
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        readonly DriveList drives;
        readonly Breadcrumb crumbs;
        readonly SunburstView chart;
        readonly StatTile tSize, tFiles, tDirs, tFree;
        readonly InfoPanel info;
        readonly NeonStatus status;
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 80 };

        FsNode treeRoot, hoverNode;
        readonly List<FsNode> back = new List<FsNode>(), fwd = new List<FsNode>();
        Scanner scanner;
        FsNode rescanTarget;
        string pendingPath;
        DateTime scanStart;

        public MainForm(string start)
        {
            startPath = start;
            Text = "ScanKet";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9f);
            DoubleBuffered = true;
            KeyPreview = true;
            AllowDrop = true;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(Theme.S(900), Theme.S(620));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Settings.GetInt("w", Math.Min(Theme.S(1320), wa.Width - 40));
            int h = Settings.GetInt("h", Math.Min(Theme.S(840), wa.Height - 40));
            Size = new Size(Math.Max(MinimumSize.Width, Math.Min(w, wa.Width)), Math.Max(MinimumSize.Height, Math.Min(h, wa.Height)));
            if (Settings.Get("max", "0") == "1") WindowState = FormWindowState.Maximized;

            bLang = Btn(IconKind.Globe, delegate { return Theme.Cyan; });
            bTheme = Btn(IconKind.Sun, delegate { return Theme.Yellow; });
            bAdmin = Btn(IconKind.Shield, delegate { return Theme.Orange; });
            bAbout = Btn(IconKind.Info, delegate { return Theme.Pink; });
            bBack = Btn(IconKind.Back, delegate { return Theme.Cyan; });
            bFwd = Btn(IconKind.Forward, delegate { return Theme.Cyan; });
            bUp = Btn(IconKind.Up, delegate { return Theme.Cyan; });
            bHome = Btn(IconKind.Home, delegate { return Theme.Cyan; });
            bRefresh = Btn(IconKind.Refresh, delegate { return Theme.Lime; });
            bDelete = Btn(IconKind.Trash, delegate { return Theme.Red; });
            bDelInfo = Btn(IconKind.Info, delegate { return Theme.Orange; });
            bSum = Btn(IconKind.Sigma, delegate { return Theme.Pink; }); bSum.Toggle = true;
            bLess = Btn(IconKind.Minus, delegate { return Theme.Purple; });
            bMore = Btn(IconKind.Plus, delegate { return Theme.Purple; });
            bDiff = Btn(IconKind.Delta, delegate { return Theme.Yellow; });
            bPc = Btn(IconKind.Computer, delegate { return Theme.Cyan; });
            bCleanMgr = Btn(IconKind.DiskClean, delegate { return Theme.Pink; });
            bApps = Btn(IconKind.Apps, delegate { return Theme.Orange; });
            bMgmt = Btn(IconKind.Gear, delegate { return Theme.Purple; });
            bBin = Btn(IconKind.Bin, delegate { return Theme.Lime; });
            bHealth = Btn(IconKind.Pulse, delegate { return Theme.Lime; });
            bPerf = Btn(IconKind.Speed, delegate { return Theme.Yellow; });
            bClean = Btn(IconKind.Broom, delegate { return Theme.Cyan; });
            bOptimize = Btn(IconKind.Defrag, delegate { return Theme.Orange; });
            bDupes = Btn(IconKind.Twins, delegate { return Theme.Lime; });
            bOld = Btn(IconKind.Box, delegate { return Theme.Pink; });
            bFolder = Btn(IconKind.Folder, delegate { return Theme.Pink; });
            bScan = Btn(IconKind.Play, delegate { return scanner != null ? Theme.Red : Theme.Lime; });
            bScan.Primary = true;
            bMode = Btn(IconKind.Gear, delegate { return AppMode.Advanced ? Theme.Orange : Theme.Purple; });
            bMulti = Btn(IconKind.Plus, delegate { return Theme.Pink; });
            bDiskMgmt = Btn(IconKind.Hdd, delegate { return Theme.Cyan; });
            bServices = Btn(IconKind.Bolt, delegate { return Theme.Yellow; });
            bEvents = Btn(IconKind.History, delegate { return Theme.Orange; });
            searchBox = new TextBox { Visible = false, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(searchBox);
            bFolder.Primary = true;

            drives = new DriveList();
            crumbs = new Breadcrumb();
            chart = new SunburstView();
            tSize = Tile(delegate { return Theme.Cyan; });
            tFiles = Tile(delegate { return Theme.Pink; });
            tDirs = Tile(delegate { return Theme.Orange; });
            tFree = Tile(delegate { return Theme.Lime; });
            info = new InfoPanel();
            status = new NeonStatus();
            Controls.AddRange(new Control[] { drives, crumbs, chart, info, status });

            try { isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { }
            bAdmin.Visible = !isAdmin && Environment.OSVersion.Version.Major >= 6;
            bTheme.Icon = Theme.Light ? IconKind.Moon : IconKind.Sun;

            chart.Summarize = Settings.Get("summarize", "1") == "1";
            bSum.Checked = chart.Summarize;
            chart.SetDepth(Settings.GetInt("depth", 6));

            // ---- events ----
            bLang.Click += delegate { ShowLanguageMenu(); };
            bTheme.Click += delegate { ToggleTheme(); };
            bAdmin.Click += delegate { RestartAsAdmin(null); };
            bPc.Click += delegate { FileOps.OpenSystem("pc", this); };
            bCleanMgr.Click += delegate { FileOps.OpenSystem("cleanmgr", this); };
            bApps.Click += delegate { FileOps.OpenSystem("apps", this); };
            bMgmt.Click += delegate { FileOps.OpenSystem("mgmt", this); };
            bBin.Click += delegate { FileOps.OpenSystem("bin", this); };
            bHealth.Click += delegate { ShowHealth(CurrentDrive()); };
            bPerf.Click += delegate { ShowPerf(CurrentDrive()); };
            bClean.Click += delegate { ShowCleaner(); };
            bOptimize.Click += delegate { ShowOptimizer(CurrentDrive()); };
            bDupes.Click += delegate { ShowDupes(chart.Root != null ? chart.Root.FullPath : null); };
            bOld.Click += delegate { ShowOld(chart.Root != null ? chart.Root.FullPath : null); };
            drives.DriveContext += delegate(string p, Point pt) { ShowDriveMenu(p, pt); };
            bAbout.Click += delegate
            {
                using (var f = new AboutForm()) f.ShowDialog(this);
            };
            bFolder.Click += delegate { ChooseFolder(); };
            bBack.Click += delegate { GoBack(); };
            bFwd.Click += delegate { GoForward(); };
            bUp.Click += delegate { GoUp(); };
            bHome.Click += delegate { if (treeRoot != null) Navigate(treeRoot, true); };
            bRefresh.Click += delegate { if (scanner != null) scanner.Cancel = true; else Rescan(chart.Root); };
            bDelete.Click += delegate { DeleteSelected(false); };
            bDelInfo.Click += delegate { ShowDeleteInfo(); };
            bSum.Click += delegate { chart.Summarize = bSum.Checked; };
            bLess.Click += delegate { chart.SetDepth(chart.MaxDepth - 1); };
            bMore.Click += delegate { chart.SetDepth(chart.MaxDepth + 1); };
            bDiff.Click += delegate { ShowDiff(chart.Root != null ? chart.Root.FullPath : null); };
            drives.DriveClicked += delegate(string p) { SelectDrive(p); };
            drives.DriveDoubleClicked += delegate(string p) { selectedPath = p; StartScan(p, null); };
            bMode.Click += delegate { AppMode.Advanced = !AppMode.Advanced; ApplyMode(); };
            bMulti.Click += delegate { ShowAdvancedTools(); };
            bDiskMgmt.Click += delegate { FileOps.OpenSystem("diskmgmt", this); };
            bServices.Click += delegate { FileOps.OpenSystem("services", this); };
            bEvents.Click += delegate { FileOps.OpenSystem("events", this); };
            searchBox.KeyDown += delegate(object s2, KeyEventArgs e2)
            {
                if (e2.KeyCode == Keys.Enter) { RunSearch(); e2.Handled = e2.SuppressKeyPress = true; }
                else if (e2.KeyCode == Keys.Escape) { CloseSearch(); e2.Handled = e2.SuppressKeyPress = true; }
            };
            bScan.Click += delegate
            {
                if (scanner != null) { scanner.Cancel = true; return; }
                string t = ScanTarget();
                if (t == null) { ChooseFolder(); return; }
                if (treeRoot != null && selectedPath == null) Rescan(chart.Root); else StartScan(t, null);
            };
            crumbs.NodeClicked += delegate(FsNode n) { Navigate(n, true); };
            chart.Drill += delegate(FsNode n) { Navigate(n, true); };
            chart.CenterClicked += delegate { GoUp(); };
            chart.HoverChanged += delegate(FsNode n) { hoverNode = n; info.SetItem(n ?? chart.Selected); };
            chart.SelectedChanged += delegate(FsNode n) { info.SetItem(n); UpdateDeleteTip(); };
            chart.ContextRequested += delegate(FsNode n, Point p) { ShowMenu(n, chart, p, null); };
            chart.DepthChanged += delegate(int d) { UpdateButtons(); };
            info.RowClicked += delegate(FsNode n)
            {
                if (n.IsDir && n.Children != null && n.Children.Count > 0) Navigate(n, true);
                else chart.Select(n);
            };
            info.RowContext += delegate(FsNode n, Point p) { ShowMenu(n, info, p, null); };
            poll.Tick += OnPoll;

            ApplyTexts();
            UpdateButtons();
            UpdateTiles();
            status.Set(Lang.T("ready"), Lang.T("hint"));
        }

        NeonButton Btn(IconKind k, Func<Color> c)
        {
            var b = new NeonButton { Icon = k, Accent = c() };
            Controls.Add(b);
            accents.Add(new KeyValuePair<Control, Func<Color>>(b, c));
            return b;
        }

        StatTile Tile(Func<Color> c)
        {
            var t = new StatTile { Accent = c() };
            Controls.Add(t);
            accents.Add(new KeyValuePair<Control, Func<Color>>(t, c));
            return t;
        }

        // ---------------- day / night ----------------
        void ToggleTheme()
        {
            Theme.SetLight(!Theme.Light);
            Settings.Set("theme", Theme.Light ? "light" : "dark");
            Settings.Save();
            ApplyTheme();
        }

        void ApplyTheme()
        {
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            foreach (var kv in accents)
            {
                var b = kv.Key as NeonButton;
                if (b != null) b.Accent = kv.Value();
                var t = kv.Key as StatTile;
                if (t != null) t.Accent = kv.Value();
            }
            foreach (Control c in Controls) { c.BackColor = Theme.Bg; c.ForeColor = Theme.Text; c.Invalidate(); }
            ApplyGroupColors();
            bTheme.Icon = Theme.Light ? IconKind.Moon : IconKind.Sun;
            tips.SetToolTip(bTheme, Lang.T(Theme.Light ? "theme_dark" : "theme_light"));
            chart.ThemeChanged();
            DarkTitleBar();
            Invalidate();
        }

        /// <summary>Dark window caption on Windows 10 1809+ / 11 while the night theme is on (ignored elsewhere).</summary>
        void DarkTitleBar()
        {
            if (Environment.OSVersion.Version.Major < 10 || !IsHandleCreated) return;
            try
            {
                int on = Theme.Light ? 0 : 1;
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
                // nudge the frame so the caption repaints right away
                if (WindowState == FormWindowState.Normal) { Width += 1; Width -= 1; }
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DarkTitleBar(); }

        void ApplyTexts()
        {
            Theme.ResetFonts();
            Font = Theme.Font(9f);
            UpdateScanButton();
            if (bMode != null) ApplyMode();
            tips.SetToolTip(bLang, Lang.T("language"));
            tips.SetToolTip(bAdmin, Lang.T("admin"));
            tips.SetToolTip(bAbout, Lang.T("about"));
            tips.SetToolTip(bBack, Lang.T("back"));
            tips.SetToolTip(bFwd, Lang.T("forward"));
            tips.SetToolTip(bUp, Lang.T("up"));
            tips.SetToolTip(bHome, Lang.T("home"));
            tips.SetToolTip(bRefresh, scanner != null ? Lang.T("stop") : Lang.T("refresh"));
            UpdateDeleteTip();
            tips.SetToolTip(bDelInfo, Lang.T("del_info_tip"));
            tips.SetToolTip(bSum, Lang.T("summarize"));
            tips.SetToolTip(bLess, Lang.T("depth_less"));
            tips.SetToolTip(bMore, Lang.T("depth_more"));
            tips.SetToolTip(bDiff, Lang.T("df_tip"));
            tips.SetToolTip(bTheme, Lang.T(Theme.Light ? "theme_dark" : "theme_light"));
            tips.SetToolTip(bPc, Lang.T("q_pc"));
            tips.SetToolTip(bCleanMgr, Lang.T("q_cleanmgr"));
            tips.SetToolTip(bApps, Lang.T("q_apps"));
            tips.SetToolTip(bMgmt, Lang.T("q_mgmt"));
            tips.SetToolTip(bBin, Lang.T("q_bin"));
            tips.SetToolTip(bHealth, Lang.T("health"));
            tips.SetToolTip(bPerf, Lang.T("perf"));
            tips.SetToolTip(bClean, Lang.T("clean"));
            tips.SetToolTip(bOptimize, Lang.T("optimize"));
            tips.SetToolTip(bDupes, Lang.T("dupes_tip"));
            tips.SetToolTip(bOld, Lang.T("old_tip"));
            bFolder.Text = Lang.T("choose_folder");
            tSize.Title = Lang.T("size");
            tFiles.Title = Lang.T("files");
            tDirs.Title = Lang.T("folders");
            tFree.Title = Lang.T("free");
            foreach (Control c in Controls) c.Invalidate();
            Invalidate();
        }

        // ---------------- layout & header ----------------
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (status == null) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            int pad = Theme.S(10), headerH = Theme.S(64), statusH = Theme.S(26), bs = Theme.S(40), gap = Theme.S(6);
            int bx = W - pad - bs;
            foreach (var b in new[] { bAbout, bLang, bTheme, bAdmin })
            {
                if (!b.Visible) continue;
                b.SetBounds(bx, (headerH - bs) / 2, bs, bs); bx -= bs + gap;
            }
            groups.Clear();
            // quick Windows tools: a labelled box in the header, next to the settings buttons
            int hb = Theme.S(36), gp = Theme.S(5);
            bool adv = AppMode.Advanced;
            foreach (var b in new[] { bMgmt, bDiskMgmt, bServices, bEvents }) b.Visible = adv;
            bMulti.Visible = adv;
            var quick = adv ? new[] { bPc, bCleanMgr, bApps, bBin, bMgmt, bDiskMgmt, bServices, bEvents } : new[] { bPc, bCleanMgr, bApps, bBin };
            int qw = quick.Length * hb + (quick.Length - 1) * gap;
            int labelW = W >= Theme.S(1100) ? Theme.S(78) : 0;
            int qx = bx + bs - qw - gap * 3;
            int qy = (headerH - hb) / 2;
            foreach (var b in quick) { b.SetBounds(qx, qy, hb, hb); qx += hb + gap; }
            AddGroup(quick, Theme.Orange, labelW > 0 ? "Windows" : null, labelW, gp);
            int mw = W >= Theme.S(1250) ? Theme.S(190) : hb;
            bMode.SetBounds(quick[0].Left - labelW - gp - gap * 3 - mw, qy, mw, hb);
            int top = headerH + pad, bottom = H - statusH - pad;
            int leftW = Theme.S(250);
            int rightW = W >= Theme.S(1180) ? Theme.S(300) : 0;
            int folderH = Theme.S(44);
            int cx = pad + leftW + pad;
            int cw = W - cx - pad - (rightW > 0 ? rightW + pad : 0);
            int x = cx;
            // toolbar: 6 navigation + 3 view buttons on the left, 5 quick Windows buttons on the right; shrink when narrow
            // toolbar: 5 navigation + 3 view buttons, then (apart) delete + (i), and 5 quick Windows buttons on the right
            int tb = Math.Max(Theme.S(28), Math.Min(bs, (int)((cw - 24 * gap) / 10.6f)));
            int ty0 = top + (bs - tb) / 2;
            // disk tools above the drive list, same size as the toolbar buttons
            int lx = pad;
            var tools = new[] { bHealth, bPerf, bClean, bOptimize, bDupes, bOld };
            int tl = Math.Min(tb, (leftW - (tools.Length - 1) * gap) / tools.Length), tly = top + (bs - tl) / 2;
            foreach (var b in tools)
            { b.SetBounds(lx, tly, tl, tl); lx += tl + gap; }
            AddGroup(tools, Theme.Lime, null, 0, Theme.S(4));
            int dTop = top + bs + gap;
            drives.SetBounds(pad, dTop, leftW, bottom - dTop - folderH - pad);
            if (bMulti.Visible)
            {
                bFolder.SetBounds(pad, bottom - folderH, leftW - folderH - gap, folderH);
                bMulti.SetBounds(pad + leftW - folderH, bottom - folderH, folderH, folderH);
            }
            else bFolder.SetBounds(pad, bottom - folderH, leftW, folderH);
            // toolbar groups, each in its own box: navigation · view · (apart, red) delete
            x += Theme.S(4);
            var nav = new[] { bBack, bFwd, bUp, bHome, bRefresh };
            foreach (var b in nav) { b.SetBounds(x, ty0, tb, tb); x += tb + gap; }
            AddGroup(nav, Theme.Cyan, null, 0, Theme.S(4));
            x += gap * 3;
            var view = new[] { bSum, bLess, bMore, bDiff };
            foreach (var b in view) { b.SetBounds(x, ty0, tb, tb); x += tb + gap; }
            AddGroup(view, Theme.Purple, null, 0, Theme.S(4));
            x += gap * 5;
            bDelete.SetBounds(x, ty0, tb, tb); x += tb + gap / 2;
            int iw = Math.Max(Theme.S(22), tb * 6 / 10);
            bDelInfo.SetBounds(x, ty0, iw, tb);
            AddGroup(new[] { bDelete, bDelInfo }, Theme.Red, null, 0, Theme.S(4));
            ApplyGroupColors();
            int sbw = Math.Min(Theme.S(260), cw / 3);
            crumbs.SetBounds(cx, top + bs + gap, cw - sbw - gap, Theme.S(34));
            searchBox.SetBounds(cx + Theme.S(4), top + bs + gap + Theme.S(4), cw - sbw - gap - Theme.S(8), Theme.S(26));
            bScan.SetBounds(cx + cw - sbw, top + bs + gap, sbw, Theme.S(34));
            int tileH = Math.Max(Theme.S(96), Math.Min(Theme.S(150), (int)(H * 0.13f)));
            int ty = bottom - tileH;
            int tw = (cw - 3 * pad) / 4;
            var tiles = new[] { tSize, tFiles, tDirs, tFree };
            for (int i = 0; i < 4; i++) tiles[i].SetBounds(cx + i * (tw + pad), ty, i == 3 ? cw - 3 * (tw + pad) : tw, tileH);
            int chartTop = crumbs.Bottom + pad;
            chart.SetBounds(cx, chartTop, cw, ty - pad - chartTop);
            info.Visible = rightW > 0;
            if (rightW > 0) info.SetBounds(W - pad - rightW, top, rightW, bottom - top);
            status.SetBounds(0, H - statusH, W, statusH);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        /// <summary>A box behind a group of buttons, so the groups read at a glance instead of one row of neon.</summary>
        class ButtonGroup { public Rectangle R; public Color Accent; public string Label; public NeonButton[] Buttons; }
        readonly List<ButtonGroup> groups = new List<ButtonGroup>();

        void AddGroup(NeonButton[] buttons, Color accent, string label, int labelW, int gp)
        {
            Rectangle r = Rectangle.Empty;
            foreach (var b in buttons) r = r.IsEmpty ? b.Bounds : Rectangle.Union(r, b.Bounds);
            r.Inflate(gp, gp);
            if (labelW > 0) { r.X -= labelW; r.Width += labelW; }
            groups.Add(new ButtonGroup { R = r, Accent = accent, Label = label, Buttons = buttons });
        }

        static Color GroupFill(Color accent) { return Theme.Mix(accent, Theme.Bg, Theme.Light ? 0.9f : 0.86f); }

        /// <summary>The buttons clear their corners with BackColor: inside a box that must be the box colour.</summary>
        void ApplyGroupColors()
        {
            foreach (var gr in groups)
                foreach (var b in gr.Buttons)
                {
                    var c = GroupFill(gr.Accent);
                    if (b.BackColor != c) { b.BackColor = c; b.Invalidate(); }
                }
        }

        void DrawGroups(Graphics g)
        {
            foreach (var gr in groups)
            {
                using (var p = Theme.Round(new RectangleF(gr.R.X + 0.5f, gr.R.Y + 0.5f, gr.R.Width - 1, gr.R.Height - 1), Theme.Sf(9)))
                {
                    using (var b = new SolidBrush(GroupFill(gr.Accent))) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.A(gr.Accent, Theme.Light ? 120 : 95), Theme.Sf(1.2f))) g.DrawPath(pen, p);
                }
                if (gr.Label != null)
                    Theme.Text1(g, gr.Label, Theme.Font(8.5f, true), gr.Accent,
                        new RectangleF(gr.R.X + Theme.Sf(8), gr.R.Y, Theme.Sf(76), gr.R.Height));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            int headerH = Theme.S(64);
            var hr = new Rectangle(0, 0, ClientSize.Width, headerH);
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, ClientSize.Width, headerH + 1), Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, hr);
            DrawGroups(g);
            // synthwave sun (original drawing)
            float sr = Theme.Sf(19), sx = Theme.Sf(16), sy = (headerH - 2 * sr) / 2;
            var sun = new RectangleF(sx, sy, 2 * sr, 2 * sr);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(sun);
                for (int i = 3; i >= 1; i--) using (var pen = new Pen(Theme.A(Theme.Pink, 30 / i), Theme.Sf(i * 3))) g.DrawPath(pen, path);
                using (var b = new LinearGradientBrush(sun, Theme.Yellow, Theme.Pink, LinearGradientMode.Vertical)) g.FillPath(b, path);
            }
            using (var b = new SolidBrush(Theme.Bg2))
                for (int i = 0; i < 4; i++)
                {
                    float ly = sy + sr + i * sr * 0.24f + Theme.Sf(1);
                    g.FillRectangle(b, sx - 2, ly, 2 * sr + 4, Theme.Sf(1 + i * 0.7f));
                }
            float tx = sx + 2 * sr + Theme.Sf(14);
            var logo = Theme.Font(19f, true);
            Theme.GlowText(g, "SCAN", logo, Theme.Pink, new PointF(tx, Theme.Sf(9)), 110);
            float w1 = Theme.MeasureGlow(g, "SCAN", logo).Width;
            Theme.GlowText(g, "KET", logo, Theme.Cyan, new PointF(tx + w1 + Theme.Sf(2), Theme.Sf(9)), 110);
            Theme.Text1(g, Lang.T("app_sub") + "  ·  v" + Program.Version + (Settings.Portable ? "  ·  portable" : ""), Theme.Font(8f), Theme.TextDim,
                new RectangleF(tx, Theme.Sf(41), ClientSize.Width / 2f, Theme.Sf(18)));
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, ClientSize.Width + 1, 2), Theme.Pink, Theme.Cyan, 0f))
            {
                var blend = new ColorBlend { Colors = new[] { Theme.Pink, Theme.Purple, Theme.Cyan }, Positions = new[] { 0f, 0.5f, 1f } };
                b.InterpolationColors = blend;
                g.FillRectangle(b, 0, headerH - 2, ClientSize.Width, 2);
            }
        }

        // ---------------- scanning ----------------
        void StartScan(string path, FsNode replace)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (scanner != null) { pendingPath = path; scanner.Cancel = true; return; }
            foreach (var part in path.Split('|'))
                if (!Directory.Exists(part))
                {
                    NeonDialog.Info(this, Lang.T("error"), Lang.T("not_ready") + ":\n" + part, Theme.Red);
                    return;
                }
            CloseSearch();
            scanner = new Scanner();
            rescanTarget = replace;
            chart.Notice = null;
            chart.ScanTotal = 0; chart.ScanTotalFromLast = false; chart.ScanFilesTotal = 0;
            try { var prevScans = Snapshots.List(path); if (prevScans.Count > 0) chart.ScanFilesTotal = prevScans[0].Files; } catch { }
            try
            {
                if (replace != null && replace.Size > 0) { chart.ScanTotal = replace.Size; chart.ScanTotalFromLast = true; }
                else if (Path.GetPathRoot(path) == path)
                {
                    var di = new DriveInfo(path);
                    if (di.IsReady) chart.ScanTotal = di.TotalSize - di.TotalFreeSpace;
                }
                else
                {
                    var last = Snapshots.List(path);
                    if (last.Count > 0) { chart.ScanTotal = last[0].Size; chart.ScanTotalFromLast = true; }
                }
            }
            catch { }
            scanStart = DateTime.Now;
            chart.ScanStart = scanStart;
            if (replace == null) drives.Active = path.IndexOf('|') < 0 && Path.GetPathRoot(path) == path ? path : null;
            drives.Invalidate();
            chart.ScanFiles = 0; chart.ScanBytes = 0;
            chart.StartScanAnimation();
            bRefresh.Icon = IconKind.Stop; bRefresh.Invalidate();
            tips.SetToolTip(bRefresh, Lang.T("stop"));
            UpdateScanButton();
            UpdateButtons();
            var sc = scanner;
            var t = new Thread(delegate()
            {
                FsNode r = null; Exception err = null;
                try { r = sc.Scan(path); } catch (Exception ex) { err = ex; }
                try { BeginInvoke((MethodInvoker)delegate { ScanDone(sc, r, err); }); } catch { }
            }, 64 * 1024 * 1024);
            t.IsBackground = true;
            t.Start();
            poll.Start();
        }

        void OnPoll(object s, EventArgs e)
        {
            var sc = scanner;
            if (sc == null) return;
            chart.ScanFiles = Interlocked.Read(ref sc.FilesDone);
            chart.ScanBytes = Interlocked.Read(ref sc.BytesDone);
            double el = (DateTime.Now - scanStart).TotalSeconds;
            string rate = el > 0.5 ? "  ·  " + Lang.F("scan_rate", Theme.Count((long)(chart.ScanFiles / el))) : "";
            status.Set(Lang.T("scanning") + rate + "  ·  " + sc.Current, null);
            string n, u;
            Theme.SplitSize(chart.ScanBytes, out n, out u);
            tSize.Set(n, u, "", -1);
            tFiles.Set(Theme.Count(chart.ScanFiles), "", "", -1);
            tDirs.Set(Theme.Count(Interlocked.Read(ref sc.DirsDone)), "", "", -1);
        }

        void ScanDone(Scanner sc, FsNode r, Exception err)
        {
            poll.Stop();
            scanner = null;
            chart.StopScanAnimation();
            bRefresh.Icon = IconKind.Refresh; bRefresh.Invalidate();
            tips.SetToolTip(bRefresh, Lang.T("refresh"));
            selectedPath = null;
            UpdateScanButton();
            double secs = (DateTime.Now - scanStart).TotalSeconds;

            if (pendingPath != null)
            {
                string p = pendingPath; pendingPath = null;
                StartScan(p, null);
                return;
            }
            if (err != null || r == null)
            {
                NeonDialog.Info(this, Lang.T("error"), err != null ? err.Message : "?", Theme.Red);
                UpdateButtons();
                return;
            }
            var target = rescanTarget;
            rescanTarget = null;
            if (target != null && target.Parent != null && treeRoot != null && treeRoot.IsAncestorOf(target))
            {
                bool viewInside = target.IsAncestorOf(chart.Root);
                target.ReplaceWith(r);
                back.Clear(); fwd.Clear();
                if (viewInside) ShowNode(r, true); else ShowNode(chart.Root, false);
            }
            else
            {
                treeRoot = r;
                back.Clear(); fwd.Clear();
                ShowNode(r, true);
            }
            string msg = sc.Cancel ? Lang.T("cancelled") : Lang.F("scan_done", secs);
            long files = Interlocked.Read(ref sc.FilesDone);
            if (secs > 0.05) msg += "  ·  " + Lang.F("scan_rate", Theme.Count((long)(files / secs)));
            if (sc.Errors > 0) msg += "  ·  " + Lang.F("denied", sc.Errors);
            if (!sc.Cancel) msg += SaveSnapshot();
            SetCoverageNotice(sc.Cancel);
            status.Set(msg, Lang.T("hint"));
            drives.Reload();
            UpdateScanButton();
            if (!sc.Cancel) MeasureRead(r, msg);
        }

        /// <summary>After a scan: read the biggest files found directly from the disk for ~1.5 s and show the speed.</summary>
        void MeasureRead(FsNode r, string msg)
        {
            string root;
            try
            {
                root = Path.GetPathRoot(r.FullPath);
                var di = new DriveInfo(root);
                if (di.DriveType != DriveType.Fixed && di.DriveType != DriveType.Removable) return;
            }
            catch { return; }
            var largest = Scanner.LargestFiles(r, 8);
            var t = new Thread(delegate()
            {
                double seq, rnd;
                bool ok = false;
                try { ok = DiskBench.QuickRead(largest, out seq, out rnd); } catch { seq = rnd = 0; }
                if (!ok) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (scanner != null) return;   // a new scan has started meanwhile
                        lastRead = Lang.F("read_speed", root.TrimEnd('\\'), seq.ToString("0"), rnd.ToString("0.0"));
                        status.Set(msg + "  ·  " + lastRead, Lang.T("hint"));
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }
        string lastRead;

        void Rescan(FsNode n)
        {
            if (n == null || n.IsGroup) return;
            if (!n.IsDir) n = n.Parent;
            if (n == null) return;
            StartScan(n.FullPath, n.Parent == null ? null : n);
        }

        void ChooseFolder()
        {
            using (var d = new FolderBrowserDialog { Description = Lang.T("start_hint"), ShowNewFolderButton = false })
            {
                if (treeRoot != null) d.SelectedPath = chart.Root.FullPath;
                if (d.ShowDialog(this) == DialogResult.OK) StartScan(d.SelectedPath, null);
            }
        }

        // ---------------- navigation ----------------
        void ShowNode(FsNode n, bool animate)
        {
            chart.SetRoot(n, animate);
            crumbs.Node = n;
            info.SetView(n);
            info.SetItem(null);
            info.InvalidateTypes();
            Text = "ScanKet – " + n.FullPath;
            UpdateTiles();
            UpdateButtons();
        }

        void Navigate(FsNode n, bool push)
        {
            if (n == null || n == chart.Root || scanner != null) return;
            if (push && chart.Root != null) { back.Add(chart.Root); fwd.Clear(); }
            ShowNode(n, true);
        }

        bool Alive(FsNode n) { return n != null && treeRoot != null && treeRoot.IsAncestorOf(n); }

        void GoBack()
        {
            while (back.Count > 0)
            {
                var n = back[back.Count - 1]; back.RemoveAt(back.Count - 1);
                if (!Alive(n)) continue;
                fwd.Add(chart.Root); Navigate(n, false); return;
            }
        }

        void GoForward()
        {
            while (fwd.Count > 0)
            {
                var n = fwd[fwd.Count - 1]; fwd.RemoveAt(fwd.Count - 1);
                if (!Alive(n)) continue;
                back.Add(chart.Root); Navigate(n, false); return;
            }
        }

        void GoUp() { if (chart.Root != null && chart.Root.Parent != null) Navigate(chart.Root.Parent, true); }

        void UpdateButtons()
        {
            bool idle = scanner == null, has = chart.Root != null && idle;
            bBack.Enabled = has && back.Count > 0;
            bFwd.Enabled = has && fwd.Count > 0;
            bUp.Enabled = has && chart.Root.Parent != null;
            bHome.Enabled = has && chart.Root != treeRoot;
            bRefresh.Enabled = !idle || chart.Root != null;
            bDelete.Enabled = has;
            bDelInfo.Enabled = true;
            bLess.Enabled = chart.MaxDepth > 2;
            bMore.Enabled = chart.MaxDepth < 12;
        }

        void UpdateTiles()
        {
            var n = chart.Root;
            if (n == null)
            {
                tSize.Set("0", Lang.T("u_b"), "", -1); tFiles.Set("0", "", "", -1); tDirs.Set("0", "", "", -1); tFree.Set("-", "", "", -1);
                return;
            }
            string num, unit;
            Theme.SplitSize(n.Size, out num, out unit);
            float frac = treeRoot != null && treeRoot.Size > 0 ? (float)n.Size / treeRoot.Size : 1;
            tSize.Set(num, unit, (frac * 100).ToString("0.0") + "%  " + Lang.F("of_total", Theme.Size(treeRoot.Size)), frac);
            tFiles.Set(Theme.Count(n.Files), "", Theme.Count(treeRoot.Files) + " " + Lang.T("files").ToLowerInvariant() + " · " + Path.GetFileName(treeRoot.FullPath.TrimEnd('\\')), -1);
            tDirs.Set(Theme.Count(n.Dirs), "", Theme.Count(treeRoot.Dirs) + " " + Lang.T("folders").ToLowerInvariant(), -1);
            try
            {
                var d = new DriveInfo(Path.GetPathRoot(treeRoot.FullPath));
                Theme.SplitSize(d.TotalFreeSpace, out num, out unit);
                float used = d.TotalSize > 0 ? (float)(d.TotalSize - d.TotalFreeSpace) / d.TotalSize : 0;
                tFree.Set(num, unit, Lang.F("of_total", Theme.Size(d.TotalSize)) + "  ·  " + d.DriveFormat, 1 - used);
            }
            catch { tFree.Set("-", "", "", -1); }
        }

        FsNode Target() { return chart.Selected ?? hoverNode; }

        // ---------------- context menu ----------------
        void ShowMenu(FsNode n, Control c, Point p, Action<FsNode> removed)
        {
            if (n == null) return;
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(9.5f), ShowImageMargin = false, ForeColor = Theme.Text };
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            Action<FsNode> gone = delegate(FsNode x) { if (removed != null) removed(x); };

            if (n.IsGroup)
            {
                Add(m, Lang.T("m_largest"), null, delegate { ShowList(n); });
                Add(m, Lang.T("m_explorer"), null, delegate { FileOps.ShowInExplorer(n.Parent, this); });
                m.Show(c, p);
                return;
            }
            bool dir = n.IsDir;
            bool canGo = dir && !n.IsLink && n.Children != null && n.Children.Count > 0 && n != chart.Root;
            if (canGo) Add(m, Lang.T("m_goto"), null, delegate { Navigate(n, true); }).Font = Theme.Font(9.5f, true);
            Add(m, Lang.T("m_open"), null, delegate { FileOps.Open(n, this); });
            Add(m, Lang.T("m_explorer"), null, delegate { FileOps.ShowInExplorer(n, this); });
            if (AppMode.Advanced) Add(m, Lang.T("m_cmd"), null, delegate { FileOps.CommandPrompt(n, this); });
            m.Items.Add(new ToolStripSeparator());
            Add(m, Lang.T("m_copypath"), null, delegate { FileOps.CopyPath(n); status.Set(Lang.T("copied"), null); });
            Add(m, Lang.T("m_copyto"), null, delegate
            {
                if (FileOps.CopyTo(n, this)) status.Set(Lang.F("done_op", n.Name) + "  ·  " + Lang.T("refresh_hint"), null);
            });
            Add(m, Lang.T("m_moveto"), null, delegate { if (FileOps.MoveTo(n, this)) { RemoveNode(n); gone(n); } });
            Add(m, Lang.T("m_rename"), null, delegate { if (FileOps.Rename(n, this)) { chart.Rebuild(false); crumbs.Invalidate(); info.Invalidate(); } });
            m.Items.Add(new ToolStripSeparator());
            var del = Add(m, Lang.T("m_recycle"), "Del", delegate { DoRecycle(n, gone); });
            del.ForeColor = Theme.Orange;
            var kill = Add(m, Lang.T("m_delete"), "Shift+Del", delegate { if (FileOps.DeleteForever(n, this)) { RemoveNode(n); gone(n); } });
            kill.ForeColor = Theme.Red;
            m.Items.Add(new ToolStripSeparator());
            if (dir && !n.IsLink)
            {
                Add(m, Lang.T("m_rescan"), "F5", delegate { Rescan(n); });
                Add(m, Lang.T("m_largest"), null, delegate { ShowList(n); });
                Add(m, Lang.T("m_types"), null, delegate { ShowTypes(n); });
                Add(m, Lang.T("m_dupes"), null, delegate { ShowDupes(n.FullPath); });
                Add(m, Lang.T("m_old"), null, delegate { ShowOld(n.FullPath); });
                Add(m, Lang.T("m_diff"), null, delegate { ShowDiff(n.FullPath); });
                Add(m, Lang.T("m_export"), null, delegate { FileOps.ExportCsv(n, this); });
                if (AppMode.Advanced) Add(m, Lang.T("m_json"), null, delegate { Reports.SaveJson(n, this); });
            }
            else if (!dir)
                Add(m, Lang.T("m_hash"), null, delegate { FileOps.Sha256(n, this, delegate(string s) { status.Set(s, null); }); });
            if (AppMode.Advanced && !n.IsGroup && !(n.Parent == null && n.IsVirtual)) Add(m, Lang.T("m_access"), null, delegate { Reports.ShowAccess(n, this); });
            if (AppMode.Advanced && !n.IsLink) Add(m, Lang.T("m_defrag"), null, delegate { ShowOptimizerFor(n.FullPath); });
            Add(m, Lang.T("m_props"), null, delegate { FileOps.Properties(n, this); });
            bool busy = scanner != null;
            foreach (ToolStripItem it in m.Items) if (busy && it.Text != Lang.T("m_open") && it.Text != Lang.T("m_explorer") && it.Text != Lang.T("m_copypath")) it.Enabled = false;
            m.Show(c, p);
        }

        static ToolStripMenuItem Add(ContextMenuStrip m, string text, string keys, Action act)
        {
            var it = new ToolStripMenuItem(text) { ForeColor = Theme.Text };
            if (keys != null) it.ShortcutKeyDisplayString = keys;
            it.Click += delegate { act(); };
            m.Items.Add(it);
            return it;
        }

        /// <summary>Item the delete button / Del key works on: only what the user selected on the chart or in the list.</summary>
        FsNode DeleteTarget()
        {
            var n = chart.Selected;
            if (n == null || n.IsGroup || n.Parent == null || FileOps.IsProtected(n.FullPath)) return null;
            return n;
        }

        void DeleteSelected(bool forever)
        {
            if (scanner != null) return;
            var n = DeleteTarget();
            if (n == null) { NeonDialog.Info(this, Lang.T("del_info_title"), Lang.T("del_none"), Theme.Orange); return; }
            if (forever ? FileOps.DeleteForever(n, this) : FileOps.Recycle(n, this)) RemoveNode(n);
        }

        void UpdateDeleteTip()
        {
            var n = DeleteTarget();
            tips.SetToolTip(bDelete, n != null ? Lang.F("del_tip_sel", n.Name, Theme.Size(n.Size)) : Lang.T("del_tip_none"));
        }

        void ShowDeleteInfo()
        {
            NeonDialog.InfoLink(this, Lang.T("del_info_title"), Lang.F("del_info_text", FileOps.Pretty(DeleteLog.FilePath)), Theme.Orange,
                Lang.T("del_open_log"), null, delegate { DeleteLog.Open(this); });
        }
        void DoRecycle(FsNode n, Action<FsNode> gone)
        {
            if (scanner != null) return;
            if (FileOps.Recycle(n, this)) { RemoveNode(n); if (gone != null) gone(n); }
        }

        void RemoveNode(FsNode n)
        {
            if (n.Parent == null) return;
            if (n.IsAncestorOf(chart.Root)) chart.SetRoot(n.Parent, false);
            if (chart.Selected == n) chart.Select(null);
            n.Detach();
            hoverNode = null;
            ShowNode(chart.Root, false);
            status.Set(Lang.F("done_op", n.Name), null);
        }

        void ShowList(FsNode n)
        {
            List<FsNode> list;
            if (n.IsGroup) { list = new List<FsNode>(n.GroupItems); list.Sort(delegate(FsNode a, FsNode b) { return b.Size.CompareTo(a.Size); }); }
            else list = Scanner.LargestFiles(n, 500);
            using (var d = new ListDialog(Lang.T("largest_title") + " – " + (n.IsGroup ? n.Parent.Name : n.Name),
                new[] { Lang.T("col_name"), Lang.T("col_size"), Lang.T("col_path") }, new[] { 260, 110, 420 }))
            {
                foreach (var f in list)
                {
                    var it = new ListViewItem(new[] { f.Name, Theme.Size(f.Size), f.FullPath }) { Tag = f };
                    d.List.Items.Add(it);
                }
                d.List.DoubleClick += delegate
                {
                    if (d.List.SelectedItems.Count > 0) FileOps.ShowInExplorer((FsNode)d.List.SelectedItems[0].Tag, d);
                };
                d.List.MouseClick += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Right || d.List.SelectedItems.Count == 0) return;
                    var item = d.List.SelectedItems[0];
                    ShowMenu((FsNode)item.Tag, d.List, e.Location, delegate { d.List.Items.Remove(item); });
                };
                d.ShowDialog(this);
            }
        }

        void ShowTypes(FsNode n)
        {
            var stats = Scanner.Extensions(n);
            using (var d = new ListDialog(Lang.T("types_title") + " – " + n.Name,
                new[] { Lang.T("col_ext"), Lang.T("col_count"), Lang.T("col_size"), "%" }, new[] { 220, 120, 140, 90 }))
            {
                foreach (var s in stats)
                {
                    double pct = n.Size > 0 ? 100.0 * s.Size / n.Size : 0;
                    d.List.Items.Add(new ListViewItem(new[] { s.Ext.Length > 0 ? s.Ext : Lang.T("no_ext"), Theme.Count(s.Count), Theme.Size(s.Size), pct.ToString("0.00") }));
                }
                d.ShowDialog(this);
            }
        }

        // ---------------- misc ----------------
        void ShowLanguageMenu()
        {
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(10f), ForeColor = Theme.Text };
            for (int i = 0; i < Lang.Codes.Length; i++)
            {
                string code = Lang.Codes[i];
                var it = new ToolStripMenuItem(Lang.NativeNames[i]) { Checked = code == Lang.Code, ForeColor = Theme.Text };
                it.Click += delegate
                {
                    Lang.Code = code;
                    Settings.Set("lang", code);
                    Settings.Save();
                    ApplyTexts();
                    if (chart.Root != null) chart.Rebuild(false);
                    UpdateTiles();
                    status.Set(Lang.T("ready"), Lang.T("hint"));
                };
                m.Items.Add(it);
            }
            m.Show(bLang, new Point(0, bLang.Height));
        }

        // ---------------- drives: menu & health ----------------
        void ShowDriveMenu(string path, Point p)
        {
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(9.5f), ShowImageMargin = false, ForeColor = Theme.Text };
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            Add(m, Lang.T("m_scan"), null, delegate { StartScan(path, null); }).Font = Theme.Font(9.5f, true);
            Add(m, Lang.T("m_explorer"), null, delegate
            {
                try { Process.Start("explorer.exe", "\"" + path + "\""); } catch { }
            });
            Add(m, Lang.T("m_health"), null, delegate { ShowHealth(path); });
            Add(m, Lang.T("m_perf"), null, delegate { ShowPerf(path); });
            Add(m, Lang.T("m_optimize"), null, delegate { ShowOptimizer(path); });
            Add(m, Lang.T("m_old_drive"), null, delegate { ShowOld(path); });
            Add(m, Lang.T("m_diff_drive"), null, delegate { ShowDiff(path); });
            m.Items.Add(new ToolStripSeparator());
            Add(m, Lang.T("m_props"), null, delegate { FileOps.Properties(new FsNode { Name = path, RootPath = path }, this); });
            m.Show(drives, p);
        }

        void ShowHealth(string letter)
        {
            using (var f = new HealthForm(letter, isAdmin))
            {
                bool restart = false;
                f.RestartRequested += delegate { restart = true; f.Close(); };
                f.ShowDialog(this);
                if (restart) RestartAsAdmin("/health:" + (letter ?? "").TrimEnd('\\'));
            }
        }

        void ShowDupes(string folder)
        {
            using (var f = new DupForm(folder)) f.ShowDialog(this);
            if (treeRoot != null) status.Set(Lang.T("refresh_hint"), null);
        }

        /// <summary>After a complete scan: keep a snapshot of the whole tree and tell how much it changed since the last one.</summary>
        string SaveSnapshot()
        {
            if (treeRoot == null || treeRoot.IsVirtual) return "";
            string root = treeRoot.FullPath, hint = "";
            try
            {
                var now = DateTime.Now;
                SnapInfo prev = null;
                foreach (var s in Snapshots.List(root)) if ((now - s.Time).TotalHours >= 1) { prev = s; break; }
                if (prev != null) hint = "  ·  " + Lang.F("df_status", prev.Time.ToString("d"), DiffForm.Signed(treeRoot.Size - prev.Size));
                var tree = Snapshots.FromTree(treeRoot);
                long dirs = treeRoot.Dirs;
                var t = new Thread(delegate()
                {
                    string f = null;
                    try { f = Snapshots.Save(root, tree, dirs, now); } catch { }
                    if (f != null) try { BeginInvoke((MethodInvoker)delegate { if (treeRoot != null && treeRoot.FullPath == root) lastSnapFile = f; }); } catch { }
                });
                t.IsBackground = true;
                t.Priority = ThreadPriority.BelowNormal;
                lastSnapFile = null;
                t.Start();
            }
            catch { }
            return hint;
        }

        /// <summary>A stopped scan, or one that saw much less than the drive holds, draws misleading proportions: say so on the chart.</summary>
        void SetCoverageNotice(bool cancelled)
        {
            chart.Notice = null; chart.NoticeShort = null; chart.NoticeCollapsed = false;
            if (treeRoot == null) return;
            int pct = -1;
            try
            {
                string root = treeRoot.FullPath;
                if (Path.GetPathRoot(root) == root)
                {
                    var di = new DriveInfo(root);
                    long used = di.TotalSize - di.TotalFreeSpace;
                    if (used > 0) pct = (int)Math.Min(100, treeRoot.Size * 100 / used);
                }
            }
            catch { }
            if (cancelled)
            {
                chart.Notice = pct >= 0 ? Lang.F("cov_cancel", pct) : Lang.T("cov_cancel_nopct");
                chart.NoticeShort = pct >= 0 ? Lang.F("cov_cancel_short", pct) : Lang.T("cov_cancel_short0");
                chart.NoticeColor = Theme.Orange;
            }
            else if (pct >= 0 && pct < 85)
            {
                chart.Notice = Lang.F(isAdmin ? "cov_low_admin" : "cov_low", pct);
                chart.NoticeShort = Lang.F("cov_low_short", pct);
                chart.NoticeColor = Theme.Yellow;
            }
            chart.Invalidate();
        }

        // ---------------- modes ----------------
        void ApplyMode()
        {
            bool adv = AppMode.Advanced;
            bMode.Text = AppMode.Advanced ? Lang.T("mode_adv") : Lang.T("mode_std");
            if (bMode.Width < Theme.S(100)) bMode.Text = "";
            bMode.Accent = adv ? Theme.Orange : Theme.Purple;
            tips.SetToolTip(bMode, Lang.T(adv ? "mode_adv_tip" : "mode_std_tip"));
            tips.SetToolTip(bMulti, Lang.T("adv_tools_tip"));
            tips.SetToolTip(bDiskMgmt, Lang.T("q_diskmgmt"));
            tips.SetToolTip(bServices, Lang.T("q_services"));
            tips.SetToolTip(bEvents, Lang.T("q_events"));
            PerformLayout();
            ApplyMode2();
            info.Invalidate();
            Invalidate();
        }

        void ApplyMode2()
        {
            bMode.Text = bMode.Width >= Theme.S(100) ? (AppMode.Advanced ? Lang.T("mode_adv") : Lang.T("mode_std")) : "";
            bMode.Invalidate();
        }

        /// <summary>Several folders in one chart (advanced): D:\\Photos + E:\\Photos side by side.</summary>
        void ChooseSeveral()
        {
            var list = new List<string>();
            while (true)
            {
                using (var d = new FolderBrowserDialog { Description = Lang.F("multi_pick", list.Count + 1), ShowNewFolderButton = false })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) break;
                    if (!list.Contains(d.SelectedPath)) list.Add(d.SelectedPath);
                }
                if (!NeonDialog.Confirm(this, Lang.T("multi_title"), Lang.F("multi_more", string.Join("\n", list.ToArray())), Theme.Pink)) break;
            }
            if (list.Count == 1) StartScan(list[0], null);
            else if (list.Count > 1) StartScan(string.Join("|", list.ToArray()), null);
        }

        /// <summary>Advanced tools for many folders, shares and servers.</summary>
        void ShowAdvancedTools()
        {
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(9.5f), ShowImageMargin = false, ForeColor = Theme.Text };
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            Add(m, Lang.T("adv_multi"), null, delegate { ChooseSeveral(); });
            Add(m, Lang.T("adv_list"), null, delegate { string j = Fleet.PickList(this); if (j != null) StartScan(j, null); });
            m.Items.Add(new ToolStripSeparator());
            Add(m, Lang.T("adv_compare"), null, delegate { Fleet.CompareReports(this); });
            if (treeRoot != null) Add(m, Lang.T("adv_json"), null, delegate { Reports.SaveJson(treeRoot, this); });
            m.Items.Add(new ToolStripSeparator());
            foreach (int days in new[] { 7, 30, 90, 365 })
            {
                int dd = days;
                Add(m, Lang.F("adv_growth", dd), null, delegate { Fleet.ShowGrowing(this, dd); });
            }
            string root = treeRoot != null && !treeRoot.IsVirtual ? treeRoot.FullPath : selectedPath;
            Add(m, root != null ? Lang.F("adv_schedule", root) : Lang.T("adv_schedule0"), null, delegate { Fleet.ScheduleDialog(this, root); });
            m.Show(bMulti, new Point(bMulti.Width, 0), ToolStripDropDownDirection.AboveRight);
        }

        // ---------------- search (Ctrl+F) ----------------
        void OpenSearch()
        {
            if (treeRoot == null || scanner != null) { status.Set(Lang.T("search_need_scan"), null); return; }
            searchBox.Font = Theme.Font(10f);
            searchBox.BackColor = Theme.Panel; searchBox.ForeColor = Theme.Text;
            searchBox.Visible = true;
            searchBox.BringToFront();
            searchBox.Focus();
            searchBox.SelectAll();
            status.Set(Lang.T("search_help"), null);
        }

        void CloseSearch()
        {
            if (searchBox == null) return;
            searchBox.Visible = false;
            if (chart.Marked != null) { chart.Marked = null; chart.Hits = null; chart.Invalidate(); }
            lastSearch = null;
            chart.Focus();
        }

        void RunSearch()
        {
            if (chart.Root == null) return;
            var fs = new FileSearch(searchBox.Text);
            if (fs.Empty) { CloseSearch(); return; }
            fs.Run(chart.Root);
            lastSearch = fs;
            chart.Marked = fs.Marked();
            chart.Hits = new HashSet<FsNode>(fs.Found);
            chart.Invalidate();
            status.Set(fs.Count == 0 ? Lang.F("search_none", chart.Root.FullPath) : Lang.F("search_found", Theme.Count(fs.Count), Theme.Size(fs.Bytes), chart.Root.FullPath), Lang.T("search_keys"));
        }

        void ShowSearchList()
        {
            var fs = lastSearch;
            if (fs == null || fs.Found.Count == 0) return;
            using (var d = new ListDialog(Lang.F("search_title", searchBox.Text), new[] { Lang.T("col_name"), Lang.T("col_size"), Lang.T("col_path") }, new[] { 260, 110, 420 }))
            {
                foreach (var f in fs.Found) d.List.Items.Add(new ListViewItem(new[] { (f.IsDir ? "▸ " : "") + f.Name, Theme.Size(f.Size), f.FullPath }) { Tag = f });
                d.List.DoubleClick += delegate
                {
                    if (d.List.SelectedItems.Count == 0) return;
                    var n = (FsNode)d.List.SelectedItems[0].Tag;
                    d.Close();
                    Navigate(n.IsDir ? n : n.Parent, true);
                    if (!n.IsDir) chart.Select(n);
                };
                d.List.MouseClick += delegate(object s2, MouseEventArgs e2)
                {
                    if (e2.Button != MouseButtons.Right || d.List.SelectedItems.Count == 0) return;
                    var item = d.List.SelectedItems[0];
                    ShowMenu((FsNode)item.Tag, d.List, e2.Location, delegate { d.List.Items.Remove(item); });
                };
                d.ShowDialog(this);
            }
        }

        void SelectDrive(string p)
        {
            if (scanner != null) return;
            selectedPath = p;
            drives.Active = p;
            drives.Invalidate();
            UpdateScanButton();
            chart.EmptyHint = Lang.F("scan_press", Short(p)); chart.Invalidate();
            status.Set(Lang.F("drive_picked", p.TrimEnd('\\')), Lang.T("hint"));
        }

        /// <summary>What the Scan button scans: the drive picked in the list, otherwise the folder on the chart.</summary>
        string ScanTarget()
        {
            if (selectedPath != null) return selectedPath;
            if (chart.Root != null) return chart.Root.FullPath;
            return null;
        }

        void UpdateScanButton()
        {
            if (bScan == null) return;
            if (scanner != null)
            {
                bScan.Text = Lang.T("scan_stop_btn"); bScan.Icon = IconKind.Stop; bScan.Accent = Theme.Red;
                tips.SetToolTip(bScan, Lang.T("scan_stop_tip"));
            }
            else
            {
                string t = ScanTarget();
                bScan.Text = t == null ? Lang.T("scan_btn_pick") : Lang.F(selectedPath == null && treeRoot != null ? "scan_btn_again" : "scan_btn", Short(t));
                bScan.Icon = IconKind.Play; bScan.Accent = Theme.Lime;
                tips.SetToolTip(bScan, Lang.T("scan_btn_tip"));
            }
            bScan.Invalidate();
        }

        static string Short(string p)
        {
            p = (p ?? "").TrimEnd('\\');
            if (p.Length <= 2) return p;
            string n = Path.GetFileName(p);
            return string.IsNullOrEmpty(n) ? p : n;
        }

        void ShowDiff(string folder)
        {
            if (string.IsNullOrEmpty(folder)) folder = treeRoot != null ? treeRoot.FullPath : null;
            if (string.IsNullOrEmpty(folder)) { NeonDialog.Info(this, Lang.T("df_title"), Lang.T("df_need_scan"), Theme.Yellow); return; }
            string r = treeRoot != null ? treeRoot.FullPath.TrimEnd('\\') : null;
            bool inTree = r != null && scanner == null && (string.Equals(folder.TrimEnd('\\'), r, StringComparison.OrdinalIgnoreCase)
                || folder.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase));
            Action<string> show = delegate(string path) { var n = FindNode(path); if (n != null) Navigate(n.IsDir ? n : n.Parent, true); };
            using (var f = inTree ? new DiffForm(treeRoot.FullPath, treeRoot, lastSnapFile, folder, show) : new DiffForm(folder, null, null, null, null))
                f.ShowDialog(this);
        }

        FsNode FindNode(string path)
        {
            if (treeRoot == null || string.IsNullOrEmpty(path)) return null;
            string r = treeRoot.FullPath.TrimEnd('\\');
            if (string.Equals(path.TrimEnd('\\'), r, StringComparison.OrdinalIgnoreCase)) return treeRoot;
            if (!path.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) return null;
            var n = treeRoot;
            foreach (var part in path.Substring(r.Length + 1).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                FsNode next = null;
                if (n.Children != null) foreach (var c in n.Children) if (string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) return n;
                n = next;
            }
            return n;
        }

        void ShowOld(string folder)
        {
            using (var f = new OldForm(folder)) f.ShowDialog(this);
            if (treeRoot != null) status.Set(Lang.T("refresh_hint"), null);
        }

        void ShowPerf(string letter)
        {
            using (var f = new PerfForm(letter)) f.ShowDialog(this);
        }

        string CurrentDrive()
        {
            if (drives.Active != null) return drives.Active;
            return treeRoot != null ? Path.GetPathRoot(treeRoot.FullPath) : null;
        }

        void ShowCleaner()
        {
            using (var f = new CleanerForm(isAdmin))
            {
                bool restart = false;
                f.RestartRequested += delegate { restart = true; f.Close(); };
                f.ShowDialog(this);
                if (restart) { RestartAsAdmin("/clean"); return; }
            }
            drives.Reload();
            UpdateTiles();
        }

        void ShowOptimizer(string letter)
        {
            using (var f = new OptimizeForm(letter, isAdmin))
            {
                bool restart = false;
                f.RestartRequested += delegate { restart = true; f.Close(); };
                f.ShowDialog(this);
                if (restart) RestartAsAdmin("/optimize:" + (f.CurrentLetter ?? "").TrimEnd('\\'));
            }
        }

        /// <summary>Targeted defragmentation of one file or folder (only ever runs on a hard disk).</summary>
        void ShowOptimizerFor(string path)
        {
            using (var f = new OptimizeForm(null, isAdmin, path))
            {
                bool restart = false;
                f.RestartRequested += delegate { restart = true; f.Close(); };
                f.ShowDialog(this);
                if (restart) RestartAsAdmin("/optimize:" + (f.CurrentLetter ?? "").TrimEnd('\\'));
            }
        }

        void RestartAsAdmin(string extra)
        {
            string arg = "";
            if (extra != null) arg = extra;
            else if (treeRoot != null)
            {
                string p = treeRoot.FullPath;
                if (p.EndsWith("\\")) p += "\\";
                arg = "\"" + p + "\"";
            }
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, arg) { Verb = "runas", UseShellExecute = true });
                Close();
            }
            catch (System.ComponentModel.Win32Exception) { }  // user declined UAC
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // typing in the search box: the form shortcuts (Backspace, Del, +, -, Home) must not fire
            if (searchBox != null && searchBox.Focused && keyData != (Keys.Control | Keys.F) && keyData != Keys.F3) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Control | Keys.F: OpenSearch(); return true;
                case Keys.F3: if (lastSearch != null) ShowSearchList(); else OpenSearch(); return true;
                case Keys.Escape: if (scanner != null) { scanner.Cancel = true; return true; } if (chart.Marked != null) { CloseSearch(); return true; } break;
                case Keys.F5: if (scanner == null) Rescan(chart.Root); return true;
                case Keys.Back: GoUp(); return true;
                case Keys.Alt | Keys.Left: GoBack(); return true;
                case Keys.Alt | Keys.Right: GoForward(); return true;
                case Keys.Home: if (treeRoot != null) Navigate(treeRoot, true); return true;
                // Del / Shift+Del act only on the item the user explicitly selected (never on what the mouse happens to hover)
                // and always go through the detailed confirmation where "Cancel" is the default button
                case Keys.Delete: DeleteSelected(false); return true;
                case Keys.Shift | Keys.Delete: DeleteSelected(true); return true;
                case Keys.Add: case Keys.Oemplus: chart.SetDepth(chart.MaxDepth + 1); return true;
                case Keys.Subtract: case Keys.OemMinus: chart.SetDepth(chart.MaxDepth - 1); return true;
                case Keys.Control | Keys.O: ChooseFolder(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string p = files[0];
            if (File.Exists(p)) p = Path.GetDirectoryName(p);
            StartScan(p, null);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            drives.Reload();
            DarkTitleBar();
            if (string.IsNullOrEmpty(startPath)) return;
            if (startPath.StartsWith("/health", StringComparison.OrdinalIgnoreCase))
            {
                string letter = startPath.Length > 8 ? startPath.Substring(8) : null;
                BeginInvoke((MethodInvoker)delegate { ShowHealth(letter); });
            }
            else if (startPath.StartsWith("/optimize", StringComparison.OrdinalIgnoreCase))
            {
                string letter = startPath.Length > 10 ? startPath.Substring(10) : null;
                BeginInvoke((MethodInvoker)delegate { ShowOptimizer(letter); });
            }
            else if (startPath.StartsWith("/perf", StringComparison.OrdinalIgnoreCase))
            {
                string letter = startPath.Length > 6 ? startPath.Substring(6) : null;
                BeginInvoke((MethodInvoker)delegate { ShowPerf(letter); });
            }
            else if (startPath.StartsWith("/dupes", StringComparison.OrdinalIgnoreCase))
            {
                string folder = startPath.Length > 7 ? startPath.Substring(7).Trim('"') : null;
                BeginInvoke((MethodInvoker)delegate { ShowDupes(folder); });
            }
            else if (startPath.StartsWith("/diff", StringComparison.OrdinalIgnoreCase))
            {
                string folder = startPath.Length > 6 ? startPath.Substring(6).Trim('"') : null;
                BeginInvoke((MethodInvoker)delegate { ShowDiff(folder); });
            }
            else if (startPath.StartsWith("/old", StringComparison.OrdinalIgnoreCase))
            {
                string folder = startPath.Length > 5 ? startPath.Substring(5).Trim('"') : null;
                BeginInvoke((MethodInvoker)delegate { ShowOld(folder); });
            }
            else if (startPath.Equals("/about", StringComparison.OrdinalIgnoreCase))
                BeginInvoke((MethodInvoker)delegate { using (var f = new AboutForm()) f.ShowDialog(this); });
            else if (startPath.Equals("/clean", StringComparison.OrdinalIgnoreCase))
                BeginInvoke((MethodInvoker)delegate { ShowCleaner(); });
            else StartScan(startPath.Trim('"'), null);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (scanner != null) scanner.Cancel = true;
            Settings.Set("lang", Lang.Code);
            Settings.Set("depth", chart.MaxDepth);
            Settings.Set("summarize", chart.Summarize ? 1 : 0);
            Settings.Set("max", WindowState == FormWindowState.Maximized ? 1 : 0);
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Settings.Set("w", b.Width); Settings.Set("h", b.Height);
            Settings.Save();
            base.OnFormClosing(e);
        }
    }
}
