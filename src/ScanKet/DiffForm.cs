// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>"What changed": compares the current scan (or the newest snapshot) with an earlier snapshot of the same
    /// folder or drive. Two views: drill-down by folders and "where exactly" (own change of each folder + big files).</summary>
    public class DiffForm : Form
    {
        static readonly string[] Filters = { "all", "grew", "shrank", "added", "removed" };

        readonly string root;
        readonly FsNode live;
        readonly Action<string> showInChart;
        readonly List<SnapInfo> baselines = new List<SnapInfo>();
        readonly SnapInfo nowInfo;              // null = the live scan
        readonly ListView list;
        readonly NeonButton bBase, bView, bFilter, bUp, bShow, bExplorer, bCsv, bClear, bOk;
        readonly ToolTip tips = new ToolTip();
        SnapNode nowTree;
        SnapInfo baseInfo;
        DiffNode diff, cur;
        int viewIdx, filterIdx;
        string error;

        string pairOld, pairNew;    // comparing two reports instead of snapshots

        public DiffForm(string root, FsNode live, string currentSnapFile, string focusPath, Action<string> showInChart)
            : this(root, live, currentSnapFile, focusPath, showInChart, false) { }

        /// <summary>Compares two trees from outside (two JSON reports, e.g. of two servers or two dates).</summary>
        public DiffForm(SnapNode older, string olderLabel, SnapNode newer, string newerLabel, string rootPath)
            : this(rootPath, null, null, null, null, true)
        {
            pairOld = olderLabel; pairNew = newerLabel;
            diff = DiffNode.Build(older, newer);
            cur = diff;
            Text = "ScanKet – " + Lang.T("rc_title");
            Fill();
        }

        DiffForm(string root, FsNode live, string currentSnapFile, string focusPath, Action<string> showInChart, bool pair)
        {
            this.root = root;
            this.live = live;
            this.showInChart = showInChart;
            Text = "ScanKet – " + Lang.T("df_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1180), Theme.S(800));
            MinimumSize = new Size(Theme.S(960), Theme.S(600));
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var snaps = pair ? new List<SnapInfo>() : Snapshots.List(root);
            if (live != null) nowTree = Snapshots.FromTree(live);
            else if (snaps.Count > 0) { nowInfo = snaps[0]; currentSnapFile = snaps[0].File; }
            foreach (var s in snaps) if (!string.Equals(s.File, currentSnapFile, StringComparison.OrdinalIgnoreCase)) baselines.Add(s);

            bBase = Btn(IconKind.History, Theme.Orange, "");
            bView = Btn(IconKind.None, Theme.Purple, "");
            bFilter = Btn(IconKind.None, Theme.Purple, "");
            bUp = Btn(IconKind.Up, Theme.Cyan, Lang.T("df_up"));
            bShow = Btn(IconKind.Sigma, Theme.Pink, Lang.T("df_show_chart"));
            bExplorer = Btn(IconKind.Folder, Theme.Cyan, Lang.T("m_explorer"));
            bCsv = Btn(IconKind.None, Theme.Purple, "CSV");
            bClear = Btn(IconKind.Trash, Theme.Red, Lang.T("df_clear"));
            bOk = Btn(IconKind.None, Theme.Cyan, Lang.T("ok"));
            bOk.DialogResult = DialogResult.OK;
            CancelButton = bOk;

            list = NeonList.Create();
            list.MultiSelect = true;
            Controls.Add(list);
            TableExport.Attach(list, this, "ScanKet_changes", null);

            tips.SetToolTip(bBase, Lang.T("df_base_tip"));
            tips.SetToolTip(bView, Lang.T("df_view_tip"));
            tips.SetToolTip(bClear, Lang.T("df_clear_tip"));

            bBase.Click += delegate { ChooseBase(); };
            bView.MouseUp += delegate(object s, MouseEventArgs e) { viewIdx = 1 - viewIdx; Fill(); };
            bFilter.MouseUp += delegate(object s, MouseEventArgs e) { filterIdx = ((filterIdx + (e.Button == MouseButtons.Right ? -1 : 1)) % Filters.Length + Filters.Length) % Filters.Length; Fill(); };
            bUp.Click += delegate { if (cur != null && cur.Parent != null) { cur = cur.Parent; Fill(); } };
            bShow.Click += delegate { var p = SelPath(); if (p != null && showInChart != null) { showInChart(p); Close(); } };
            bExplorer.Click += delegate
            {
                var p = SelPath();
                if (p == null) return;
                try
                {
                    if (Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\"");
                    else if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                    else NeonDialog.Info(this, Lang.T("df_title"), Lang.T("df_gone_now"), Theme.Orange);
                }
                catch { }
            };
            bCsv.Click += delegate { TableExport.SaveCsv(list, this, "ScanKet_changes.csv"); };
            bClear.Click += delegate { ClearSnapshots(); };
            list.DoubleClick += delegate
            {
                var d = Sel();
                if (d == null) return;
                if (viewIdx == 0 && d.IsDir && d.Children != null && d.Children.Count > 0) { cur = d; Fill(); }
                else if (viewIdx == 1 && d.IsDir) { cur = d; viewIdx = 0; Fill(); }
            };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Back && cur != null && cur.Parent != null) { cur = cur.Parent; Fill(); e.Handled = true; }
                if (e.KeyCode == Keys.Enter) { var d = Sel(); if (d != null && d.IsDir) { cur = d; viewIdx = 0; Fill(); } e.Handled = true; }
            };
            list.SelectedIndexChanged += delegate { UpdateButtons(); };

            if (pair) return;
            if (baselines.Count > 0) SetBase(baselines[0], RelOf(focusPath));
            else Fill();
        }

        NeonButton Btn(IconKind k, Color c, string text)
        {
            var b = new NeonButton { Icon = k, Accent = c, Text = text };
            Controls.Add(b);
            return b;
        }

        string RelOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string r = root.TrimEnd('\\');
            return path.Length > r.Length && path.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase) ? path.Substring(r.Length + 1) : "";
        }

        void SetBase(SnapInfo b, string focusRel)
        {
            baseInfo = b;
            error = null;
            string keep = focusRel ?? (cur != null ? RelOf(cur.Path(root)) : "");
            try
            {
                Cursor = Cursors.WaitCursor;
                if (nowTree == null && nowInfo != null) nowTree = Snapshots.Load(nowInfo);
                var oldTree = Snapshots.Load(b);
                diff = DiffNode.Build(oldTree, nowTree);
                cur = diff.Find(keep);
            }
            catch (Exception ex) { error = ex.Message; diff = cur = null; }
            finally { Cursor = Cursors.Default; }
            Fill();
        }

        void ChooseBase()
        {
            if (baselines.Count == 0) return;
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(9.5f), ShowImageMargin = false, ForeColor = Theme.Text };
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            foreach (var s in baselines)
            {
                var snap = s;
                var it = new ToolStripMenuItem(s.Label + "  ·  " + Ago(s.Time)) { ForeColor = Theme.Text };
                if (s == baseInfo) it.Font = Theme.Font(9.5f, true);
                it.Click += delegate { SetBase(snap, null); };
                m.Items.Add(it);
            }
            m.Show(bBase, new Point(0, bBase.Height));
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalDays >= 1) return Lang.F("df_days_ago", (int)d.TotalDays);
            if (d.TotalHours >= 1) return Lang.F("df_hours_ago", (int)d.TotalHours);
            return Lang.F("df_min_ago", Math.Max(1, (int)d.TotalMinutes));
        }

        public static string Signed(long v)
        {
            if (v == 0) return "±0";
            return (v > 0 ? "+" : "−") + Theme.Size(Math.Abs(v));
        }

        // ---------------- table ----------------
        bool Pass(DiffNode d, long v)
        {
            switch (Filters[filterIdx])
            {
                case "grew": return v > 0;
                case "shrank": return v < 0;
                case "added": return d.Added;
                case "removed": return d.Removed;
                default: return true;
            }
        }

        void Fill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Columns.Clear();
            bool flat = viewIdx == 1;
            list.Columns.Add(Lang.T(flat ? "df_col_where" : "df_col_name"), Theme.S(300));
            if (flat) list.Columns.Add(Lang.T("du_col_folder"), Theme.S(340));
            list.Columns.Add(Lang.T("df_col_was"), Theme.S(110), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("df_col_now"), Theme.S(110), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T(flat ? "df_col_own" : "df_col_change"), Theme.S(130), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("df_col_note"), Theme.S(140));
            if (cur != null)
            {
                var rows = new List<DiffNode>();
                if (flat) rows = DiffNode.Hotspots(cur, 1024 * 1024, 2000);
                else if (cur.Children != null) rows.AddRange(cur.Children);
                var shown = new List<DiffNode>();
                foreach (var d in rows) if (Pass(d, Val(d, flat))) shown.Add(d);
                if (!flat)
                    shown.Sort(delegate(DiffNode a, DiffNode b)
                    {
                        if (Filters[filterIdx] == "shrank" || Filters[filterIdx] == "removed") return a.Delta.CompareTo(b.Delta);
                        int c = b.Delta.CompareTo(a.Delta);
                        return c != 0 ? c : Math.Max(b.New, b.Old).CompareTo(Math.Max(a.New, a.Old));
                    });
                foreach (var d in shown)
                {
                    long v = Val(d, flat);
                    string name = (d.IsDir ? "▸ " : "") + (flat && d.Parent == null ? root : d.Name);
                    var cells = new List<string> { name };
                    if (flat) cells.Add(d.Parent != null ? d.Parent.Path(root) : "");
                    cells.Add(d.Old < 0 ? "–" : Theme.Size(d.Old));
                    cells.Add(d.New < 0 ? "–" : Theme.Size(d.New));
                    cells.Add(Signed(v));
                    cells.Add(d.Added ? Lang.T("df_new") : d.Removed ? Lang.T("df_gone") : flat && d.IsDir ? Lang.T("df_small_files") : "");
                    Color? col = d.Added ? Theme.Pink : d.Removed ? Theme.Purple : v > 0 ? Theme.Orange : v < 0 ? Theme.Lime : (Color?)Theme.TextDim;
                    list.Items.Add(new ListViewItem(cells.ToArray()) { Tag = new RowTag { Data = d, Color = col } });
                }
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            NeonList.Fit(list, 0);
            bView.Text = Lang.F("df_view", Lang.T(viewIdx == 0 ? "df_view_tree" : "df_view_flat"));
            bFilter.Text = Lang.F("du_show", Lang.T("df_f_" + Filters[filterIdx]));
            bBase.Text = pairOld != null ? Lang.F("rc_pair", pairOld, pairNew) : baseInfo != null ? Lang.F("df_base", baseInfo.Time.ToString("g"), Ago(baseInfo.Time)) : Lang.T("df_no_base_btn");
            UpdateButtons();
            PerformLayout();
            Invalidate();
        }

        static long Val(DiffNode d, bool flat) { return flat && d.IsDir ? d.Own : d.Delta; }

        DiffNode Sel() { return list.SelectedItems.Count > 0 ? ((RowTag)list.SelectedItems[0].Tag).Data as DiffNode : null; }

        string SelPath()
        {
            var d = Sel() ?? cur;
            return d != null ? d.Path(root) : null;
        }

        void UpdateButtons()
        {
            bool has = diff != null;
            bBase.Enabled = baselines.Count > 0;
            bView.Enabled = bFilter.Enabled = bCsv.Enabled = has;
            bUp.Enabled = has && viewIdx == 0 && cur != null && cur.Parent != null;
            bUp.Visible = viewIdx == 0;
            string p = has ? SelPath() : null;
            bExplorer.Enabled = p != null;
            var s = has ? (Sel() ?? cur) : null;
            bShow.Enabled = live != null && showInChart != null && s != null && s.New >= 0;
            bClear.Enabled = baselines.Count > 0 || nowInfo != null;
        }

        void ClearSnapshots()
        {
            int n = Snapshots.List(root).Count;
            if (n == 0) return;
            if (!NeonDialog.ConfirmCheck(this, Lang.T("df_clear"), Lang.F("df_clear_q", n, root), Theme.Red, null, Lang.T("df_clear"))) return;
            int k = Snapshots.Clear(root);
            History.Add("snapshots", root, "mode", "clear", "files", History.N(k));
            NeonDialog.Info(this, Lang.T("df_clear"), Lang.F("df_cleared", k), Theme.Lime);
            Close();
        }

        // ---------------- layout / painting ----------------
        int pad { get { return Theme.S(14); } }
        int TilesY { get { return Theme.S(92); } }
        int TilesH { get { return Theme.S(78); } }
        int ToolY { get { return TilesY + TilesH + Theme.S(16); } }
        int PathY { get { return ToolY + Theme.S(46); } }
        int ListY { get { return PathY + Theme.S(30); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int W = ClientSize.Width, H = ClientSize.Height, gap = Theme.S(8), bh = Theme.S(36);
            bBase.SetBounds(pad, ToolY, Theme.S(400), bh);
            bView.SetBounds(bBase.Right + gap, ToolY, Theme.S(270), bh);
            bFilter.SetBounds(bView.Right + gap, ToolY, Theme.S(220), bh);
            bCsv.SetBounds(W - pad - Theme.S(80), ToolY, Theme.S(80), bh);
            int by = H - pad - Theme.S(40);
            bUp.SetBounds(pad, by, Theme.S(130), Theme.S(40));
            int x = viewIdx == 0 ? bUp.Right + gap : pad;
            bShow.SetBounds(x, by, Theme.S(240), Theme.S(40));
            bExplorer.SetBounds(bShow.Right + gap, by, Theme.S(240), Theme.S(40));
            bOk.SetBounds(W - pad - Theme.S(110), by, Theme.S(110), Theme.S(40));
            bClear.SetBounds(bOk.Left - gap * 2 - Theme.S(230), by, Theme.S(230), Theme.S(40));
            list.SetBounds(pad, ListY, W - 2 * pad, Math.Max(Theme.S(80), by - gap - Theme.S(26) - ListY));
            NeonList.Fit(list, 0);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("df_title"), Theme.Font(14f, true), Theme.Yellow, new PointF(pad, Theme.Sf(12)), 90);
            Theme.Text1(g, root, Theme.Font(10f, true), Theme.Cyan, new RectangleF(pad + Theme.Sf(260), Theme.Sf(14), ClientSize.Width - 2 * pad - Theme.Sf(260), Theme.Sf(26)));
            Theme.TextWrap(g, pairOld != null ? Lang.T("rc_note") : Lang.F("df_note", Snapshots.Keep, Theme.Size(Snapshots.FileMin)), Theme.Font(8.5f), Theme.TextDim,
                new RectangleF(pad, Theme.Sf(46), ClientSize.Width - 2 * pad, Theme.Sf(40)));

            // tiles: was / now / change
            int W = ClientSize.Width, gap = Theme.S(10), tw = (W - 2 * pad - 2 * gap) / 3;
            var d = cur ?? diff;
            string nowLabel = pairNew ?? (live != null ? Lang.T("df_now_scan") : nowInfo != null ? nowInfo.Time.ToString("g") : "");
            Tile(g, new Rectangle(pad, TilesY, tw, TilesH), Lang.T("df_col_was") + (pairOld != null ? "  ·  " + pairOld : baseInfo != null ? "  ·  " + baseInfo.Time.ToString("g") : ""),
                d == null || d.Old < 0 ? "–" : Theme.Size(d.Old), Theme.Purple);
            Tile(g, new Rectangle(pad + tw + gap, TilesY, tw, TilesH), Lang.T("df_col_now") + "  ·  " + nowLabel,
                d == null || d.New < 0 ? "–" : Theme.Size(d.New), Theme.Cyan);
            long delta = d != null ? d.Delta : 0;
            Tile(g, new Rectangle(pad + 2 * (tw + gap), TilesY, W - 2 * pad - 2 * (tw + gap), TilesH), Lang.T("df_col_change"),
                d == null ? "–" : Signed(delta), delta > 0 ? Theme.Orange : delta < 0 ? Theme.Lime : Theme.TextDim);

            // path / hint line
            string line = error != null ? Lang.T("error") + ": " + error
                : diff == null ? Lang.T(baselines.Count == 0 ? "df_first" : "df_pick")
                : viewIdx == 0 ? (cur != null ? cur.Path(root) : root) + "   ·   " + Lang.T("df_tree_hint")
                : Lang.T("df_flat_hint");
            Theme.Text1(g, line, Theme.Font(9f, true), error != null ? Theme.Red : diff == null ? Theme.Yellow : Theme.Cyan,
                new RectangleF(pad, PathY, W - 2 * pad, Theme.Sf(24)));
            if (diff != null && !list.Visible)
                Theme.TextWrap(g, Lang.T("df_nothing"), Theme.Font(10f), Theme.TextDim, new RectangleF(pad + Theme.Sf(20), ListY + Theme.Sf(30), W - 2 * pad - Theme.Sf(40), Theme.Sf(80)));
            if (diff == null && baselines.Count == 0)
                Theme.TextWrap(g, Lang.T("df_first_long"), Theme.Font(10f), Theme.TextDim, new RectangleF(pad + Theme.Sf(20), ListY + Theme.Sf(30), W - 2 * pad - Theme.Sf(40), Theme.Sf(120)));
        }

        void Tile(Graphics g, Rectangle r, string title, string value, Color c)
        {
            using (var p = Theme.Round(r, Theme.Sf(10)))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.A(c, 150), 1.3f)) g.DrawPath(pen, p);
            }
            Theme.Text1(g, title, Theme.Font(8.5f, true), c, new RectangleF(r.X + Theme.Sf(12), r.Y + Theme.Sf(6), r.Width - Theme.Sf(24), Theme.Sf(22)));
            Theme.Text1(g, value, Theme.Font(17f, true), Theme.Text, new RectangleF(r.X + Theme.Sf(12), r.Y + Theme.Sf(28), r.Width - Theme.Sf(24), Theme.Sf(44)));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
