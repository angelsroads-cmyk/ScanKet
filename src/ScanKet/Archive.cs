// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ScanKet
{
    public class OldFile
    {
        public string Path;
        public long Size;
        public DateTime LastUse;          // latest of last write / last access (local time)
        public DateTime Modified;         // last write (local time), used to detect changes before archiving
        public bool Mark = true;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Folder { get { return System.IO.Path.GetDirectoryName(Path); } }
        public string Ext { get { return System.IO.Path.GetExtension(Path).ToLowerInvariant(); } }
        public double Years { get { return (DateTime.Now - LastUse).TotalDays / 365.25; } }
    }

    public class OldOptions
    {
        public readonly List<string> Folders = new List<string>();
        public int Years = 3;
        public long MinSize = 1024 * 1024;
        public string Kind = "all";
        public bool SystemFolders;
    }

    /// <summary>Finds files that were neither opened nor changed for N years.
    /// "Last use" = the later of the last-write and last-access times: Windows often does not update the access time,
    /// so the write time alone would call a file "unused" that is read every day.</summary>
    public class OldEngine
    {
        public volatile bool Cancel;
        public long Seen, Found, FoundBytes;
        public int Errors;

        static List<string> SystemDirs()
        {
            var l = new List<string>();
            Action<string> add = delegate(string p) { if (!string.IsNullOrEmpty(p)) l.Add(DupEngine.Norm(p)); };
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
            return n == "$recycle.bin" || n == "recycler" || n == "system volume information" || n == "scanketbench"
                || n == DupActions.QuarantineName.ToLowerInvariant() || n.StartsWith(ArchiveActions.FolderPrefix.ToLowerInvariant())
                || n == "$windows.~bt" || n == "$windows.~ws" || n == "windows.old";
        }

        public List<OldFile> Run(OldOptions o)
        {
            var res = new List<OldFile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sys = o.SystemFolders ? new List<string>() : SystemDirs();
            DateTime limit = DateTime.Now.AddDays(-365.25 * o.Years);
            var stack = new Stack<string>();
            foreach (var f in o.Folders) { string n = DupEngine.Norm(f); if (n.Length == 2) n += "\\"; stack.Push(n); }
            while (stack.Count > 0 && !Cancel)
            {
                string dir = stack.Pop();
                bool skip = false;
                foreach (var s in sys) if (string.Equals(DupEngine.Norm(dir), s, StringComparison.OrdinalIgnoreCase)) skip = true;
                if (skip) continue;
                FileSystemInfo[] items;
                try { items = new DirectoryInfo(dir).GetFileSystemInfos(); } catch { Errors++; continue; }
                foreach (var it in items)
                {
                    if (Cancel) break;
                    FileAttributes a;
                    try { a = it.Attributes; } catch { continue; }
                    if ((a & FileAttributes.ReparsePoint) != 0) continue;
                    if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;   // system and hidden files are never archived
                    if ((a & FileAttributes.Directory) != 0) { if (!SkipName(it.Name)) stack.Push(it.FullName); continue; }
                    var fi = (FileInfo)it;
                    Seen++;
                    long size;
                    DateTime w, acc;
                    try { size = fi.Length; w = fi.LastWriteTime; acc = fi.LastAccessTime; } catch { continue; }
                    if (size < o.MinSize || size <= 0) continue;
                    if (o.Kind != "all" && DupEngine.KindOf(fi.Extension.ToLowerInvariant()) != o.Kind) continue;
                    DateTime use = acc > w ? acc : w;
                    if (use > DateTime.Now) use = w;              // a broken clock / future date never counts as "old"
                    if (use > limit) continue;
                    if (!seen.Add(fi.FullName)) continue;
                    res.Add(new OldFile { Path = fi.FullName, Size = size, LastUse = use, Modified = w });
                    Found++; FoundBytes += size;
                }
            }
            res.Sort(delegate(OldFile x, OldFile y) { return y.Size.CompareTo(x.Size); });
            return res;
        }
    }

    public class ArchItem { public string Original, Copy, Status; public long Size; }

    public class ArchOp
    {
        public string Id, Mode, File, Target;   // mode: copy, move
        public DateTime Time;
        public bool Undone;
        public readonly List<ArchItem> Items = new List<ArchItem>();
        public int Done { get { int n = 0; foreach (var i in Items) if (i.Status == "ok") n++; return n; } }
        public long Bytes { get { long b = 0; foreach (var i in Items) if (i.Status == "ok") b += i.Size; return b; } }
    }

    /// <summary>Copies or moves old files into "ScanKet Archive <date>" on another drive, keeping the folder structure.
    /// Every copy is compared byte by byte with the original; only then (for "move") is the original deleted.
    /// Every operation is journaled and can be undone.</summary>
    public static class ArchiveActions
    {
        public const string FolderPrefix = "ScanKet Archive";
        public static string OpsDir { get { return Path.Combine(History.Dir, "Archive"); } }

        static string NewId()
        {
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string b = id; int k = 1;
            while (File.Exists(Path.Combine(OpsDir, id + ".txt"))) id = b + "-" + (k++);
            return id;
        }

        /// <summary>Where a file goes: target\ScanKet Archive yyyy-MM-dd\C\Users\…\file (drive letter becomes a folder).</summary>
        public static string TargetOf(string file, string archiveRoot)
        {
            string root = Path.GetPathRoot(file);
            string rel = file.Substring(root.Length);
            string drive = root.TrimEnd('\\', ':').Replace("\\\\", "").Replace("\\", "_").Replace(":", "");
            if (drive.Length == 0) drive = "root";
            return Path.Combine(Path.Combine(archiveRoot, drive), rel);
        }

        public static string NewArchiveRoot(string target)
        {
            return Path.Combine(target, FolderPrefix + " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        public static ArchOp Execute(List<OldFile> files, string target, bool move, Func<bool> cancel, Action<int, int, long> progress)
        {
            var op = new ArchOp { Id = NewId(), Mode = move ? "move" : "copy", Time = DateTime.Now, Target = NewArchiveRoot(target) };
            var todo = new List<OldFile>();
            foreach (var f in files) if (f.Mark) todo.Add(f);
            long doneBytes = 0;
            for (int n = 0; n < todo.Count; n++)
            {
                if (cancel()) break;
                var f = todo[n];
                var item = new ArchItem { Original = f.Path, Size = f.Size };
                op.Items.Add(item);
                try
                {
                    var fi = new FileInfo(f.Path);
                    if (!fi.Exists) item.Status = "missing";
                    else if (FileOps.IsProtected(f.Path) || (fi.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0) item.Status = "protected";
                    else if (fi.Length != f.Size || fi.LastWriteTime != f.Modified) item.Status = "changed";   // touched since the scan: leave it
                    else
                    {
                        string dst = TargetOf(f.Path, op.Target);
                        if (File.Exists(dst)) item.Status = "exists";
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            File.Copy(f.Path, dst, false);
                            try
                            {
                                File.SetCreationTime(dst, fi.CreationTime);
                                File.SetLastWriteTime(dst, fi.LastWriteTime);
                                File.SetLastAccessTime(dst, fi.LastAccessTime);
                            }
                            catch { }
                            item.Copy = dst;
                            if (!DupActions.SameBytes(f.Path, dst)) { try { ForceDelete(dst); } catch { } item.Copy = null; item.Status = "verify_failed"; }
                            else if (move)
                            {
                                // the verified copy is the backup now: remove the original (read-only flag cleared first)
                                if ((fi.Attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(f.Path, fi.Attributes & ~FileAttributes.ReadOnly);
                                File.Delete(f.Path);
                                item.Status = "ok";
                            }
                            else item.Status = "ok";
                        }
                    }
                }
                catch (Exception ex) { item.Status = ex.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
                if (item.Status == "ok") doneBytes += f.Size;
                if (progress != null) progress(n + 1, todo.Count, doneBytes);
            }
            Save(op);
            var sb = new StringBuilder();
            sb.Append(op.Time.ToString("yyyy-MM-dd HH:mm:ss")).Append("\tARCHIVE-").Append(op.Mode.ToUpperInvariant()).Append('\t')
              .Append(op.Done).Append(" files, ").Append(Theme.Size(op.Bytes)).Append("\t-> ").Append(op.Target).Append("\r\n");
            foreach (var i in op.Items) sb.Append("\t\t").Append(i.Status).Append('\t').Append(i.Size).Append('\t').Append(i.Original).Append("\r\n");
            if (move) DeleteLog.WriteText(sb.ToString());
            History.Add("archive", op.Id, "mode", op.Mode, "files", History.N(op.Done), "bytes", History.N(op.Bytes),
                "skipped", History.N(op.Items.Count - op.Done), "target", op.Target);
            return op;
        }

        /// <summary>Undo: "move" puts the files back from the archive (and removes the archive copies),
        /// "copy" only removes the archive copies (the originals never went anywhere).</summary>
        public static int Undo(ArchOp op, List<string> failed)
        {
            int ok = 0;
            foreach (var i in op.Items)
            {
                if (i.Status != "ok" || i.Copy == null) continue;
                try
                {
                    if (op.Mode == "move")
                    {
                        if (File.Exists(i.Original)) { failed.Add(i.Original + " – " + Lang.T("du_undo_exists")); continue; }
                        if (!File.Exists(i.Copy)) { failed.Add(i.Original + " – " + Lang.T("ar_undo_gone")); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(i.Original));
                        if (string.Equals(Path.GetPathRoot(i.Copy), Path.GetPathRoot(i.Original), StringComparison.OrdinalIgnoreCase))
                            File.Move(i.Copy, i.Original);
                        else
                        {
                            var src = new FileInfo(i.Copy);
                            File.Copy(i.Copy, i.Original, false);
                            try { File.SetCreationTime(i.Original, src.CreationTime); File.SetLastWriteTime(i.Original, src.LastWriteTime); File.SetLastAccessTime(i.Original, src.LastAccessTime); } catch { }
                            if (!DupActions.SameBytes(i.Copy, i.Original)) { try { File.Delete(i.Original); } catch { } failed.Add(i.Original + " – verify"); continue; }
                            ForceDelete(i.Copy);
                        }
                    }
                    else if (File.Exists(i.Copy)) ForceDelete(i.Copy);
                    i.Status = "restored";
                    ok++;
                }
                catch (Exception ex) { failed.Add(i.Original + " – " + ex.Message); }
            }
            try { if (Directory.Exists(op.Target)) DeleteEmpty(op.Target); } catch { }
            op.Undone = true;
            Save(op);
            History.Add("archive", op.Id, "mode", "undo-" + op.Mode, "files", History.N(ok), "bytes", "0", "skipped", History.N(failed.Count), "target", op.Target);
            return ok;
        }

        /// <summary>Delete a copy ScanKet made itself; read-only copies of read-only originals are allowed too.</summary>
        static void ForceDelete(string path)
        {
            var a = File.GetAttributes(path);
            if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }

        static void DeleteEmpty(string dir)
        {
            foreach (var d in Directory.GetDirectories(dir)) DeleteEmpty(d);
            if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
        }

        static void Save(ArchOp op)
        {
            try
            {
                Directory.CreateDirectory(OpsDir);
                var sb = new StringBuilder();
                sb.Append("#op\t").Append(op.Id).Append('\t').Append(op.Mode).Append('\t').Append(op.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                  .Append('\t').Append(op.Undone ? "undone" : "").Append('\t').Append(op.Target).Append("\r\n");
                foreach (var i in op.Items) sb.Append(i.Status).Append('\t').Append(i.Size).Append('\t').Append(i.Original).Append('\t').Append(i.Copy ?? "").Append("\r\n");
                op.File = Path.Combine(OpsDir, op.Id + ".txt");
                File.WriteAllText(op.File, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<ArchOp> LoadOps()
        {
            var list = new List<ArchOp>();
            try
            {
                if (!Directory.Exists(OpsDir)) return list;
                foreach (var file in Directory.GetFiles(OpsDir, "*.txt"))
                {
                    var lines = File.ReadAllLines(file, Encoding.UTF8);
                    if (lines.Length == 0 || !lines[0].StartsWith("#op")) continue;
                    var h = lines[0].Split('\t');
                    var op = new ArchOp { Id = h[1], Mode = h[2], File = file, Undone = h.Length > 4 && h[4] == "undone", Target = h.Length > 5 ? h[5] : "" };
                    DateTime.TryParseExact(h[3], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out op.Time);
                    for (int k = 1; k < lines.Length; k++)
                    {
                        var p = lines[k].Split('\t');
                        if (p.Length < 4) continue;
                        long sz; long.TryParse(p[1], out sz);
                        op.Items.Add(new ArchItem { Status = p[0], Size = sz, Original = p[2], Copy = p[3].Length > 0 ? p[3] : null });
                    }
                    list.Add(op);
                }
            }
            catch { }
            list.Sort(delegate(ArchOp a, ArchOp b) { return b.Time.CompareTo(a.Time); });
            return list;
        }
    }
}
