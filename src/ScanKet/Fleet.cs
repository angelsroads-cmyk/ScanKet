// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Tools for many machines and shares (advanced mode): compare two JSON reports, scan a list of network
    /// folders from a text file, find the fastest growing folders across snapshots, and keep snapshots on a schedule.</summary>
    public static class Fleet
    {
        // ---------------- a small JSON reader (no extra assemblies: works on .NET 4.0 Client Profile / XP) ----------------
        public static object ParseJson(string s)
        {
            int i = 0;
            var v = Value(s, ref i);
            return v;
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON: unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    string k = Str(s, ref i);
                    Ws(s, ref i);
                    if (s[i] != ':') throw new FormatException("JSON: ':' expected at " + i);
                    i++;
                    d[k] = Value(s, ref i);
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("JSON: ',' or '}' expected at " + i);
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("JSON: ',' or ']' expected at " + i);
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            string num = s.Substring(st, i - st);
            long lv;
            if (long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
            double dv;
            if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
            throw new FormatException("JSON: bad value at " + st);
        }

        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON: string expected at " + i);
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("JSON: unterminated string");
        }

        static long L(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return 0;
            if (v is long) return (long)v;
            if (v is double) return (long)(double)v;
            return 0;
        }

        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : ""; }

        // ---------------- reports → comparable trees ----------------
        public class Report { public string File, Root, Computer, Created; public SnapNode Tree; public long Bytes; }

        public static Report LoadReport(string file)
        {
            var o = ParseJson(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
            if (o == null || S(o, "tool") != "ScanKet") throw new InvalidDataException(Lang.T("rc_not_report"));
            object tree;
            if (!o.TryGetValue("tree", out tree) || !(tree is Dictionary<string, object>)) throw new InvalidDataException(Lang.T("rc_not_report"));
            var r = new Report { File = file, Root = S(o, "root"), Computer = S(o, "computer"), Created = S(o, "created"), Bytes = L(o, "bytes") };
            r.Tree = ToSnap((Dictionary<string, object>)tree, true);
            return r;
        }

        static SnapNode ToSnap(Dictionary<string, object> d, bool isRoot)
        {
            var n = new SnapNode { Name = isRoot ? "" : S(d, "name"), Size = L(d, "bytes"), Files = L(d, "files"), IsDir = S(d, "type") != "file" };
            object kids;
            if (d.TryGetValue("children", out kids) && kids is List<object>)
                foreach (var k in (List<object>)kids)
                {
                    var kd = k as Dictionary<string, object>;
                    if (kd != null) n.Add(ToSnap(kd, false));
                }
            return n;
        }

        public static string ReportLabel(Report r)
        {
            string when = r.Created;
            DateTime t;
            if (DateTime.TryParse(r.Created, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) when = t.ToLocalTime().ToString("g");
            return (r.Computer.Length > 0 ? r.Computer + " · " : "") + r.Root + " · " + when;
        }

        public static void CompareReports(IWin32Window owner)
        {
            string a = PickJson(owner, Lang.T("rc_pick_old")); if (a == null) return;
            string b = PickJson(owner, Lang.T("rc_pick_new")); if (b == null) return;
            try
            {
                var ra = LoadReport(a); var rb = LoadReport(b);
                using (var f = new DiffForm(ra.Tree, ReportLabel(ra), rb.Tree, ReportLabel(rb), rb.Root)) f.ShowDialog(owner);
            }
            catch (Exception ex) { NeonDialog.Info(owner, Lang.T("rc_title"), Lang.T("error") + ": " + ex.Message, Theme.Red); }
        }

        static string PickJson(IWin32Window owner, string title)
        {
            using (var d = new OpenFileDialog { Filter = "ScanKet JSON (*.json)|*.json", Title = title })
                return d.ShowDialog(owner) == DialogResult.OK ? d.FileName : null;
        }

        // ---------------- list of folders from a text file ----------------
        /// <summary>One path per line (\\server\share, D:\Data …); empty lines and lines starting with # or ; are skipped.
        /// Returns the paths joined with '|' – the format the scanner takes for several roots.</summary>
        public static string ReadList(string file, List<string> missing)
        {
            var ok = new List<string>();
            foreach (var raw in File.ReadAllLines(file, Encoding.UTF8))
            {
                string p = raw.Trim().Trim('"');
                if (p.Length == 0 || p.StartsWith("#") || p.StartsWith(";")) continue;
                p = Environment.ExpandEnvironmentVariables(p);
                if (Directory.Exists(p)) { if (!ok.Contains(p)) ok.Add(p); }
                else if (missing != null) missing.Add(p);
            }
            return string.Join("|", ok.ToArray());
        }

        public static string PickList(IWin32Window owner)
        {
            using (var d = new OpenFileDialog { Filter = Lang.T("fl_filter") + " (*.txt;*.lst)|*.txt;*.lst|*.*|*.*", Title = Lang.T("fl_pick") })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return null;
                var missing = new List<string>();
                string joined;
                try { joined = ReadList(d.FileName, missing); }
                catch (Exception ex) { NeonDialog.Info(owner, Lang.T("error"), ex.Message, Theme.Red); return null; }
                if (joined.Length == 0) { NeonDialog.Info(owner, Lang.T("fl_title"), Lang.T("fl_none"), Theme.Orange); return null; }
                if (missing.Count > 0)
                    NeonDialog.Info(owner, Lang.T("fl_title"), Lang.F("fl_missing", missing.Count) + "\n" + string.Join("\n", missing.GetRange(0, Math.Min(10, missing.Count)).ToArray()), Theme.Orange);
                return joined;
            }
        }

        // ---------------- growing folders across snapshots ----------------
        public class Growth { public string Root, Path; public long Was, Now, Delta; public DateTime From, To; }

        /// <summary>For every scanned drive or folder: newest snapshot vs the one taken at least `days` ago
        /// (or the oldest one), and the folders that grew by themselves the most.</summary>
        public static List<Growth> Growing(int days, int top)
        {
            var res = new List<Growth>();
            if (!Directory.Exists(Snapshots.BaseDir)) return res;
            foreach (var dir in Directory.GetDirectories(Snapshots.BaseDir))
            {
                try
                {
                    var files = Directory.GetFiles(dir, "*.sksnap");
                    if (files.Length < 2) continue;
                    // the root comes from the newest header
                    Array.Sort(files); Array.Reverse(files);
                    var all = Snapshots.List(RootOf(files[0]));
                    if (all.Count < 2) continue;
                    var now = all[0];
                    SnapInfo was = all[all.Count - 1];
                    foreach (var s in all) if ((now.Time - s.Time).TotalDays >= days) { was = s; break; }
                    var d = DiffNode.Build(Snapshots.Load(was), Snapshots.Load(now));
                    foreach (var h in DiffNode.Hotspots(d, 1024 * 1024, top * 3))
                    {
                        long v = h.IsDir ? h.Own : h.Delta;
                        if (v <= 0) continue;
                        res.Add(new Growth { Root = now.Root, Path = h.Path(now.Root), Was = Math.Max(0, h.Old), Now = Math.Max(0, h.New), Delta = v, From = was.Time, To = now.Time });
                    }
                }
                catch { }
            }
            res.Sort(delegate(Growth a, Growth b) { return b.Delta.CompareTo(a.Delta); });
            if (res.Count > top) res.RemoveRange(top, res.Count - top);
            return res;
        }

        static string RootOf(string snapFile)
        {
            using (var fs = new FileStream(snapFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
            {
                var p = (r.ReadLine() ?? "").Split('\t');
                return p.Length > 1 ? p[1] : "";
            }
        }

        public static string GrowthJson(List<Growth> l, int days)
        {
            var sb = new StringBuilder("{\n  \"tool\": \"ScanKet\", \"kind\": \"growth\", \"days\": " + days + ", \"computer\": " + Q(Environment.MachineName) + ",\n  \"folders\": [\n");
            for (int i = 0; i < l.Count; i++)
            {
                var g = l[i];
                sb.Append("    {\"root\": ").Append(Q(g.Root)).Append(", \"path\": ").Append(Q(g.Path)).Append(", \"growth\": ").Append(g.Delta)
                  .Append(", \"was\": ").Append(g.Was).Append(", \"now\": ").Append(g.Now)
                  .Append(", \"from\": ").Append(Q(g.From.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)))
                  .Append(", \"to\": ").Append(Q(g.To.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)))
                  .Append(i < l.Count - 1 ? "},\n" : "}\n");
            }
            return sb.Append("  ]\n}\n").ToString();
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        public static void ShowGrowing(IWin32Window owner, int days)
        {
            List<Growth> l;
            Cursor.Current = Cursors.WaitCursor;
            try { l = Growing(days, 200); } finally { Cursor.Current = Cursors.Default; }
            if (l.Count == 0) { NeonDialog.Info(owner, Lang.T("gr_title"), Lang.T("gr_none"), Theme.Yellow); return; }
            using (var d = new ListDialog(Lang.F("gr_title_days", days), new[] { Lang.T("gr_col_growth"), Lang.T("col_path"), Lang.T("df_col_was"), Lang.T("df_col_now"), Lang.T("gr_col_period") },
                new[] { 110, 420, 100, 100, 220 }))
            {
                foreach (var g in l)
                    d.List.Items.Add(new ListViewItem(new[] { DiffForm.Signed(g.Delta), g.Path, Theme.Size(g.Was), Theme.Size(g.Now), g.From.ToString("d") + " → " + g.To.ToString("d") }) { Tag = g });
                d.List.DoubleClick += delegate
                {
                    if (d.List.SelectedItems.Count == 0) return;
                    var g = (Growth)d.List.SelectedItems[0].Tag;
                    try { if (Directory.Exists(g.Path)) System.Diagnostics.Process.Start("explorer.exe", "\"" + g.Path + "\""); else if (File.Exists(g.Path)) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + g.Path + "\""); } catch { }
                };
                d.ShowDialog(owner);
            }
        }

        // ---------------- snapshots on a schedule (Windows Task Scheduler) ----------------
        static string TaskName(string root) { return "ScanKet\\Snapshot " + Snapshots.Key(root); }

        public static bool HasTask(string root)
        {
            string o;
            return Shell.Run(Shell.Sys("schtasks.exe"), "/Query /TN \"" + TaskName(root) + "\"", 10000, out o) == 0;
        }

        /// <summary>Creates (or replaces) a daily task that runs "ScanKet.exe /snapshot:root" at the given hour, as the current user.</summary>
        public static bool CreateTask(string root, int hour, out string output)
        {
            string exe = Application.ExecutablePath;
            // "D:\." instead of "D:\" so that no backslash escapes the closing quote
            string r = root.EndsWith("\\") ? root + "." : root;
            string tr = "\\\"" + exe + "\\\" /snapshot:\\\"" + r + "\\\"";
            string args = "/Create /F /SC DAILY /ST " + hour.ToString("00") + ":00 /TN \"" + TaskName(root) + "\" /TR \"" + tr + "\"";
            return Shell.Run(Shell.Sys("schtasks.exe"), args, 20000, out output) == 0;
        }

        public static bool DeleteTask(string root, out string output)
        {
            return Shell.Run(Shell.Sys("schtasks.exe"), "/Delete /F /TN \"" + TaskName(root) + "\"", 20000, out output) == 0;
        }

        public static void ScheduleDialog(IWin32Window owner, string root)
        {
            if (string.IsNullOrEmpty(root) || root.IndexOf('|') >= 0) { NeonDialog.Info(owner, Lang.T("sch_title"), Lang.T("sch_need_root"), Theme.Yellow); return; }
            string o;
            if (HasTask(root))
            {
                if (!NeonDialog.ConfirmCheck(owner, Lang.T("sch_title"), Lang.F("sch_exists", root), Theme.Orange, null, Lang.T("sch_remove"))) return;
                bool ok = DeleteTask(root, out o);
                NeonDialog.Info(owner, Lang.T("sch_title"), ok ? Lang.F("sch_removed", root) : Lang.T("error") + ": " + o, ok ? Theme.Lime : Theme.Red);
                return;
            }
            if (!NeonDialog.ConfirmCheck(owner, Lang.T("sch_title"), Lang.F("sch_q", root, "03:00", Application.ExecutablePath), Theme.Cyan, null, Lang.T("sch_create"))) return;
            bool created = CreateTask(root, 3, out o);
            NeonDialog.Info(owner, Lang.T("sch_title"), created ? Lang.F("sch_done", root) : Lang.T("error") + ": " + o, created ? Theme.Lime : Theme.Red);
        }

        // ---------------- headless: /snapshot:path and /growth ----------------
        public static int HeadlessSnapshot(string path)
        {
            try
            {
                if (path.StartsWith("@")) path = ReadList(path.Substring(1), null);
                foreach (var part in path.Split('|')) if (!Directory.Exists(part)) return 3;
                foreach (var part in path.Split('|'))
                {
                    var sc = new Scanner();
                    var r = sc.Scan(part);
                    Snapshots.Save(r.FullPath, Snapshots.FromTree(r), r.Dirs, DateTime.Now);
                }
                return 0;
            }
            catch { return 4; }
        }

        public static int HeadlessGrowth(string[] args)
        {
            int days = 30, top = 50; string outFile = null;
            foreach (var a in args)
            {
                string lo = a.ToLowerInvariant();
                if (lo.StartsWith("/days:")) int.TryParse(a.Substring(6), out days);
                else if (lo.StartsWith("/top:")) int.TryParse(a.Substring(5), out top);
                else if (lo.StartsWith("/out:")) outFile = a.Substring(5).Trim('"');
            }
            try
            {
                string json = GrowthJson(Growing(days, top), days);
                File.WriteAllText(outFile ?? Path.Combine(Environment.CurrentDirectory, "ScanKet_growth.json"), json, new UTF8Encoding(false));
                return 0;
            }
            catch { return 4; }
        }
    }
}
