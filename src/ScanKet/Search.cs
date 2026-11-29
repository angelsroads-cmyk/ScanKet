// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ScanKet
{
    /// <summary>Standard or Advanced: the advanced mode adds tools for administrators and DevOps engineers.</summary>
    public static class AppMode
    {
        public static bool Advanced
        {
            get { return Settings.Get("mode", "standard") == "advanced"; }
            set { Settings.Set("mode", value ? "advanced" : "standard"); Settings.Save(); }
        }
    }

    /// <summary>Ctrl+F in the scanned tree. Words match names (* and ? work), "&gt;100MB" / "&lt;1KB" limit the size,
    /// "*.mp4" / ".mp4" / "ext:mp4" pick extensions, "type:video" (image, video, audio, doc, archive) picks a kind.</summary>
    public class FileSearch
    {
        readonly List<Regex> names = new List<Regex>();
        readonly List<string> exts = new List<string>();
        readonly List<string> kinds = new List<string>();
        long min = -1, max = -1;
        public bool Empty { get { return names.Count == 0 && exts.Count == 0 && kinds.Count == 0 && min < 0 && max < 0; } }
        /// <summary>Only a size / type filter: then only files match (every folder would be "larger than 1 GB").</summary>
        bool FilesOnly { get { return names.Count == 0; } }

        public readonly List<FsNode> Found = new List<FsNode>();
        public int Count;
        public long Bytes;
        public const int Keep = 5000;

        public FileSearch(string query)
        {
            foreach (var raw in (query ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = raw.Trim();
                string lo = t.ToLowerInvariant();
                long v;
                if ((lo.StartsWith(">") || lo.StartsWith("<")) && ParseSize(lo.TrimStart('>', '<', '='), out v))
                {
                    if (lo[0] == '>') min = v; else max = v;
                    continue;
                }
                if (lo.StartsWith("ext:")) { foreach (var e in lo.Substring(4).Split(',')) if (e.Trim('.').Length > 0) exts.Add("." + e.Trim('.')); continue; }
                if (lo.StartsWith("type:") || lo.StartsWith("тип:")) { kinds.Add(lo.Substring(lo.IndexOf(':') + 1)); continue; }
                if (lo.StartsWith("*.") && lo.IndexOfAny(new[] { '*', '?' }, 2) < 0) { exts.Add(lo.Substring(1)); continue; }
                if (lo.StartsWith(".") && lo.Length > 1 && lo.IndexOfAny(new[] { '*', '?', '.' }, 1) < 0) { exts.Add(lo); continue; }
                string pattern = t.IndexOfAny(new[] { '*', '?' }) >= 0
                    ? "^" + Regex.Escape(t).Replace("\\*", ".*").Replace("\\?", ".") + "$"
                    : Regex.Escape(t);
                names.Add(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
            }
        }

        public static bool ParseSize(string s, out long v)
        {
            v = 0;
            var m = Regex.Match(s.Replace(',', '.').Trim(), @"^([0-9]+(?:\.[0-9]+)?)\s*([kmgtкмгт]?)[bб]?$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            double d = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            switch (m.Groups[2].Value.ToLowerInvariant())
            {
                case "k": case "к": d *= 1024; break;
                case "m": case "м": d *= 1024 * 1024; break;
                case "g": case "г": d *= 1024.0 * 1024 * 1024; break;
                case "t": case "т": d *= 1024.0 * 1024 * 1024 * 1024; break;
            }
            v = (long)d;
            return true;
        }

        bool Match(FsNode n)
        {
            if (n.IsGroup || n.Parent == null) return false;
            if (FilesOnly && n.IsDir) return false;
            if (min >= 0 && n.Size < min) return false;
            if (max >= 0 && n.Size > max) return false;
            string ext = n.IsDir ? "" : n.Extension.ToLowerInvariant();
            if (exts.Count > 0 && (n.IsDir || !exts.Contains(ext))) return false;
            if (kinds.Count > 0 && (n.IsDir || !kinds.Contains(DupEngine.KindOf(ext)))) return false;
            foreach (var r in names) if (!r.IsMatch(n.Name)) return false;
            return true;
        }

        public void Run(FsNode root)
        {
            var stack = new Stack<FsNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (Match(n))
                {
                    Count++;
                    if (!n.IsDir || !HasFoundAncestor(n)) Bytes += n.Size;
                    if (Found.Count < Keep) Found.Add(n);
                }
                if (n.Children != null) foreach (var c in n.Children) stack.Push(c);
            }
            Found.Sort(delegate(FsNode a, FsNode b) { return b.Size.CompareTo(a.Size); });
        }

        bool HasFoundAncestor(FsNode n)
        {
            for (var p = n.Parent; p != null; p = p.Parent) if (Match(p)) return true;
            return false;
        }

        /// <summary>Matches plus every folder on the way to them: these stay bright on the chart.</summary>
        public HashSet<FsNode> Marked()
        {
            var set = new HashSet<FsNode>();
            foreach (var f in Found)
                for (var p = f; p != null && set.Add(p); p = p.Parent) { }
            return set;
        }
    }
}
