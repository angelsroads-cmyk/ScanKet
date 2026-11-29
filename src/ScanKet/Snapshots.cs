// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ScanKet
{
    /// <summary>Folder (and big file) sizes of one scan, kept to answer "what grew since last time?".</summary>
    public class SnapNode
    {
        public string Name;
        public long Size, Files;
        public bool IsDir;
        public Dictionary<string, SnapNode> Children;     // null for files

        public SnapNode Child(string name)
        {
            SnapNode c;
            return Children != null && Children.TryGetValue(name, out c) ? c : null;
        }

        public void Add(SnapNode c)
        {
            if (Children == null) Children = new Dictionary<string, SnapNode>(StringComparer.OrdinalIgnoreCase);
            Children[c.Name] = c;
        }
    }

    public class SnapInfo
    {
        public string File, Root;
        public DateTime Time;                // local time
        public long Size, Files, Dirs;
        public string Label { get { return Time.ToString("g") + "  ·  " + Theme.Size(Size); } }
    }

    /// <summary>Snapshots live in History\Snapshots\&lt;root key&gt;\yyyyMMdd-HHmmss.sksnap (gzip text).
    /// Only folder sizes and files of FileMin and bigger are stored: a whole drive takes about a megabyte.</summary>
    public static class Snapshots
    {
        public const long FileMin = 10L * 1024 * 1024;
        public const int Keep = 20;
        const string Magic = "#ScanKet snapshot 1";

        public static string BaseDir { get { return Path.Combine(History.Dir, "Snapshots"); } }

        public static string Key(string root)
        {
            var sb = new StringBuilder();
            foreach (char c in (root ?? "").TrimEnd('\\').ToUpperInvariant())
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            if (sb.Length == 0) sb.Append("root");
            if (sb.Length > 80) sb.Length = 80;
            return sb.ToString() + "_" + ((uint)Norm(root).GetHashCode()).ToString("x8");
        }

        static string Norm(string p) { return (p ?? "").TrimEnd('\\').ToUpperInvariant(); }
        static string DirOf(string root) { return Path.Combine(BaseDir, Key(root)); }

        // ---------------- build ----------------
        /// <summary>Copy of a scanned tree with only folders and big files (runs on the UI thread: no file system access).</summary>
        public static SnapNode FromTree(FsNode n)
        {
            var s = new SnapNode { Name = n.Parent == null ? "" : n.Name, Size = n.Size, Files = n.Files, IsDir = true };
            if (n.Children != null)
                foreach (var c in n.Children)
                {
                    if (c.IsGroup) continue;
                    if (c.IsDir) s.Add(FromTree(c));
                    else if (c.Size >= FileMin) s.Add(new SnapNode { Name = c.Name, Size = c.Size, Files = 1 });
                }
            return s;
        }

        // ---------------- save / list / load ----------------
        /// <summary>Save a snapshot. A snapshot younger than an hour is replaced, so quick rescans do not push the
        /// older ones out; only the last <see cref="Keep"/> are kept.</summary>
        public static string Save(string root, SnapNode tree, long dirs, DateTime time)
        {
            string dir = DirOf(root);
            Directory.CreateDirectory(dir);
            foreach (var old in List(root))
                if ((time - old.Time).TotalHours < 1 && old.Time <= time) try { File.Delete(old.File); } catch { }
            string file = Path.Combine(dir, time.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".sksnap");
            string tmp = file + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            using (var gz = new GZipStream(fs, CompressionMode.Compress))
            using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
            {
                w.Write(Magic); w.Write('\t'); w.Write(root); w.Write('\t');
                w.Write(time.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)); w.Write('\t');
                w.Write(tree.Size); w.Write('\t'); w.Write(tree.Files); w.Write('\t'); w.Write(dirs); w.Write('\n');
                Write(w, tree, 0);
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            var all = List(root);
            for (int i = Keep; i < all.Count; i++) try { File.Delete(all[i].File); } catch { }
            return file;
        }

        static void Write(StreamWriter w, SnapNode n, int depth)
        {
            if (n.Children == null) return;
            foreach (var c in n.Children.Values)
            {
                w.Write(c.IsDir ? 'D' : 'F'); w.Write('\t'); w.Write(depth); w.Write('\t'); w.Write(c.Name.Replace('\t', ' ').Replace('\n', ' '));
                w.Write('\t'); w.Write(c.Size); w.Write('\t'); w.Write(c.Files); w.Write('\n');
                if (c.IsDir) Write(w, c, depth + 1);
            }
        }

        /// <summary>Snapshots of this root, newest first (only the headers are read).</summary>
        public static List<SnapInfo> List(string root)
        {
            var l = new List<SnapInfo>();
            try
            {
                string dir = DirOf(root);
                if (!Directory.Exists(dir)) return l;
                foreach (var f in Directory.GetFiles(dir, "*.sksnap"))
                {
                    var i = Header(f);
                    if (i != null && string.Equals(Norm(i.Root), Norm(root), StringComparison.Ordinal)) l.Add(i);
                }
            }
            catch { }
            l.Sort(delegate(SnapInfo a, SnapInfo b) { return b.Time.CompareTo(a.Time); });
            return l;
        }

        static SnapInfo Header(string file)
        {
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                using (var r = new StreamReader(gz, Encoding.UTF8))
                    return ParseHeader(r.ReadLine(), file);
            }
            catch { return null; }
        }

        static SnapInfo ParseHeader(string line, string file)
        {
            if (line == null || !line.StartsWith(Magic)) return null;
            var p = line.Split('\t');
            if (p.Length < 6) return null;
            var i = new SnapInfo { File = file, Root = p[1] };
            DateTime t;
            if (!DateTime.TryParse(p[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) return null;
            i.Time = t.ToLocalTime();
            long.TryParse(p[3], out i.Size); long.TryParse(p[4], out i.Files); long.TryParse(p[5], out i.Dirs);
            return i;
        }

        public static SnapNode Load(SnapInfo info)
        {
            using (var fs = new FileStream(info.File, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
            {
                if (ParseHeader(r.ReadLine(), info.File) == null) throw new InvalidDataException("not a ScanKet snapshot");
                var root = new SnapNode { Name = "", Size = info.Size, Files = info.Files, IsDir = true };
                var stack = new List<SnapNode> { root };
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    var p = line.Split('\t');
                    if (p.Length < 5) continue;
                    int depth;
                    if (!int.TryParse(p[1], out depth) || depth < 0 || depth >= stack.Count) continue;
                    var n = new SnapNode { Name = p[2], IsDir = p[0] == "D" };
                    long.TryParse(p[3], out n.Size); long.TryParse(p[4], out n.Files);
                    stack[depth].Add(n);
                    if (n.IsDir)
                    {
                        if (stack.Count > depth + 1) stack.RemoveRange(depth + 1, stack.Count - depth - 1);
                        stack.Add(n);
                    }
                }
                return root;
            }
        }

        public static int Clear(string root)
        {
            int n = 0;
            foreach (var i in List(root)) try { File.Delete(i.File); n++; } catch { }
            return n;
        }
    }

    /// <summary>One row of a comparison: a folder or big file with its size then and now (-1 = did not exist).</summary>
    public class DiffNode
    {
        public string Name;
        public DiffNode Parent;
        public bool IsDir;
        public long Old = -1, New = -1, OldFiles, NewFiles;
        public List<DiffNode> Children;
        public long Delta { get { return Math.Max(New, 0) - Math.Max(Old, 0); } }
        public bool Added { get { return Old < 0 && New >= 0; } }
        public bool Removed { get { return New < 0 && Old >= 0; } }

        /// <summary>The change not explained by the sub-folders and big files listed below:
        /// small files directly in this folder (or in folders too small to matter).</summary>
        public long Own
        {
            get
            {
                long d = Delta;
                if (Children != null) foreach (var c in Children) d -= c.Delta;
                return d;
            }
        }

        public string Path(string root)
        {
            var parts = new List<string>();
            for (var n = this; n.Parent != null; n = n.Parent) parts.Add(n.Name);
            var sb = new StringBuilder(root.TrimEnd('\\'));
            for (int i = parts.Count - 1; i >= 0; i--) sb.Append('\\').Append(parts[i]);
            if (sb.Length == 2 && sb[1] == ':') sb.Append('\\');
            return sb.ToString();
        }

        public static DiffNode Build(SnapNode oldN, SnapNode newN)
        {
            return Build(oldN, newN, null);
        }

        static DiffNode Build(SnapNode o, SnapNode n, DiffNode parent)
        {
            var d = new DiffNode { Parent = parent, Name = (n ?? o).Name, IsDir = (n ?? o).IsDir };
            if (o != null) { d.Old = o.Size; d.OldFiles = o.Files; }
            if (n != null) { d.New = n.Size; d.NewFiles = n.Files; }
            if (d.IsDir)
            {
                d.Children = new List<DiffNode>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (n != null && n.Children != null)
                    foreach (var c in n.Children.Values) { seen.Add(c.Name); d.Children.Add(Build(o != null ? o.Child(c.Name) : null, c, d)); }
                if (o != null && o.Children != null)
                    foreach (var c in o.Children.Values) if (!seen.Contains(c.Name)) d.Children.Add(Build(c, null, d));
            }
            return d;
        }

        public DiffNode Find(string relPath)
        {
            var n = this;
            foreach (var part in (relPath ?? "").Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                DiffNode next = null;
                if (n.Children != null) foreach (var c in n.Children) if (string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) return n;
                n = next;
            }
            return n;
        }

        /// <summary>"Where exactly": folders by their own change plus big files, biggest absolute change first.</summary>
        public static List<DiffNode> Hotspots(DiffNode root, long min, int max)
        {
            var l = new List<DiffNode>();
            var stack = new Stack<DiffNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                long v = n.IsDir ? n.Own : n.Delta;
                if (Math.Abs(v) >= min && (n.Parent != null || n.IsDir)) l.Add(n);
                // all children: a folder with zero total change can still hide moves between its sub-folders
                if (n.Children != null) foreach (var c in n.Children) stack.Push(c);
            }
            l.Sort(delegate(DiffNode a, DiffNode b) { return Math.Abs(b.IsDir ? b.Own : b.Delta).CompareTo(Math.Abs(a.IsDir ? a.Own : a.Delta)); });
            if (l.Count > max) l.RemoveRange(max, l.Count - max);
            return l;
        }
    }
}
