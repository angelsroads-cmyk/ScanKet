// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Cleaner window: tick groups on the left, Analyze shows what would go, Clean removes only what is ticked.</summary>
    public class CleanerForm : Form
    {
        readonly bool isAdmin;
        readonly List<CleanTarget> targets;
        readonly Panel side;
        readonly List<NeonCheck> checks = new List<NeonCheck>();
        readonly Dictionary<string, NeonCheck> regChecks = new Dictionary<string, NeonCheck>();
        readonly ListView list;
        readonly NeonButton bAnalyze, bClean, bAdmin, bAll, bNone, bHistory;
        readonly ToolTip tips = new ToolTip();
        Thread worker;
        volatile bool cancel;
        bool analyzed;
        long foundBytes, foundFiles;
        int foundReg;
        string message = "", progress = "";
        Color messageColor;
        List<RegIssue> regIssues = new List<RegIssue>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
        public event Action RestartRequested;

        public CleanerForm(bool admin)
        {
            isAdmin = admin;
            Text = "ScanKet – " + Lang.T("c_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1060), Theme.S(740));
            MinimumSize = new Size(Theme.S(860), Theme.S(600));
            ShowInTaskbar = false;
            // no size grip: WinForms hit-tests it with unsigned coordinates, so on a monitor left of / above the
            // primary one (negative coordinates) every click in a maximized dialog was eaten as "resize corner"
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            messageColor = Theme.TextDim;

            side = new Panel { AutoScroll = true, BackColor = Theme.Panel };
            NeonScroll.Attach(side);
            Controls.Add(side);
            targets = Cleaner.Targets();
            int y = Theme.S(6);
            string group = null;
            foreach (var t in targets)
            {
                if (t.Group != group) { group = t.Group; y = AddHeader(Lang.T(group), y); }
                string desc = t.Desc + (t.Admin && !isAdmin ? "  " + Lang.T("c_admin_tag") : "");
                var c = AddCheck(t.Title, desc, t.Default && !(t.Admin && !isAdmin), t, ref y);
                c.Enabled = !(t.Admin && !isAdmin);
            }
            y = AddHeader(Lang.T("c_g_reg"), y);
            foreach (var r in Cleaner.RegCategories)
            {
                bool needAdmin = r == "r_shared" || r == "r_help";
                string desc = Lang.T(r + "_d") + (needAdmin && !isAdmin ? "  " + Lang.T("c_admin_tag") : (r == "r_run" || r == "r_apppaths") && !isAdmin ? "  " + Lang.T("c_hkcu_only") : "");
                var c = AddCheck(Lang.T(r), desc, !(needAdmin && !isAdmin), r, ref y);
                c.Enabled = !(needAdmin && !isAdmin);
                regChecks[r] = c;
            }
            side.Controls.Add(new Control { Height = Theme.S(8), Top = y, Width = 1 });

            bAnalyze = Btn(IconKind.Pulse, Theme.Cyan, Lang.T("c_analyze"));
            bClean = Btn(IconKind.Broom, Theme.Pink, Lang.T("c_clean"));
            bClean.Primary = true;
            bAdmin = Btn(IconKind.Shield, Theme.Orange, Lang.T("h_admin_btn"));
            bAdmin.Visible = !isAdmin && Environment.OSVersion.Version.Major >= 6;
            bAll = Btn(IconKind.Check, Theme.Lime, null);
            bNone = Btn(IconKind.Minus, Theme.Purple, null);
            tips.SetToolTip(bAll, Lang.T("c_all"));
            tips.SetToolTip(bNone, Lang.T("c_none"));
            tips.SetToolTip(bAdmin, Lang.T("admin"));
            bAnalyze.Click += delegate { StartAnalyze(); };
            bClean.Click += delegate { StartClean(); };
            bAdmin.Click += delegate { if (RestartRequested != null) RestartRequested(); };
            bHistory = Btn(IconKind.History, Theme.Cyan, Lang.T("history"));
            bHistory.Click += delegate { ShowHistory(); };
            bAll.Click += delegate { foreach (var c in checks) if (c.Enabled) c.Checked = true; };
            bNone.Click += delegate { foreach (var c in checks) c.Checked = false; };

            list = NeonList.Create();
            list.Columns.Add(Lang.T("c_col_item"), Theme.S(240));
            list.Columns.Add(Lang.T("c_col_details"), Theme.S(380));
            list.Columns.Add(Lang.T("o_col_size"), Theme.S(120), HorizontalAlignment.Right);
            list.DoubleClick += delegate { ShowFiles(); };
            NeonList.CheckChanged += OnRowCheck;
            Controls.Add(list);
            list.Visible = false;
            timer.Tick += delegate { if (worker == null || !worker.IsAlive) timer.Stop(); Invalidate(new Rectangle(0, Theme.S(50), ClientSize.Width, Theme.S(110)), false); };
            UpdateButtons();
        }

        int AddHeader(string text, int y)
        {
            var h = new Caption { Text = text, Top = y + Theme.S(6), Left = Theme.S(10), Height = Theme.S(26) };
            side.Controls.Add(h);
            return h.Bottom + Theme.S(2);
        }

        NeonCheck AddCheck(string title, string desc, bool on, object tag, ref int y)
        {
            var c = new NeonCheck { Text = title, Description = desc, Checked = on, Tag = tag, Accent = Theme.Cyan, BackColor = Theme.Panel, Top = y, Left = Theme.S(6), Height = Theme.S(64) };
            side.Controls.Add(c);
            checks.Add(c);
            c.CheckedChanged += delegate { if (analyzed) { analyzed = false; SetMessage(Lang.T("c_reanalyze"), Theme.TextDim); UpdateButtons(); } };
            y += c.Height + Theme.S(2);
            return c;
        }

        NeonButton Btn(IconKind k, Color c, string text)
        {
            var b = new NeonButton { Icon = k, Accent = c, Text = text };
            Controls.Add(b);
            return b;
        }

        /// <summary>Small group caption in the left list.</summary>
        class Caption : NeonControl
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Panel);
                Theme.Smooth(e.Graphics);
                Theme.GlowText(e.Graphics, Text, Theme.Font(9f, true), Theme.Pink, new PointF(0, Theme.Sf(4)), 60);
            }
        }

        bool Busy { get { return worker != null && worker.IsAlive; } }

        void UpdateButtons()
        {
            bool busy = Busy;
            bAnalyze.Text = busy ? Lang.T("o_stop") : Lang.T("c_analyze");
            bAnalyze.Icon = busy ? IconKind.Stop : IconKind.Pulse;
            bAnalyze.Enabled = true;
            bClean.Enabled = !busy && analyzed && Selected() > 0;
            bAll.Enabled = bNone.Enabled = !busy;
            foreach (var c in checks)
            {
                bool lockAdmin = false;
                var t = c.Tag as CleanTarget;
                if (t != null && t.Admin && !isAdmin) lockAdmin = true;
                string r = c.Tag as string;
                if (r != null && (r == "r_shared" || r == "r_help") && !isAdmin) lockAdmin = true;
                c.Enabled = !busy && !lockAdmin;
            }
        }

        int Selected()
        {
            int n = 0;
            foreach (ListViewItem it in list.Items) { var t = it.Tag as RowTag; if (t != null && t.HasCheck && t.Check) n++; }
            return n;
        }

        void OnRowCheck(ListView l) { if (l == list) { Recount(); UpdateButtons(); Invalidate(); } }

        void Recount()
        {
            foundBytes = 0; foundFiles = 0; foundReg = 0;
            foreach (ListViewItem it in list.Items)
            {
                var t = it.Tag as RowTag;
                if (t == null || !t.HasCheck || !t.Check) continue;
                var ct = t.Data as CleanTarget;
                if (ct != null) { foundBytes += ct.Bytes; foundFiles += ct.Count; }
                if (t.Data is RegIssue) foundReg++;
            }
        }

        // ---------------- work ----------------
        void StartAnalyze()
        {
            if (Busy) { cancel = true; return; }
            cancel = false;
            analyzed = false;
            list.Items.Clear();
            list.Visible = false;
            var chosen = new List<CleanTarget>();
            var regCats = new List<string>();
            foreach (var c in checks)
            {
                if (!c.Checked || !c.Enabled) continue;
                var t = c.Tag as CleanTarget;
                if (t != null) chosen.Add(t); else regCats.Add((string)c.Tag);
            }
            SetMessage("", Theme.TextDim);
            Run(delegate
            {
                foreach (var t in chosen)
                {
                    if (cancel) break;
                    progress = t.Title;
                    Cleaner.Analyze(t, isAdmin, delegate { return cancel; });
                }
                List<RegIssue> issues = new List<RegIssue>();
                if (!cancel && regCats.Count > 0) { progress = Lang.T("c_g_reg"); issues = Cleaner.ScanRegistry(regCats, isAdmin); }
                return delegate
                {
                    regIssues = issues;
                    FillList(chosen);
                    analyzed = !cancel;
                    if (cancel) SetMessage(Lang.T("cancelled"), Theme.Orange);
                    else if (list.Items.Count == 0) SetMessage(Lang.T("c_clean_already"), Theme.Lime);
                    else SetMessage(Lang.T("c_review"), Theme.Cyan);
                };
            });
        }

        void FillList(List<CleanTarget> chosen)
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var t in chosen)
            {
                if (t.Count > 0)
                    list.Items.Add(new ListViewItem(new[] { t.Title, Lang.F("c_files_fmt", Theme.Count(t.Count)), Theme.Size(t.Bytes) })
                    { Tag = new RowTag { HasCheck = true, Data = t, Bold = true } });
                else if (t.Note != null)
                    list.Items.Add(new ListViewItem(new[] { t.Title, t.Note, "" }) { Tag = new RowTag { Color = Theme.Orange } });
            }
            foreach (var i in regIssues)
                list.Items.Add(new ListViewItem(new[] { Lang.T(i.Category), i.Display, Lang.F("c_missing", i.Path) }) { Tag = new RowTag { HasCheck = true, Data = i } });
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            NeonList.Fit(list, 1);
            Recount();
            UpdateButtons();
        }

        void StartClean()
        {
            if (Busy || !analyzed) return;
            var files = new List<CleanTarget>();
            var regs = new List<RegIssue>();
            foreach (ListViewItem it in list.Items)
            {
                var t = it.Tag as RowTag;
                if (t == null || !t.HasCheck || !t.Check) continue;
                if (t.Data is CleanTarget) files.Add((CleanTarget)t.Data);
                else if (t.Data is RegIssue) regs.Add((RegIssue)t.Data);
            }
            if (files.Count == 0 && regs.Count == 0) return;
            long bytes = 0, count = 0;
            bool recycle = false;
            foreach (var t in files) { bytes += t.Bytes; count += t.Count; if (t.Recycle) recycle = true; }
            string text = Lang.F("c_confirm", Theme.Count(count), Theme.Size(bytes), regs.Count);
            if (recycle) text += "\n\n" + Lang.T("c_confirm_recycle");
            if (regs.Count > 0) text += "\n\n" + Lang.T("c_confirm_reg");
            if (!NeonDialog.Confirm(this, Lang.T("c_clean"), text, Theme.Pink)) return;
            cancel = false;
            Run(delegate
            {
                long freed = 0, del = 0, skip = 0;
                foreach (var t in files)
                {
                    if (cancel) break;
                    progress = t.Title;
                    long d, s;
                    freed += Cleaner.Clean(t, delegate { return cancel; }, out d, out s);
                    del += d; skip += s;
                }
                int regFixed = 0;
                string backup = null, err = null;
                if (!cancel && regs.Count > 0) { progress = Lang.T("c_g_reg"); regFixed = Cleaner.FixRegistry(regs, out backup, out err); }
                return delegate
                {
                    list.Items.Clear();
                    list.Visible = false;
                    analyzed = false;
                    string m = Lang.F("c_result", Theme.Size(freed), Theme.Count(del), Theme.Count(skip));
                    if (regs.Count > 0) m += "  ·  " + Lang.F("c_result_reg", regFixed);
                    SetMessage(m, err != null ? Theme.Orange : Theme.Lime);
                    lastBackup = backup;
                    var names = new List<string>();
                    foreach (var t in files) names.Add(t.Title);
                    History.Add("clean", "clean", "freed", History.N(freed), "files", History.N(del), "skipped", History.N(skip),
                        "reg", History.N(regFixed), "backup", backup ?? "", "groups", string.Join(", ", names.ToArray()), "cancel", cancel ? "1" : "0");
                    if (err != null) NeonDialog.Info(this, Lang.T("c_title"), err, Theme.Orange);
                    else if (backup != null && regFixed > 0) NeonDialog.Saved(this, Lang.T("c_title"), Lang.F("c_backup_done", backup), backup, false);
                };
            });
        }

        string lastBackup;

        void ShowHistory()
        {
            var cols = new List<HistCol>
            {
                new HistCol(Lang.T("hist_freed"), 120, true, delegate(HistRec r, HistRec p) { return Theme.Size(Math.Max(0, r.L("freed"))) + (r["cancel"] == "1" ? "  ✕" : ""); }),
                new HistCol(Lang.T("hist_files"), 110, true, delegate(HistRec r, HistRec p) { return Theme.Count(Math.Max(0, r.L("files"))); }),
                new HistCol(Lang.T("hist_skipped"), 110, true, delegate(HistRec r, HistRec p) { return Theme.Count(Math.Max(0, r.L("skipped"))); }),
                new HistCol(Lang.T("c_g_reg"), 90, true, delegate(HistRec r, HistRec p) { return Theme.Count(Math.Max(0, r.L("reg"))); }),
                new HistCol(Lang.T("hist_what"), 300, false, delegate(HistRec r, HistRec p) { return r["groups"]; }),
                new HistCol(Lang.T("hist_backup"), 260, false, delegate(HistRec r, HistRec p) { return r["backup"]; })
            };
            using (var f = new HistoryForm(Lang.T("c_title") + " – " + Lang.T("history"), "clean", cols)) f.ShowDialog(this);
        }

        void Run(Func<MethodInvoker> work)
        {
            worker = new Thread(delegate()
            {
                MethodInvoker done = null;
                try { done = work(); }
                catch (Exception ex) { string msg = ex.Message; done = delegate { SetMessage(Lang.T("error") + ": " + msg, Theme.Red); }; }
                try { BeginInvoke((MethodInvoker)delegate { worker = null; progress = ""; try { if (done != null) done(); } finally { UpdateButtons(); Invalidate(); } }); } catch { }
            });
            worker.IsBackground = true;
            worker.Start();
            timer.Start();
            UpdateButtons();
        }

        void ShowFiles()
        {
            if (list.SelectedItems.Count == 0) return;
            var t = ((RowTag)list.SelectedItems[0].Tag).Data as CleanTarget;
            if (t == null || t.Files.Count == 0) return;
            using (var d = new ListDialog(t.Title, new[] { Lang.T("col_path"), Lang.T("col_size") }, new[] { 620, 120 }))
            {
                int n = 0;
                foreach (var kv in t.Files)
                {
                    if (++n > 20000) break;
                    d.List.Items.Add(new ListViewItem(new[] { kv.Key, Theme.Size(kv.Value) }));
                }
                d.ShowDialog(this);
            }
        }

        void SetMessage(string m, Color c) { message = m ?? ""; messageColor = c; Invalidate(); }

        // ---------------- layout / painting ----------------
        int pad { get { return Theme.S(14); } }
        int SideW { get { return Theme.S(340); } }
        int Top0 { get { return Theme.S(58); } }
        int SumH { get { return Theme.S(96); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int W = ClientSize.Width, H = ClientSize.Height, bh = Theme.S(40), gap = Theme.S(8);
            int sideH = H - Top0 - pad - bh - gap;
            side.SetBounds(pad, Top0, SideW, sideH);
            int cw = side.ClientSize.Width - Theme.S(12);
            foreach (Control c in side.Controls) c.Width = cw;
            bAll.SetBounds(pad, H - pad - bh, bh, bh);
            bNone.SetBounds(pad + bh + gap, H - pad - bh, bh, bh);
            int x = pad + SideW + Theme.S(14), w = W - x - pad;
            int bw = Theme.S(190);
            bClean.SetBounds(W - pad - bw, H - pad - bh, bw, bh);
            bAnalyze.SetBounds(bClean.Left - gap - bw, H - pad - bh, bw, bh);
            bHistory.SetBounds(W - pad - Theme.S(150), Theme.S(10), Theme.S(150), Theme.S(38));
            bAdmin.SetBounds(bHistory.Left - Theme.S(8) - Theme.S(250), Theme.S(10), Theme.S(250), Theme.S(38));
            int ly = Top0 + SumH + Theme.S(12);
            list.SetBounds(x, ly, w, Math.Max(Theme.S(80), H - ly - pad - bh - gap - Theme.S(30)));
            NeonList.Fit(list, 1);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("c_title"), Theme.Font(14f, true), Theme.Cyan, new PointF(pad, Theme.Sf(12)), 90);
            using (var pen = new Pen(Theme.A(Theme.Pink, 120))) g.DrawRectangle(pen, side.Left - 1, side.Top - 1, side.Width + 1, side.Height + 1);

            int x = pad + SideW + Theme.S(14), w = ClientSize.Width - x - pad;
            var sr = new Rectangle(x, Top0, w, SumH);
            Color ac = analyzed && (foundBytes > 0 || foundReg > 0) ? Theme.Pink : Theme.Cyan;
            Theme.DrawPanel(g, sr, ac, Lang.T("c_found"));
            string num, unit;
            Theme.SplitSize(foundBytes, out num, out unit);
            if (!analyzed && !Busy) { num = "--"; unit = ""; }
            float dh = Theme.Sf(40);
            float nw = SevenSeg.Draw(g, num, sr.X + Theme.Sf(18), sr.Y + Theme.Sf(38), dh, ac);
            Theme.GlowText(g, unit, Theme.Font(14f, true), ac, new PointF(sr.X + Theme.Sf(26) + nw, sr.Y + Theme.Sf(54)), 50);
            string sub = analyzed ? Lang.F("c_summary", Theme.Count(foundFiles), foundReg) : (Busy ? progress : Lang.T("c_hint"));
            Theme.TextWrap(g, sub, Theme.Font(9f), Theme.Text, new RectangleF(sr.X + Theme.Sf(220), sr.Y + Theme.Sf(38), sr.Width - Theme.Sf(236), sr.Height - Theme.Sf(44)));

            if (!list.Visible)
            {
                var pr = list.Bounds;
                Theme.DrawPanel(g, pr, Theme.Lime, Lang.T("c_safe_title"));
                Theme.TextWrap(g, Busy ? progress : Lang.T("c_safety"), Theme.Font(9.5f), Theme.Text, new RectangleF(pr.X + Theme.Sf(18), pr.Y + Theme.Sf(40), pr.Width - Theme.Sf(36), pr.Height - Theme.Sf(48)));
            }
            float my = list.Bottom + Theme.Sf(6);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(messageColor))
                g.DrawString(message, Theme.Font(9f, true), b, new RectangleF(x, my, w, Theme.Sf(24)), sf);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (Busy) cancel = true; else Close(); return true; }
            if (keyData == Keys.F5 && !Busy) { StartAnalyze(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Busy) { cancel = true; var w = worker; if (w != null) w.Join(10000); }
            timer.Stop();
            NeonList.CheckChanged -= OnRowCheck;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) { tips.Dispose(); timer.Dispose(); } base.Dispose(disposing); }
    }
}
