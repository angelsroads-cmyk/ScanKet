// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>"Old files": files nobody opened or changed for 1–5+ years, grouped by age, and a safe way to copy or move
    /// them to an archive on another drive (byte-verified copies, journal, undo).</summary>
    public class OldForm : Form
    {
        static readonly int[] YearsList = { 1, 2, 3, 4, 5 };
        static readonly long[] MinSizes = { 0, 100 * 1024, 1024 * 1024, 10 * 1024 * 1024, 100 * 1024 * 1024 };
        static readonly string[] KindsList = { "all", "image", "video", "audio", "doc", "archive" };
        static readonly string[] Sorts = { "size", "age", "name", "folder" };
        const int MaxShown = 5000;

        // cloud storage price, US dollars per TB per month (cheap archive tiers … hot storage)
        static readonly double[] Prices = { 1, 2, 5, 7, 10, 20, 23 };
        int priceIdx;
        NeonButton bPrice;
        readonly ListView folders, list;
        readonly NeonButton bAdd, bRemove, bYears, bMin, bKind, bStart, bJournal, bSort, bAll, bNone, bCsv, bTarget, bCopy, bMove;
        readonly NeonCheck cSystem;
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
        int yearsIdx, minIdx, kindIdx, sortIdx;
        int bucket = -1;                       // -1 = all ages, 0..4 = 1–2, 2–3, 3–4, 4–5, 5+ years
        List<OldFile> files;
        readonly HashSet<OldFile> shown = new HashSet<OldFile>();   // actions only ever touch rows the table shows
        OldEngine engine;
        Thread worker;
        string target;
        string message = "";
        Color messageColor = Theme.TextDim;
        volatile bool cancelOp;
        int opDone, opTotal;
        long opBytes;
        readonly Rectangle[] bucketRects = new Rectangle[5];

        public OldForm(string startFolder)
        {
            Text = "ScanKet – " + Lang.T("ol_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1180), Theme.S(820));
            MinimumSize = new Size(Theme.S(940), Theme.S(660));
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            yearsIdx = Clamp(Settings.GetInt("ol_years", 2), YearsList.Length);
            minIdx = Clamp(Settings.GetInt("ol_min", 2), MinSizes.Length);
            kindIdx = Clamp(Settings.GetInt("ol_kind", 0), KindsList.Length);
            target = Settings.Get("ol_target", "");
            if (target.Length > 0 && !Directory.Exists(target)) target = "";

            folders = NeonList.Create();
            folders.Columns.Add(Lang.T("du_col_folder"), Theme.S(400));
            bAdd = Btn(IconKind.Plus, Theme.Cyan, Lang.T("du_add"));
            bRemove = Btn(IconKind.Minus, Theme.Purple, Lang.T("du_remove"));
            bYears = Btn(IconKind.History, Theme.Orange, "");
            bMin = Btn(IconKind.None, Theme.Purple, "");
            bKind = Btn(IconKind.None, Theme.Purple, "");
            cSystem = new NeonCheck { Text = Lang.T("du_system"), Accent = Theme.Red, Checked = false };
            bStart = Btn(IconKind.Box, Theme.Lime, Lang.T("ol_start"));
            bStart.Primary = true;
            bJournal = Btn(IconKind.History, Theme.Cyan, Lang.T("ol_journal"));
            bSort = Btn(IconKind.None, Theme.Purple, "");
            bAll = Btn(IconKind.Check, Theme.Cyan, Lang.T("ol_all"));
            bNone = Btn(IconKind.Minus, Theme.Cyan, Lang.T("ol_none"));
            bCsv = Btn(IconKind.None, Theme.Purple, "CSV");
            bPrice = Btn(IconKind.None, Theme.Yellow, "");
            bPrice.Visible = AppMode.Advanced;
            priceIdx = Clamp(Settings.GetInt("ol_price", 2), Prices.Length);
            bTarget = Btn(IconKind.Folder, Theme.Pink, "");
            bCopy = Btn(IconKind.Box, Theme.Cyan, Lang.T("ol_copy"));
            bMove = Btn(IconKind.Box, Theme.Orange, Lang.T("ol_move"));
            bMove.Primary = true;
            Controls.AddRange(new Control[] { folders, cSystem });

            list = NeonList.Create();
            list.Columns.Add(Lang.T("du_col_file"), Theme.S(280));
            list.Columns.Add(Lang.T("du_col_folder"), Theme.S(360));
            list.Columns.Add(Lang.T("size"), Theme.S(100), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("ol_col_used"), Theme.S(150));
            list.Columns.Add(Lang.T("ol_col_age"), Theme.S(110), HorizontalAlignment.Right);
            list.Visible = false;
            Controls.Add(list);
            TableExport.Attach(list, this, "ScanKet_old_files", null);

            tips.SetToolTip(bYears, Lang.T("ol_years_tip"));
            tips.SetToolTip(bMin, Lang.T("du_min_tip"));
            tips.SetToolTip(bKind, Lang.T("du_kind_tip"));
            tips.SetToolTip(bTarget, Lang.T("ol_target_tip"));
            tips.SetToolTip(bCopy, Lang.T("ol_copy_tip"));
            tips.SetToolTip(bMove, Lang.T("ol_move_tip"));
            tips.SetToolTip(bCsv, Lang.T("du_csv_tip"));

            bAdd.Click += delegate { AddFolder(null); };
            bRemove.Click += delegate { foreach (ListViewItem it in folders.SelectedItems) folders.Items.Remove(it); UpdateButtons(); };
            bYears.MouseUp += delegate(object s, MouseEventArgs e) { if (Busy) return; yearsIdx = Wrap(yearsIdx + (e.Button == MouseButtons.Right ? -1 : 1), YearsList.Length); Save(); UpdateTexts(); };
            bMin.MouseUp += delegate(object s, MouseEventArgs e) { if (Busy) return; minIdx = Wrap(minIdx + (e.Button == MouseButtons.Right ? -1 : 1), MinSizes.Length); Save(); UpdateTexts(); };
            bKind.MouseUp += delegate(object s, MouseEventArgs e) { if (Busy) return; kindIdx = Wrap(kindIdx + (e.Button == MouseButtons.Right ? -1 : 1), KindsList.Length); Save(); UpdateTexts(); };
            bSort.MouseUp += delegate(object s, MouseEventArgs e) { sortIdx = Wrap(sortIdx + (e.Button == MouseButtons.Right ? -1 : 1), Sorts.Length); UpdateTexts(); Fill(); };
            bAll.Click += delegate { SetMarks(true); };
            bNone.Click += delegate { SetMarks(false); };
            bStart.Click += delegate { if (Busy) { if (engine != null) engine.Cancel = true; cancelOp = true; } else StartScan(); };
            bJournal.Click += delegate { using (var f = new OldJournalForm()) f.ShowDialog(this); };
            bTarget.Click += delegate { ChooseTarget(); };
            bCopy.Click += delegate { Act(false); };
            bMove.Click += delegate { Act(true); };
            bCsv.Click += delegate { TableExport.SaveCsv(list, this, "ScanKet_old_files.csv"); };
            bPrice.MouseUp += delegate(object s2, MouseEventArgs e2) { priceIdx = Wrap(priceIdx + (e2.Button == MouseButtons.Right ? -1 : 1), Prices.Length); Settings.Set("ol_price", priceIdx); Settings.Save(); UpdateTexts(); };
            tips.SetToolTip(bPrice, Lang.T("ol_price_tip"));
            list.DoubleClick += delegate
            {
                if (list.SelectedItems.Count == 0) return;
                var f = ((RowTag)list.SelectedItems[0].Tag).Data as OldFile;
                if (f != null) try { Process.Start("explorer.exe", "/select,\"" + f.Path + "\""); } catch { }
            };
            NeonList.CheckChanged += OnCheckChanged;
            timer.Tick += delegate { Invalidate(); };

            if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder)) AddFolder(startFolder);
            else
            {
                string home = "";
                try { home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch { }
                if (home.Length > 0 && Directory.Exists(home)) AddFolder(home);
            }
            if (target.Length == 0) target = SuggestTarget();
            UpdateTexts();
            UpdateButtons();
            SetMessage(Lang.T("ol_intro"), Theme.TextDim);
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
            Settings.Set("ol_years", yearsIdx); Settings.Set("ol_min", minIdx); Settings.Set("ol_kind", kindIdx);
            Settings.Set("ol_target", target ?? "");
            Settings.Save();
        }

        void UpdateTexts()
        {
            bYears.Text = Lang.F("ol_years", YearsList[yearsIdx] == 5 ? "5+" : YearsList[yearsIdx].ToString());
            bMin.Text = Lang.F("du_min", MinSizes[minIdx] == 0 ? Lang.T("ol_any") : Theme.Size(MinSizes[minIdx]));
            bKind.Text = Lang.F("du_kind", Lang.T("du_kind_" + KindsList[kindIdx]));
            bSort.Text = Lang.F("du_sort", Lang.T("ol_sort_" + Sorts[sortIdx]));
            if (bPrice != null) bPrice.Text = Lang.F("ol_price", Prices[priceIdx].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            bTarget.Text = string.IsNullOrEmpty(target) ? Lang.T("ol_target_pick") : Lang.F("ol_target", target);
            bStart.Text = Busy ? Lang.T("stop") : Lang.T("ol_start");
            bStart.Icon = Busy ? IconKind.Stop : IconKind.Box;
            Invalidate();
        }

        void UpdateButtons()
        {
            bool idle = !Busy, has = files != null && files.Count > 0;
            foreach (var b in new[] { bAdd, bRemove, bYears, bMin, bKind, bTarget }) b.Enabled = idle;
            cSystem.Enabled = idle;
            bStart.Enabled = Busy || folders.Items.Count > 0;
            foreach (var b in new[] { bSort, bAll, bNone, bCsv }) b.Enabled = idle && has;
            int n; long bytes;
            Count(out n, out bytes);
            bCopy.Enabled = bMove.Enabled = idle && n > 0 && !string.IsNullOrEmpty(target);
            UpdateTexts();
        }

        // ---------------- folders / target ----------------
        void AddFolder(string path)
        {
            if (path == null)
                using (var d = new FolderBrowserDialog { Description = Lang.T("du_add"), ShowNewFolderButton = false })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    path = d.SelectedPath;
                }
            foreach (ListViewItem it in folders.Items) if (string.Equals(((RowTag)it.Tag).Data as string, path, StringComparison.OrdinalIgnoreCase)) return;
            folders.Items.Add(new ListViewItem(path) { Tag = new RowTag { Data = path } });
            NeonList.Fit(folders, 0);
            UpdateButtons();
        }

        List<string> SourceRoots()
        {
            var l = new List<string>();
            foreach (ListViewItem it in folders.Items)
                try { l.Add(Path.GetPathRoot(Path.GetFullPath((string)((RowTag)it.Tag).Data)).ToUpperInvariant()); } catch { }
            return l;
        }

        /// <summary>The drive with the most free space that is not one of the source drives.</summary>
        string SuggestTarget()
        {
            var src = SourceRoots();
            string best = ""; long free = 0;
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                        if (src.Contains(d.RootDirectory.FullName.ToUpperInvariant())) continue;
                        if (d.AvailableFreeSpace > free) { free = d.AvailableFreeSpace; best = d.RootDirectory.FullName; }
                    }
                    catch { }
                }
            }
            catch { }
            return best;
        }

        void ChooseTarget()
        {
            using (var d = new FolderBrowserDialog { Description = Lang.T("ol_target_pick"), ShowNewFolderButton = true })
            {
                if (!string.IsNullOrEmpty(target)) d.SelectedPath = target;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                target = d.SelectedPath;
            }
            Save();
            UpdateButtons();
        }

        // ---------------- scan ----------------
        void StartScan()
        {
            if (folders.Items.Count == 0) return;
            if (cSystem.Checked && !NeonDialog.ConfirmCheck(this, Lang.T("ol_title"), Lang.T("ol_system_warn"), Theme.Red, null, Lang.T("ol_start"))) return;
            Save();
            var o = new OldOptions { Years = YearsList[yearsIdx], MinSize = MinSizes[minIdx], Kind = KindsList[kindIdx], SystemFolders = cSystem.Checked };
            foreach (ListViewItem it in folders.Items) o.Folders.Add((string)((RowTag)it.Tag).Data);
            files = null; bucket = -1;
            list.Items.Clear();
            list.Visible = false;
            engine = new OldEngine();
            var eng = engine;
            var sw = Stopwatch.StartNew();
            worker = new Thread(delegate()
            {
                List<OldFile> res = null; string err = null;
                try { res = eng.Run(o); } catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        worker = null; timer.Stop();
                        if (err != null) { SetMessage(Lang.T("error") + ": " + err, Theme.Red); UpdateButtons(); return; }
                        if (eng.Cancel) { SetMessage(Lang.T("cancelled"), Theme.Orange); UpdateButtons(); return; }
                        files = res;
                        SetMessage(res.Count == 0 ? Lang.F("ol_none_found", Theme.Count(eng.Seen), YearsList[yearsIdx]) :
                            Lang.F("ol_found", Theme.Count(res.Count), Theme.Size(eng.FoundBytes), Theme.Count(eng.Seen), sw.Elapsed.TotalSeconds.ToString("0.0")),
                            res.Count == 0 ? Theme.Lime : Theme.Cyan);
                        History.Add("archive", "scan", "mode", "scan", "files", History.N(res.Count), "bytes", History.N(eng.FoundBytes),
                            "skipped", "0", "target", string.Join("; ", o.Folders.ToArray()));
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
        static int BucketOf(OldFile f) { int y = (int)Math.Floor(f.Years); return Math.Max(0, Math.Min(4, y - 1)); }

        List<OldFile> VisibleFiles()
        {
            var l = new List<OldFile>();
            if (files == null) return l;
            foreach (var f in files) if (bucket < 0 || BucketOf(f) == bucket) l.Add(f);
            switch (Sorts[sortIdx])
            {
                case "age": l.Sort(delegate(OldFile a, OldFile b) { return a.LastUse.CompareTo(b.LastUse); }); break;
                case "name": l.Sort(delegate(OldFile a, OldFile b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); }); break;
                case "folder": l.Sort(delegate(OldFile a, OldFile b) { int c = string.Compare(a.Folder, b.Folder, StringComparison.CurrentCultureIgnoreCase); return c != 0 ? c : b.Size.CompareTo(a.Size); }); break;
                default: l.Sort(delegate(OldFile a, OldFile b) { return b.Size.CompareTo(a.Size); }); break;
            }
            if (l.Count > MaxShown) l.RemoveRange(MaxShown, l.Count - MaxShown);
            return l;
        }

        void Fill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            shown.Clear();
            foreach (var f in VisibleFiles())
            {
                shown.Add(f);
                list.Items.Add(new ListViewItem(new[] { f.Name, f.Folder, Theme.Size(f.Size), f.LastUse.ToString("d"), Lang.F("ol_age", f.Years.ToString("0.0")) })
                { Tag = new RowTag { HasCheck = true, Check = f.Mark, Data = f, Color = f.Mark ? (Color?)null : Theme.TextDim } });
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            NeonList.Fit(list, 1);
            UpdateButtons();
            Invalidate();
        }

        void OnCheckChanged(ListView lv)
        {
            if (lv != list) return;
            foreach (ListViewItem it in list.Items)
            {
                var t = (RowTag)it.Tag;
                var f = t.Data as OldFile;
                if (f == null || f.Mark == t.Check) continue;
                f.Mark = t.Check;
                t.Color = f.Mark ? (Color?)null : Theme.TextDim;
            }
            list.Invalidate();
            UpdateButtons();
            Invalidate();
        }

        void SetMarks(bool on)
        {
            foreach (ListViewItem it in list.Items)
            {
                var t = (RowTag)it.Tag;
                t.Check = on;
                ((OldFile)t.Data).Mark = on;
                t.Color = on ? (Color?)null : Theme.TextDim;
            }
            list.Invalidate();
            UpdateButtons();
            Invalidate();
        }

        void Count(out int n, out long bytes)
        {
            n = 0; bytes = 0;
            if (files == null) return;
            foreach (var f in Selected()) { n++; bytes += f.Size; }
        }

        List<OldFile> Selected()
        {
            var l = new List<OldFile>();
            if (files != null) foreach (var f in files) if (f.Mark && shown.Contains(f)) l.Add(f);
            return l;
        }

        void Buckets(long[] size, int[] count)
        {
            if (files == null) return;
            foreach (var f in files) { int b = BucketOf(f); size[b] += f.Size; count[b]++; }
        }

        // ---------------- actions ----------------
        void Act(bool move)
        {
            if (Busy || files == null || string.IsNullOrEmpty(target)) return;
            int n; long bytes;
            Count(out n, out bytes);
            if (n == 0) return;
            if (!Directory.Exists(target)) { NeonDialog.Info(this, Lang.T("ol_title"), Lang.F("ol_target_missing", target), Theme.Red); return; }
            long free = -1;
            try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target))).AvailableFreeSpace; } catch { }
            if (free >= 0 && free < bytes + Math.Min(bytes / 50, 1L << 30) + (64L << 20))
            {
                NeonDialog.Info(this, Lang.T("ol_title"), Lang.F("ol_no_space", Theme.Size(bytes), Theme.Size(free), target), Theme.Red);
                return;
            }
            string tgtRoot = "";
            try { tgtRoot = Path.GetPathRoot(Path.GetFullPath(target)).ToUpperInvariant(); } catch { }
            bool sameDrive = false;
            var sel = Selected();
            foreach (var f in sel) if (Path.GetPathRoot(f.Path).ToUpperInvariant() == tgtRoot) { sameDrive = true; break; }

            var sample = new System.Text.StringBuilder();
            int k = 0;
            foreach (var f in sel) if (k < 6) { sample.Append("\n   • ").Append(f.Path); k++; }
            if (n > k) sample.Append("\n   ").Append(Lang.F("dc_more", Theme.Count(n - k)));
            string text = Lang.F(move ? "ol_confirm_move" : "ol_confirm_copy", Theme.Count(n), Theme.Size(bytes), "→ " + ArchiveActions.NewArchiveRoot(target)) + sample
                + "\n\n" + Lang.T(move ? "ol_note_move" : "ol_note_copy");
            if (sameDrive) text += "\n\n" + Lang.T("ol_same_drive");
            bool ok = move
                ? NeonDialog.ConfirmCheck(this, Lang.T("ol_move"), text, Theme.Orange, Lang.F("ol_sure_move", Theme.Size(bytes)), Lang.T("ol_move"))
                : NeonDialog.ConfirmCheck(this, Lang.T("ol_copy"), text, Theme.Cyan, null, Lang.T("ol_copy"));
            if (!ok) return;
            Save();
            cancelOp = false;
            opDone = 0; opTotal = n; opBytes = 0;
            var snapshot = sel;
            string tgt = target;
            worker = new Thread(delegate()
            {
                ArchOp op = null; string err = null;
                try { op = ArchiveActions.Execute(snapshot, tgt, move, delegate { return cancelOp; }, delegate(int d, int t, long b) { opDone = d; opTotal = t; opBytes = b; }); }
                catch (Exception ex) { err = ex.Message; }
                try { BeginInvoke((MethodInvoker)delegate { worker = null; timer.Stop(); Finished(op, err); }); } catch { }
            });
            worker.IsBackground = true;
            worker.Start();
            timer.Start();
            UpdateButtons();
        }

        void Finished(ArchOp op, string err)
        {
            opTotal = 0;
            if (err != null || op == null) { SetMessage(Lang.T("error") + ": " + err, Theme.Red); UpdateButtons(); return; }
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in op.Items) if (i.Status == "ok") done.Add(i.Original);
            if (op.Mode == "move") files.RemoveAll(delegate(OldFile f) { return done.Contains(f.Path); });
            else foreach (var f in files) if (done.Contains(f.Path)) f.Mark = false;
            int skipped = op.Items.Count - op.Done;
            string m = Lang.F("ol_done_" + op.Mode, Theme.Count(op.Done), Theme.Size(op.Bytes));
            if (skipped > 0) m += "  ·  " + Lang.F("du_skipped", Theme.Count(skipped));
            SetMessage(m, skipped > 0 ? Theme.Orange : Theme.Lime);
            Fill();
            string text = m + "\n\n" + Lang.F("ol_after", op.Target) + "\n\n" + Lang.T("ol_after_undo");
            if (skipped > 0) text += "\n\n" + Lang.T("ol_skip_reasons");
            if (op.Done > 0 && Directory.Exists(op.Target)) NeonDialog.Saved(this, Lang.T("ol_title"), text, op.Target, false);
            else NeonDialog.Info(this, Lang.T("ol_title"), text, skipped > 0 ? Theme.Orange : Theme.Lime);
        }

        /// <summary>What keeping these bytes in the cloud costs, at the price chosen on the chip.</summary>
        string Money(long bytes, int months)
        {
            double v = bytes / 1099511627776.0 * Prices[priceIdx] * months;
            return "$" + v.ToString(v < 10 ? "0.00" : "0", System.Globalization.CultureInfo.InvariantCulture);
        }

        void SetMessage(string m, Color c) { message = m ?? ""; messageColor = c; Invalidate(); }

        // ---------------- layout / painting ----------------
        int pad { get { return Theme.S(14); } }
        int TopY { get { return Theme.S(56); } }
        int FoldersH { get { return Theme.S(176); } }
        int BucketY { get { return TopY + FoldersH + Theme.S(40); } }
        int BucketH { get { return Theme.S(62); } }
        int ToolY { get { return BucketY + BucketH + Theme.S(34); } }
        int ListY { get { return ToolY + Theme.S(46); } }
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
            bYears.SetBounds(ox, TopY + Theme.S(24), ow, bh);
            bMin.SetBounds(ox, TopY + Theme.S(24) + bh + gap, (ow - gap) / 2, bh);
            bKind.SetBounds(bMin.Right + gap, bMin.Top, ow - (ow - gap) / 2 - gap, bh);
            cSystem.SetBounds(ox, bMin.Bottom + Theme.S(4), ow, Theme.S(28));
            bStart.SetBounds(ox, TopY + FoldersH - bh, ow, bh);

            int bw = (W - 2 * pad - 4 * gap) / 5;
            for (int i = 0; i < 5; i++) bucketRects[i] = new Rectangle(pad + i * (bw + gap), BucketY, i == 4 ? W - 2 * pad - 4 * (bw + gap) : bw, BucketH);

            var tool = new[] { bSort, bAll, bNone };
            var tw = new[] { 240, 180, 180 };
            int x = pad;
            for (int i = 0; i < tool.Length; i++) { tool[i].SetBounds(x, ToolY, Theme.S(tw[i]), bh); x += Theme.S(tw[i]) + gap; }
            bCsv.SetBounds(W - pad - Theme.S(80), ToolY, Theme.S(80), bh);
            bPrice.SetBounds(bCsv.Left - gap - Theme.S(230), ToolY, Theme.S(230), bh);
            list.SetBounds(pad, ListY, W - 2 * pad, Math.Max(Theme.S(80), BottomY - ListY - gap));
            NeonList.Fit(list, 1);

            int by = H - pad - Theme.S(40), ab = Theme.S(210);
            bMove.SetBounds(W - pad - ab, by, ab, Theme.S(40));
            bCopy.SetBounds(bMove.Left - gap - ab, by, ab, Theme.S(40));
            int tx = pad + Theme.S(330);
            bTarget.SetBounds(tx, by, Math.Max(Theme.S(160), bCopy.Left - gap * 2 - tx), Theme.S(40));
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (files == null || Busy) return;
            for (int i = 0; i < 5; i++)
                if (bucketRects[i].Contains(e.Location)) { bucket = bucket == i ? -1 : i; Fill(); return; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hand = false;
            if (files != null) foreach (var r in bucketRects) if (r.Contains(e.Location)) hand = true;
            Cursor = hand ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("ol_title"), Theme.Font(14f, true), Theme.Orange, new PointF(pad, Theme.Sf(12)), 90);
            Theme.Text1(g, Lang.T("du_where"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(pad, TopY, Theme.Sf(600), Theme.Sf(22)));
            Theme.Text1(g, Lang.T("du_options"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(bYears.Left, TopY, Theme.Sf(400), Theme.Sf(22)));
            Theme.Text1(g, Lang.T("ol_ages"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(pad, BucketY - Theme.Sf(26), Theme.Sf(300), Theme.Sf(22)));
            Theme.Text1(g, Lang.T("ol_access_note"), Theme.Font(8.5f), Theme.TextDim,
                new RectangleF(pad + Theme.Sf(300), BucketY - Theme.Sf(26), ClientSize.Width - 2 * pad - Theme.Sf(300), Theme.Sf(22)), StringAlignment.Far);

            // age buckets
            var size = new long[5]; var count = new int[5];
            Buckets(size, count);
            Color[] cols = { Theme.Cyan, Theme.Lime, Theme.Yellow, Theme.Orange, Theme.Pink };
            for (int i = 0; i < 5; i++)
            {
                var r = bucketRects[i];
                bool active = files != null && count[i] > 0, sel = bucket == i;
                using (var p = Theme.Round(r, Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(sel ? Theme.A(cols[i], 70) : Theme.Panel)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.A(cols[i], active ? (sel ? 255 : 170) : 60), sel ? 2f : 1.2f)) g.DrawPath(pen, p);
                }
                Theme.Text1(g, Lang.T("ol_b" + i), Theme.Font(8.5f, true), active ? cols[i] : Theme.TextDim,
                    new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(4), r.Width - Theme.Sf(20), Theme.Sf(22)));
                string v = files == null ? "–" : count[i] == 0 ? "0" : Theme.Size(size[i]) + "  ·  " + Theme.Count(count[i]);
                Theme.Text1(g, v, Theme.Font(10.5f, true), active ? Theme.Text : Theme.TextDim,
                    new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(26), r.Width - Theme.Sf(20), Theme.Sf(30)));
            }

            string res = Lang.T("ol_results");
            if (bucket >= 0) res += "  ·  " + Lang.T("ol_b" + bucket) + "  (" + Lang.T("ol_bucket_reset") + ")";
            if (files != null && files.Count > MaxShown) res += "  ·  " + Lang.F("ol_shown", Theme.Count(MaxShown), Theme.Count(files.Count));
            Theme.Text1(g, res, Theme.Font(9f, true), Theme.Cyan, new RectangleF(pad, ToolY - Theme.Sf(28), ClientSize.Width - 2 * pad, Theme.Sf(24)));
            if (!list.Visible)
                Theme.TextWrap(g, Lang.T("ol_empty"), Theme.Font(10f), Theme.TextDim, new RectangleF(pad + Theme.Sf(20), ListY + Theme.Sf(30), ClientSize.Width - 2 * pad - Theme.Sf(40), Theme.Sf(160)));

            // status line
            string st = message;
            Color sc = messageColor;
            if (Busy && opTotal > 0) { st = Lang.F("ol_progress_act", Theme.Count(opDone), Theme.Count(opTotal), Theme.Size(opBytes)); sc = Theme.Yellow; }
            else if (Busy && engine != null) { st = Lang.F("ol_progress", Theme.Count(engine.Seen), Theme.Count(engine.Found), Theme.Size(engine.FoundBytes)); sc = Theme.Yellow; }
            Theme.Text1(g, st, Theme.Font(9f, true), sc, new RectangleF(pad, BottomY + Theme.Sf(2), ClientSize.Width - 2 * pad, Theme.Sf(24)));
            int n; long bytes;
            Count(out n, out bytes);
            if (files != null)
                Theme.Text1(g, Lang.F("ol_selected", Theme.Count(n), Theme.Size(bytes)) + (AppMode.Advanced && bytes > 0 ? "  ·  " + Lang.F("ol_cost", Money(bytes, 1), Money(bytes, 12)) : ""), Theme.Font(10f, true), n > 0 ? Theme.Orange : Theme.TextDim,
                    new RectangleF(pad, ClientSize.Height - pad - Theme.Sf(40), bTarget.Left - pad - Theme.Sf(10), Theme.Sf(40)));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Busy && opTotal > 0) { e.Cancel = true; cancelOp = true; return; }   // stop after the current file, never half-way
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

    /// <summary>Journal of archive operations with undo.</summary>
    public class OldJournalForm : Form
    {
        readonly ListView list;
        readonly NeonButton bUndo, bOpen, bLog, bOk;
        List<ArchOp> ops;

        public OldJournalForm()
        {
            Text = "ScanKet – " + Lang.T("ol_journal");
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
            list.Columns.Add(Lang.T("hist_action"), Theme.S(170));
            list.Columns.Add(Lang.T("hist_files"), Theme.S(90), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("size"), Theme.S(100), HorizontalAlignment.Right);
            list.Columns.Add(Lang.T("ol_col_where"), Theme.S(330));
            list.Columns.Add(Lang.T("hist_results"), Theme.S(200));
            bUndo = new NeonButton { Text = Lang.T("du_undo"), Icon = IconKind.Back, Accent = Theme.Lime, Primary = true };
            bOpen = new NeonButton { Text = Lang.T("ol_open_archive"), Icon = IconKind.Folder, Accent = Theme.Cyan };
            bLog = new NeonButton { Text = Lang.T("del_open_log"), Accent = Theme.Purple };
            bOk = new NeonButton { Text = Lang.T("ok"), Accent = Theme.Cyan, DialogResult = DialogResult.OK };
            Controls.AddRange(new Control[] { list, bUndo, bOpen, bLog, bOk });
            AcceptButton = bOk; CancelButton = bOk;
            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            TableExport.Attach(list, this, "ScanKet_archive_journal", null);
            bUndo.Click += delegate { Undo(); };
            bOpen.Click += delegate
            {
                var op = Sel();
                if (op != null && Directory.Exists(op.Target)) try { Process.Start("explorer.exe", "\"" + op.Target + "\""); } catch { }
            };
            bLog.Click += delegate { DeleteLog.Open(this); };
            Fill();
        }

        void Fill()
        {
            ops = ArchiveActions.LoadOps();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var op in ops)
            {
                int restored = 0; long bytes = 0;
                foreach (var i in op.Items) { if (i.Status == "restored") restored++; if (i.Status == "ok" || i.Status == "restored") bytes += i.Size; }
                string st = op.Undone ? Lang.F("du_st_undone", Theme.Count(restored)) : Lang.T("du_st_can_undo");
                list.Items.Add(new ListViewItem(new[] { op.Time.ToString("g"), Lang.T("ol_mode_" + op.Mode), Theme.Count(op.Done + restored), Theme.Size(bytes), op.Target, st })
                { Tag = new RowTag { Data = op, Color = op.Undone ? Theme.TextDim : op.Mode == "move" ? Theme.Orange : (Color?)null } });
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            if (list.Items.Count > 0) list.Items[0].Selected = true;
            UpdateButtons();
            Invalidate();
        }

        ArchOp Sel() { return list.SelectedItems.Count > 0 ? ((RowTag)list.SelectedItems[0].Tag).Data as ArchOp : null; }

        void UpdateButtons()
        {
            var op = Sel();
            bUndo.Enabled = op != null && !op.Undone && op.Done > 0;
            bOpen.Enabled = op != null && Directory.Exists(op.Target);
        }

        void Undo()
        {
            var op = Sel();
            if (op == null) return;
            if (!NeonDialog.ConfirmCheck(this, Lang.T("du_undo"), Lang.F("ol_undo_q_" + op.Mode, Theme.Count(op.Done), Theme.Size(op.Bytes), op.Target), Theme.Lime, null, Lang.T("du_undo"))) return;
            var failed = new List<string>();
            int n = ArchiveActions.Undo(op, failed);
            string m = Lang.F("du_undo_done", Theme.Count(n));
            if (failed.Count > 0) m += "\n\n" + Lang.F("du_undo_failed", failed.Count) + "\n" + string.Join("\n", failed.GetRange(0, Math.Min(8, failed.Count)).ToArray());
            NeonDialog.Info(this, Lang.T("du_undo"), m, failed.Count > 0 ? Theme.Orange : Theme.Lime);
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
            bOpen.SetBounds(bUndo.Right + gap, y, Theme.S(230), bh);
            bOk.SetBounds(W - pad - Theme.S(100), y, Theme.S(100), bh);
            bLog.SetBounds(bOk.Left - gap - Theme.S(250), y, Theme.S(250), bh);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("ol_journal"), Theme.Font(14f, true), Theme.Cyan, new PointF(Theme.Sf(14), Theme.Sf(12)), 90);
            Theme.TextWrap(g, Lang.T("ol_journal_hint"), Theme.Font(9f), Theme.TextDim, new RectangleF(Theme.Sf(14), Theme.Sf(46), ClientSize.Width - Theme.Sf(28), Theme.Sf(40)));
            if (ops != null && ops.Count == 0)
                Theme.Text1(g, Lang.T("hist_empty"), Theme.Font(10f), Theme.TextDim, new RectangleF(0, Theme.Sf(200), ClientSize.Width, Theme.Sf(30)), StringAlignment.Center);
        }
    }
}
