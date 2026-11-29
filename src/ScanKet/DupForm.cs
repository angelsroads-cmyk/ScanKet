// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Duplicate finder. Safety first: reference folders are never touched, every group always keeps at least
    /// one copy, the Recycle Bin is the default, quarantine and undo are available, every action is journaled.</summary>
    public class DupForm : Form
    {
        static readonly long[] MinSizes = { 1024, 100 * 1024, 1024 * 1024, 10 * 1024 * 1024, 100 * 1024 * 1024 };
        static readonly string[] KindsList = { "all", "image", "video", "audio", "doc", "archive" };
        static readonly string[] Sorts = { "wasted", "size", "count", "name", "type" };

        readonly ListView folders, list;
        readonly NeonButton bAdd, bRemove, bMin, bKind, bStart, bJournal, bSort, bShow, bRule, bApplyRule, bAllGroups, bNoGroups, bRecycle, bQuarantine, bForever, bCsv;
        readonly NeonCheck cHidden, cSystem;
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
        int minIdx, kindIdx, sortIdx, showIdx, ruleIdx;
        List<DupGroup> groups;
        DupEngine engine;
        Thread worker;
        string message = "";
        Color messageColor = Theme.TextDim;
        volatile bool cancelOp;
        int opDone, opTotal;

        public DupForm(string startFolder)
        {
            Text = "ScanKet – " + Lang.T("du_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1180), Theme.S(780));
            MinimumSize = new Size(Theme.S(900), Theme.S(620));
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            minIdx = Clamp(Settings.GetInt("du_min", 2), MinSizes.Length);
            kindIdx = Clamp(Settings.GetInt("du_kind", 0), KindsList.Length);
            ruleIdx = Clamp(Settings.GetInt("du_rule", 0), DupMarker.Rules.Length);

            folders = NeonList.Create();
            folders.Columns.Add(Lang.T("du_col_folder"), Theme.S(400));
            bAdd = Btn(IconKind.Plus, Theme.Cyan, Lang.T("du_add"));
            bRemove = Btn(IconKind.Minus, Theme.Purple, Lang.T("du_remove"));
            bMin = Btn(IconKind.None, Theme.Purple, "");
            bKind = Btn(IconKind.None, Theme.Purple, "");
            cHidden = new NeonCheck { Text = Lang.T("du_hidden"), Accent = Theme.Orange, Checked = Settings.Get("du_hidden", "0") == "1" };
            cSystem = new NeonCheck { Text = Lang.T("du_system"), Accent = Theme.Red, Checked = false };
            bStart = Btn(IconKind.Twins, Theme.Lime, Lang.T("du_start"));
            bStart.Primary = true;
            bJournal = Btn(IconKind.History, Theme.Cyan, Lang.T("du_journal"));
            bSort = Btn(IconKind.None, Theme.Purple, "");
            bShow = Btn(IconKind.None, Theme.Purple, "");
            bRule = Btn(IconKind.None, Theme.Orange, "");
            bApplyRule = Btn(IconKind.Check, Theme.Orange, Lang.T("du_apply_rule"));
            bAllGroups = Btn(IconKind.Check, Theme.Cyan, Lang.T("du_all_groups"));
            bNoGroups = Btn(IconKind.Minus, Theme.Cyan, Lang.T("du_no_groups"));
            bRecycle = Btn(IconKind.Trash, Theme.Orange, Lang.T("du_recycle"));
            bRecycle.Primary = true;
            bQuarantine = Btn(IconKind.Folder, Theme.Cyan, Lang.T("du_quarantine"));
            bForever = Btn(IconKind.Trash, Theme.Red, Lang.T("du_forever"));
            bCsv = Btn(IconKind.None, Theme.Purple, "CSV");
            Controls.AddRange(new Control[] { folders, cHidden, cSystem });

            list = NeonList.Create();
            list.Columns.Add(Lang.T("du_col_file"), Theme.S(300));
            list.Columns.Add(Lang.T("du_col_folder"), Theme.S(380));
            list.Columns.Add(Lang.T("size"), Theme.S(100), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("du_col_date"), Theme.S(140));
            list.Columns.Add(Lang.T("du_col_status"), Theme.S(170));
            list.Visible = false;
            Controls.Add(list);

            tips.SetToolTip(bMin, Lang.T("du_min_tip"));
            tips.SetToolTip(bKind, Lang.T("du_kind_tip"));
            tips.SetToolTip(bRule, Lang.T("du_rule_tip"));
            tips.SetToolTip(bQuarantine, Lang.T("du_quarantine_tip"));
            tips.SetToolTip(bRecycle, Lang.T("du_recycle_tip"));
            tips.SetToolTip(bForever, Lang.T("du_forever_tip"));
            tips.SetToolTip(bCsv, Lang.T("du_csv_tip"));

            bAdd.Click += delegate { AddFolder(null); };
            bRemove.Click += delegate { foreach (ListViewItem it in folders.SelectedItems) folders.Items.Remove(it); UpdateButtons(); };
            bMin.MouseUp += delegate(object s, MouseEventArgs e) { if (Busy) return; minIdx = Wrap(minIdx + (e.Button == MouseButtons.Right ? -1 : 1), MinSizes.Length); Save(); UpdateTexts(); };
            bKind.MouseUp += delegate(object s, MouseEventArgs e) { if (Busy) return; kindIdx = Wrap(kindIdx + (e.Button == MouseButtons.Right ? -1 : 1), KindsList.Length); Save(); UpdateTexts(); };
            bSort.MouseUp += delegate(object s, MouseEventArgs e) { sortIdx = Wrap(sortIdx + (e.Button == MouseButtons.Right ? -1 : 1), Sorts.Length); UpdateTexts(); Fill(); };
            bShow.MouseUp += delegate(object s, MouseEventArgs e) { showIdx = Wrap(showIdx + (e.Button == MouseButtons.Right ? -1 : 1), KindsList.Length); UpdateTexts(); Fill(); };
            bRule.MouseUp += delegate(object s, MouseEventArgs e) { ruleIdx = Wrap(ruleIdx + (e.Button == MouseButtons.Right ? -1 : 1), DupMarker.Rules.Length); Save(); UpdateTexts(); };
            bApplyRule.Click += delegate { if (groups == null) return; DupMarker.Apply(groups, DupMarker.Rules[ruleIdx], FolderOrder()); Fill(); };
            bAllGroups.Click += delegate { SetGroups(true); };
            bNoGroups.Click += delegate { SetGroups(false); };
            bStart.Click += delegate { if (Busy) { if (engine != null) engine.Cancel = true; cancelOp = true; } else StartScan(); };
            bJournal.Click += delegate { using (var f = new DupJournalForm()) f.ShowDialog(this); };
            bRecycle.Click += delegate { Act("recycle"); };
            bQuarantine.Click += delegate { Act("quarantine"); };
            bForever.Click += delegate { Act("permanent"); };
            bCsv.Click += delegate { ExportCsv(); };
            list.DoubleClick += delegate
            {
                if (list.SelectedItems.Count == 0) return;
                var f = ((RowTag)list.SelectedItems[0].Tag).Data as DupFile;
                if (f != null) try { Process.Start("explorer.exe", "/select,\"" + f.Path + "\""); } catch { }
            };
            NeonList.CheckChanged += OnCheckChanged;
            timer.Tick += delegate { Invalidate(new Rectangle(0, BottomY, ClientSize.Width, ClientSize.Height - BottomY)); };

            if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder)) AddFolder(startFolder);
            UpdateTexts();
            UpdateButtons();
            SetMessage(Lang.T("du_intro"), Theme.TextDim);
        }

        NeonButton Btn(IconKind k, Color c, string text)
        {
            var b = new NeonButton { Icon = k, Accent = c, Text = text };
            Controls.Add(b);
            return b;
        }

        static int Clamp(int v, int n) { return v < 0 || v >= n ? 0 : v; }
        static int Wrap(int v, int n) { return ((v % n) + n) % n; }
        bool Busy { get { return worker != null; } }

        void Save()
        {
            Settings.Set("du_min", minIdx); Settings.Set("du_kind", kindIdx); Settings.Set("du_rule", ruleIdx);
            Settings.Set("du_hidden", cHidden.Checked ? "1" : "0");
            Settings.Save();
        }

        static string KindName(string k) { return Lang.T("du_kind_" + k); }

        void UpdateTexts()
        {
            bMin.Text = Lang.F("du_min", Theme.Size(MinSizes[minIdx]));
            bKind.Text = Lang.F("du_kind", KindName(KindsList[kindIdx]));
            bSort.Text = Lang.F("du_sort", Lang.T("du_sort_" + Sorts[sortIdx]));
            bShow.Text = Lang.F("du_show", KindName(KindsList[showIdx]));
            bRule.Text = Lang.F("du_rule", Lang.T("du_rule_" + DupMarker.Rules[ruleIdx]));
            bStart.Text = Busy ? Lang.T("stop") : Lang.T("du_start");
            bStart.Icon = Busy ? IconKind.Stop : IconKind.Twins;
            Invalidate();
        }

        void UpdateButtons()
        {
            bool idle = !Busy, has = groups != null && groups.Count > 0;
            foreach (var b in new[] { bAdd, bRemove, bMin, bKind }) b.Enabled = idle;
            cHidden.Enabled = cSystem.Enabled = idle;
            bStart.Enabled = Busy || folders.Items.Count > 0;
            foreach (var b in new[] { bSort, bShow, bRule, bApplyRule, bAllGroups, bNoGroups, bCsv }) b.Enabled = idle && has;
            int files; long bytes; int gs;
            Count(out files, out bytes, out gs);
            foreach (var b in new[] { bRecycle, bQuarantine, bForever }) b.Enabled = idle && files > 0;
            UpdateTexts();
        }

        // ---------------- folders ----------------
        void AddFolder(string path)
        {
            if (path == null)
                using (var d = new FolderBrowserDialog { Description = Lang.T("du_add"), ShowNewFolderButton = false })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    path = d.SelectedPath;
                }
            foreach (ListViewItem it in folders.Items) if (string.Equals(((RowTag)it.Tag).Data as string, path, StringComparison.OrdinalIgnoreCase)) return;
            folders.Items.Add(new ListViewItem(path) { Tag = new RowTag { HasCheck = true, Check = false, Data = path } });
            NeonList.Fit(folders, 0);
            UpdateButtons();
        }

        List<string> FolderOrder()
        {
            var l = new List<string>();
            foreach (ListViewItem it in folders.Items) l.Add((string)((RowTag)it.Tag).Data);
            return l;
        }

        // ---------------- scan ----------------
        void StartScan()
        {
            if (folders.Items.Count == 0) return;
            if (cSystem.Checked && !NeonDialog.ConfirmCheck(this, Lang.T("du_title"), Lang.T("du_system_warn"), Theme.Red, null, Lang.T("du_start"))) return;
            Save();
            var o = new DupOptions { MinSize = MinSizes[minIdx], Kind = KindsList[kindIdx], Hidden = cHidden.Checked, SystemFolders = cSystem.Checked };
            foreach (ListViewItem it in folders.Items)
            {
                var t = (RowTag)it.Tag;
                o.Folders.Add((string)t.Data);
                if (t.Check) o.RefFolders.Add((string)t.Data);
            }
            groups = null;
            list.Items.Clear();
            engine = new DupEngine();
            var eng = engine;
            var order = FolderOrder();
            string rule = DupMarker.Rules[ruleIdx];
            var sw = Stopwatch.StartNew();
            worker = new Thread(delegate()
            {
                List<DupGroup> res = null; string err = null;
                try { res = eng.Run(o); if (!eng.Cancel) DupMarker.Apply(res, rule, order); } catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        worker = null; timer.Stop();
                        if (err != null) { SetMessage(Lang.T("error") + ": " + err, Theme.Red); UpdateButtons(); return; }
                        if (eng.Cancel) { SetMessage(Lang.T("cancelled"), Theme.Orange); UpdateButtons(); return; }
                        groups = res;
                        long wasted = 0; foreach (var g in res) wasted += g.Wasted;
                        SetMessage(res.Count == 0 ? Lang.F("du_none_found", Theme.Count(eng.Seen)) :
                            Lang.F("du_found", Theme.Count(res.Count), Theme.Size(wasted), Theme.Count(eng.Seen), sw.Elapsed.TotalSeconds.ToString("0.0")), res.Count == 0 ? Theme.Lime : Theme.Cyan);
                        History.Add("dupes", "scan", "mode", "scan", "groups", History.N(res.Count), "bytes", History.N(wasted), "files", History.N(eng.Seen), "folders", string.Join("; ", o.Folders.ToArray()));
                        Fill();
                        UpdateButtons();
                    });
                }
                catch { }
            });
            worker.IsBackground = true;
            worker.Start();
            timer.Start();
            UpdateButtons();
        }

        // ---------------- results ----------------
        List<DupGroup> VisibleGroups()
        {
            var l = new List<DupGroup>();
            if (groups == null) return l;
            string k = KindsList[showIdx];
            foreach (var g in groups) if (g.Files.Count > 1 && (k == "all" || g.Kind == k)) l.Add(g);
            switch (Sorts[sortIdx])
            {
                case "size": l.Sort(delegate(DupGroup a, DupGroup b) { return b.Size.CompareTo(a.Size); }); break;
                case "count": l.Sort(delegate(DupGroup a, DupGroup b) { return b.Files.Count.CompareTo(a.Files.Count); }); break;
                case "name": l.Sort(delegate(DupGroup a, DupGroup b) { return string.Compare(a.Files[0].Name, b.Files[0].Name, StringComparison.CurrentCultureIgnoreCase); }); break;
                case "type": l.Sort(delegate(DupGroup a, DupGroup b) { int c = string.Compare(a.Files[0].Ext, b.Files[0].Ext, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : b.Wasted.CompareTo(a.Wasted); }); break;
                default: l.Sort(delegate(DupGroup a, DupGroup b) { return b.Wasted.CompareTo(a.Wasted); }); break;
            }
            return l;
        }

        const int MaxGroupsShown = 4000;

        void Fill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            int shown = 0;
            foreach (var g in VisibleGroups())
            {
                if (++shown > MaxGroupsShown) break;
                var head = new ListViewItem(new[] { GroupTitle(g), "", Theme.Size(g.Size), "", Lang.F("du_wasted", Theme.Size(g.Wasted)) })
                { Tag = new RowTag { HasCheck = true, Check = g.Include, Bold = true, Color = g.Include ? Theme.Cyan : Theme.TextDim, Data = g } };
                list.Items.Add(head);
                foreach (var f in g.Files)
                {
                    var it = new ListViewItem(new[] { f.Name, f.Folder, Theme.Size(f.Size), f.Modified.ToLocalTime().ToString("g"), "" })
                    { Tag = new RowTag { HasCheck = !f.Reference, Check = f.Mark, Data = f } };
                    Style(it, f);
                    list.Items.Add(it);
                }
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            NeonList.Fit(list, 1);
            UpdateButtons();
            Invalidate();
        }

        static string GroupTitle(DupGroup g)
        {
            return Lang.F("du_group", g.Id, g.Files.Count) + "  ·  " + g.Files[0].Name;
        }

        void Style(ListViewItem it, DupFile f)
        {
            var t = (RowTag)it.Tag;
            bool inc = f.Group.Include;
            if (f.Reference) { it.SubItems[4].Text = "◆ " + Lang.T("du_st_ref"); t.Color = inc ? Theme.Lime : Theme.TextDim; }
            else if (f.Mark) { it.SubItems[4].Text = "✕ " + Lang.T("du_st_remove"); t.Color = inc ? Theme.Orange : Theme.TextDim; }
            else { it.SubItems[4].Text = "★ " + Lang.T("du_st_keep"); t.Color = inc ? Theme.Text : Theme.TextDim; }
        }

        void OnCheckChanged(ListView lv)
        {
            if (lv == folders) { UpdateButtons(); return; }
            if (lv != list) return;
            bool refused = false;
            foreach (ListViewItem it in list.Items)
            {
                var t = (RowTag)it.Tag;
                var g = t.Data as DupGroup;
                if (g != null)
                {
                    if (g.Include != t.Check) { g.Include = t.Check; t.Color = g.Include ? Theme.Cyan : Theme.TextDim; RestyleGroup(g); }
                    continue;
                }
                var f = t.Data as DupFile;
                if (f == null || f.Mark == t.Check) continue;
                if (t.Check)
                {
                    // at least one copy of every group must stay
                    int keep = 0;
                    foreach (var x in f.Group.Files) if (!x.Mark && x != f) keep++;
                    if (keep == 0) { t.Check = false; refused = true; continue; }
                }
                f.Mark = t.Check;
                RestyleGroup(f.Group);
            }
            if (refused) SetMessage(Lang.T("du_keep_one"), Theme.Orange);
            list.Invalidate();
            UpdateButtons();
            Invalidate();
        }

        void RestyleGroup(DupGroup g)
        {
            foreach (ListViewItem it in list.Items)
            {
                var f = ((RowTag)it.Tag).Data as DupFile;
                if (f != null && f.Group == g) { ((RowTag)it.Tag).Check = f.Mark; Style(it, f); }
            }
        }

        void SetGroups(bool include)
        {
            foreach (var g in VisibleGroups()) g.Include = include;
            Fill();
        }

        void Count(out int files, out long bytes, out int gs)
        {
            files = 0; bytes = 0; gs = 0;
            if (groups == null) return;
            foreach (var g in groups)
            {
                if (!g.Include || g.Files.Count < 2) continue;
                int keep = 0, m = 0;
                foreach (var f in g.Files) { if (f.Mark && !f.Reference) m++; else keep++; }
                if (keep == 0 || m == 0) continue;
                files += m; bytes += m * g.Size; gs++;
            }
        }

        // ---------------- actions ----------------
        void Act(string mode)
        {
            if (Busy || groups == null) return;
            int files; long bytes; int gs;
            Count(out files, out bytes, out gs);
            if (files == 0) return;
            var sample = new StringBuilder();
            int n = 0;
            foreach (var g in groups)
            {
                if (!g.Include) continue;
                foreach (var f in g.Files) if (f.Mark && !f.Reference && n < 6) { sample.Append("\n   • ").Append(f.Path); n++; }
            }
            if (files > n) sample.Append("\n   … ").Append(Lang.F("dc_more", Theme.Count(files - n)));
            string what = Lang.F("du_confirm", Theme.Count(files), Theme.Count(gs), Theme.Size(bytes)) + sample + "\n\n" + Lang.T("du_confirm_safe");
            bool ok;
            switch (mode)
            {
                case "quarantine":
                    ok = NeonDialog.ConfirmCheck(this, Lang.T("du_quarantine"), what + "\n\n" + Lang.T("du_note_quarantine"), Theme.Cyan, null, Lang.T("du_quarantine"));
                    break;
                case "permanent":
                    ok = NeonDialog.ConfirmCheck(this, Lang.T("du_forever"), what + "\n\n" + Lang.T("du_note_forever"), Theme.Red, Lang.F("dc_sure", Theme.Size(bytes)), Lang.T("dc_btn_forever"));
                    break;
                default:
                    ok = NeonDialog.ConfirmCheck(this, Lang.T("du_recycle"), what + "\n\n" + Lang.T("du_note_recycle"), Theme.Orange,
                        bytes >= 1L << 30 || files >= 500 ? Lang.F("dc_sure", Theme.Size(bytes)) : null, Lang.T("du_recycle"));
                    break;
            }
            if (!ok) return;
            cancelOp = false;
            opDone = 0; opTotal = files;
            var snapshot = groups;
            worker = new Thread(delegate()
            {
                DupOp op = null; string err = null;
                try { op = DupActions.Execute(snapshot, mode, delegate { return cancelOp; }, delegate(int d, int t) { opDone = d; opTotal = t; }); }
                catch (Exception ex) { err = ex.Message; }
                try { BeginInvoke((MethodInvoker)delegate { worker = null; timer.Stop(); Finished(op, err); }); } catch { }
            });
            worker.IsBackground = true;
            worker.Start();
            timer.Start();
            UpdateButtons();
        }

        void Finished(DupOp op, string err)
        {
            if (err != null || op == null) { SetMessage(Lang.T("error") + ": " + err, Theme.Red); UpdateButtons(); return; }
            // drop what is gone; groups with a single file left are no longer duplicates
            var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in op.Items) if (i.Status == "ok") gone.Add(i.Original);
            foreach (var g in groups) g.Files.RemoveAll(delegate(DupFile f) { return gone.Contains(f.Path); });
            groups.RemoveAll(delegate(DupGroup g) { return g.Files.Count < 2; });
            int skipped = op.Items.Count - op.Done;
            string m = Lang.F("du_done_" + op.Mode, Theme.Count(op.Done), Theme.Size(op.Bytes));
            if (skipped > 0) m += "  ·  " + Lang.F("du_skipped", Theme.Count(skipped));
            SetMessage(m, skipped > 0 ? Theme.Orange : Theme.Lime);
            Fill();
            string text = m + "\n\n" + (op.Mode == "permanent" ? Lang.T("du_after_forever") : Lang.T("du_after_undo"));
            if (skipped > 0) text += "\n\n" + Lang.T("du_skip_reasons");
            NeonDialog.Info(this, Lang.T("du_title"), text, skipped > 0 ? Theme.Orange : Theme.Lime);
        }

        void ExportCsv()
        {
            if (groups == null) return;
            using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "ScanKet_duplicates.csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var sb = new StringBuilder("group;size;md5;path;modified;action\r\n");
                    foreach (var g in VisibleGroups())
                        foreach (var f in g.Files)
                            sb.Append(g.Id).Append(';').Append(g.Size).Append(';').Append(g.Hash).Append(";\"").Append(f.Path.Replace("\"", "\"\"")).Append("\";")
                              .Append(f.Modified.ToLocalTime().ToString("s")).Append(';').Append(f.Reference ? "reference" : f.Mark ? "remove" : "keep").Append("\r\n");
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                    SetMessage(Lang.F("done_op", Path.GetFileName(d.FileName)), Theme.Lime);
                    NeonDialog.Saved(this, "CSV", Lang.F("csv_saved", d.FileName), d.FileName, true);
                }
                catch (Exception ex) { NeonDialog.Info(this, Lang.T("error"), ex.Message, Theme.Red); }
            }
        }

        void SetMessage(string m, Color c) { message = m ?? ""; messageColor = c; Invalidate(); }

        // ---------------- layout / painting ----------------
        int pad { get { return Theme.S(14); } }
        int TopY { get { return Theme.S(56); } }
        int FoldersH { get { return Theme.S(196); } }
        int ToolY { get { return TopY + FoldersH + Theme.S(52); } }
        int ListY { get { return ToolY + Theme.S(48); } }
        int BottomY { get { return ClientSize.Height - pad - Theme.S(40) - Theme.S(34); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int W = ClientSize.Width, H = ClientSize.Height, gap = Theme.S(8), bh = Theme.S(36);
            bJournal.SetBounds(W - pad - Theme.S(220), Theme.S(10), Theme.S(220), bh);
            int fw = (int)(W * 0.5f);
            folders.SetBounds(pad, TopY + Theme.S(24), fw, FoldersH - Theme.S(24) - bh - gap);
            NeonList.Fit(folders, 0);
            bAdd.SetBounds(pad, TopY + FoldersH - bh, Theme.S(170), bh);
            bRemove.SetBounds(bAdd.Right + gap, TopY + FoldersH - bh, Theme.S(150), bh);
            int ox = pad + fw + Theme.S(20), ow = W - ox - pad;
            bMin.SetBounds(ox, TopY + Theme.S(24), (ow - gap) / 2, bh);
            bKind.SetBounds(bMin.Right + gap, TopY + Theme.S(24), ow - (ow - gap) / 2 - gap, bh);
            cHidden.SetBounds(ox, TopY + Theme.S(70), ow, Theme.S(30));
            cSystem.SetBounds(ox, TopY + Theme.S(106), ow, Theme.S(30));
            bStart.SetBounds(ox, TopY + FoldersH - bh, ow, bh);

            int x = pad;
            var tool = new[] { bShow, bSort, bRule, bApplyRule, bAllGroups, bNoGroups };
            var tw = new[] { 210, 230, 260, 230, 150, 150 };
            int total = 0; foreach (var t in tw) total += Theme.S(t);
            float k = Math.Min(1f, (W - 2 * pad - gap * (tool.Length - 1)) / (float)total);
            for (int i = 0; i < tool.Length; i++) { int w = (int)(Theme.S(tw[i]) * k); tool[i].SetBounds(x, ToolY, w, bh); x += w + gap; }
            list.SetBounds(pad, ListY, W - 2 * pad, Math.Max(Theme.S(80), BottomY - ListY - gap));
            NeonList.Fit(list, 1);

            int by = H - pad - Theme.S(40), bw = Theme.S(180);
            bForever.SetBounds(W - pad - bw, by, bw, Theme.S(40));
            bQuarantine.SetBounds(bForever.Left - gap - bw, by, bw, Theme.S(40));
            bRecycle.SetBounds(bQuarantine.Left - gap - bw, by, bw, Theme.S(40));
            bCsv.SetBounds(bRecycle.Left - gap * 3 - Theme.S(80), by, Theme.S(80), Theme.S(40));
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("du_title"), Theme.Font(14f, true), Theme.Lime, new PointF(pad, Theme.Sf(12)), 90);
            Theme.Text1(g, Lang.T("du_where"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(pad, TopY, Theme.Sf(600), Theme.Sf(22)));
            Theme.Text1(g, Lang.T("du_ref_hint"), Theme.Font(8.5f), Theme.Orange, new RectangleF(pad + Theme.Sf(110), TopY, folders.Width - Theme.Sf(110), Theme.Sf(22)), StringAlignment.Far);
            Theme.Text1(g, Lang.T("du_options"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(bMin.Left, TopY, Theme.Sf(400), Theme.Sf(22)));
            Theme.Text1(g, Lang.T("du_results"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(pad, ToolY - Theme.Sf(28), Theme.Sf(600), Theme.Sf(24)));
            if (!list.Visible)
                Theme.TextWrap(g, Lang.T("du_empty"), Theme.Font(10f), Theme.TextDim, new RectangleF(pad + Theme.Sf(20), ListY + Theme.Sf(30), ClientSize.Width - 2 * pad - Theme.Sf(40), Theme.Sf(160)));

            // status line
            float sy = BottomY;
            string st = message;
            Color sc = messageColor;
            if (Busy && engine != null && engine.Phase != "done" && opTotal == 0)
            {
                st = Lang.F("du_progress_" + (engine.Phase == "" ? "collect" : engine.Phase), Theme.Count(engine.Seen), Theme.Count(engine.Candidates),
                    Theme.Size(engine.HashedBytes), Theme.Size(engine.BytesToHash));
                sc = Theme.Yellow;
            }
            else if (Busy && opTotal > 0) { st = Lang.F("du_progress_act", Theme.Count(opDone), Theme.Count(opTotal)); sc = Theme.Yellow; }
            Theme.Text1(g, st, Theme.Font(9f, true), sc, new RectangleF(pad, sy + Theme.Sf(2), ClientSize.Width - 2 * pad, Theme.Sf(24)));
            int files; long bytes; int gs;
            Count(out files, out bytes, out gs);
            if (groups != null)
                Theme.Text1(g, Lang.F("du_selected", Theme.Count(files), Theme.Count(gs), Theme.Size(bytes)), Theme.Font(10f, true), files > 0 ? Theme.Orange : Theme.TextDim,
                    new RectangleF(pad, ClientSize.Height - pad - Theme.Sf(40), bCsv.Left - pad - Theme.Sf(10), Theme.Sf(40)));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Busy && opTotal > 0) { e.Cancel = true; return; }   // never interrupt a running removal half-way by closing
            if (engine != null) engine.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (Busy) { if (engine != null) engine.Cancel = true; cancelOp = true; } else Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { NeonList.CheckChanged -= OnCheckChanged; tips.Dispose(); timer.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Journal of duplicate operations with undo and quarantine clean-up.</summary>
    public class DupJournalForm : Form
    {
        readonly ListView list;
        readonly NeonButton bUndo, bPurge, bOpenQ, bLog, bOk;
        List<DupOp> ops;

        public DupJournalForm()
        {
            Text = "ScanKet – " + Lang.T("du_journal");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1080), Theme.S(560));
            MinimumSize = new Size(Theme.S(1000), Theme.S(420));
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            list = NeonList.Create();
            list.MultiSelect = false;
            list.Columns.Add(Lang.T("hist_date"), Theme.S(150));
            list.Columns.Add(Lang.T("hist_action"), Theme.S(200));
            list.Columns.Add(Lang.T("hist_files"), Theme.S(100), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("size"), Theme.S(110), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("hist_results"), Theme.S(300));
            bUndo = new NeonButton { Text = Lang.T("du_undo"), Icon = IconKind.Back, Accent = Theme.Lime, Primary = true };
            bPurge = new NeonButton { Text = Lang.T("du_purge"), Icon = IconKind.Trash, Accent = Theme.Red };
            bOpenQ = new NeonButton { Text = Lang.T("du_open_q"), Icon = IconKind.Folder, Accent = Theme.Cyan };
            bLog = new NeonButton { Text = Lang.T("del_open_log"), Accent = Theme.Purple };
            bOk = new NeonButton { Text = Lang.T("ok"), Accent = Theme.Cyan, DialogResult = DialogResult.OK };
            Controls.AddRange(new Control[] { list, bUndo, bPurge, bOpenQ, bLog, bOk });
            AcceptButton = bOk; CancelButton = bOk;
            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            TableExport.Attach(list, this, "ScanKet_duplicates_journal", null);
            bUndo.Click += delegate { Undo(); };
            bPurge.Click += delegate { Purge(); };
            bOpenQ.Click += delegate
            {
                var op = Sel();
                if (op == null) return;
                foreach (var i in op.Items)
                    if (i.Moved != null && File.Exists(i.Moved)) { try { Process.Start("explorer.exe", "/select,\"" + i.Moved + "\""); } catch { } return; }
            };
            bLog.Click += delegate { DeleteLog.Open(this); };
            Fill();
        }

        void Fill()
        {
            ops = DupActions.LoadOps();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var op in ops)
            {
                int restored = 0, purged = 0;
                foreach (var i in op.Items) { if (i.Status == "restored") restored++; if (i.Status == "purged") purged++; }
                string st = op.Undone ? Lang.F("du_st_undone", Theme.Count(restored)) : purged > 0 ? Lang.T("du_st_purged") :
                    op.Mode == "permanent" ? Lang.T("du_st_final") : Lang.T("du_st_can_undo");
                list.Items.Add(new ListViewItem(new[] { op.Time.ToString("g"), Lang.T("du_mode_" + op.Mode), Theme.Count(op.Done + restored + purged), Theme.Size(SumSize(op)), st })
                { Tag = new RowTag { Data = op, Color = op.Undone ? Theme.TextDim : op.Mode == "permanent" ? Theme.Red : (Color?)null } });
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            if (list.Items.Count > 0) list.Items[0].Selected = true;
            UpdateButtons();
            Invalidate();
        }

        static long SumSize(DupOp op) { long b = 0; foreach (var i in op.Items) if (i.Status == "ok" || i.Status == "restored" || i.Status == "purged") b += i.Size; return b; }

        DupOp Sel() { return list.SelectedItems.Count > 0 ? ((RowTag)list.SelectedItems[0].Tag).Data as DupOp : null; }

        void UpdateButtons()
        {
            var op = Sel();
            bool can = op != null && !op.Undone && op.Done > 0;
            bUndo.Enabled = can && op.Mode != "permanent";
            bPurge.Enabled = can && op.Mode == "quarantine";
            bOpenQ.Enabled = can && op.Mode == "quarantine";
        }

        void Undo()
        {
            var op = Sel();
            if (op == null) return;
            if (!NeonDialog.ConfirmCheck(this, Lang.T("du_undo"), Lang.F("du_undo_q", Theme.Count(op.Done), Lang.T("du_mode_" + op.Mode)), Theme.Lime, null, Lang.T("du_undo"))) return;
            var failed = new List<string>();
            int n = DupActions.Undo(op, failed);
            string m = Lang.F("du_undo_done", Theme.Count(n));
            if (failed.Count > 0) m += "\n\n" + Lang.F("du_undo_failed", failed.Count) + "\n" + string.Join("\n", failed.GetRange(0, Math.Min(8, failed.Count)).ToArray());
            NeonDialog.Info(this, Lang.T("du_undo"), m, failed.Count > 0 ? Theme.Orange : Theme.Lime);
            Fill();
        }

        void Purge()
        {
            var op = Sel();
            if (op == null) return;
            if (!NeonDialog.ConfirmCheck(this, Lang.T("du_purge"), Lang.F("du_purge_q", Theme.Count(op.Done), Theme.Size(op.Bytes)), Theme.Red,
                Lang.F("dc_sure", Theme.Size(op.Bytes)), Lang.T("dc_btn_forever"))) return;
            int n = DupActions.PurgeQuarantine(op);
            NeonDialog.Info(this, Lang.T("du_purge"), Lang.F("du_purge_done", Theme.Count(n)), Theme.Lime);
            Fill();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int pad = Theme.S(14), bh = Theme.S(38), gap = Theme.S(8), W = ClientSize.Width, H = ClientSize.Height;
            list.SetBounds(pad, Theme.S(86), W - 2 * pad, H - Theme.S(86) - bh - 2 * pad);
            NeonList.Fit(list, 4);
            int y = H - pad - bh;
            bUndo.SetBounds(pad, y, Theme.S(180), bh);
            bOpenQ.SetBounds(bUndo.Right + gap, y, Theme.S(200), bh);
            bPurge.SetBounds(bOpenQ.Right + gap, y, Theme.S(270), bh);
            bOk.SetBounds(W - pad - Theme.S(100), y, Theme.S(100), bh);
            bLog.SetBounds(bOk.Left - gap - Theme.S(250), y, Theme.S(250), bh);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("du_journal"), Theme.Font(14f, true), Theme.Cyan, new PointF(Theme.Sf(14), Theme.Sf(12)), 90);
            Theme.TextWrap(g, Lang.T("du_journal_hint"), Theme.Font(9f), Theme.TextDim, new RectangleF(Theme.Sf(14), Theme.Sf(46), ClientSize.Width - Theme.Sf(28), Theme.Sf(40)));
            if (ops != null && ops.Count == 0)
                Theme.Text1(g, Lang.T("hist_empty"), Theme.Font(10f), Theme.TextDim, new RectangleF(0, Theme.Sf(200), ClientSize.Width, Theme.Sf(30)), StringAlignment.Center);
        }
    }
}
