// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>
    /// Disk optimization: file-level defragmentation with a cluster map for hard disks, TRIM and safe Windows
    /// settings for SSDs, and nothing at all for USB sticks, memory cards, floppies, CD/DVD and network drives.
    /// </summary>
    public class OptimizeForm : Form
    {
        class DriveEntry
        {
            public string Root, Label = "", Model = "", Fs = "";
            public long Size, Free;
            public VolumeKind Kind;
        }

        readonly bool isAdmin;
        readonly string wantLetter, filter;
        List<DriveEntry> drives;
        int current;
        readonly List<Rectangle> tabRects = new List<Rectangle>();
        int hoverTab = -1;
        readonly ToolTip tips = new ToolTip();
        readonly NeonButton bHistory;
        readonly NeonButton bRefresh, bAdmin, bAnalyze, bDefrag, bSelected, bStop, bTrimNow, bApply, bRecommended, bRestore;
        readonly ListView fragList;
        readonly List<NeonCheck> checks = new List<NeonCheck>();
        List<SsdTweak> tweaks;
        DefragEngine engine;
        Thread worker;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
        string message = "";
        Color messageColor;
        bool analyzed;
        public event Action RestartRequested;

        public string CurrentLetter { get { var d = Cur; return d != null ? d.Root : wantLetter; } }

        public OptimizeForm(string letter, bool admin) : this(letter, admin, null) { }

        public OptimizeForm(string letter, bool admin, string filterPath)
        {
            isAdmin = admin;
            filter = filterPath;
            wantLetter = !string.IsNullOrEmpty(filterPath) ? Path.GetPathRoot(filterPath) : letter;
            Text = "ScanKet – " + Lang.T("o_title");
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

            bRefresh = Btn(IconKind.Refresh, Theme.Lime, null);
            bAdmin = Btn(IconKind.Shield, Theme.Orange, Lang.T("h_admin_btn"));
            bAnalyze = Btn(IconKind.Pulse, Theme.Cyan, Lang.T("o_analyze"));
            bDefrag = Btn(IconKind.Defrag, Theme.Orange, Lang.T("o_defrag"));
            bDefrag.Primary = true;
            bSelected = Btn(IconKind.Check, Theme.Pink, Lang.T("o_selected"));
            bStop = Btn(IconKind.Stop, Theme.Red, Lang.T("o_stop"));
            bTrimNow = Btn(IconKind.Bolt, Theme.Cyan, Lang.T("o_trim_now"));
            bApply = Btn(IconKind.Check, Theme.Lime, Lang.T("o_apply"));
            bApply.Primary = true;
            bRecommended = Btn(IconKind.Shield, Theme.Cyan, Lang.T("o_recommended"));
            bRestore = Btn(IconKind.Back, Theme.Purple, Lang.T("o_restore"));
            bAdmin.Visible = false;
            tips.SetToolTip(bRefresh, Lang.T("h_refresh"));
            tips.SetToolTip(bAdmin, Lang.T("admin"));

            bRefresh.Click += delegate { if (!Busy) LoadDrives(); };
            bAdmin.Click += delegate { if (RestartRequested != null) RestartRequested(); };
            bHistory = Btn(IconKind.History, Theme.Cyan, Lang.T("history"));
            bHistory.Click += delegate { ShowHistory(); };
            bAnalyze.Click += delegate { StartAnalyze(); };
            bDefrag.Click += delegate { StartDefrag(false); };
            bSelected.Click += delegate { StartDefrag(true); };
            bStop.Click += delegate { if (engine != null) engine.Cancel = true; };
            bTrimNow.Click += delegate { RunTrim(); };
            bApply.Click += delegate { ApplyTweaks(null); };
            bRecommended.Click += delegate { foreach (var c in checks) { var t = (SsdTweak)c.Tag; if (t.Recommended.HasValue) c.Checked = t.Recommended.Value; } };
            bRestore.Click += delegate { RestoreTweaks(); };

            fragList = NeonList.Create();
            fragList.MultiSelect = true;
            fragList.Columns.Add(Lang.T("o_col_file"), Theme.S(420));
            fragList.Columns.Add(Lang.T("o_col_frag"), Theme.S(110), HorizontalAlignment.Right);
            fragList.Columns.Add(Lang.T("o_col_size"), Theme.S(110), HorizontalAlignment.Right);
            fragList.SelectedIndexChanged += delegate { UpdateButtons(); };
            fragList.DoubleClick += delegate
            {
                if (fragList.SelectedItems.Count == 0) return;
                var f = ((RowTag)fragList.SelectedItems[0].Tag).Data as FragFile;
                if (f != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f.Path + "\""); } catch { }
            };
            Controls.Add(fragList);
            timer.Tick += delegate { OnTick(); };
        }

        NeonButton Btn(IconKind k, Color c, string text)
        {
            var b = new NeonButton { Icon = k, Accent = c, Text = text };
            Controls.Add(b);
            return b;
        }

        bool Busy { get { return worker != null && worker.IsAlive; } }
        DriveEntry Cur { get { return drives != null && current < drives.Count ? drives[current] : null; } }

        protected override void OnShown(EventArgs e) { base.OnShown(e); LoadDrives(); }

        void LoadDrives()
        {
            drives = null;
            ShowFor(null);
            Invalidate();
            var t = new Thread(delegate()
            {
                var list = new List<DriveEntry>();
                DriveInfo[] all;
                try { all = DriveInfo.GetDrives(); } catch { all = new DriveInfo[0]; }
                foreach (var di in all)
                {
                    var d = new DriveEntry { Root = di.Name };
                    try
                    {
                        string model;
                        d.Kind = DiskHealth.Classify(di.Name, out model);
                        d.Model = model;
                        bool floppy = d.Kind == VolumeKind.Floppy;
                        if (!floppy && di.IsReady)
                        {
                            d.Label = di.VolumeLabel; d.Fs = di.DriveFormat; d.Size = di.TotalSize; d.Free = di.TotalFreeSpace;
                        }
                        else if (d.Kind == VolumeKind.Hdd || d.Kind == VolumeKind.Ssd) continue;
                    }
                    catch { d.Kind = VolumeKind.Unknown; }
                    list.Add(d);
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        drives = list;
                        int pick = -1;
                        for (int i = 0; i < list.Count; i++)
                            if (!string.IsNullOrEmpty(wantLetter) && string.Equals(list[i].Root.TrimEnd('\\'), wantLetter.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) pick = i;
                        // no (known) drive asked for: start on the first hard disk or SSD
                        for (int i = 0; i < list.Count && pick < 0; i++) if (list[i].Kind == VolumeKind.Hdd || list[i].Kind == VolumeKind.Ssd) pick = i;
                        SelectDrive(Math.Max(0, pick));
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void SelectDrive(int i)
        {
            if (Busy) return;
            current = i;
            engine = null;
            analyzed = false;
            message = "";
            fragList.Items.Clear();
            ShowFor(Cur);
            PerformLayout();
            Invalidate();
        }

        void ShowFor(DriveEntry d)
        {
            bool hdd = d != null && d.Kind == VolumeKind.Hdd;
            bool ssd = d != null && d.Kind == VolumeKind.Ssd;
            bool ntfs = d != null && string.Equals(d.Fs, "NTFS", StringComparison.OrdinalIgnoreCase);
            bool hddOk = hdd && ntfs && isAdmin;
            bAnalyze.Visible = bDefrag.Visible = bSelected.Visible = bStop.Visible = hddOk;
            fragList.Visible = hddOk;
            bTrimNow.Visible = bApply.Visible = bRecommended.Visible = bRestore.Visible = ssd;
            foreach (var c in checks) { Controls.Remove(c); c.Dispose(); }
            checks.Clear();
            tweaks = null;
            if (ssd)
            {
                tweaks = SsdTweaks.For(d.Root);
                foreach (var t in tweaks)
                {
                    var c = new NeonCheck { Text = t.Title, Description = t.Desc, Checked = t.Current, Tag = t, Accent = Theme.Cyan, BackColor = Color.Transparent };
                    checks.Add(c);
                    Controls.Add(c);
                    c.BringToFront();
                }
            }
            bAdmin.Visible = !isAdmin && Environment.OSVersion.Version.Major >= 6 && (hdd && ntfs || ssd);
            UpdateButtons();
        }

        void UpdateButtons()
        {
            bool busy = Busy;
            bAnalyze.Enabled = !busy;
            bDefrag.Enabled = !busy && analyzed && engine != null && engine.FragFiles > 0;
            bSelected.Enabled = !busy && analyzed && fragList.SelectedItems.Count > 0;
            bStop.Enabled = busy;
            bRefresh.Enabled = !busy;
            bool canSsd = isAdmin && !busy;
            bApply.Enabled = bRecommended.Enabled = bRestore.Enabled = canSsd;
            bTrimNow.Enabled = canSsd && SsdTweaks.HasRetrim;
            foreach (var c in checks) c.Enabled = canSsd;
        }

        // ---------------- HDD: analysis & defragmentation ----------------
        void StartAnalyze()
        {
            var d = Cur;
            if (Busy || d == null || d.Kind != VolumeKind.Hdd) return;
            engine = new DefragEngine(d.Root, filter);
            analyzed = false;
            fragList.Items.Clear();
            SetMessage(Lang.T("o_analyzing"), Theme.Cyan);
            var eng = engine;
            Run(delegate
            {
                bool ok = eng.Analyze();
                return delegate
                {
                    analyzed = ok && !eng.Cancel;
                    if (!ok) SetMessage(eng.Error == "admin" ? Lang.T("o_need_admin") : eng.Error == "fs" ? Lang.T("o_fs") : Lang.T("error") + ": " + eng.Error, Theme.Red);
                    else if (eng.Cancel) SetMessage(Lang.T("cancelled"), Theme.Orange);
                    else if (eng.FragFiles == 0) SetMessage(Lang.T("o_nofrag"), Theme.Lime);
                    else SetMessage(Lang.F("o_found", Theme.Count(eng.FragFiles), eng.FragPercent.ToString("0.0")), Theme.Orange);
                    FillList();
                };
            });
        }

        void StartDefrag(bool selectedOnly)
        {
            var d = Cur;
            if (Busy || engine == null || !analyzed || d == null || d.Kind != VolumeKind.Hdd) return;   // never on SSD / USB / unknown media
            var files = new List<FragFile>();
            if (selectedOnly)
            {
                foreach (ListViewItem it in fragList.SelectedItems)
                {
                    var f = ((RowTag)it.Tag).Data as FragFile;
                    if (f != null && !f.Done) files.Add(f);
                }
            }
            else lock (engine.Fragmented) foreach (var f in engine.Fragmented) if (!f.Done) files.Add(f);
            if (files.Count == 0) return;
            if (!NeonDialog.Confirm(this, Lang.T("o_defrag"), Lang.F("o_confirm", Theme.Count(files.Count), d.Root), Theme.Orange)) return;
            engine.Cancel = false;
            SetMessage(Lang.T("o_working"), Theme.Orange);
            var eng = engine;
            double before = eng.FragPercent;
            string droot = d.Root.TrimEnd('\\');
            Run(delegate
            {
                eng.Defragment(files);
                return delegate
                {
                    string m = Lang.F("o_done_fmt", Theme.Count(eng.Moved), Theme.Count(files.Count), Theme.Count(eng.Failed));
                    if (eng.Cancel) m = Lang.T("cancelled") + "  ·  " + m;
                    History.Add("optimize", droot, "drive", droot, "kind", "HDD", "action", "defrag", "files", History.N(files.Count),
                        "moved", History.N(eng.Moved), "failed", History.N(eng.Failed), "before", History.N(before), "cancel", eng.Cancel ? "1" : "0");
                    SetMessage(m, eng.Failed > 0 ? Theme.Orange : Theme.Lime);
                    FillList();
                };
            });
        }

        void Run(Func<MethodInvoker> work)
        {
            worker = new Thread(delegate()
            {
                MethodInvoker done = null;
                try { done = work(); }
                catch (Exception ex) { string msg = ex.Message; done = delegate { SetMessage(Lang.T("error") + ": " + msg, Theme.Red); }; }
                try { BeginInvoke((MethodInvoker)delegate { worker = null; try { if (done != null) done(); } finally { UpdateButtons(); Invalidate(); } }); } catch { }
            });
            worker.IsBackground = true;
            worker.Start();
            timer.Start();
            UpdateButtons();
        }

        void OnTick()
        {
            if (!Busy) { timer.Stop(); }
            Invalidate(new Rectangle(0, BodyTop, ClientSize.Width, Math.Max(1, ClientSize.Height - BodyTop)), false);
            Update();
        }

        void FillList()
        {
            fragList.BeginUpdate();
            fragList.Items.Clear();
            if (engine != null)
                lock (engine.Fragmented)
                {
                    int n = 0;
                    foreach (var f in engine.Fragmented)
                    {
                        if (f.Done) continue;
                        if (++n > 5000) break;
                        var it = new ListViewItem(new[] { f.Path, Theme.Count(f.Fragments), Theme.Size(f.Size) })
                        { Tag = new RowTag { Data = f, Color = f.Failed ? (Color?)Theme.Red : null } };
                        fragList.Items.Add(it);
                    }
                }
            fragList.EndUpdate();
            NeonList.Fit(fragList, 0);
            UpdateButtons();
        }

        void SetMessage(string m, Color c) { message = m ?? ""; messageColor = c; Invalidate(); }

        // ---------------- SSD ----------------
        void RunTrim()
        {
            var d = Cur;
            if (Busy || d == null || d.Kind != VolumeKind.Ssd || !SsdTweaks.HasRetrim) return;
            if (!SsdTweaks.TrimOn()) { SetMessage(Lang.T("o_trim_disabled"), Theme.Orange); return; }
            SetMessage(Lang.T("o_retrim_running"), Theme.Cyan);
            string root = d.Root.TrimEnd('\\');
            Run(delegate
            {
                string o;
                // "defrag X: /L" = ReTrim only: tells the SSD which blocks are free, moves no data
                int rc = Shell.Run(Shell.Sys("defrag.exe"), root + " /L", 30 * 60 * 1000, out o);
                return delegate
                {
                    History.Add("optimize", root, "drive", root, "kind", "SSD", "action", "trim", "ok", rc == 0 ? "1" : "0", "code", History.N(rc));
                    SetMessage(rc == 0 ? Lang.F("o_trim_ok", root) : Lang.T("o_trim_fail") + " (" + rc + ")", rc == 0 ? Theme.Lime : Theme.Red);
                };
            });
        }

        void ApplyTweaks(Dictionary<string, bool> want)
        {
            if (tweaks == null || !isAdmin) return;
            var errors = new List<string>();
            int changed = 0;
            foreach (var c in checks)
            {
                var t = (SsdTweak)c.Tag;
                bool v = want != null ? (want.ContainsKey(t.Id) ? want[t.Id] : t.Current) : c.Checked;
                if (v == t.Current) continue;
                SsdTweaks.SaveOriginal(t);
                string err = t.Apply(v);
                if (err != null) errors.Add(t.Title + ": " + err);
                else changed++;
                t.Current = t.Read();
                c.Checked = t.Current;
            }
            if (changed > 0 || errors.Count > 0)
            {
                var d0 = Cur;
                var states = new List<string>();
                foreach (var c in checks) { var t = (SsdTweak)c.Tag; states.Add(t.Title + ": " + (t.Current ? "✓" : "✕")); }
                string dr = d0 != null ? d0.Root.TrimEnd('\\') : "";
                History.Add("optimize", dr, "drive", dr, "kind", "SSD", "action", want != null ? "restore" : "tweaks", "changed", History.N(changed),
                    "errors", string.Join("; ", errors.ToArray()), "state", string.Join(", ", states.ToArray()));
            }
            if (errors.Count > 0) SetMessage(string.Join("  ·  ", errors.ToArray()), Theme.Red);
            else SetMessage(changed > 0 ? Lang.F("o_applied", changed) : Lang.T("o_nothing"), changed > 0 ? Theme.Lime : Theme.TextDim);
            Invalidate();
        }

        void RestoreTweaks()
        {
            var want = new Dictionary<string, bool>();
            foreach (var t in tweaks ?? new List<SsdTweak>())
            {
                var o = SsdTweaks.Original(t);
                if (o.HasValue) want[t.Id] = o.Value;
            }
            if (want.Count == 0) { SetMessage(Lang.T("o_nothing"), Theme.TextDim); return; }
            ApplyTweaks(want);
        }

        void ShowHistory()
        {
            var cols = new List<HistCol>
            {
                new HistCol(Lang.T("hist_disk"), 110, false, delegate(HistRec r, HistRec p) { return r["drive"] + "  " + r["kind"]; }),
                new HistCol(Lang.T("hist_action"), 190, false, delegate(HistRec r, HistRec p) { return Lang.T("hist_act_" + r["action"]); }),
                new HistCol(Lang.T("hist_results"), 560, false, delegate(HistRec r, HistRec p)
                {
                    switch (r["action"])
                    {
                        case "defrag":
                            return Lang.F("hist_defrag_res", Theme.Count(Math.Max(0, r.L("moved"))), Theme.Count(Math.Max(0, r.L("files"))), Theme.Count(Math.Max(0, r.L("failed"))),
                                r.D("before") >= 0 ? r.D("before").ToString("0.0") : "?") + (r["cancel"] == "1" ? "  ·  " + Lang.T("cancelled") : "");
                        case "trim": return r["ok"] == "1" ? Lang.T("hist_ok") : Lang.T("o_trim_fail") + " (" + r["code"] + ")";
                        default: return Lang.F("hist_tweaks_res", r["changed"]) + "  ·  " + r["state"] + (r["errors"].Length > 0 ? "  ·  " + r["errors"] : "");
                    }
                })
            };
            using (var f = new HistoryForm(Lang.T("o_title") + " – " + Lang.T("history"), "optimize", cols)) f.ShowDialog(this);
        }

        // ---------------- layout ----------------
        int pad { get { return Theme.S(14); } }
        int TabsTop { get { return Theme.S(54); } }
        int TabsH { get { return Theme.S(58); } }
        int BodyTop { get { return TabsTop + TabsH + Theme.S(14); } }
        int LeftW { get { return Theme.S(270); } }

        Rectangle MapRect
        {
            get
            {
                int x = pad + LeftW + Theme.S(14), w = ClientSize.Width - x - pad;
                int h = Math.Max(Theme.S(150), (int)((ClientSize.Height - BodyTop - pad) * 0.46f));
                return new Rectangle(x, BodyTop, w, h);
            }
        }

        Rectangle TweakRect
        {
            get
            {
                int x = pad + LeftW + Theme.S(14);
                return new Rectangle(x, BodyTop, ClientSize.Width - x - pad, ClientSize.Height - BodyTop - pad - Theme.S(58));
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (fragList == null) return;
            int W = ClientSize.Width, H = ClientSize.Height, bs = Theme.S(38), bh = Theme.S(40), gap = Theme.S(8);
            bRefresh.SetBounds(W - pad - bs, Theme.S(10), bs, bs);
            int aw = Theme.S(250);
            int hw = Theme.S(150);
            bHistory.SetBounds(bRefresh.Left - gap - hw, Theme.S(10), hw, bs);
            bAdmin.SetBounds(bHistory.Left - gap - aw, Theme.S(10), aw, bs);

            // HDD
            int y = BodyTop + Theme.S(212);
            foreach (var b in new[] { bAnalyze, bDefrag, bSelected, bStop }) { b.SetBounds(pad, y, LeftW, bh); y += bh + gap; }
            var m = MapRect;
            int ly = m.Bottom + Theme.S(36);
            fragList.SetBounds(m.X, ly, m.Width, Math.Max(Theme.S(60), H - ly - pad));
            NeonList.Fit(fragList, 0);

            // SSD
            int ty = BodyTop + Theme.S(262) + Theme.S(12) + Theme.S(150) - bh - Theme.S(14);
            bTrimNow.SetBounds(pad + Theme.S(14), ty, LeftW - Theme.S(28), bh);
            var tr = TweakRect;
            int cy = tr.Y + Theme.S(40);
            foreach (var c in checks)
            {
                int ch = Theme.S(76);
                c.SetBounds(tr.X + Theme.S(16), cy, tr.Width - Theme.S(32), ch);
                cy += ch + Theme.S(4);
            }
            int bw = Theme.S(200), by = H - pad - bh;
            bApply.SetBounds(W - pad - bw, by, bw, bh);
            bRecommended.SetBounds(bApply.Left - gap - bw, by, bw, bh);
            bRestore.SetBounds(bRecommended.Left - gap - bw, by, bw, bh);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        // ---------------- painting ----------------
        internal static string KindText(VolumeKind k)
        {
            switch (k)
            {
                case VolumeKind.Hdd: return "HDD";
                case VolumeKind.Ssd: return "SSD";
                case VolumeKind.Removable: return "USB / SD";
                case VolumeKind.Floppy: return "FDD";
                case VolumeKind.Optical: return "CD / DVD";
                case VolumeKind.Network: return Lang.T("o_k_net");
                case VolumeKind.Ram: return "RAM";
                default: return "?";
            }
        }

        internal static Color KindColor(VolumeKind k)
        {
            switch (k)
            {
                case VolumeKind.Hdd: return Theme.Orange;
                case VolumeKind.Ssd: return Theme.Cyan;
                case VolumeKind.Removable: return Theme.Purple;
                default: return Theme.TextDim;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("o_title"), Theme.Font(14f, true), Theme.Orange, new PointF(pad, Theme.Sf(12)), 90);
            if (filter != null)
                Theme.Text1(g, Lang.F("o_filter", filter), Theme.Font(8.5f), Theme.TextDim, new RectangleF(pad + Theme.Sf(250), Theme.Sf(14), ClientSize.Width - Theme.Sf(560), Theme.Sf(24)));
            if (drives == null)
            {
                Theme.Text1(g, Lang.T("h_loading"), Theme.Font(11f, true), Theme.TextDim, new RectangleF(0, TabsTop, ClientSize.Width, Theme.Sf(200)), StringAlignment.Center);
                return;
            }
            DrawTabs(g);
            var d = Cur;
            if (d == null) return;
            switch (d.Kind)
            {
                case VolumeKind.Hdd: PaintHdd(g, d); break;
                case VolumeKind.Ssd: PaintSsd(g, d); break;
                default: PaintOther(g, d); break;
            }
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
                bool act = i == current, hov = i == hoverTab;
                Color kc = KindColor(d.Kind);
                using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(act ? Theme.A(kc, 45) : hov ? Theme.A(kc, 25) : Theme.Panel)) g.FillPath(b, p);
                    if (act) Theme.Glow(g, p, kc, 1.5f, 60);
                    else using (var pen = new Pen(Theme.A(kc, 150), 1.2f)) g.DrawPath(pen, p);
                }
                Theme.Text1(g, d.Root.TrimEnd('\\'), Theme.Font(11f, true), Theme.Text, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(4), Theme.Sf(40), Theme.Sf(26)));
                Theme.Text1(g, KindText(d.Kind), Theme.Font(8.5f, true), kc, new RectangleF(r.X + Theme.Sf(46), r.Y + Theme.Sf(4), r.Width - Theme.Sf(52), Theme.Sf(26)), StringAlignment.Far);
                string sub = d.Label.Length > 0 ? d.Label : (d.Model.Length > 0 ? d.Model : d.Fs);
                Theme.Text1(g, sub, Theme.Font(8f), Theme.TextDim, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(30), r.Width - Theme.Sf(16), Theme.Sf(20)));
            }
        }

        void DrawMessage(Graphics g, RectangleF r)
        {
            if (message.Length > 0) Theme.Text1(g, message, Theme.Font(9f, true), messageColor, r);
        }

        void PaintOther(Graphics g, DriveEntry d)
        {
            string key;
            switch (d.Kind)
            {
                case VolumeKind.Removable: key = "o_usb"; break;
                case VolumeKind.Floppy: key = "o_floppy"; break;
                case VolumeKind.Optical: key = "o_optical"; break;
                case VolumeKind.Network: key = "o_network"; break;
                case VolumeKind.Ram: key = "o_ram"; break;
                default: key = "o_unknown"; break;
            }
            var r = new Rectangle(pad, BodyTop, ClientSize.Width - 2 * pad, Theme.S(170));
            Theme.DrawPanel(g, r, Theme.Purple, d.Root.TrimEnd('\\') + "  ·  " + KindText(d.Kind) + (d.Model.Length > 0 ? "  ·  " + d.Model : ""));
            Theme.TextWrap(g, Lang.T(key), Theme.Font(10.5f), Theme.Text, new RectangleF(r.X + Theme.Sf(18), r.Y + Theme.Sf(40), r.Width - Theme.Sf(36), r.Height - Theme.Sf(50)));
        }

        void PaintHdd(Graphics g, DriveEntry d)
        {
            bool ntfs = string.Equals(d.Fs, "NTFS", StringComparison.OrdinalIgnoreCase);
            if (!ntfs || !isAdmin)
            {
                var r0 = new Rectangle(pad, BodyTop, ClientSize.Width - 2 * pad, Theme.S(170));
                Theme.DrawPanel(g, r0, Theme.Orange, d.Root.TrimEnd('\\') + "  ·  HDD" + (d.Model.Length > 0 ? "  ·  " + d.Model : ""));
                Theme.TextWrap(g, !ntfs ? Lang.T("o_fs") : Lang.T("o_need_admin"), Theme.Font(10.5f), Theme.Text, new RectangleF(r0.X + Theme.Sf(18), r0.Y + Theme.Sf(40), r0.Width - Theme.Sf(36), r0.Height - Theme.Sf(50)));
                return;
            }
            var e = engine;
            // stats card
            var sr = new Rectangle(pad, BodyTop, LeftW, Theme.S(200));
            double pct = e != null && e.Phase >= 2 ? e.FragPercent : -1;
            Color pc = pct < 0 ? Theme.TextDim : pct < 5 ? Theme.Lime : pct < 15 ? Theme.Orange : Theme.Red;
            Theme.DrawPanel(g, sr, pc, Lang.T("o_frag"));
            string v = pct < 0 ? "--" : pct.ToString(pct < 10 ? "0.0" : "0");
            float dh = Theme.Sf(40), w = SevenSeg.Measure(v, dh);
            SevenSeg.Draw(g, v, sr.X + Theme.Sf(18), sr.Y + Theme.Sf(36), dh, pc);
            Theme.GlowText(g, "%", Theme.Font(14f, true), pc, new PointF(sr.X + Theme.Sf(26) + w, sr.Y + Theme.Sf(54)), 50);
            float ry = sr.Y + Theme.Sf(92), rh = Theme.Sf(20);
            Action<string, string> row = delegate(string k, string val)
            {
                Theme.Text1(g, Lang.T(k), Theme.Font(8.5f), Theme.TextDim, new RectangleF(sr.X + Theme.Sf(16), ry, sr.Width * 0.62f, rh));
                Theme.Text1(g, val, Theme.Font(8.5f, true), Theme.Text, new RectangleF(sr.X + sr.Width * 0.55f, ry, sr.Width * 0.45f - Theme.Sf(14), rh), StringAlignment.Far);
                ry += rh;
            };
            row("o_files", e != null ? Theme.Count(e.Files) : "-");
            row("o_fragfiles", e != null ? Theme.Count(e.FragFiles) : "-");
            row("o_fragments", e != null ? Theme.Count(e.Fragments) : "-");
            row("o_moved", e != null && e.Phase >= 3 || e != null && e.Moved > 0 ? Theme.Count(e.Moved) + (e.ToMove > 0 ? " / " + Theme.Count(e.ToMove) : "") : "-");
            row("free", Theme.Size(d.Free) + " / " + Theme.Size(d.Size));

            // legend under the buttons
            float lgy = bStop.Bottom + Theme.Sf(14);
            var legend = new[] { new KeyValuePair<string, Color>("o_leg_free", MapFree), new KeyValuePair<string, Color>("o_leg_used", MapUsed),
                new KeyValuePair<string, Color>("o_leg_frag", Theme.Red), new KeyValuePair<string, Color>("o_leg_done", Theme.Lime),
                new KeyValuePair<string, Color>("o_leg_mft", Theme.Purple), new KeyValuePair<string, Color>("o_leg_work", Theme.Yellow) };
            for (int i = 0; i < legend.Length; i++)
            {
                float lx = pad + (i % 2) * (LeftW / 2f), lyy = lgy + (i / 2) * Theme.Sf(22);
                using (var b = new SolidBrush(legend[i].Value)) g.FillRectangle(b, lx, lyy + Theme.Sf(5), Theme.Sf(11), Theme.Sf(11));
                Theme.Text1(g, Lang.T(legend[i].Key), Theme.Font(8f), Theme.Text, new RectangleF(lx + Theme.Sf(16), lyy, LeftW / 2f - Theme.Sf(18), Theme.Sf(22)));
            }

            // map
            var m = MapRect;
            Theme.DrawPanel(g, m, Theme.Cyan, Lang.T("o_map") + "  ·  " + d.Root.TrimEnd('\\') + (d.Model.Length > 0 ? "  ·  " + d.Model : ""));
            DrawMap(g, new Rectangle(m.X + Theme.S(12), m.Y + Theme.S(34), m.Width - Theme.S(24), m.Height - Theme.S(46)), e);

            // status line between map and list
            float sy = m.Bottom + Theme.Sf(6);
            string head = Lang.T("o_list") + (e != null && analyzed ? "  (" + Theme.Count(fragList.Items.Count) + ")" : "");
            Theme.GlowText(g, head, Theme.Font(9f, true), Theme.Cyan, new PointF(m.X, sy + Theme.Sf(2)), 60);
            float hw = Theme.MeasureGlow(g, head, Theme.Font(9f, true)).Width + Theme.Sf(20);
            string msg = Busy && e != null ? (e.Phase == 1 ? Lang.T("o_reading_map") : e.Current) : message;
            Color mc = Busy ? Theme.TextDim : messageColor;
            if (!string.IsNullOrEmpty(msg))
                using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(mc))
                    g.DrawString(msg, Theme.Font(8.5f, !Busy), b, new RectangleF(m.X + hw, sy, m.Width - hw, Theme.Sf(24)), sf);
            if (!analyzed && !Busy)
                Theme.TextWrap(g, Lang.T("o_hdd_hint"), Theme.Font(10f), Theme.TextDim, new RectangleF(fragList.Left + Theme.Sf(16), fragList.Top + Theme.Sf(40), fragList.Width - Theme.Sf(32), Theme.Sf(80)));
        }

        static Color MapFree { get { return Theme.Light ? Color.FromArgb(232, 226, 240) : Color.FromArgb(38, 30, 66); } }
        static Color MapUsed { get { return Theme.Light ? Color.FromArgb(90, 150, 210) : Color.FromArgb(40, 120, 170); } }

        void DrawMap(Graphics g, Rectangle r, DefragEngine e)
        {
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            int cs = Theme.S(9), step = cs + Math.Max(1, Theme.S(2));
            int cols = Math.Max(1, (r.Width + step - cs) / step), rows = Math.Max(1, (r.Height + step - cs) / step);
            int n = cols * rows;
            float ox = r.X + (r.Width - (cols * step - (step - cs))) / 2f;
            var brushes = new Dictionary<int, SolidBrush>();
            Func<Color, SolidBrush> br = delegate(Color c)
            {
                SolidBrush b;
                if (!brushes.TryGetValue(c.ToArgb(), out b)) brushes[c.ToArgb()] = b = new SolidBrush(c);
                return b;
            };
            bool has = e != null && e.TotalClusters > 0;
            for (int j = 0; j < n; j++)
            {
                Color c = MapFree;
                if (has)
                {
                    int a = (int)((long)j * DefragEngine.Cells / n), b = Math.Max(a + 1, (int)((long)(j + 1) * DefragEngine.Cells / n));
                    float used = 0; int mark = 0;
                    for (int k = a; k < b && k < DefragEngine.Cells; k++)
                    {
                        used += e.Used[k];
                        int mk = e.Mark[k];
                        // priority: working > fragmented > MFT > done
                        int pr = mk == 4 ? 4 : mk == 1 ? 3 : mk == 3 ? 2 : mk == 2 ? 1 : 0;
                        int cur = mark == 4 ? 4 : mark == 1 ? 3 : mark == 3 ? 2 : mark == 2 ? 1 : 0;
                        if (pr > cur) mark = mk;
                    }
                    used /= (b - a);
                    if (mark == 4) c = Theme.Yellow;
                    else if (mark == 1) c = Theme.Red;
                    else if (mark == 3) c = Theme.Purple;
                    else if (mark == 2) c = Theme.Lime;
                    else if (used > 0.02f) c = Theme.Mix(MapFree, MapUsed, 0.35f + 0.65f * used);
                }
                g.FillRectangle(br(c), ox + (j % cols) * step, r.Y + (j / cols) * step, cs, cs);
            }
            foreach (var b in brushes.Values) b.Dispose();
            g.SmoothingMode = oldMode;
        }

        void PaintSsd(Graphics g, DriveEntry d)
        {
            // left: verdict + TRIM
            var r1 = new Rectangle(pad, BodyTop, LeftW, Theme.S(262));
            Theme.DrawPanel(g, r1, Theme.Cyan, "SSD  ·  " + d.Root.TrimEnd('\\'));
            Theme.GlowText(g, "SSD", Theme.Font(26f, true), Theme.Cyan, new PointF(r1.X + Theme.Sf(16), r1.Y + Theme.Sf(32)), 110);
            Theme.Text1(g, d.Model, Theme.Font(8.5f, true), Theme.Text, new RectangleF(r1.X + Theme.Sf(16), r1.Y + Theme.Sf(80), r1.Width - Theme.Sf(28), Theme.Sf(20)));
            Theme.Text1(g, Lang.T("o_ssd_nodefrag"), Theme.Font(9.5f, true), Theme.Light ? Theme.Red : Theme.Orange, new RectangleF(r1.X + Theme.Sf(16), r1.Y + Theme.Sf(104), r1.Width - Theme.Sf(28), Theme.Sf(24)));
            Theme.TextWrap(g, Lang.T("o_ssd_why"), Theme.Font(8.5f), Theme.TextDim, new RectangleF(r1.X + Theme.Sf(16), r1.Y + Theme.Sf(130), r1.Width - Theme.Sf(28), r1.Height - Theme.Sf(138)));

            var r2 = new Rectangle(pad, r1.Bottom + Theme.S(12), LeftW, Theme.S(150));
            bool trimKnown = SsdTweaks.HasTrim, trim = trimKnown && SsdTweaks.TrimOn();
            Color tc = !trimKnown ? Theme.TextDim : trim ? Theme.Lime : Theme.Red;
            Theme.DrawPanel(g, r2, tc, "TRIM");
            string tt = !trimKnown ? Lang.T("o_trim_old") : trim ? Lang.T("o_trim_on") : Lang.T("o_trim_off");
            var box = new RectangleF(r2.X + Theme.Sf(14), r2.Y + Theme.Sf(34), r2.Width - Theme.Sf(28), Theme.Sf(40));
            using (var p = Theme.Round(box, Theme.Sf(8)))
            {
                using (var b = new SolidBrush(Theme.A(tc, Theme.Light ? 40 : 55))) g.FillPath(b, p);
                Theme.Glow(g, p, tc, 1.4f, 60);
            }
            Theme.Text1(g, tt, Theme.Font(trimKnown ? 12f : 8.5f, true), Theme.Light ? tc : Theme.Hi, box, StringAlignment.Center);
            if (!SsdTweaks.HasRetrim && trimKnown)
                Theme.TextWrap(g, Lang.T("o_trim_auto"), Theme.Font(8f), Theme.TextDim, new RectangleF(r2.X + Theme.Sf(14), r2.Y + Theme.Sf(80), r2.Width - Theme.Sf(28), Theme.Sf(60)));

            // right: Windows settings for SSD
            var tr = TweakRect;
            Theme.DrawPanel(g, tr, Theme.Cyan, Lang.T("o_tweaks_title"));
            float iy = checks.Count > 0 ? checks[checks.Count - 1].Bottom + Theme.Sf(12) : tr.Y + Theme.Sf(40);
            string info = Lang.T("o_prefetch_info") + (isAdmin ? "" : "\n\n" + Lang.T("o_need_admin_ssd"));
            Theme.TextWrap(g, info, Theme.Font(8.5f), isAdmin ? Theme.TextDim : (Theme.Light ? Theme.Red : Theme.Orange), new RectangleF(tr.X + Theme.Sf(18), iy, tr.Width - Theme.Sf(36), tr.Bottom - iy - Theme.Sf(8)));
            DrawMessage(g, new RectangleF(pad, ClientSize.Height - pad - Theme.Sf(40), bRestore.Left - pad - Theme.Sf(10), Theme.Sf(40)));
        }

        // ---------------- input ----------------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1;
            for (int i = 0; i < tabRects.Count; i++) if (tabRects[i].Contains(e.Location)) h = i;
            if (h != hoverTab) { hoverTab = h; Cursor = h >= 0 && !Busy ? Cursors.Hand : Cursors.Default; Invalidate(new Rectangle(0, TabsTop, ClientSize.Width, TabsH + 1)); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hoverTab >= 0) { hoverTab = -1; Invalidate(); } }

        // tabs react on button-down (see HealthForm)
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || Busy) return;
            for (int i = 0; i < tabRects.Count; i++)
                if (tabRects[i].Contains(e.Location) && i != current) { SelectDrive(i); return; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (Busy && engine != null) engine.Cancel = true; else Close(); return true; }
            if (keyData == Keys.F5 && !Busy) { LoadDrives(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Busy)
            {
                if (engine != null) engine.Cancel = true;
                // a move in progress finishes its current small step (a few MB) and stops; wait for it
                var w = worker;
                if (w != null) w.Join(20000);
            }
            if (engine != null) engine.Close();
            timer.Stop();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) { tips.Dispose(); timer.Dispose(); } base.Dispose(disposing); }
    }
}
