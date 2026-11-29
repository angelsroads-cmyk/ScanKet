// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>One saved measurement / action: time, object key (disk, drive …) and named values.</summary>
    public class HistRec
    {
        public DateTime Time;
        public string Key = "";
        public readonly Dictionary<string, string> F = new Dictionary<string, string>();
        public string this[string k] { get { string v; return F.TryGetValue(k, out v) ? v : ""; } }
        public long L(string k) { long v; return long.TryParse(this[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1; }
        public double D(string k) { double v; return double.TryParse(this[k], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1; }
    }

    /// <summary>History of every section (disk health, performance, cleanup, optimization, duplicates).
    /// Plain text, one record per line, next to the settings (portable mode: next to the program).</summary>
    public static class History
    {
        const int MaxRecords = 3000;

        public static string Dir
        {
            get
            {
                string d = Path.GetDirectoryName(Settings.FilePath ?? "");
                if (string.IsNullOrEmpty(d)) d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScanKet");
                return Path.Combine(d, "History");
            }
        }

        static string FileOf(string section) { return Path.Combine(Dir, section + ".txt"); }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        public static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        public static string N(long v) { return v.ToString(CultureInfo.InvariantCulture); }

        /// <summary>Adds a record. kv = name, value, name, value …</summary>
        public static void Add(string section, string key, params string[] kv)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append('\t').Append(Clean(key));
                for (int i = 0; i + 1 < kv.Length; i += 2) sb.Append('\t').Append(Clean(kv[i])).Append('=').Append(Clean(kv[i + 1]));
                sb.Append("\r\n");
                string path = FileOf(section);
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
                // keep the file small: drop the oldest records
                var fi = new FileInfo(path);
                if (fi.Length > 600 * 1024)
                {
                    var lines = File.ReadAllLines(path, Encoding.UTF8);
                    if (lines.Length > MaxRecords)
                    {
                        var keep = new string[MaxRecords];
                        Array.Copy(lines, lines.Length - MaxRecords, keep, 0, MaxRecords);
                        File.WriteAllLines(path, keep, new UTF8Encoding(false));
                    }
                }
            }
            catch { }
        }

        /// <summary>All records of a section, oldest first.</summary>
        public static List<HistRec> Load(string section)
        {
            var list = new List<HistRec>();
            try
            {
                string path = FileOf(section);
                if (!File.Exists(path)) return list;
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 2) continue;
                    DateTime t;
                    if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    var r = new HistRec { Time = t, Key = parts[1] };
                    for (int i = 2; i < parts.Length; i++)
                    {
                        int e = parts[i].IndexOf('=');
                        if (e > 0) r.F[parts[i].Substring(0, e)] = parts[i].Substring(e + 1);
                    }
                    list.Add(r);
                }
            }
            catch { }
            return list;
        }

        public static HistRec Last(string section, string key)
        {
            HistRec last = null;
            foreach (var r in Load(section)) if (r.Key == key) last = r;
            return last;
        }

        public static void Clear(string section)
        {
            try { string p = FileOf(section); if (File.Exists(p)) File.Delete(p); } catch { }
        }
    }

    /// <summary>One column of the history table. prev = the previous (older) record of the same object, may be null.</summary>
    public class HistCol
    {
        public string Title;
        public int Width;
        public bool Right;
        public Func<HistRec, HistRec, string> Text;
        public Func<HistRec, HistRec, Color?> Color;
        public HistCol(string title, int width, bool right, Func<HistRec, HistRec, string> text) { Title = title; Width = width; Right = right; Text = text; }
    }

    /// <summary>Neon window with the history table of one section, newest first.</summary>
    public class HistoryForm : Form
    {
        readonly string section, title;
        readonly List<HistCol> cols;
        readonly ListView list;
        readonly NeonButton bClear, bOk, bCopy, bCsv;
        int count;
        string note;

        public HistoryForm(string title, string section, List<HistCol> cols)
        {
            this.title = title; this.section = section; this.cols = cols;
            Text = "ScanKet – " + title;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(1260), Theme.S(600));
            MinimumSize = new Size(Theme.S(640), Theme.S(380));
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            list = NeonList.Create();
            list.Columns.Add(Lang.T("hist_date"), Theme.S(140));
            foreach (var c in cols) list.Columns.Add(c.Title, Theme.S(c.Width), c.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            bClear = new NeonButton { Text = Lang.T("hist_clear"), Icon = IconKind.Trash, Accent = Theme.Red };
            bOk = new NeonButton { Text = Lang.T("ok"), Primary = true, Accent = Theme.Cyan, DialogResult = DialogResult.OK };
            bClear.Click += delegate
            {
                if (!NeonDialog.Confirm(this, title, Lang.T("hist_clear_q"), Theme.Red)) return;
                History.Clear(section);
                Fill();
            };
            bCopy = new NeonButton { Text = Lang.T("tbl_copy_btn"), Icon = IconKind.Check, Accent = Theme.Cyan };
            bCsv = new NeonButton { Text = Lang.T("tbl_csv"), Icon = IconKind.Folder, Accent = Theme.Lime };
            Action<int> copied = delegate(int n) { note = n > 0 ? Lang.F("tbl_copied", Theme.Count(n)) : null; Invalidate(); };
            bCopy.Click += delegate { copied(TableExport.Copy(list)); };
            bCsv.Click += delegate { TableExport.SaveCsv(list, this, "ScanKet_history_" + section); };
            TableExport.Attach(list, this, "ScanKet_history_" + section, copied);
            new ToolTip().SetToolTip(bCopy, Lang.T("tbl_copy_tip"));
            Controls.AddRange(new Control[] { list, bClear, bOk, bCopy, bCsv });
            AcceptButton = bOk; CancelButton = bOk;
            Fill();
        }

        void Fill()
        {
            var recs = History.Load(section);
            count = recs.Count;
            var prevOf = new Dictionary<HistRec, HistRec>();
            var lastByKey = new Dictionary<string, HistRec>();
            foreach (var r in recs)
            {
                HistRec p;
                if (lastByKey.TryGetValue(r.Key, out p)) prevOf[r] = p;
                lastByKey[r.Key] = r;
            }
            list.BeginUpdate();
            list.Items.Clear();
            for (int i = recs.Count - 1; i >= 0; i--)
            {
                var r = recs[i];
                HistRec prev;
                prevOf.TryGetValue(r, out prev);
                var cells = new List<string> { r.Time.ToString("g") };
                Color? color = null;
                foreach (var c in cols)
                {
                    string s;
                    try { s = c.Text(r, prev) ?? ""; } catch { s = ""; }
                    cells.Add(s);
                    if (c.Color != null && color == null) { try { color = c.Color(r, prev); } catch { } }
                }
                list.Items.Add(new ListViewItem(cells.ToArray()) { Tag = new RowTag { Color = color } });
            }
            list.EndUpdate();
            bClear.Enabled = bCopy.Enabled = bCsv.Enabled = count > 0;
            list.Visible = count > 0;
            PerformLayout();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (list == null) return;
            int pad = Theme.S(14), bh = Theme.S(38);
            list.SetBounds(pad, Theme.S(56), ClientSize.Width - 2 * pad, ClientSize.Height - Theme.S(56) - bh - 2 * pad);
            NeonList.Fit(list, list.Columns.Count - 1);
            bOk.SetBounds(ClientSize.Width - pad - Theme.S(124), ClientSize.Height - pad - bh, Theme.S(124), bh);
            bClear.SetBounds(pad, ClientSize.Height - pad - bh, Theme.S(220), bh);
            bCopy.SetBounds(bClear.Right + Theme.S(24), ClientSize.Height - pad - bh, Theme.S(260), bh);
            bCsv.SetBounds(bCopy.Right + Theme.S(8), ClientSize.Height - pad - bh, Theme.S(220), bh);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, title, Theme.Font(14f, true), Theme.Cyan, new PointF(Theme.Sf(14), Theme.Sf(12)), 90);
            Theme.Text1(g, count == 0 ? Lang.T("hist_empty") : note ?? Lang.F("hist_count", Theme.Count(count)), Theme.Font(9f, note != null), note != null ? Theme.Lime : Theme.TextDim,
                new RectangleF(Theme.Sf(240), Theme.Sf(16), ClientSize.Width - Theme.Sf(260), Theme.Sf(26)), StringAlignment.Far);
            if (count == 0)
                Theme.Text1(g, Lang.T("hist_empty_hint"), Theme.Font(10f), Theme.TextDim, new RectangleF(0, list.Top + Theme.Sf(60), ClientSize.Width, Theme.Sf(30)), StringAlignment.Center);
        }

        /// <summary>Signed difference "+12" / "−3" / "" when equal or unknown.</summary>
        public static string Delta(long now, long before)
        {
            if (now < 0 || before < 0 || now == before) return "";
            return (now > before ? "+" : "−") + Theme.Count(Math.Abs(now - before));
        }
    }
}
