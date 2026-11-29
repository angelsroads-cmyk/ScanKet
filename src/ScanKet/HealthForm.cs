// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Disk health window: one tab per physical disk, health verdict, temperature, identity and S.M.A.R.T. table.</summary>
    public class HealthForm : Form
    {
        List<DiskData> disks;
        int current;
        readonly string wantLetter;
        readonly bool isAdmin;
        readonly ListView list;
        readonly NeonButton bRefresh, bAdmin, bHistory;
        // previous saved check of every disk, taken once when the window opens (for "changes since last check")
        readonly Dictionary<string, HistRec> prevRec = new Dictionary<string, HistRec>();
        bool prevLoaded;
        readonly ToolTip tips = new ToolTip();
        readonly List<Rectangle> tabRects = new List<Rectangle>();
        int hoverTab = -1;
        bool loading;
        public event Action RestartRequested;

        public HealthForm(string letter, bool admin)
        {
            wantLetter = letter;
            isAdmin = admin;
            Text = "ScanKet – " + Lang.T("h_title");
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(960), Theme.S(700));
            MinimumSize = new Size(Theme.S(780), Theme.S(560));
            ShowInTaskbar = false;
            // no size grip: WinForms hit-tests it with unsigned coordinates, so on a monitor left of / above the
            // primary one (negative coordinates) every click in a maximized dialog was eaten as "resize corner"
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            bRefresh = new NeonButton { Icon = IconKind.Refresh, Accent = Theme.Lime };
            bAdmin = new NeonButton { Icon = IconKind.Shield, Accent = Theme.Orange, Text = Lang.T("h_admin_btn"), Visible = false };
            tips.SetToolTip(bRefresh, Lang.T("h_refresh"));
            tips.SetToolTip(bAdmin, Lang.T("admin"));
            bRefresh.Click += delegate { Reload(); };
            bHistory = new NeonButton { Icon = IconKind.History, Accent = Theme.Cyan, Text = Lang.T("history") };
            bHistory.Click += delegate { ShowHistory(); };
            bAdmin.Click += delegate { if (RestartRequested != null) RestartRequested(); };

            list = new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None,
                BackColor = Theme.Panel, ForeColor = Theme.Text, OwnerDraw = true, Font = Theme.Font(9f), MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (var b = new SolidBrush(Theme.PanelHi)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var pen = new Pen(Theme.Pink)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Theme.Text1(e.Graphics, e.Header.Text, Theme.Font(8.5f, true), Theme.Cyan, new RectangleF(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    e.Header.TextAlign == HorizontalAlignment.Right ? StringAlignment.Far : StringAlignment.Near);
            };
            NeonList.Decorate(list);
            list.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { };
            list.DrawSubItem += DrawCell;
            Controls.AddRange(new Control[] { bRefresh, bAdmin, bHistory, list });
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Reload(); }

        void Reload()
        {
            if (loading) return;
            loading = true;
            bRefresh.Enabled = false;
            Invalidate();
            var t = new Thread(delegate()
            {
                List<DiskData> res;
                try { res = DiskHealth.ReadAll(); } catch { res = new List<DiskData>(); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        bool first = disks == null;
                        disks = res;
                        loading = false;
                        SaveHistory(res);
                        bRefresh.Enabled = true;
                        if (first && !string.IsNullOrEmpty(wantLetter))
                            for (int i = 0; i < disks.Count; i++)
                                if ((" " + disks[i].Letters + " ").IndexOf(" " + wantLetter.TrimEnd('\\') + " ", StringComparison.OrdinalIgnoreCase) >= 0) current = i;
                        if (current >= disks.Count) current = 0;
                        bool needAdmin = false;
                        foreach (var d in disks) if (d.NeedAdmin) needAdmin = true;
                        bAdmin.Visible = needAdmin && !isAdmin && Environment.OSVersion.Version.Major >= 6;
                        Fill();
                        PerformLayout();
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        DiskData Cur { get { return disks != null && current < disks.Count ? disks[current] : null; } }

        void Fill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Columns.Clear();
            var d = Cur;
            if (d != null && d.IsNvme && d.NvmeRows.Count > 0)
            {
                list.Columns.Add(Lang.T("h_col_attr"), Theme.S(420));
                list.Columns.Add(Lang.T("h_col_value"), Theme.S(300));
                foreach (var r in d.NvmeRows) list.Items.Add(new ListViewItem(new[] { r[0], r[1] }) { Tag = r[2] == "1" });
            }
            else if (d != null && d.Attrs.Count > 0)
            {
                list.Columns.Add("ID", Theme.S(48));
                list.Columns.Add(Lang.T("h_col_attr"), Theme.S(320));
                list.Columns.Add(Lang.T("h_col_cur"), Theme.S(90), HorizontalAlignment.Right);
                list.Columns.Add(Lang.T("h_col_worst"), Theme.S(90), HorizontalAlignment.Right);
                list.Columns.Add(Lang.T("h_col_thr"), Theme.S(80), HorizontalAlignment.Right);
                list.Columns.Add(Lang.T("h_col_raw"), Theme.S(200), HorizontalAlignment.Right);
                foreach (var a in d.Attrs)
                    list.Items.Add(new ListViewItem(new[] { a.Id.ToString("X2"), a.Name, a.Current.ToString(), a.Worst.ToString(), a.Threshold.ToString(), a.Raw.ToString("X12") }) { Tag = a.Failing || a.Warn });
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            FitColumns();
        }

        /// <summary>Last column takes the remaining width, so the table always fills its frame.</summary>
        void FitColumns()
        {
            int n = list.Columns.Count;
            if (n == 0) return;
            int used = 0;
            for (int i = 0; i < n - 1; i++) used += list.Columns[i].Width;
            int sb = SystemInformation.VerticalScrollBarWidth + 2;
            list.Columns[n - 1].Width = Math.Max(Theme.S(120), list.ClientSize.Width - used - sb);
        }

        void DrawCell(object s, DrawListViewSubItemEventArgs e)
        {
            var g = e.Graphics;
            bool warn = e.Item.Tag is bool && (bool)e.Item.Tag;
            Color bg = e.Item.Selected ? Theme.Sel : (e.ItemIndex % 2 == 0 ? Theme.Panel : Theme.PanelHi);
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            if (e.ColumnIndex == 0 && warn)
                using (var b = new SolidBrush(Theme.Yellow)) g.FillRectangle(b, e.Bounds.X, e.Bounds.Y + 2, Theme.S(3), e.Bounds.Height - 4);
            Color fg = warn ? (Theme.Light ? Theme.Red : Theme.Yellow) : (e.ColumnIndex == 0 ? Theme.Cyan : Theme.Text);
            var al = list.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? StringAlignment.Far : StringAlignment.Near;
            Theme.Text1(g, e.SubItem.Text, Theme.Font(9f, warn), fg, new RectangleF(e.Bounds.X + Theme.Sf(6), e.Bounds.Y, e.Bounds.Width - Theme.Sf(12), e.Bounds.Height), al);
        }

        // ---------------- layout / painting ----------------
        int pad { get { return Theme.S(14); } }
        int TabsTop { get { return Theme.S(54); } }
        int TabsH { get { return Theme.S(58); } }
        int CardsTop { get { return TabsTop + TabsH + Theme.S(12); } }
        int CardsH { get { return Theme.S(262); } }
        int ListTop { get { return CardsTop + CardsH + Theme.S(40); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int bs = Theme.S(38);
            bRefresh.SetBounds(ClientSize.Width - pad - bs, Theme.S(10), bs, bs);
            int aw = Theme.S(250);
            int hw = Theme.S(150);
            bHistory.SetBounds(bRefresh.Left - Theme.S(8) - hw, Theme.S(10), hw, bs);
            bAdmin.SetBounds(bHistory.Left - Theme.S(8) - aw, Theme.S(10), aw, bs);
            list.SetBounds(pad, ListTop, ClientSize.Width - 2 * pad, Math.Max(Theme.S(60), ClientSize.Height - ListTop - pad));
            FitColumns();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        public static Color HealthColor(int h)
        {
            switch (h)
            {
                case 1: return Theme.Lime;
                case 2: return Theme.Yellow;
                case 3: return Theme.Red;
                default: return Theme.TextDim;
            }
        }

        public static string HealthText(int h)
        {
            switch (h)
            {
                case 1: return Lang.T("h_good");
                case 2: return Lang.T("h_caution");
                case 3: return Lang.T("h_bad");
                default: return Lang.T("h_unknown");
            }
        }

        static Color TempColor(int t)
        {
            if (t < 0) return Theme.TextDim;
            if (t < 50) return Theme.Cyan;
            if (t < 60) return Theme.Orange;
            return Theme.Red;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, Lang.T("h_title"), Theme.Font(14f, true), Theme.Pink, new PointF(pad, Theme.Sf(12)), 90);
            if (disks == null)
            {
                Theme.Text1(g, Lang.T("h_loading"), Theme.Font(11f, true), Theme.TextDim, new RectangleF(0, TabsTop, ClientSize.Width, Theme.Sf(200)), StringAlignment.Center);
                return;
            }
            if (disks.Count == 0)
            {
                Theme.Text1(g, Lang.T("h_none"), Theme.Font(11f, true), Theme.TextDim, new RectangleF(0, TabsTop, ClientSize.Width, Theme.Sf(200)), StringAlignment.Center);
                return;
            }
            DrawTabs(g);
            var d = Cur;
            int W = ClientSize.Width;
            int leftW = Theme.S(250);
            var rHealth = new Rectangle(pad, CardsTop, leftW, Theme.S(146));
            var rTemp = new Rectangle(pad, rHealth.Bottom + Theme.S(10), leftW, CardsH - rHealth.Height - Theme.S(10));
            var rInfo = new Rectangle(pad + leftW + Theme.S(12), CardsTop, W - 2 * pad - leftW - Theme.S(12), CardsH);
            DrawHealth(g, rHealth, d);
            DrawTemp(g, rTemp, d);
            DrawInfo(g, rInfo, d);

            float ly = CardsTop + CardsH + Theme.Sf(12);
            Theme.GlowText(g, d.IsNvme ? Lang.T("h_nvme_log") : Lang.T("h_attrs"), Theme.Font(9f, true), Theme.Cyan, new PointF(pad, ly), 60);
            if (!list.Visible)
            {
                string msg = d.NeedAdmin ? Lang.T("h_need_admin") : Lang.T("h_na");
                var r = new Rectangle(pad, ListTop, W - 2 * pad, Math.Max(Theme.S(60), ClientSize.Height - ListTop - pad));
                Theme.DrawPanel(g, r, d.NeedAdmin ? Theme.Orange : Theme.Purple, null);
                Theme.TextWrap(g, msg, Theme.Font(10.5f), Theme.Text, new RectangleF(r.X + Theme.Sf(18), r.Y + Theme.Sf(18), r.Width - Theme.Sf(36), r.Height - Theme.Sf(24)));
            }
        }

        void DrawTabs(Graphics g)
        {
            tabRects.Clear();
            int n = disks.Count, gap = Theme.S(8);
            int tw = Math.Min(Theme.S(200), (ClientSize.Width - 2 * pad - (n - 1) * gap) / Math.Max(1, n));
            for (int i = 0; i < n; i++)
            {
                var d = disks[i];
                var r = new Rectangle(pad + i * (tw + gap), TabsTop, tw, TabsH);
                tabRects.Add(r);
                bool act = i == current, hov = i == hoverTab;
                Color hc = HealthColor(d.Health);
                using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(act ? Theme.A(hc, 45) : hov ? Theme.A(hc, 25) : Theme.Panel)) g.FillPath(b, p);
                    if (act) Theme.Glow(g, p, hc, 1.5f, 60);
                    else using (var pen = new Pen(Theme.A(hc, 150), 1.2f)) g.DrawPath(pen, p);
                }
                float dot = Theme.Sf(12);
                using (var b = new SolidBrush(hc)) g.FillEllipse(b, r.X + Theme.Sf(10), r.Y + Theme.Sf(10), dot, dot);
                string head = HealthText(d.Health) + (d.Temperature >= 0 ? "   " + d.Temperature + " °C" : "");
                Theme.Text1(g, head, Theme.Font(9f, true), hc, new RectangleF(r.X + Theme.Sf(28), r.Y + Theme.Sf(4), r.Width - Theme.Sf(34), Theme.Sf(24)));
                string sub = (d.Letters.Length > 0 ? d.Letters : Lang.F("h_disk", d.Number)) + "  ·  " + (d.Model.Length > 0 ? d.Model : Lang.F("h_disk", d.Number));
                Theme.Text1(g, sub, Theme.Font(8f), Theme.Text, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(30), r.Width - Theme.Sf(16), Theme.Sf(20)));
            }
        }

        void DrawHealth(Graphics g, Rectangle r, DiskData d)
        {
            Color hc = HealthColor(d.Health);
            Theme.DrawPanel(g, r, hc, Lang.T("h_status"));
            var box = new RectangleF(r.X + Theme.Sf(14), r.Y + Theme.Sf(34), r.Width - Theme.Sf(28), Theme.Sf(58));
            using (var p = Theme.Round(box, Theme.Sf(8)))
            {
                using (var b = new SolidBrush(Theme.A(hc, Theme.Light ? 40 : 55))) g.FillPath(b, p);
                Theme.Glow(g, p, hc, 1.6f, 70);
            }
            Theme.Text1(g, HealthText(d.Health).ToUpper(), Theme.Font(16f, true), Theme.Light ? hc : Theme.Hi, box, StringAlignment.Center);
            if (d.Life >= 0)
            {
                float y = box.Bottom + Theme.Sf(10);
                Theme.Text1(g, Lang.T("h_life"), Theme.Font(8.5f, true), Theme.TextDim, new RectangleF(box.X, y, box.Width * 0.5f, Theme.Sf(26)));
                string v = d.Life.ToString();
                float dh = Theme.Sf(22), w = SevenSeg.Measure(v + "%", dh);
                SevenSeg.Draw(g, v, box.Right - w - Theme.Sf(16), y + Theme.Sf(2), dh, hc);
                Theme.Text1(g, "%", Theme.Font(10f, true), hc, new RectangleF(box.Right - Theme.Sf(16), y, Theme.Sf(16), Theme.Sf(26)), StringAlignment.Far);
            }
        }

        void DrawTemp(Graphics g, Rectangle r, DiskData d)
        {
            Color tc = TempColor(d.Temperature);
            Theme.DrawPanel(g, r, tc, Lang.T("h_temp"));
            string v = d.Temperature >= 0 ? d.Temperature.ToString() : "--";
            float dh = Math.Min(Theme.Sf(48), r.Height - Theme.Sf(46));
            float w = SevenSeg.Measure(v, dh);
            var uf = Theme.Font(14f, true);
            float uw = Theme.MeasureGlow(g, "°C", uf).Width;
            float x = r.X + (r.Width - w - uw - Theme.Sf(8)) / 2;
            float y = r.Y + Theme.Sf(34) + (r.Height - Theme.Sf(40) - dh) / 2;
            SevenSeg.Draw(g, v, x, y, dh, tc);
            Theme.GlowText(g, "°C", uf, tc, new PointF(x + w + Theme.Sf(8), y + dh - uf.GetHeight(g) * 0.95f), 50);
        }

        void DrawInfo(Graphics g, Rectangle r, DiskData d)
        {
            Theme.DrawPanel(g, r, Theme.Cyan, d.Model.Length > 0 ? d.Model : Lang.F("h_disk", d.Number));
            var rows = new List<string[]>();
            Action<string, string> add = delegate(string k, string v) { if (!string.IsNullOrEmpty(v)) rows.Add(new[] { Lang.T(k), v }); };
            add("h_serial", d.Serial);
            add("h_fw", d.Firmware);
            add("h_iface", d.Bus == "?" ? "" : d.Bus);
            add("h_type", d.MediaKind == 1 ? "SSD" : d.MediaKind == 2 ? "HDD" : "");
            add("h_capacity", d.Capacity > 0 ? Theme.Size(d.Capacity) + "  (" + (d.Capacity / 1000000000.0).ToString("0.#") + " GB)" : "");
            add("h_letters", d.Letters);
            add("h_hours", d.PowerOnHours >= 0 ? Lang.F("h_hours_fmt", Theme.Count(d.PowerOnHours), (d.PowerOnHours / 24.0).ToString("0")) : "");
            add("h_cycles", d.PowerCycles >= 0 ? Theme.Count(d.PowerCycles) : "");
            add("h_read", d.HostRead >= 0 ? Theme.Size(d.HostRead) : "");
            add("h_written", d.HostWritten >= 0 ? Theme.Size(d.HostWritten) : "");
            add("h_unsafe", d.UnsafeShutdowns >= 0 ? Theme.Count(d.UnsafeShutdowns) : "");
            var prev = PrevOf(d);
            string merr = d.MediaErrors >= 0 ? Theme.Count(d.MediaErrors) : "";
            if (prev != null && d.MediaErrors >= 0 && prev.L("merr") >= 0 && d.MediaErrors != prev.L("merr"))
                merr += "  (" + HistoryForm.Delta(d.MediaErrors, prev.L("merr")) + ")";
            add("h_media_err", merr);
            long bad = BadSectors(d);
            if (bad >= 0) add("h_badsec", Theme.Count(bad) + (prev != null && prev.L("bad") >= 0 && bad != prev.L("bad") ? "  (" + HistoryForm.Delta(bad, prev.L("bad")) + ")" : ""));
            bool worse;
            string since = SinceText(d, prev, out worse);

            float x = r.X + Theme.Sf(16), y = r.Y + Theme.Sf(34), rh = Theme.Sf(19);
            // "since the last check" gets its own full-width line at the bottom of the card
            if (since != null)
                Theme.Text1(g, Lang.T("h_since") + ":  " + since, Theme.Font(9f, true), worse ? Theme.Red : Theme.Lime,
                    new RectangleF(x, r.Bottom - Theme.Sf(30), r.Width - Theme.Sf(32), Theme.Sf(22)));
            float infoBottom = since != null ? r.Bottom - Theme.Sf(34) : r.Bottom;
            float kw = Math.Min(Theme.Sf(200), r.Width * 0.42f);
            bool twoCols = rows.Count * rh > infoBottom - r.Y - Theme.Sf(44);
            float colW = twoCols ? (r.Width - Theme.Sf(32)) / 2f : r.Width - Theme.Sf(32);
            if (twoCols) kw = Math.Min(kw, colW * 0.5f);
            int perCol = twoCols ? (rows.Count + 1) / 2 : rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                float cx = x + (i >= perCol ? colW : 0);
                float cy = y + (i % perCol) * rh;
                if (cy + rh > infoBottom - Theme.Sf(4)) continue;
                Theme.Text1(g, rows[i][0], Theme.Font(8.5f), Theme.TextDim, new RectangleF(cx, cy, kw, rh));
                bool warnRow = (rows[i][0] == Lang.T("h_media_err") && d.MediaErrors > 0) || (rows[i][0] == Lang.T("h_badsec") && bad > 0);
                Color vc = warnRow ? (Theme.Light ? Theme.Red : Theme.Yellow) : Theme.Text;
                Theme.Text1(g, rows[i][1], Theme.Font(8.5f, true), vc, new RectangleF(cx + kw, cy, colW - kw - Theme.Sf(6), rh));
            }
        }

        // ---------------- history ----------------
        static string KeyOf(DiskData d) { return (d.Model ?? "") + "|" + (d.Serial ?? "") + (string.IsNullOrEmpty(d.Serial) ? "|" + d.Number : ""); }

        HistRec PrevOf(DiskData d) { HistRec r; return prevRec.TryGetValue(KeyOf(d), out r) ? r : null; }

        /// <summary>Reallocated + pending + uncorrectable sectors of a SATA disk (-1 when unknown).</summary>
        static long BadSectors(DiskData d)
        {
            if (d.IsNvme || d.Attrs.Count == 0) return -1;
            long sum = 0; bool any = false;
            foreach (var a in d.Attrs)
                if (a.Id == 5 || a.Id == 197 || a.Id == 198) { sum += a.Raw & 0xFFFFFFFF; any = true; }
            return any ? sum : -1;
        }

        void SaveHistory(List<DiskData> res)
        {
            bool first = !prevLoaded;
            prevLoaded = true;
            foreach (var d in res)
            {
                if (!d.SmartRead && d.Temperature < 0 && d.Life < 0 && d.MediaErrors < 0) continue;   // nothing to remember
                string key = KeyOf(d);
                var last = History.Last("health", key);
                if (first) prevRec[key] = last;
                long bad = BadSectors(d);
                bool changed = last == null || last.L("health") != d.Health || last.L("merr") != d.MediaErrors || last.L("bad") != bad || last.L("life") != d.Life;
                if (!changed && (DateTime.Now - last.Time).TotalHours < 1) continue;
                History.Add("health", key,
                    "model", d.Model.Length > 0 ? d.Model : Lang.F("h_disk", d.Number), "letters", d.Letters,
                    "health", History.N(d.Health), "temp", History.N(d.Temperature), "life", History.N(d.Life),
                    "merr", History.N(d.MediaErrors), "bad", History.N(bad), "hours", History.N(d.PowerOnHours),
                    "read", History.N(d.HostRead), "written", History.N(d.HostWritten), "unsafe", History.N(d.UnsafeShutdowns), "cycles", History.N(d.PowerCycles));
            }
        }

        /// <summary>"Since the last check (date): media errors +12, written +40 GB …"; worse = errors or bad sectors grew, or health dropped.</summary>
        static string SinceText(DiskData d, HistRec prev, out bool worse)
        {
            worse = false;
            if (prev == null) return null;
            var parts = new List<string>();
            long me = d.MediaErrors, pme = prev.L("merr");
            if (me >= 0 && pme >= 0 && me != pme) { parts.Add(Lang.T("h_media_err") + " " + HistoryForm.Delta(me, pme)); if (me > pme) worse = true; }
            long bad = BadSectors(d), pbad = prev.L("bad");
            if (bad >= 0 && pbad >= 0 && bad != pbad) { parts.Add(Lang.T("h_badsec") + " " + HistoryForm.Delta(bad, pbad)); if (bad > pbad) worse = true; }
            if (d.Health > 0 && prev.L("health") > 0 && d.Health > prev.L("health")) worse = true;
            if (d.Life >= 0 && prev.L("life") >= 0 && d.Life != prev.L("life")) parts.Add(Lang.T("h_life") + " " + HistoryForm.Delta(d.Life, prev.L("life")) + "%");
            if (d.HostWritten >= 0 && prev.L("written") >= 0 && d.HostWritten > prev.L("written")) parts.Add(Lang.T("h_written") + " +" + Theme.Size(d.HostWritten - prev.L("written")));
            string when = prev.Time.ToString("g");
            if (parts.Count == 0) return Lang.F("h_since_same", when);
            return Lang.F("h_since_fmt", when, string.Join(", ", parts.ToArray()));
        }

        void ShowHistory()
        {
            var cols = new List<HistCol>
            {
                new HistCol(Lang.T("hist_disk"), 230, false, delegate(HistRec r, HistRec p) { return r["model"] + (r["letters"].Length > 0 ? "  (" + r["letters"] + ")" : ""); }),
                new HistCol(Lang.T("hist_state"), 110, false, delegate(HistRec r, HistRec p) { return HealthText((int)r.L("health")); }),
                new HistCol(Lang.T("h_temp"), 100, true, delegate(HistRec r, HistRec p) { return r.L("temp") >= 0 ? r.L("temp") + " °C" : ""; }),
                new HistCol(Lang.T("h_life"), 120, true, delegate(HistRec r, HistRec p) { return r.L("life") >= 0 ? r.L("life") + " %" : ""; }),
                new HistCol(Lang.T("h_media_err"), 130, true, delegate(HistRec r, HistRec p)
                {
                    if (r.L("merr") < 0) return "";
                    string dl = p != null ? HistoryForm.Delta(r.L("merr"), p.L("merr")) : "";
                    return Theme.Count(r.L("merr")) + (dl.Length > 0 ? "  (" + dl + ")" : "");
                }),
                new HistCol(Lang.T("h_badsec"), 140, true, delegate(HistRec r, HistRec p)
                {
                    if (r.L("bad") < 0) return "";
                    string dl = p != null ? HistoryForm.Delta(r.L("bad"), p.L("bad")) : "";
                    return Theme.Count(r.L("bad")) + (dl.Length > 0 ? "  (" + dl + ")" : "");
                }),
                new HistCol(Lang.T("h_hours"), 120, true, delegate(HistRec r, HistRec p) { return r.L("hours") >= 0 ? Theme.Count(r.L("hours")) : ""; }),
                new HistCol(Lang.T("h_written"), 120, true, delegate(HistRec r, HistRec p) { return r.L("written") >= 0 ? Theme.Size(r.L("written")) : ""; })
            };
            // red row when errors / bad sectors grew since the previous check of the same disk
            cols[4].Color = delegate(HistRec r, HistRec p)
            {
                if (p == null) return null;
                if ((r.L("merr") > p.L("merr") && p.L("merr") >= 0) || (r.L("bad") > p.L("bad") && p.L("bad") >= 0)) return Theme.Red;
                return null;
            };
            using (var f = new HistoryForm(Lang.T("h_title") + " – " + Lang.T("history"), "health", cols)) f.ShowDialog(this);
        }

        // ---------------- input ----------------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1;
            for (int i = 0; i < tabRects.Count; i++) if (tabRects[i].Contains(e.Location)) h = i;
            if (h != hoverTab) { hoverTab = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hoverTab >= 0) { hoverTab = -1; Invalidate(); } }

        // Tabs react on button-down (instant, and independent of WinForms' MouseClick bookkeeping).
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < tabRects.Count; i++)
                if (tabRects[i].Contains(e.Location) && i != current) { current = i; Fill(); Invalidate(); return; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.F5) { Reload(); return true; }
            if (disks != null && disks.Count > 1 && (keyData == (Keys.Control | Keys.Tab) || keyData == Keys.Right || keyData == Keys.Left))
            {
                current = (current + (keyData == Keys.Left ? disks.Count - 1 : 1)) % disks.Count;
                Fill(); Invalidate(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
    }
}
