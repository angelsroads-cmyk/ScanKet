// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ScanKet
{
    public class FsNode
    {
        public string Name;
        public FsNode Parent;
        public List<FsNode> Children;   // null for files
        public long Size;
        /// <summary>Space really taken on the disk: smaller for sparse, NTFS-compressed and cloud-only (OneDrive) files,
        /// larger for many small files because of the cluster size.</summary>
        public long Alloc;
        /// <summary>Root that holds several scanned folders (D:\Photos + E:\Photos); its children carry full paths as names.</summary>
        public bool IsVirtual;
        public long Files;              // files inside (1 for a file)
        public long Dirs;               // sub-folders inside (not counting itself)
        public bool IsDir;
        public bool IsLink;             // junction / symlink – not followed (prevents loops)
        public bool Denied;
        public long WriteTime;          // FILETIME (UTC)
        public string RootPath;         // only for the scan root

        // virtual "N small files" segment
        public bool IsGroup;
        public List<FsNode> GroupItems;

        public string FullPath
        {
            get
            {
                if (IsGroup) return Parent != null ? Parent.FullPath : "";
                if (Parent == null) return RootPath;
                var parts = new List<string>();
                FsNode n = this;
                while (n.Parent != null) { parts.Add(n.Name); n = n.Parent; }
                int last = parts.Count - 1;
                StringBuilder sb;
                if (n.IsVirtual) { sb = new StringBuilder(parts[last].TrimEnd('\\')); last--; }
                else sb = new StringBuilder(n.RootPath.TrimEnd('\\'));
                for (int i = last; i >= 0; i--) sb.Append('\\').Append(parts[i]);
                if (sb.Length == 2 && sb[1] == ':') sb.Append('\\');
                return sb.ToString();
            }
        }

        public DateTime Modified
        {
            get
            {
                try { return WriteTime > 0 ? DateTime.FromFileTimeUtc(WriteTime).ToLocalTime() : DateTime.MinValue; }
                catch { return DateTime.MinValue; }
            }
        }

        public string Extension
        {
            get
            {
                int i = Name.LastIndexOf('.');
                if (i <= 0 || i == Name.Length - 1) return "";
                return Name.Substring(i).ToLowerInvariant();
            }
        }

        public bool IsAncestorOf(FsNode n)
        {
            for (var p = n; p != null; p = p.Parent) if (p == this) return true;
            return false;
        }

        /// <summary>Removes the node from the tree and updates all ancestors.</summary>
        public void Detach()
        {
            var p = Parent;
            if (p == null || p.Children == null) return;
            p.Children.Remove(this);
            long dirs = Dirs + (IsDir ? 1 : 0);
            for (var a = p; a != null; a = a.Parent) { a.Size -= Size; a.Alloc -= Alloc; a.Files -= Files; a.Dirs -= dirs; }
        }

        /// <summary>Replaces this node in its parent by a freshly scanned node.</summary>
        public void ReplaceWith(FsNode fresh)
        {
            var p = Parent;
            if (p == null) return;
            int i = p.Children.IndexOf(this);
            if (i < 0) return;
            fresh.Parent = p; fresh.Name = Name; fresh.RootPath = null;
            p.Children[i] = fresh;
            long ds = fresh.Size - Size, da = fresh.Alloc - Alloc, df = fresh.Files - Files, dd = fresh.Dirs - Dirs;
            for (var a = p; a != null; a = a.Parent) { a.Size += ds; a.Alloc += da; a.Files += df; a.Dirs += dd; Scanner.SortChildren(a); }
        }
    }

    public class Scanner
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public uint ftCreationLow, ftCreationHigh, ftAccessLow, ftAccessHigh, ftWriteLow, ftWriteHigh;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileW(string name, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string name, out uint high);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceW(string root, out uint sectorsPerCluster, out uint bytesPerSector, out uint freeClusters, out uint totalClusters);

        // sparse, compressed, offline, recall-on-open, recall-on-data-access (cloud placeholders): ask Windows for the real allocation
        const uint ATTR_SPECIAL_ALLOC = 0x200 | 0x800 | 0x1000 | 0x40000 | 0x400000;
        long cluster = 4096;

        const uint ATTR_DIR = 0x10, ATTR_REPARSE = 0x400;
        static readonly IntPtr INVALID = new IntPtr(-1);
        // FindExInfoBasic + FIND_FIRST_EX_LARGE_FETCH exist only on Windows 7+
        static readonly bool UseEx = Environment.OSVersion.Version >= new Version(6, 1);

        public volatile bool Cancel;
        public long FilesDone, DirsDone, BytesDone;
        public int Errors;
        public volatile string Current = "";

        public static string LongPath(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
            return @"\\?\" + p;
        }

        /// <summary>Several folders at once ("D:\\Photos|E:\\Photos"): a virtual root holds them side by side.</summary>
        public FsNode Scan(string path)
        {
            if (path.IndexOf('|') < 0) return ScanOne(path);
            var parts = path.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            var root = new FsNode { IsDir = true, IsVirtual = true, RootPath = path, Name = string.Join(" + ", parts), Children = new List<FsNode>() };
            foreach (var part in parts)
            {
                if (Cancel) break;
                var c = ScanOne(part);
                c.Parent = root; c.Name = c.RootPath; c.RootPath = null;
                root.Children.Add(c);
                root.Size += c.Size; root.Alloc += c.Alloc; root.Files += c.Files; root.Dirs += c.Dirs + 1;
            }
            SortChildren(root);
            return root;
        }

        FsNode ScanOne(string path)
        {
            string full = path;
            try { full = Path.GetFullPath(path); } catch { }
            if (full.Length > 3) full = full.TrimEnd('\\');
            var root = new FsNode { IsDir = true, RootPath = full, Name = full };
            try { root.WriteTime = Directory.GetLastWriteTimeUtc(full).ToFileTimeUtc(); } catch { }
            cluster = 4096;
            try
            {
                string vol = Path.GetPathRoot(full);
                if (!vol.EndsWith("\\")) vol += "\\";
                uint spc, bps, fc, tc;
                if (GetDiskFreeSpaceW(vol, out spc, out bps, out fc, out tc) && spc > 0 && bps > 0) cluster = (long)spc * bps;
            }
            catch { }
            ScanDir(root, full);
            return root;
        }

        void ScanDir(FsNode node, string path)
        {
            node.Children = new List<FsNode>();
            Current = path;
            Interlocked.Increment(ref DirsDone);
            WIN32_FIND_DATA d;
            string pattern = LongPath(path.TrimEnd('\\')) + @"\*";
            IntPtr h = UseEx ? FindFirstFileExW(pattern, 1, out d, 0, IntPtr.Zero, 2) : FindFirstFileW(pattern, out d);
            if (h == INVALID)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != 2 && err != 18) { node.Denied = true; Interlocked.Increment(ref Errors); }
                return;
            }
            var subdirs = new List<FsNode>();
            try
            {
                do
                {
                    if (Cancel) break;
                    string name = d.cFileName;
                    if (name == "." || name == "..") continue;
                    long wt = ((long)d.ftWriteHigh << 32) | d.ftWriteLow;
                    if ((d.dwFileAttributes & ATTR_DIR) != 0)
                    {
                        var c = new FsNode { Name = name, Parent = node, IsDir = true, WriteTime = wt };
                        if ((d.dwFileAttributes & ATTR_REPARSE) != 0) { c.IsLink = true; c.Children = new List<FsNode>(); }
                        else subdirs.Add(c);
                        node.Children.Add(c);
                    }
                    else
                    {
                        long size = ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
                        long alloc = (size + cluster - 1) / cluster * cluster;
                        if ((d.dwFileAttributes & ATTR_SPECIAL_ALLOC) != 0)
                        {
                            // does not open the file, so cloud-only files are not downloaded
                            uint hi; uint lo = GetCompressedFileSizeW(LongPath(path.TrimEnd('\\') + "\\" + name), out hi);
                            if (lo != 0xFFFFFFFF || Marshal.GetLastWin32Error() == 0) alloc = Math.Min(alloc, ((long)hi << 32) | lo);
                        }
                        node.Children.Add(new FsNode { Name = name, Parent = node, Size = size, Alloc = alloc, Files = 1, WriteTime = wt });
                        Interlocked.Increment(ref FilesDone);
                        Interlocked.Add(ref BytesDone, size);
                    }
                } while (FindNextFileW(h, out d));
            }
            finally { FindClose(h); }

            foreach (var c in subdirs)
            {
                if (Cancel) break;
                ScanDir(c, path.TrimEnd('\\') + "\\" + c.Name);
            }
            long s = 0, f = 0, dirs = 0, al = 0;
            foreach (var c in node.Children)
            {
                s += c.Size; f += c.Files; al += c.Alloc;
                if (c.IsDir) dirs += c.Dirs + 1;
            }
            node.Size = s; node.Files = f; node.Dirs = dirs; node.Alloc = al;
            SortChildren(node);
        }

        public static void SortChildren(FsNode n)
        {
            if (n.Children != null && n.Children.Count > 1)
                n.Children.Sort(delegate(FsNode a, FsNode b) { return b.Size.CompareTo(a.Size); });
        }

        // ---------- statistics helpers ----------
        public static List<FsNode> LargestFiles(FsNode root, int max)
        {
            var list = new List<FsNode>();
            long min = 0;
            var stack = new Stack<FsNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n.Children == null)
                {
                    if (list.Count < max || n.Size > min)
                    {
                        list.Add(n);
                        if (list.Count > max * 2)
                        {
                            list.Sort(delegate(FsNode a, FsNode b) { return b.Size.CompareTo(a.Size); });
                            list.RemoveRange(max, list.Count - max);
                            min = list[list.Count - 1].Size;
                        }
                    }
                    continue;
                }
                foreach (var c in n.Children) stack.Push(c);
            }
            list.Sort(delegate(FsNode a, FsNode b) { return b.Size.CompareTo(a.Size); });
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        public class ExtStat { public string Ext; public long Count; public long Size; }

        public static List<ExtStat> Extensions(FsNode root)
        {
            var map = new Dictionary<string, ExtStat>();
            var stack = new Stack<FsNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n.Children != null) { foreach (var c in n.Children) stack.Push(c); continue; }
                string e = n.Extension;
                ExtStat st;
                if (!map.TryGetValue(e, out st)) { st = new ExtStat { Ext = e }; map[e] = st; }
                st.Count++; st.Size += n.Size;
            }
            var list = new List<ExtStat>(map.Values);
            list.Sort(delegate(ExtStat a, ExtStat b) { return b.Size.CompareTo(a.Size); });
            return list;
        }
    }
}
