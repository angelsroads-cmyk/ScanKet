// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Disk performance test: sequential and random read/write with queue depth and threads,
    /// the same test patterns that are customary in disk benchmarks (SEQ1M Q8T1, RND4K Q32T1 …).</summary>
    public class PerfForm : Form
    {
        class DriveEntry { public string Root, Label = "", Fs = "", Model = ""; public VolumeKind Kind; public long Size, Free; public LinkInfo Link; }

        static readonly int[] Counts = { 1, 3, 5, 9 };
        static readonly int[] SizesMiB = { 16, 64, 256, 512, 1024, 2048, 4096, 8192 };
        static readonly int[] Times = { 1, 3, 5, 10 };
        static readonly string[] Units = { "MB/s", "GB/s", "IOPS", "μs" };

        List<DriveEntry> drives;
        int current, hoverTab = -1;
        readonly string wantLetter;
        readonly List<Rectangle> tabRects = new List<Rectangle>();
        readonly NeonButton bCount, bSize, bTime, bProfile, bUnit, bMode, bAll, bCopy, bHistory;
        readonly List<NeonButton> bTests = new List<NeonButton>();
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 60 };

        int countIdx, sizeIdx, timeIdx, profile, unit, mode;   // mode: 0 read+write, 1 read, 2 write
        BenchTest[] tests;
        BenchResult[,] results;            // [test, 0 = read / 1 = write]
        int runTest = -1, runCol = -1;
        string state = "";
        int progress = -1;
        float phase;
        volatile bool cancel;
        Thread worker;
        bool closeWhenDone;

        public PerfForm(string letter)
        {
            wantLetter = letter;
            Text = "ScanKet – " + Lang.T("perf_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(940), Theme.S(700));
            MinimumSize = new Size(Theme.S(760), Theme.S(600));
            ShowInTaskbar = false;
            // no size grip: on a monitor with negative coordinates it eats every click in a maximized dialog
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            countIdx = Clamp(Settings.GetInt("perf_count", 1), Counts.Length);
            sizeIdx = Clamp(Settings.GetInt("perf_size", 4), SizesMiB.Length);
            timeIdx = Clamp(Settings.GetInt("perf_time", 2), Times.Length);
            profile = Clamp(Settings.GetInt("perf_profile", 0), 4);
            unit = Clamp(Settings.GetInt("perf_unit", 0), Units.Length);
            mode = Clamp(Settings.GetInt("perf_mode", 0), 3);

            bCount = Chip(Theme.Purple, delegate(int d) { countIdx = Wrap(countIdx + d, Counts.Length); });
            bSize = Chip(Theme.Purple, delegate(int d) { sizeIdx = Wrap(sizeIdx + d, SizesMiB.Length); });
            bTime = Chip(Theme.Purple, delegate(int d) { timeIdx = Wrap(timeIdx + d, Times.Length); });
            bProfile = Chip(Theme.Orange, delegate(int d) { profile = Wrap(profile + d, 4); BuildTests(); });
            bUnit = Chip(Theme.Cyan, delegate(int d) { unit = Wrap(unit + d, Units.Length); });
            bMode = Chip(Theme.Pink, delegate(int d) { mode = Wrap(mode + d, 3); });
            tips.SetToolTip(bTime, Lang.T("p_time_tip"));
            tips.SetToolTip(bSize, Lang.T("p_size_tip"));

            bAll = new NeonButton { Text = Lang.T("p_all"), Primary = true, Accent = Theme.Lime, Icon = IconKind.Speed };
            bAll.Click += delegate { if (worker != null) cancel = true; else Start(-1); };
            bCopy = new NeonButton { Text = Lang.T("p_copy"), Accent = Theme.Cyan, Icon = IconKind.Check };
            bCopy.Click += delegate { NeonDialog.CopyText(this, Lang.T("perf_title"), Report()); };
            bHistory = new NeonButton { Text = Lang.T("history"), Accent = Theme.Cyan, Icon = IconKind.History };
            bHistory.Click += delegate { ShowHistory(); };
            Controls.AddRange(new Control[] { bAll, bCopy, bHistory });
            anim.Tick += delegate { phase += 0.15f; InvalidateGrid(); };
            BuildTests();
            UpdateTexts();
        }

        static int Clamp(int v, int n) { return v < 0 || v >= n ? 0 : v; }
        static int Wrap(int v, int n) { return ((v % n) + n) % n; }

        /// <summary>Option chip: left click – next value, right click – previous one.</summary>
        NeonButton Chip(Color c, Action<int> change)
        {
            var b = new NeonButton { Accent = c };
            b.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (worker != null || !b.ClientRectangle.Contains(e.Location)) return;
                if (e.Button == MouseButtons.Left) change(1);
                else if (e.Button == MouseButtons.Right) change(-1);
                else return;
                SaveOptions();
                UpdateTexts();
                Invalidate();
            };
            Controls.Add(b);
            return b;
        }

        void SaveOptions()
        {
            Settings.Set("perf_count", countIdx); Settings.Set("perf_size", sizeIdx); Settings.Set("perf_time", timeIdx);
            Settings.Set("perf_profile", profile); Settings.Set("perf_unit", unit); Settings.Set("perf_mode", mode);
            Settings.Save();
        }

        static string ProfileName(int p) { return Lang.T(new[] { "p_prof_default", "p_prof_nvme", "p_prof_peak", "p_prof_real" }[p]); }
        static string ModeName(int m) { return Lang.T(new[] { "p_mode_rw", "p_mode_r", "p_mode_w" }[m]); }
        static string SizeText(int mib) { return mib >= 1024 ? (mib / 1024) + " GiB" : mib + " MiB"; }

        void UpdateTexts()
        {
            bCount.Text = Lang.F("p_count", Counts[countIdx]);
            bSize.Text = Lang.F("p_size", SizeText(SizesMiB[sizeIdx]));
            bTime.Text = Lang.F("p_time", Times[timeIdx]);
            bProfile.Text = ProfileName(profile);
            bUnit.Text = Units[unit];
            bMode.Text = ModeName(mode);
            bAll.Text = worker != null ? Lang.T("stop") : Lang.T("p_all");
            bAll.Icon = worker != null ? IconKind.Stop : IconKind.Speed;
            bAll.Accent = worker != null ? Theme.Red : Theme.Lime;
            foreach (var b in new[] { bCount, bSize, bTime, bProfile, bUnit, bMode }) b.Enabled = worker == null || b == bUnit;
            foreach (var b in bTests) b.Enabled = worker == null;
            bCopy.Enabled = worker == null && HasResults();
        }

        void BuildTests()
        {
            switch (profile)
            {
                case 1: tests = DiskBench.Nvme; break;
                case 2: tests = DiskBench.Peak; break;
                case 3: tests = DiskBench.Real; break;
                default: tests = DiskBench.Default; break;
            }
            results = new BenchResult[tests.Length, 2];
            foreach (var b in bTests) { Controls.Remove(b); b.Dispose(); }
            bTests.Clear();
            for (int i = 0; i < tests.Length; i++)
            {
                int idx = i;
                var b = new NeonButton { Text = tests[i].Label, Accent = tests[i].Seq ? Theme.Orange : Theme.Purple };
                b.Click += delegate { if (worker == null) Start(idx); };
                tips.SetToolTip(b, Lang.T(tests[i].Seq ? "p_tip_seq" : "p_tip_rnd"));
                bTests.Add(b);
                Controls.Add(b);
            }
            PerformLayout();
            Invalidate();
        }

        bool HasResults()
        {
            foreach (var r in results) if (r != null) return true;
            return false;
        }

        // ---------------- drives ----------------
        protected override void OnShown(EventArgs e) { base.OnShown(e); LoadDrives(); }

        void LoadDrives()
        {
            var t = new Thread(delegate()
            {
                var list = new List<DriveEntry>();
                DriveInfo[] all;
                try { all = DriveInfo.GetDrives(); } catch { all = new DriveInfo[0]; }
                foreach (var di in all)
                {
                    try
                    {
                        if (di.DriveType == DriveType.CDRom || di.DriveType == DriveType.NoRootDirectory) continue;
                        string model;
                        var d = new DriveEntry { Root = di.Name };
                        d.Kind = DiskHealth.Classify(di.Name, out model);
                        if (d.Kind == VolumeKind.Floppy || d.Kind == VolumeKind.Optical || !di.IsReady) continue;
                        d.Model = model ?? "";
                        d.Label = di.VolumeLabel ?? ""; d.Fs = di.DriveFormat ?? ""; d.Size = di.TotalSize; d.Free = di.AvailableFreeSpace;
                        if (d.Kind == VolumeKind.Hdd || d.Kind == VolumeKind.Ssd || d.Kind == VolumeKind.Removable || d.Kind == VolumeKind.Unknown)
                            try { d.Link = DiskLink.Read(di.Name); } catch { }
                        list.Add(d);
                    }
                    catch { }
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        drives = list;
                        current = 0;
                        for (int i = 0; i < list.Count; i++)
                            if (!string.IsNullOrEmpty(wantLetter) && string.Equals(list[i].Root.TrimEnd('\\'), wantLetter.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) current = i;
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        DriveEntry Cur { get { return drives != null && current < drives.Count ? drives[current] : null; } }

        // ---------------- running ----------------
        void Start(int only)
        {
            var d = Cur;
            if (d == null || worker != null) return;
            long size = SizesMiB[sizeIdx] * 1048576L;
            // refresh the free space: something may have changed since the window opened
            try { d.Free = new DriveInfo(d.Root).AvailableFreeSpace; } catch { }
            if (d.Free < size + 64L * 1048576)
            {
                NeonDialog.Info(this, Lang.T("perf_title"), Lang.F("p_nospace", Theme.Size(size + 64L * 1048576), d.Root.TrimEnd('\\'), Theme.Size(d.Free)), Theme.Orange);
                return;
            }
            if (only < 0) results = new BenchResult[tests.Length, 2];
            else { results[only, 0] = null; results[only, 1] = null; }
            cancel = false;
            int count = Counts[countIdx], secs = Times[timeIdx], md = mode;
            var list = tests;
            string root = d.Root;
            worker = new Thread(delegate() { Work(root, size, count, secs, md, list, only); });
            worker.IsBackground = true;
            UpdateTexts();
            anim.Start();
            worker.Start();
        }

        void Ui(MethodInvoker m)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(m); } catch { }
        }

        void Work(string root, long size, int count, int secs, int md, BenchTest[] list, int only)
        {
            string file = null, dir = null, error = null;
            Func<bool> stop = delegate { return cancel; };
            try
            {
                Ui(delegate { state = Lang.F("p_prepare", 0); progress = 0; });
                file = DiskBench.Prepare(root, size, delegate(int p) { Ui(delegate { state = Lang.F("p_prepare", p); progress = p; }); }, stop, out dir);
                for (int col = 0; col < 2 && !cancel; col++)
                {
                    if ((col == 0 && md == 2) || (col == 1 && md == 1)) continue;
                    for (int i = 0; i < list.Length && !cancel; i++)
                    {
                        if (only >= 0 && i != only) continue;
                        BenchResult best = null;
                        for (int run = 1; run <= count && !cancel; run++)
                        {
                            int ti = i, c = col, rn = run;
                            Ui(delegate
                            {
                                runTest = ti; runCol = c; progress = -1;
                                state = Lang.F("p_running", list[ti].Label, Lang.T(c == 0 ? "p_read" : "p_write"), rn, count);
                            });
                            var r = DiskBench.Run(file, size, col == 1, list[i], secs, stop);
                            if (cancel) break;
                            if (best == null || r.MBps > best.MBps) best = r;
                            var show = best;
                            Ui(delegate { results[ti, c] = show; InvalidateGrid(); });
                            if (run < count) Thread.Sleep(400);   // short pause between runs
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { error = ex.Message; }
            finally { DiskBench.Cleanup(file, dir); }
            Ui(delegate
            {
                worker = null;
                anim.Stop();
                runTest = -1; runCol = -1; progress = -1;
                state = error != null ? Lang.F("p_error", error) : cancel ? Lang.T("p_stopped") : Lang.T("p_done");
                if (error == null && !cancel) SaveHistory(root, size, count, secs, md, list);
                UpdateTexts();
                Invalidate();
                if (closeWhenDone) Close();
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // never leave the test file behind: stop, let the worker delete it, then close
            if (worker != null) { cancel = true; closeWhenDone = true; e.Cancel = true; state = Lang.T("p_stopping"); Invalidate(); return; }
            base.OnFormClosing(e);
        }

        // ---------------- values ----------------
        string Value(BenchResult r)
        {
            if (r == null) return "0.00";
            switch (unit)
            {
                case 1: return (r.MBps / 1000).ToString("0.000");
                case 2: return r.Iops < 1000 ? r.Iops.ToString("0.0") : r.Iops.ToString("0");
                case 3: return r.LatUs < 10000 ? r.LatUs.ToString("0.00") : r.LatUs.ToString("0");
                default: return r.MBps < 10000 ? r.MBps.ToString("0.00") : r.MBps.ToString("0.0");
            }
        }

        string Report()
        {
            var d = Cur;
            var sb = new StringBuilder();
            sb.Append("ScanKet ").Append(Program.Version).Append(" – ").Append(Lang.T("perf_title")).Append("\r\n");
            if (d != null)
                sb.Append(d.Root.TrimEnd('\\')).Append("  ").Append(OptimizeForm.KindText(d.Kind)).Append("  ").Append(d.Model).Append("  ").Append(d.Fs)
                  .Append("  ").Append(Theme.Size(d.Size)).Append("\r\n");
            if (d != null) { Color c0; string l = LinkLine(d, out c0), l2; CompareLine(d, out l2, out c0); sb.Append(l).Append("\r\n"); if (l2.Length > 0) sb.Append(l2).Append("\r\n"); }
            sb.Append(SizeText(SizesMiB[sizeIdx])).Append(" × ").Append(Counts[countIdx]).Append(", ").Append(Times[timeIdx]).Append(" s, ")
              .Append(ProfileName(profile)).Append(", ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append("\r\n");
            for (int col = 0; col < 2; col++)
            {
                sb.Append("\r\n[").Append(Lang.T(col == 0 ? "p_read" : "p_write")).Append("]\r\n");
                for (int i = 0; i < tests.Length; i++)
                {
                    var r = results[i, col];
                    sb.Append("  ").Append(tests[i].Label.PadRight(16));
                    if (r == null) { sb.Append("-\r\n"); continue; }
                    sb.Append(r.MBps.ToString("0.00").PadLeft(10)).Append(" MB/s  [")
                      .Append(r.Iops.ToString("0.0").PadLeft(10)).Append(" IOPS]  <")
                      .Append(r.LatUs.ToString("0.00").PadLeft(10)).Append(" μs>\r\n");
                }
            }
            return sb.ToString();
        }

        // ---------------- history ----------------
        void SaveHistory(string root, long size, int count, int secs, int md, BenchTest[] list)
        {
            if (list != tests) return;
            var kv = new List<string>();
            DriveEntry d = null;
            foreach (var x in drives ?? new List<DriveEntry>()) if (x.Root == root) d = x;
            kv.AddRange(new[] { "drive", root.TrimEnd('\\'), "kind", d != null ? OptimizeForm.KindText(d.Kind) : "", "model", d != null ? d.Model : "",
                "profile", ProfileName(profile), "size", SizeText((int)(size / 1048576)), "runs", History.N(count), "time", History.N(secs) });
            var sb = new StringBuilder();
            for (int i = 0; i < list.Length; i++)
            {
                var r = results[i, 0]; var w = results[i, 1];
                if (r == null && w == null) continue;
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(list[i].Label).Append(": ").Append(r != null ? r.MBps.ToString("0.0") : "–").Append(" / ").Append(w != null ? w.MBps.ToString("0.0") : "–");
            }
            if (sb.Length == 0) return;
            kv.Add("res"); kv.Add(sb.ToString());
            History.Add("perf", root.TrimEnd('\\'), kv.ToArray());
        }

        void ShowHistory()
        {
            var cols = new List<HistCol>
            {
                new HistCol(Lang.T("hist_disk"), 200, false, delegate(HistRec r, HistRec p) { return r["drive"] + "  " + r["kind"] + (r["model"].Length > 0 ? "  ·  " + r["model"] : ""); }),
                new HistCol(Lang.T("hist_settings"), 260, false, delegate(HistRec r, HistRec p) { return r["profile"] + "  ·  " + r["size"] + " × " + r["runs"] + ", " + r["time"] + " s"; }),
                new HistCol(Lang.T("hist_results"), 480, false, delegate(HistRec r, HistRec p) { return r["res"]; })
            };
            using (var f = new HistoryForm(Lang.T("perf_title") + " – " + Lang.T("history"), "perf", cols)) f.ShowDialog(this);
        }

        // ---------------- layout ----------------
        int pad { get { return Theme.S(14); } }
        int TabsTop { get { return Theme.S(54); } }
        int TabsH { get { return Theme.S(52); } }
        int ChipsTop { get { return TabsTop + TabsH + Theme.S(12); } }
        int GridTop { get { return ChipsTop + Theme.S(36) + Theme.S(14); } }
        int LeftW { get { return Theme.S(178); } }
        int HeadH { get { return Theme.S(40); } }
        int FootH { get { return Theme.S(180); } }
        int RowH { get { return Math.Max(Theme.S(56), Math.Min(Theme.S(104), (ClientSize.Height - GridTop - HeadH - FootH - Theme.S(8)) / Math.Max(1, tests.Length) - Theme.S(8))); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (bAll == null || tests == null) return;
            int x = pad, h = Theme.S(36), gap = Theme.S(8);
            int W = ClientSize.Width - 2 * pad;
            var chips = new[] { bProfile, bCount, bSize, bTime, bMode, bUnit };
            var widths = new[] { 150, 120, 150, 120, 170, 90 };
            int total = 0; foreach (int w in widths) total += Theme.S(w);
            float k = Math.Min(1f, (W - gap * (chips.Length - 1)) / (float)total);
            for (int i = 0; i < chips.Length; i++)
            {
                int w = (int)(Theme.S(widths[i]) * k);
                chips[i].SetBounds(x, ChipsTop, w, h); x += w + gap;
            }
            bAll.SetBounds(pad, GridTop, LeftW, HeadH);
            int y = GridTop + HeadH + Theme.S(8);
            foreach (var b in bTests) { b.SetBounds(pad, y, LeftW, RowH); y += RowH + Theme.S(8); }
            bHistory.SetBounds(ClientSize.Width - pad - Theme.S(150), Theme.S(10), Theme.S(150), Theme.S(36));
            bCopy.SetBounds(ClientSize.Width - pad - Theme.S(230), ClientSize.Height - pad - Theme.S(38), Theme.S(230), Theme.S(38));
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        RectangleF Cell(int i, int col)
        {
            float cw = (ClientSize.Width - 2 * pad - LeftW - Theme.Sf(24)) / 2f;
            float x = pad + LeftW + Theme.Sf(12) + col * (cw + Theme.Sf(12));
            float y = GridTop + HeadH + Theme.Sf(8) + i * (RowH + Theme.Sf(8));
            return new RectangleF(x, y, cw, RowH);
        }

        void InvalidateGrid()
        {
            Invalidate(new Rectangle(0, GridTop, ClientSize.Width, ClientSize.Height - GridTop));
        }

        // ---------------- painting ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("perf_title"), Theme.Font(14f, true), Theme.Yellow, new PointF(pad, Theme.Sf(12)), 90);
            if (drives == null)
            {
                Theme.Text1(g, Lang.T("h_loading"), Theme.Font(11f, true), Theme.TextDim, new RectangleF(0, TabsTop, ClientSize.Width, Theme.Sf(40)), StringAlignment.Center);
                return;
            }
            DrawTabs(g);
            if (drives.Count == 0) Theme.Text1(g, Lang.T("p_nodrives"), Theme.Font(10f, true), Theme.TextDim, new RectangleF(pad, TabsTop, ClientSize.Width, TabsH));

            // column headers
            for (int col = 0; col < 2; col++)
            {
                var c = Cell(0, col);
                var hr = new RectangleF(c.X, GridTop, c.Width, HeadH);
                Color ac = col == 0 ? Theme.Cyan : Theme.Pink;
                bool off = (col == 0 && mode == 2) || (col == 1 && mode == 1);
                using (var p = Theme.Round(hr, Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(Theme.A(ac, off ? 10 : 30))) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.A(ac, off ? 60 : 150), 1.2f)) g.DrawPath(pen, p);
                }
                string head = Lang.T(col == 0 ? "p_read" : "p_write") + " (" + Units[unit] + ")";
                Theme.Text1(g, head, Theme.Font(11f, true), off ? Theme.TextDim : ac, hr, StringAlignment.Center);
            }

            double max = 0;
            foreach (var r in results) if (r != null) max = Math.Max(max, Metric(r));
            for (int i = 0; i < tests.Length; i++)
                for (int col = 0; col < 2; col++)
                    DrawCell(g, Cell(i, col), results[i, col], col, i == runTest && col == runCol, max);

            DrawFooter(g);
        }

        double Metric(BenchResult r)
        {
            switch (unit) { case 2: return r.Iops; case 3: return r.LatUs; default: return r.MBps; }
        }

        void DrawCell(Graphics g, RectangleF r, BenchResult res, int col, bool running, double max)
        {
            Color ac = col == 0 ? Theme.Cyan : Theme.Pink;
            using (var p = Theme.Round(r, Theme.Sf(8)))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                // bar: share of the best value in the table (shorter is better for latency, so it is not drawn there)
                if (res != null && max > 0 && unit != 3)
                {
                    float frac = (float)Math.Max(0.02, Math.Min(1, Metric(res) / max));
                    var state0 = g.Save();
                    g.SetClip(p);
                    var bar = new RectangleF(r.X, r.Y, r.Width * frac, r.Height);
                    using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Theme.A(ac, 18), Theme.A(ac, Theme.Light ? 70 : 85), LinearGradientMode.Horizontal))
                        g.FillRectangle(b, bar);
                    g.Restore(state0);
                }
                if (running)
                {
                    int a = 70 + (int)(60 * (0.5 + 0.5 * Math.Sin(phase)));
                    Theme.Glow(g, p, Theme.Yellow, 1.6f, a);
                }
                else using (var pen = new Pen(Theme.A(ac, res != null ? 170 : 80), 1.2f)) g.DrawPath(pen, p);
            }
            string v = Value(res);
            float dh = Math.Min(r.Height * 0.52f, Theme.Sf(44));
            float uw = Theme.Sf(56);
            float w = SevenSeg.Measure(v, dh);
            float avail = r.Width - uw - Theme.Sf(24);
            if (w > avail) { dh *= avail / w; w = avail; }
            float x = r.Right - uw - Theme.Sf(12) - w;
            SevenSeg.Draw(g, v, x, r.Y + (r.Height - dh) / 2, dh, res != null ? (Theme.Light ? Theme.Mix(ac, Color.Black, 0.2f) : ac) : Theme.A(ac, 70));
            Theme.Text1(g, Units[unit], Theme.Font(9f, true), res != null ? Theme.Text : Theme.TextDim,
                new RectangleF(r.Right - uw - Theme.Sf(6), r.Y + r.Height / 2, uw, r.Height / 2 - Theme.Sf(4)), StringAlignment.Near, StringAlignment.Near);
        }

        void DrawFooter(Graphics g)
        {
            int W = ClientSize.Width;
            float top = ClientSize.Height - FootH - pad + Theme.Sf(8);
            var d = Cur;
            // drive line
            string line = d == null ? "" : d.Root.TrimEnd('\\') + "  ·  " + OptimizeForm.KindText(d.Kind) + (d.Model.Length > 0 ? "  ·  " + d.Model : "") +
                (d.Fs.Length > 0 ? "  ·  " + d.Fs : "") + "  ·  " + Lang.F("p_free", Theme.Size(d.Free), Theme.Size(d.Size));
            Theme.Text1(g, line, Theme.Font(9f, true), Theme.Text, new RectangleF(pad, top, W - 2 * pad, Theme.Sf(22)));
            // connection + comparison with the link limit and with the typical speed of this class of drive
            Color lc;
            string l1 = LinkLine(d, out lc), l2;
            Color c2;
            CompareLine(d, out l2, out c2);
            Theme.Text1(g, l1, Theme.Font(9f, true), lc, new RectangleF(pad, top + Theme.Sf(26), W - 2 * pad, Theme.Sf(22)));
            Theme.Text1(g, l2, Theme.Font(9f, c2 != Theme.TextDim), c2, new RectangleF(pad, top + Theme.Sf(50), W - 2 * pad, Theme.Sf(22)));
            top += Theme.Sf(52);
            // state + progress
            var sr = new RectangleF(pad, top + Theme.Sf(26), W - 2 * pad, Theme.Sf(22));
            string st = state.Length > 0 ? state : Lang.T("p_idle");
            Theme.Text1(g, st, Theme.Font(9f, worker != null), worker != null ? Theme.Yellow : Theme.TextDim, sr);
            if (progress >= 0 && worker != null)
            {
                var pr = new RectangleF(pad + Theme.Sf(330), sr.Y + Theme.Sf(7), W - 2 * pad - Theme.Sf(330), Theme.Sf(8));
                using (var p = Theme.Round(pr, Theme.Sf(4))) using (var b = new SolidBrush(Theme.PanelHi)) g.FillPath(b, p);
                var fr = new RectangleF(pr.X, pr.Y, Math.Max(pr.Height, pr.Width * progress / 100f), pr.Height);
                using (var p = Theme.Round(fr, Theme.Sf(4))) using (var b = new LinearGradientBrush(pr, Theme.Yellow, Theme.Orange, 0f)) g.FillPath(b, p);
            }
            // explanation
            var hr = new RectangleF(pad, top + Theme.Sf(52), W - 2 * pad - Theme.Sf(246), FootH - Theme.Sf(108));
            Theme.TextWrap(g, Lang.F("p_hint", SizeText(SizesMiB[sizeIdx])), Theme.Font(8.5f), Theme.TextDim, hr);
        }

        static string MBps(double v) { return v.ToString(v >= 100 ? "0" : "0.0") + " MB/s"; }

        string LinkLine(DriveEntry d, out Color c)
        {
            c = Theme.TextDim;
            var li = d != null ? d.Link : null;
            if (li == null || li.Kind == "") return Lang.T("p_link_unknown");
            if (li.Kind == "USB") return Lang.T("p_link_usb");
            if (li.Current == "") return li.NeedAdmin ? Lang.T("p_link_admin") : Lang.T("p_link_unknown");
            c = Theme.Cyan;
            string s = Lang.F("p_link", li.Current) + "  ·  " + Lang.F("p_link_limit", MBps(li.CurrentMBps));
            if (li.Slower) { c = Theme.Orange; s += "  ·  " + Lang.F(li.Kind == "PCIe" ? "p_link_slower_pcie" : "p_link_slower", li.Best); }
            else if (li.Best != "") s += "  ·  " + Lang.T("p_link_full");
            return s;
        }

        void CompareLine(DriveEntry d, out string text, out Color c)
        {
            c = Theme.TextDim;
            var li = d != null ? d.Link : null;
            double best = 0;
            for (int i = 0; i < tests.Length; i++) if (results[i, 0] != null) best = Math.Max(best, results[i, 0].MBps);
            var parts = new List<string>();
            if (li != null && li.Typical != "") parts.Add(Lang.F("p_typical", li.Typical, li.TypicalLow.ToString("0"), li.TypicalHigh.ToString("0")));
            if (best <= 0)
            {
                text = parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) + "  ·  " + Lang.T("p_compare_after") : "";
                return;
            }
            c = Theme.Text;
            var res = new List<string> { Lang.F("p_best_read", MBps(best)) };
            if (li != null && li.CurrentMBps > 0) res.Add(Lang.F("p_of_link", Math.Min(100, (int)Math.Round(best * 100 / li.CurrentMBps))));
            if (li != null && li.TypicalLow > 0)
            {
                if (best < li.TypicalLow * 0.7) { res.Add(Lang.F("p_below_typical", li.Typical)); c = Theme.Orange; }
                else res.Add(Lang.F("p_typical_ok", li.Typical));
                res.Add(Lang.F("p_typical_range", li.TypicalLow.ToString("0"), li.TypicalHigh.ToString("0")));
            }
            text = string.Join("  ·  ", res.ToArray());
        }

        void DrawTabs(Graphics g)
        {
            tabRects.Clear();
            int n = drives.Count, gap = Theme.S(8);
            if (n == 0) return;
            int tw = Math.Min(Theme.S(170), (ClientSize.Width - 2 * pad - (n - 1) * gap) / n);
            for (int i = 0; i < n; i++)
            {
                var d = drives[i];
                var r = new Rectangle(pad + i * (tw + gap), TabsTop, tw, TabsH);
                tabRects.Add(r);
                bool act = i == current, hov = i == hoverTab && worker == null;
                Color kc = OptimizeForm.KindColor(d.Kind);
                if (kc == Theme.TextDim) kc = Theme.Purple;
                using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(act ? Theme.A(kc, 45) : hov ? Theme.A(kc, 25) : Theme.Panel)) g.FillPath(b, p);
                    if (act) Theme.Glow(g, p, kc, 1.5f, 60);
                    else using (var pen = new Pen(Theme.A(kc, 150), 1.2f)) g.DrawPath(pen, p);
                }
                Theme.Text1(g, d.Root.TrimEnd('\\'), Theme.Font(11f, true), Theme.Text, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(4), Theme.Sf(40), Theme.Sf(26)));
                Theme.Text1(g, OptimizeForm.KindText(d.Kind), Theme.Font(8.5f, true), kc, new RectangleF(r.X + Theme.Sf(46), r.Y + Theme.Sf(4), r.Width - Theme.Sf(52), Theme.Sf(26)), StringAlignment.Far);
                string sub = d.Label.Length > 0 ? d.Label : (d.Model.Length > 0 ? d.Model : d.Fs);
                Theme.Text1(g, sub, Theme.Font(8f), Theme.TextDim, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(28), r.Width - Theme.Sf(16), Theme.Sf(20)));
            }
        }

        // ---------------- input ----------------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1;
            for (int i = 0; i < tabRects.Count; i++) if (tabRects[i].Contains(e.Location)) h = i;
            if (h != hoverTab) { hoverTab = h; Cursor = h >= 0 && worker == null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hoverTab >= 0) { hoverTab = -1; Invalidate(); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || worker != null) return;
            for (int i = 0; i < tabRects.Count; i++)
                if (tabRects[i].Contains(e.Location) && i != current)
                {
                    current = i;
                    results = new BenchResult[tests.Length, 2];
                    state = "";
                    UpdateTexts();
                    Invalidate();
                    return;
                }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (worker != null) cancel = true; else Close(); return true; }
            if (keyData == Keys.F5 && worker == null) { Start(-1); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tips.Dispose(); anim.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
