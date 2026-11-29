// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace ScanKet
{
    public class DupFile
    {
        public string Path;
        public long Size;
        public DateTime Modified;          // UTC
        public bool Reference;             // inside a reference (protected) folder: never removed
        public bool Mark;                  // marked for removal
        public DupGroup Group;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Folder { get { return System.IO.Path.GetDirectoryName(Path); } }
        public string Ext { get { return System.IO.Path.GetExtension(Path).ToLowerInvariant(); } }
    }

    public class DupGroup
    {
        public int Id;
        public long Size;
        public string Hash;
        public bool Include = true;        // the user may exclude a whole group from mass actions
        public readonly List<DupFile> Files = new List<DupFile>();
        public long Wasted { get { return Size * (Files.Count - 1); } }
        public int Marked { get { int n = 0; foreach (var f in Files) if (f.Mark) n++; return n; } }
        public string Kind { get { return Files.Count > 0 ? DupEngine.KindOf(Files[0].Ext) : "other"; } }
    }

    public class DupOptions
    {
        public readonly List<string> Folders = new List<string>();
        public readonly List<string> RefFolders = new List<string>();
        public long MinSize = 1024;
        public string Kind = "all";        // all, image, video, audio, doc, archive
        public bool Hidden;                // include hidden / system files
        public bool SystemFolders;         // include Windows, Program Files, AppData …
    }

    /// <summary>Exact duplicate finder: size → hash of the first and last 64 KiB → full MD5. Before anything is removed,
    /// every copy is compared byte by byte with the copy that stays (see DupActions).</summary>
    public class DupEngine
    {
        public volatile bool Cancel;
        public volatile string Phase = "";
        public long Seen, Candidates, HashedFiles, HashedBytes, BytesToHash;
        public int Errors;

        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>();
        static DupEngine()
        {
            Action<string, string> add = delegate(string kind, string exts) { foreach (var e in exts.Split(' ')) Kinds["." + e] = kind; };
            add("image", "jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 cr3 nef arw dng orf rw2 psd svg ico jfif");
            add("video", "mp4 mkv avi mov wmv flv webm m4v mpg mpeg ts mts m2ts 3gp vob");
            add("audio", "mp3 flac wav aac ogg m4a wma opus ape alac aiff mid");
            add("doc", "pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt csv djvu epub fb2 mobi");
            add("archive", "zip rar 7z tar gz bz2 xz iso img cab");
        }

        public static string KindOf(string ext) { string k; return Kinds.TryGetValue(ext ?? "", out k) ? k : "other"; }

        public static string Norm(string p) { try { return System.IO.Path.GetFullPath(p).TrimEnd('\\'); } catch { return (p ?? "").TrimEnd('\\'); } }

        public static bool Inside(string path, string folder)
        {
            string f = Norm(folder);
            if (f.Length == 2) f += "\\"; else f += "\\";
            return path.StartsWith(f, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>System places that are skipped unless the user explicitly includes them (and never deleted from anyway).</summary>
        static List<string> SystemDirs()
        {
            var l = new List<string>();
            Action<string> add = delegate(string p) { if (!string.IsNullOrEmpty(p)) l.Add(Norm(p)); };
            try { add(Environment.GetFolderPath(Environment.SpecialFolder.Windows)); } catch { }
            try { add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)); } catch { }
            add(Environment.GetEnvironmentVariable("ProgramFiles(x86)"));
            add(Environment.GetEnvironmentVariable("ProgramW6432"));
            try { add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)); } catch { }
            try { add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)); } catch { }
            try { add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)); } catch { }
            return l;
        }

        static bool SkipName(string name)
        {
            string n = name.ToLowerInvariant();
            return n == "$recycle.bin" || n == "recycler" || n == "system volume information" || n == DupActions.QuarantineName.ToLowerInvariant()
                || n == "scanketbench" || n == "$windows.~bt" || n == "$windows.~ws" || n == "windows.old";
        }

        public List<DupGroup> Run(DupOptions o)
        {
            // ---- 1. collect files ----
            Phase = "collect";
            var bySize = new Dictionary<long, List<DupFile>>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sys = o.SystemFolders ? new List<string>() : SystemDirs();
            var stack = new Stack<string>();
            foreach (var f in o.Folders) { string n = Norm(f); if (n.Length == 2) n += "\\"; stack.Push(n); }
            while (stack.Count > 0 && !Cancel)
            {
                string dir = stack.Pop();
                bool skipDir = false;
                foreach (var s in sys) if (string.Equals(Norm(dir), s, StringComparison.OrdinalIgnoreCase)) skipDir = true;
                if (skipDir) continue;
                FileSystemInfo[] items;
                try { items = new DirectoryInfo(dir).GetFileSystemInfos(); }
                catch { Errors++; continue; }
                foreach (var it in items)
                {
                    if (Cancel) break;
                    FileAttributes a;
                    try { a = it.Attributes; } catch { continue; }
                    if ((a & FileAttributes.ReparsePoint) != 0) continue;                     // links are never followed or touched
                    if (!o.Hidden && (a & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    if ((a & FileAttributes.Directory) != 0)
                    {
                        if (!SkipName(it.Name)) stack.Push(it.FullName);
                        continue;
                    }
                    var fi = (FileInfo)it;
                    long size;
                    try { size = fi.Length; } catch { continue; }
                    Seen++;
                    if (size <= 0 || size < o.MinSize) continue;
                    if (o.Kind != "all" && KindOf(fi.Extension.ToLowerInvariant()) != o.Kind) continue;
                    if (!seenPaths.Add(fi.FullName)) continue;                                // overlapping folders
                    DateTime m;
                    try { m = fi.LastWriteTimeUtc; } catch { m = DateTime.MinValue; }
                    var df = new DupFile { Path = fi.FullName, Size = size, Modified = m };
                    foreach (var r in o.RefFolders) if (Inside(df.Path, r)) df.Reference = true;
                    List<DupFile> l;
                    if (!bySize.TryGetValue(size, out l)) { l = new List<DupFile>(); bySize[size] = l; }
                    l.Add(df);
                }
            }
            var cands = new List<List<DupFile>>();
            foreach (var kv in bySize) if (kv.Value.Count > 1) { cands.Add(kv.Value); Candidates += kv.Value.Count; BytesToHash += kv.Key * kv.Value.Count; }

            // ---- 2. quick hash: first + last 64 KiB ----
            Phase = "quick";
            var stage2 = new List<List<DupFile>>();
            foreach (var l in cands)
            {
                if (Cancel) break;
                var byQuick = new Dictionary<string, List<DupFile>>();
                foreach (var f in l)
                {
                    string h = QuickHash(f);
                    if (h == null) continue;
                    List<DupFile> x;
                    if (!byQuick.TryGetValue(h, out x)) { x = new List<DupFile>(); byQuick[h] = x; }
                    x.Add(f);
                }
                foreach (var x in byQuick.Values) if (x.Count > 1) stage2.Add(x);
            }

            // ---- 3. full hash (files up to 128 KiB were already read completely) ----
            Phase = "full";
            var groups = new List<DupGroup>();
            foreach (var l in stage2)
            {
                if (Cancel) break;
                var byFull = new Dictionary<string, List<DupFile>>();
                foreach (var f in l)
                {
                    string h = f.Size <= 128 * 1024 ? QuickHashCache(f) : FullHash(f);
                    if (h == null) continue;
                    List<DupFile> x;
                    if (!byFull.TryGetValue(h, out x)) { x = new List<DupFile>(); byFull[h] = x; }
                    x.Add(f);
                }
                foreach (var kv in byFull)
                {
                    var files = DropHardLinks(kv.Value);
                    if (files.Count < 2) continue;
                    var g = new DupGroup { Size = files[0].Size, Hash = kv.Key };
                    foreach (var f in files) { f.Group = g; g.Files.Add(f); }
                    groups.Add(g);
                }
            }
            groups.Sort(delegate(DupGroup a, DupGroup b) { return b.Wasted.CompareTo(a.Wasted); });
            for (int i = 0; i < groups.Count; i++) groups[i].Id = i + 1;
            Phase = "done";
            return groups;
        }

        readonly Dictionary<DupFile, string> quickCache = new Dictionary<DupFile, string>();
        string QuickHashCache(DupFile f) { string h; return quickCache.TryGetValue(f, out h) ? h : null; }

        string QuickHash(DupFile f)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var s = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536))
                {
                    const int chunk = 65536;
                    var buf = new byte[chunk];
                    int n = Read(s, buf, chunk);
                    md5.TransformBlock(buf, 0, n, null, 0);
                    if (f.Size > 2 * chunk)
                    {
                        s.Seek(-chunk, SeekOrigin.End);
                        n = Read(s, buf, chunk);
                        md5.TransformBlock(buf, 0, n, null, 0);
                    }
                    else if (f.Size > chunk)
                    {
                        n = Read(s, buf, chunk);
                        md5.TransformBlock(buf, 0, n, null, 0);
                    }
                    md5.TransformFinalBlock(new byte[0], 0, 0);
                    HashedFiles++;
                    string h = Hex(md5.Hash);
                    if (f.Size <= 2 * chunk) quickCache[f] = h;   // whole file was read: this IS the full hash
                    return h;
                }
            }
            catch { Errors++; return null; }
        }

        string FullHash(DupFile f)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var s = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                {
                    var buf = new byte[1 << 20];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (Cancel) return null;
                        md5.TransformBlock(buf, 0, n, null, 0);
                        HashedBytes += n;
                    }
                    md5.TransformFinalBlock(new byte[0], 0, 0);
                    return Hex(md5.Hash);
                }
            }
            catch { Errors++; return null; }
        }

        static int Read(Stream s, byte[] buf, int count)
        {
            int total = 0, n;
            while (total < count && (n = s.Read(buf, total, count - total)) > 0) total += n;
            return total;
        }

        static string Hex(byte[] b) { var sb = new StringBuilder(); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }

        // ---- hard links: two names of one file are not duplicates (deleting one frees nothing) ----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BHFI info);
        [StructLayout(LayoutKind.Sequential)]
        struct BHFI { public uint Attr, C1, C2, A1, A2, W1, W2, Vol, SizeHi, SizeLo, Links, IdxHi, IdxLo; }

        public static string FileId(string path, out uint links)
        {
            links = 1;
            try
            {
                using (var h = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    BHFI i;
                    if (!GetFileInformationByHandle(h, out i)) return null;
                    links = i.Links;
                    return i.Vol.ToString("x") + ":" + i.IdxHi.ToString("x") + ":" + i.IdxLo.ToString("x");
                }
            }
            catch { return null; }
        }

        static List<DupFile> DropHardLinks(List<DupFile> files)
        {
            var ids = new HashSet<string>();
            var res = new List<DupFile>();
            foreach (var f in files)
            {
                uint links;
                string id = FileId(f.Path, out links);
                if (id != null && !ids.Add(id)) continue;
                res.Add(f);
            }
            return res;
        }
    }

    /// <summary>Auto-mark rules: which copy in every group stays. Reference files always stay and are never marked.</summary>
    public static class DupMarker
    {
        public static readonly string[] Rules = { "newest", "oldest", "shortest", "longest", "first_folder", "none" };

        public static void Apply(List<DupGroup> groups, string rule, List<string> folderOrder)
        {
            foreach (var g in groups)
            {
                foreach (var f in g.Files) f.Mark = false;
                if (rule == "none") continue;
                DupFile keep = null;
                foreach (var f in g.Files) if (f.Reference) { keep = f; break; }   // a reference copy exists: keep it
                if (keep == null)
                {
                    foreach (var f in g.Files)
                    {
                        if (keep == null) { keep = f; continue; }
                        if (Better(f, keep, rule, folderOrder)) keep = f;
                    }
                }
                foreach (var f in g.Files) f.Mark = f != keep && !f.Reference;
            }
        }

        static int FolderRank(DupFile f, List<string> order)
        {
            for (int i = 0; i < order.Count; i++) if (DupEngine.Inside(f.Path, order[i])) return i;
            return int.MaxValue;
        }

        static bool Better(DupFile a, DupFile b, string rule, List<string> order)
        {
            switch (rule)
            {
                case "newest": return a.Modified > b.Modified;
                case "oldest": return a.Modified < b.Modified;
                case "shortest": return a.Path.Length < b.Path.Length;
                case "longest": return a.Path.Length > b.Path.Length;
                case "first_folder": return FolderRank(a, order) < FolderRank(b, order);
                default: return false;
            }
        }
    }

    /// <summary>One file touched by an operation (for the journal and undo).</summary>
    public class DupOpItem { public string Original, Moved, Status; public long Size; }

    public class DupOp
    {
        public string Id, Mode, File;     // mode: recycle, quarantine, permanent
        public DateTime Time;
        public readonly List<DupOpItem> Items = new List<DupOpItem>();
        public bool Undone;
        public long Bytes { get { long b = 0; foreach (var i in Items) if (i.Status == "ok") b += i.Size; return b; } }
        public int Done { get { int n = 0; foreach (var i in Items) if (i.Status == "ok") n++; return n; } }
    }

    /// <summary>Safe removal of marked duplicates with re-checks, journal and undo.</summary>
    public static class DupActions
    {
        public const string QuarantineName = "ScanKet Quarantine";

        public static string OpsDir { get { return Path.Combine(History.Dir, "Duplicates"); } }

        /// <summary>Removes the marked files of the included groups. Every file is checked right before:
        /// it is unchanged since the scan, it is not protected, and a copy that stays still exists and is byte-identical.</summary>
        public static DupOp Execute(List<DupGroup> groups, string mode, Func<bool> cancel, Action<int, int> progress)
        {
            var op = new DupOp { Id = NewId(), Mode = mode, Time = DateTime.Now };
            var todo = new List<DupFile>();
            foreach (var g in groups)
            {
                if (!g.Include) continue;
                int keep = 0;
                foreach (var f in g.Files) if (!f.Mark) keep++;
                if (keep == 0) continue;                       // never remove every copy of a group
                foreach (var f in g.Files) if (f.Mark && !f.Reference) todo.Add(f);
            }
            int done = 0;
            foreach (var f in todo)
            {
                if (cancel()) break;
                var item = new DupOpItem { Original = f.Path, Size = f.Size };
                op.Items.Add(item);
                string why = Check(f);
                if (why != null) { item.Status = why; }
                else
                {
                    try
                    {
                        if (mode == "quarantine") { item.Moved = Quarantine(f.Path, op.Id); item.Status = "ok"; }
                        else
                        {
                            int r = ShellDelete(f.Path, mode == "recycle");
                            item.Status = r == 0 && !File.Exists(f.Path) ? "ok" : "error 0x" + r.ToString("X");
                        }
                    }
                    catch (Exception ex) { item.Status = ex.Message.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }
                }
                done++;
                if (progress != null) progress(done, todo.Count);
            }
            Save(op);
            DeleteLog.WriteText(Summary(op));
            History.Add("dupes", op.Id, "mode", mode, "files", History.N(op.Done), "bytes", History.N(op.Bytes), "skipped", History.N(op.Items.Count - op.Done));
            return op;
        }

        /// <summary>Unique operation id (date-time with milliseconds, never reused even within one second).</summary>
        static string NewId()
        {
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string b = id; int k = 1;
            while (File.Exists(Path.Combine(OpsDir, id + ".txt"))) id = b + "-" + (k++);
            return id;
        }

        /// <summary>null when the file may be removed, otherwise the reason it was skipped.</summary>
        static string Check(DupFile f)
        {
            try
            {
                if (f.Reference) return "reference";
                if (FileOps.IsProtected(f.Path)) return "protected";
                var fi = new FileInfo(f.Path);
                if (!fi.Exists) return "missing";
                if ((fi.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) return "protected";
                if (fi.Length != f.Size || fi.LastWriteTimeUtc != f.Modified) return "changed";
                // a copy that stays must exist and be byte-for-byte identical
                foreach (var k in f.Group.Files)
                {
                    if (k.Mark || k == f) continue;
                    if (!File.Exists(k.Path)) continue;
                    uint l1, l2;
                    string a = DupEngine.FileId(f.Path, out l1), b = DupEngine.FileId(k.Path, out l2);
                    if (a != null && a == b) continue;         // same file under another name
                    if (SameBytes(f.Path, k.Path)) return null;
                }
                return "no_copy";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static bool SameBytes(string a, string b)
        {
            using (var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
            using (var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
            {
                if (x.Length != y.Length) return false;
                var bx = new byte[1 << 20]; var by = new byte[1 << 20];
                while (true)
                {
                    int nx = Fill(x, bx), ny = Fill(y, by);
                    if (nx != ny) return false;
                    if (nx == 0) return true;
                    for (int i = 0; i < nx; i++) if (bx[i] != by[i]) return false;
                }
            }
        }

        static int Fill(Stream s, byte[] buf) { int t = 0, n; while (t < buf.Length && (n = s.Read(buf, t, buf.Length - t)) > 0) t += n; return t; }

        // ---- quarantine: a folder on the same drive; moving there is instant and fully reversible ----
        public static string QuarantineRoot(string path)
        {
            string root = Path.GetPathRoot(path);
            return Path.Combine(root, QuarantineName);
        }

        static string Quarantine(string path, string opId)
        {
            string qroot = QuarantineRoot(path);
            string rel = path.Substring(Path.GetPathRoot(path).Length);
            string target = Path.Combine(Path.Combine(qroot, opId), rel);
            try { Directory.CreateDirectory(Path.GetDirectoryName(target)); }
            catch
            {
                // no right to create a folder in the drive root: use the user profile when it is on the same drive
                string alt = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanKet"), QuarantineName);
                if (!string.Equals(Path.GetPathRoot(alt), Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase)) throw;
                target = Path.Combine(Path.Combine(alt, opId), rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
            }
            File.Move(path, target);
            return target;
        }

        // ---- Recycle Bin / permanent, through the shell (warns if something cannot go to the Recycle Bin) ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct OP32 { public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags; public int aborted; public IntPtr map; public string title; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OP64 { public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags; public int aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int Op32(ref OP32 op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int Op64(ref OP64 op);

        static int ShellDelete(string path, bool undo)
        {
            // FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI (+ FOF_ALLOWUNDO | FOF_WANTNUKEWARNING for the Recycle Bin)
            ushort flags = (ushort)(0x10 | 0x4 | 0x400 | (undo ? 0x40 | 0x4000 : 0));
            if (IntPtr.Size == 8) { var op = new OP64 { wFunc = 3, pFrom = path + "\0", fFlags = flags }; return Op64(ref op); }
            var o = new OP32 { wFunc = 3, pFrom = path + "\0", fFlags = flags }; return Op32(ref o);
        }

        // ---- journal ----
        static string Summary(DupOp op)
        {
            var sb = new StringBuilder();
            sb.Append(op.Time.ToString("yyyy-MM-dd HH:mm:ss")).Append("\tDUPLICATES-").Append(op.Mode.ToUpperInvariant()).Append('\t')
              .Append(op.Done).Append(" files, ").Append(Theme.Size(op.Bytes)).Append("\top ").Append(op.Id).Append("\r\n");
            foreach (var i in op.Items) sb.Append("\t\t").Append(i.Status).Append('\t').Append(i.Size).Append('\t').Append(i.Original)
                .Append(i.Moved != null ? "\t-> " + i.Moved : "").Append("\r\n");
            return sb.ToString();
        }

        static void Save(DupOp op)
        {
            try
            {
                Directory.CreateDirectory(OpsDir);
                var sb = new StringBuilder();
                sb.Append("#op\t").Append(op.Id).Append('\t').Append(op.Mode).Append('\t').Append(op.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                  .Append('\t').Append(op.Undone ? "undone" : "").Append("\r\n");
                foreach (var i in op.Items) sb.Append(i.Status).Append('\t').Append(i.Size).Append('\t').Append(i.Original).Append('\t').Append(i.Moved ?? "").Append("\r\n");
                op.File = Path.Combine(OpsDir, op.Id + ".txt");
                File.WriteAllText(op.File, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<DupOp> LoadOps()
        {
            var list = new List<DupOp>();
            try
            {
                if (!Directory.Exists(OpsDir)) return list;
                foreach (var file in Directory.GetFiles(OpsDir, "*.txt"))
                {
                    var lines = File.ReadAllLines(file, Encoding.UTF8);
                    if (lines.Length == 0 || !lines[0].StartsWith("#op")) continue;
                    var h = lines[0].Split('\t');
                    var op = new DupOp { Id = h[1], Mode = h[2], File = file, Undone = h.Length > 4 && h[4] == "undone" };
                    DateTime.TryParseExact(h[3], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out op.Time);
                    for (int k = 1; k < lines.Length; k++)
                    {
                        var p = lines[k].Split('\t');
                        if (p.Length < 4) continue;
                        long sz; long.TryParse(p[1], out sz);
                        op.Items.Add(new DupOpItem { Status = p[0], Size = sz, Original = p[2], Moved = p[3].Length > 0 ? p[3] : null });
                    }
                    list.Add(op);
                }
            }
            catch { }
            list.Sort(delegate(DupOp a, DupOp b) { return b.Time.CompareTo(a.Time); });
            return list;
        }

        // ---- undo ----
        /// <summary>Puts the files of an operation back. Returns how many were restored; 'failed' lists the rest.</summary>
        public static int Undo(DupOp op, List<string> failed)
        {
            int ok = 0;
            Dictionary<string, string> bin = op.Mode == "recycle" ? RecycleIndex(op.Time) : null;
            foreach (var i in op.Items)
            {
                if (i.Status != "ok") continue;
                try
                {
                    if (File.Exists(i.Original)) { failed.Add(i.Original + " – " + Lang.T("du_undo_exists")); continue; }
                    string from = null;
                    if (op.Mode == "quarantine") from = i.Moved;
                    else if (op.Mode == "recycle" && bin != null && bin.TryGetValue(i.Original.ToLowerInvariant(), out from)) { }
                    if (from == null || !File.Exists(from)) { failed.Add(i.Original + " – " + Lang.T("du_undo_gone")); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(i.Original));
                    File.Move(from, i.Original);
                    if (op.Mode == "recycle")
                    {
                        // remove the matching $I information file, as Explorer's "Restore" does
                        string info = Path.Combine(Path.GetDirectoryName(from), "$I" + Path.GetFileName(from).Substring(2));
                        try { if (File.Exists(info)) File.Delete(info); } catch { }
                    }
                    i.Status = "restored";
                    ok++;
                }
                catch (Exception ex) { failed.Add(i.Original + " – " + ex.Message); }
            }
            op.Undone = true;
            Save(op);
            History.Add("dupes", op.Id, "mode", "undo-" + op.Mode, "files", History.N(ok), "bytes", "0", "skipped", History.N(failed.Count));
            DeleteLog.WriteText(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\tDUPLICATES-UNDO\t" + ok + " files restored\top " + op.Id + "\r\n");
            return ok;
        }

        /// <summary>Original path → $R… file in the Recycle Bin (Windows Vista+), only items deleted after 'since'.</summary>
        static Dictionary<string, string> RecycleIndex(DateTime since)
        {
            var map = new Dictionary<string, string>();
            string sid;
            try { using (var me = WindowsIdentity.GetCurrent()) sid = me.User.Value; } catch { return map; }
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    string dir = Path.Combine(Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin"), sid);
                    if (!Directory.Exists(dir)) continue;
                    foreach (var info in Directory.GetFiles(dir, "$I*"))
                    {
                        try
                        {
                            byte[] b = File.ReadAllBytes(info);
                            if (b.Length < 28) continue;
                            long ver = BitConverter.ToInt64(b, 0);
                            DateTime when = DateTime.FromFileTime(BitConverter.ToInt64(b, 16));
                            if (when < since.AddMinutes(-2)) continue;
                            string orig;
                            if (ver >= 2) { int len = BitConverter.ToInt32(b, 24); orig = Encoding.Unicode.GetString(b, 28, Math.Min(len * 2, b.Length - 28)).TrimEnd('\0'); }
                            else orig = Encoding.Unicode.GetString(b, 24, Math.Min(520, b.Length - 24)).TrimEnd('\0');
                            string r = Path.Combine(dir, "$R" + Path.GetFileName(info).Substring(2));
                            if (File.Exists(r)) map[orig.ToLowerInvariant()] = r;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return map;
        }

        /// <summary>Deletes the quarantine copies of an operation for good (after the user is sure).</summary>
        public static int PurgeQuarantine(DupOp op)
        {
            int n = 0;
            foreach (var i in op.Items)
            {
                if (i.Status != "ok" || i.Moved == null) continue;
                try { if (File.Exists(i.Moved)) { File.Delete(i.Moved); n++; } i.Status = "purged"; } catch { }
            }
            // remove the now empty folders of this operation
            foreach (var i in op.Items)
            {
                if (i.Moved == null) continue;
                try
                {
                    string root = null;
                    int k = i.Moved.IndexOf("\\" + op.Id + "\\", StringComparison.OrdinalIgnoreCase);
                    if (k > 0) root = i.Moved.Substring(0, k + op.Id.Length + 1);
                    if (root != null && Directory.Exists(root)) DeleteEmpty(root);
                }
                catch { }
            }
            Save(op);
            DeleteLog.WriteText(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\tDUPLICATES-QUARANTINE-PURGE\t" + n + " files\top " + op.Id + "\r\n");
            return n;
        }

        static void DeleteEmpty(string dir)
        {
            foreach (var d in Directory.GetDirectories(dir)) DeleteEmpty(d);
            if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
        }
    }
}
