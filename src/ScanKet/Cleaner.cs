// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ScanKet
{
    /// <summary>One group of junk files the user can tick (temporary files, a browser cache, ...).</summary>
    public class CleanTarget
    {
        public string Id, Group, Title, Desc;
        public bool Default, Admin, Recycle;
        public string Process;                     // running browser: skip it, its cache is in use
        public Func<List<string>> Roots;           // folders whose CONTENT may be removed (never the folder itself)
        public Func<List<string>> Single;          // single files (e.g. MEMORY.DMP)
        public string[] Patterns = { "*" };
        public bool Recurse = true;
        public int MinAgeHours;                    // keep files changed recently (they may still be in use)
        public bool OwnerCheck;                    // folder shared by all users: delete only files of the system / admins / current user
        // results of the last analysis
        public readonly List<KeyValuePair<string, long>> Files = new List<KeyValuePair<string, long>>();
        public readonly List<string> UsedRoots = new List<string>();
        public long Bytes, Count;
        public string Note;
    }

    /// <summary>A registry entry that points to something that no longer exists.</summary>
    public class RegIssue
    {
        public string Category, Hive, Key, Value, Path;   // Value == null: the whole key (App Paths entry)
        public string Display { get { return Hive + "\\" + Key + (Value != null ? "  →  " + (Value.Length == 0 ? "(default)" : Value) : ""); } }
    }

    /// <summary>
    /// Safe cleaner. Rules that protect the system:
    /// – only content of known cache / temp folders is removed, never the folders themselves, never anything outside them;
    /// – junctions and symbolic links are never followed – every item is opened first, its real location is checked
    ///   through the handle and it is deleted through that same handle, so a folder swapped for a link cannot redirect it;
    /// – in C:\Windows\Temp (writable by every user) only files of the system, administrators or the current user are removed;
    /// – read-only, system and recently changed temp files are kept, files in use are skipped;
    /// – cookies, passwords, history, sessions and bookmarks of browsers are never touched – only caches;
    /// – the registry part removes only references to files that are missing on a ready local fixed disk,
    ///   and every change is exported to a .reg backup first.
    /// </summary>
    public static class Cleaner
    {
        static string Env(Environment.SpecialFolder f) { try { return Environment.GetFolderPath(f); } catch { return ""; } }
        static string LocalApp { get { return Env(Environment.SpecialFolder.LocalApplicationData); } }
        static string RoamApp { get { return Env(Environment.SpecialFolder.ApplicationData); } }
        static string WinDir { get { return Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows"; } }
        static string ProgData { get { return Env(Environment.SpecialFolder.CommonApplicationData); } }
        static List<string> L(params string[] p) { return new List<string>(p); }

        public static List<CleanTarget> Targets()
        {
            var t = new List<CleanTarget>();
            t.Add(new CleanTarget { Id = "temp", Group = "c_g_win", Default = true, MinAgeHours = 24, Roots = delegate { return L(Path.GetTempPath()); } });
            t.Add(new CleanTarget { Id = "wintemp", Group = "c_g_win", Default = true, Admin = true, OwnerCheck = true, MinAgeHours = 24, Roots = delegate { return L(Path.Combine(WinDir, "Temp")); } });
            t.Add(new CleanTarget { Id = "recycle", Group = "c_g_win", Default = false, Recycle = true });
            t.Add(new CleanTarget
            {
                Id = "wer", Group = "c_g_win", Default = true,
                Roots = delegate
                {
                    return L(Path.Combine(LocalApp, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(LocalApp, @"Microsoft\Windows\WER\ReportQueue"),
                        Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportQueue"),
                        Path.Combine(ProgData, @"Microsoft\Windows\WER\Temp"));
                }
            });
            t.Add(new CleanTarget
            {
                Id = "dumps", Group = "c_g_win", Default = true, Patterns = new[] { "*.dmp", "*.mdmp", "*.hdmp" },
                Roots = delegate { return L(Path.Combine(LocalApp, "CrashDumps"), Path.Combine(WinDir, "Minidump"), Path.Combine(WinDir, "LiveKernelReports")); },
                Single = delegate { return L(Path.Combine(WinDir, "MEMORY.DMP")); }
            });
            t.Add(new CleanTarget
            {
                Id = "shader", Group = "c_g_win", Default = true,
                Roots = delegate
                {
                    return L(Path.Combine(LocalApp, "D3DSCache"), Path.Combine(LocalApp, @"NVIDIA\DXCache"), Path.Combine(LocalApp, @"NVIDIA\GLCache"),
                        Path.Combine(LocalApp, @"AMD\DxCache"), Path.Combine(LocalApp, @"AMD\DxcCache"), Path.Combine(LocalApp, @"AMD\GLCache"), Path.Combine(LocalApp, @"Intel\ShaderCache"));
                }
            });
            t.Add(new CleanTarget { Id = "inet", Group = "c_g_win", Default = true, Roots = delegate { return L(Path.Combine(LocalApp, @"Microsoft\Windows\INetCache"), Path.Combine(LocalApp, @"Microsoft\Windows\Temporary Internet Files")); } });
            t.Add(new CleanTarget { Id = "thumbs", Group = "c_g_win", Default = false, Recurse = false, Patterns = new[] { "thumbcache_*.db", "iconcache_*.db" }, Roots = delegate { return L(Path.Combine(LocalApp, @"Microsoft\Windows\Explorer")); } });
            t.Add(new CleanTarget { Id = "logs", Group = "c_g_win", Default = false, Admin = true, MinAgeHours = 24 * 7, Patterns = new[] { "*.log", "*.cab" }, Roots = delegate { return L(Path.Combine(WinDir, @"Logs\CBS"), Path.Combine(WinDir, @"Logs\DISM")); } });
            t.Add(new CleanTarget { Id = "recent", Group = "c_g_win", Default = false, Recurse = false, Patterns = new[] { "*.lnk" }, Roots = delegate { return L(Path.Combine(RoamApp, @"Microsoft\Windows\Recent")); } });

            Chromium(t, "chrome", "Google Chrome", "chrome", Path.Combine(LocalApp, @"Google\Chrome\User Data"));
            Chromium(t, "edge", "Microsoft Edge", "msedge", Path.Combine(LocalApp, @"Microsoft\Edge\User Data"));
            Chromium(t, "yandex", "Yandex Browser", "browser", Path.Combine(LocalApp, @"Yandex\YandexBrowser\User Data"));
            Chromium(t, "opera", "Opera", "opera", Path.Combine(LocalApp, @"Opera Software\Opera Stable"));
            Chromium(t, "operagx", "Opera GX", "opera", Path.Combine(LocalApp, @"Opera Software\Opera GX Stable"));
            Chromium(t, "brave", "Brave", "brave", Path.Combine(LocalApp, @"BraveSoftware\Brave-Browser\User Data"));
            Chromium(t, "vivaldi", "Vivaldi", "vivaldi", Path.Combine(LocalApp, @"Vivaldi\User Data"));
            string ff = Path.Combine(LocalApp, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff))
                t.Add(new CleanTarget
                {
                    Id = "firefox", Group = "c_g_browsers", Title = "Mozilla Firefox", Default = true, Process = "firefox",
                    Roots = delegate
                    {
                        var r = new List<string>();
                        foreach (var p in SafeDirs(ff))
                            foreach (var sub in new[] { "cache2", "startupCache", "thumbnails", "jumpListCache" }) r.Add(Path.Combine(p, sub));
                        return r;
                    }
                });

            foreach (var x in t)
            {
                if (x.Title == null) x.Title = Lang.T("c_" + x.Id);
                if (x.Desc == null) x.Desc = x.Group == "c_g_browsers" ? Lang.T("c_browser_d") : Lang.T("c_" + x.Id + "_d");
            }
            return t;
        }

        static void Chromium(List<CleanTarget> t, string id, string title, string process, string userData)
        {
            if (!Directory.Exists(userData)) return;
            t.Add(new CleanTarget
            {
                Id = id, Group = "c_g_browsers", Title = title, Default = true, Process = process,
                Roots = delegate
                {
                    var r = new List<string>();
                    var profiles = new List<string> { userData };   // Opera keeps the profile right in "Opera Stable"
                    foreach (var p in SafeDirs(userData))
                    {
                        string n = Path.GetFileName(p);
                        if (n == "Default" || n.StartsWith("Profile ") || n == "Guest Profile" || n == "System Profile") profiles.Add(p);
                    }
                    foreach (var p in profiles)
                        foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "ShaderCache", "GrShaderCache", "GraphiteDawnCache" })
                            r.Add(Path.Combine(p, sub));
                    return r;
                }
            });
        }

        static IEnumerable<string> SafeDirs(string dir)
        {
            string[] d;
            try { d = Directory.GetDirectories(dir); } catch { d = new string[0]; }
            foreach (var x in d)
            {
                try { if ((File.GetAttributes(x) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                yield return x;
            }
        }

        // ---------------- safety ----------------
        static readonly List<string> Protected = new List<string>();

        static bool SafeRoot(string root)
        {
            try
            {
                string full = Path.GetFullPath(root).TrimEnd('\\');
                if (full.Length <= 3) return false;   // a drive root
                if (Protected.Count == 0)
                    foreach (var p in new[] { WinDir, Environment.SystemDirectory, Env(Environment.SpecialFolder.ProgramFiles), Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                        Environment.GetEnvironmentVariable("USERPROFILE"), LocalApp, RoamApp, ProgData, Env(Environment.SpecialFolder.Desktop), Env(Environment.SpecialFolder.Personal) })
                        if (!string.IsNullOrEmpty(p)) Protected.Add(Path.GetFullPath(p).TrimEnd('\\'));
                foreach (var p in Protected) if (string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) return false;
                if (!Directory.Exists(full)) return false;
                if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }
            catch { return false; }
        }

        static bool Inside(string file, string root)
        {
            try
            {
                string f = Path.GetFullPath(file), r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                return f.StartsWith(r, StringComparison.OrdinalIgnoreCase) && f.Length > r.Length;
            }
            catch { return false; }
        }

        static bool Running(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            try { var p = System.Diagnostics.Process.GetProcessesByName(name); bool r = p.Length > 0; foreach (var x in p) x.Dispose(); return r; }
            catch { return false; }
        }

        // ---------------- analysis ----------------
        public static void Analyze(CleanTarget t, bool admin, Func<bool> cancel)
        {
            t.Files.Clear(); t.UsedRoots.Clear(); t.Bytes = 0; t.Count = 0; t.Note = null;
            if (t.Recycle)
            {
                long size, items;
                if (RecycleInfo(out size, out items)) { t.Bytes = size; t.Count = items; }
                return;
            }
            if (Running(t.Process)) { t.Note = Lang.T("c_close_browser"); return; }
            DateTime limit = DateTime.Now.AddHours(-t.MinAgeHours);
            if (t.Roots != null)
                foreach (var root in t.Roots())
                {
                    if (cancel()) return;
                    if (!SafeRoot(root)) continue;
                    t.UsedRoots.Add(Path.GetFullPath(root).TrimEnd('\\'));
                    Collect(t, root, root, limit, cancel, 0);
                }
            if (t.Single != null)
                foreach (var f in t.Single())
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.Exists) { t.Files.Add(new KeyValuePair<string, long>(fi.FullName, fi.Length)); t.Bytes += fi.Length; t.Count++; }
                    }
                    catch { }
            if (t.Admin && !admin && t.Count == 0) t.Note = Lang.T("c_need_admin");
        }

        static void Collect(CleanTarget t, string root, string dir, DateTime limit, Func<bool> cancel, int depth)
        {
            if (depth > 40 || cancel()) return;
            foreach (var pattern in t.Patterns)
            {
                string[] files;
                try { files = Directory.GetFiles(dir, pattern); } catch { files = new string[0]; }
                foreach (var f in files)
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        if ((fi.Attributes & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                        if (t.MinAgeHours > 0 && fi.LastWriteTime > limit) continue;
                        if (!Inside(fi.FullName, root)) continue;
                        t.Files.Add(new KeyValuePair<string, long>(fi.FullName, fi.Length));
                        t.Bytes += fi.Length; t.Count++;
                    }
                    catch { }
                }
            }
            if (!t.Recurse) return;
            foreach (var d in SafeDirs(dir)) Collect(t, root, d, limit, cancel, depth + 1);
        }

        /// <summary>Deletes what Analyze found. Returns freed bytes; 'skipped' counts files that were in use or protected.</summary>
        public static long Clean(CleanTarget t, Func<bool> cancel, out long deleted, out long skipped)
        {
            deleted = 0; skipped = 0;
            if (t.Recycle)
            {
                long size, items;
                RecycleInfo(out size, out items);
                if (items == 0) return 0;
                if (SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0) { deleted = items; return size; }
                skipped = items;
                return 0;
            }
            if (Running(t.Process)) { skipped = t.Count; return 0; }
            long freed = 0;
            // Resolve every root to its real location ONCE, through a handle. Later each file is checked against these.
            var roots = new List<string>();
            foreach (var r in t.UsedRoots) { string fr = RealRoot(r); if (fr != null) roots.Add(fr); }
            var singles = new List<string>();
            if (t.Single != null) foreach (var s in t.Single()) try { singles.Add(Path.GetFullPath(s)); } catch { }
            foreach (var kv in t.Files)
            {
                if (cancel()) break;
                bool listed = false;
                foreach (var r in t.UsedRoots) if (Inside(kv.Key, r)) { listed = true; break; }
                foreach (var s in singles) if (string.Equals(s, kv.Key, StringComparison.OrdinalIgnoreCase)) listed = true;
                if (!listed) { skipped++; continue; }
                long len;
                switch (SafeDelete(kv.Key, roots, singles, false, t.OwnerCheck, out len))
                {
                    case 1: freed += len; deleted++; break;
                    case -1: skipped++; break;
                    // 0: already gone
                }
            }
            // remove sub-folders that became empty (never the root itself)
            DateTime limit = DateTime.Now.AddHours(-Math.Max(1, t.MinAgeHours));
            if (t.Recurse)
                for (int i = 0; i < t.UsedRoots.Count; i++) RemoveEmpty(t.UsedRoots[i], t.UsedRoots[i], 0, limit, roots, t.OwnerCheck);
            return freed;
        }

        static void RemoveEmpty(string root, string dir, int depth, DateTime limit, List<string> realRoots, bool ownerCheck)
        {
            if (depth > 40) return;
            foreach (var d in SafeDirs(dir))
            {
                RemoveEmpty(root, d, depth + 1, limit, realRoots, ownerCheck);
                try
                {
                    // a folder created a moment ago may belong to a running program: keep it
                    long dummy;
                    if (Inside(d, root) && Directory.GetCreationTime(d) < limit && Directory.GetFileSystemEntries(d).Length == 0)
                        SafeDelete(d, realRoots, null, true, ownerCheck, out dummy);   // fails by itself if the folder is not empty
                }
                catch { }
            }
        }

        // ---------------- deletion that cannot be redirected ----------------
        // A path checked during the analysis may be changed before the deletion: someone may replace a folder on the way
        // with a junction / symbolic link (C:\Windows\Temp is writable by every user). An elevated cleaner would then
        // delete a file somewhere else. Therefore the object is OPENED first, its real location is read from the handle
        // (GetFinalPathNameByHandle) and checked, and the deletion is done through that same handle – whatever happens
        // to the path afterwards, only the checked object can be deleted.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, System.Text.StringBuilder buf, uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, int cls, ref FILE_DISPOSITION_INFO info, uint size);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern uint GetSecurityInfo(Microsoft.Win32.SafeHandles.SafeFileHandle h, int type, uint what, out IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl, out IntPtr sd);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        [StructLayout(LayoutKind.Sequential)]
        struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attributes, CreLow, CreHigh, AccLow, AccHigh, WriLow, WriHigh, VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct FILE_DISPOSITION_INFO { [MarshalAs(UnmanagedType.U1)] public bool DeleteFile; }

        const uint DELETE = 0x10000, READ_CONTROL = 0x20000, FILE_READ_ATTRIBUTES = 0x80;
        const uint OPEN_REPARSE_POINT = 0x00200000, BACKUP_SEMANTICS = 0x02000000;
        const uint ATTR_RO = 0x1, ATTR_SYS = 0x4, ATTR_DIR = 0x10, ATTR_REPARSE = 0x400;
        // GetFinalPathNameByHandle / SetFileInformationByHandle exist from Windows Vista on
        static readonly bool HandleApi = Environment.OSVersion.Version.Major >= 6;

        static string FinalPath(Microsoft.Win32.SafeHandles.SafeFileHandle h)
        {
            var sb = new System.Text.StringBuilder(1024);
            uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) return null;
            string p = sb.ToString();
            if (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) p = @"\\" + p.Substring(8);
            else if (p.StartsWith(@"\\?\")) p = p.Substring(4);
            return p.TrimEnd('\\');
        }

        /// <summary>Real location of a cleaning root (null = do not touch it).</summary>
        static string RealRoot(string root)
        {
            if (!HandleApi) return Path.GetFullPath(root).TrimEnd('\\');
            using (var h = CreateFileW(@"\\?\" + Path.GetFullPath(root).TrimEnd('\\'), FILE_READ_ATTRIBUTES, 7, IntPtr.Zero, 3, OPEN_REPARSE_POINT | BACKUP_SEMANTICS, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                BY_HANDLE_FILE_INFORMATION info;
                if (!GetFileInformationByHandle(h, out info) || (info.Attributes & ATTR_REPARSE) != 0 || (info.Attributes & ATTR_DIR) == 0) return null;
                return FinalPath(h);
            }
        }

        /// <summary>Owner is the system, a service, the administrators group or the current user (not some other account).</summary>
        static bool TrustedOwner(Microsoft.Win32.SafeHandles.SafeFileHandle h)
        {
            IntPtr owner, sd;
            if (GetSecurityInfo(h, 1, 1, out owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out sd) != 0) return false;
            try
            {
                var sid = new System.Security.Principal.SecurityIdentifier(owner);
                string v = sid.Value;
                if (v == "S-1-5-18" || v == "S-1-5-19" || v == "S-1-5-20" || v == "S-1-5-32-544" || v.StartsWith("S-1-5-80-")) return true;   // SYSTEM, services, Administrators, TrustedInstaller
                using (var me = System.Security.Principal.WindowsIdentity.GetCurrent()) return me.User != null && me.User.Equals(sid);
            }
            catch { return false; }
            finally { LocalFree(sd); }
        }

        /// <summary>Deletes one file (or empty folder) only if it really lies inside one of the real roots or is one of the
        /// expected single files. 1 = deleted, 0 = no longer exists, -1 = skipped (protected, in use, moved elsewhere ...).</summary>
        static int SafeDelete(string path, List<string> realRoots, List<string> singles, bool dir, bool ownerCheck, out long length)
        {
            length = 0;
            string full;
            try { full = Path.GetFullPath(path); } catch { return -1; }
            if (!HandleApi) return LegacyDelete(full, realRoots, singles, dir, out length);
            uint access = DELETE | FILE_READ_ATTRIBUTES | (ownerCheck ? READ_CONTROL : 0);
            uint flags = OPEN_REPARSE_POINT | (dir ? BACKUP_SEMANTICS : 0);
            using (var h = CreateFileW(@"\\?\" + full, access, 7, IntPtr.Zero, 3, flags, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    int e = Marshal.GetLastWin32Error();
                    return e == 2 || e == 3 ? 0 : -1;
                }
                BY_HANDLE_FILE_INFORMATION info;
                if (!GetFileInformationByHandle(h, out info)) return -1;
                if ((info.Attributes & (ATTR_RO | ATTR_SYS | ATTR_REPARSE)) != 0) return -1;
                if (((info.Attributes & ATTR_DIR) != 0) != dir) return -1;
                if (!dir && info.Links > 1) return -1;   // hard link to some other file: leave it alone
                string real = FinalPath(h);
                if (real == null) return -1;
                bool ok = false;
                foreach (var r in realRoots)
                    if (real.Length > r.Length + 1 && real.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
                if (!ok && singles != null)
                    foreach (var s in singles) if (string.Equals(real, s, StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
                if (!ok) return -1;
                if (ownerCheck && !TrustedOwner(h)) return -1;
                var del = new FILE_DISPOSITION_INFO { DeleteFile = true };
                if (!SetFileInformationByHandle(h, 4, ref del, 1)) return -1;   // FileDispositionInfo: removed when the handle closes
                length = ((long)info.SizeHigh << 32) | info.SizeLow;
                return 1;
            }
        }

        /// <summary>Windows XP has no handle-based path check: re-check every folder between the root and the item for
        /// junctions right before deleting (a much smaller window than between analysis and cleaning).</summary>
        static int LegacyDelete(string full, List<string> realRoots, List<string> singles, bool dir, out long length)
        {
            length = 0;
            try
            {
                string root = null;
                foreach (var r in realRoots) if (full.Length > r.Length + 1 && full.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) root = r;
                bool single = false;
                if (singles != null) foreach (var s in singles) if (string.Equals(full, s, StringComparison.OrdinalIgnoreCase)) single = true;
                if (root == null && !single) return -1;
                if (root != null)
                    for (string p = Path.GetDirectoryName(full); p != null && p.Length > root.Length; p = Path.GetDirectoryName(p))
                        if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return -1;
                var a = File.GetAttributes(full);
                if ((a & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) return -1;
                if (((a & FileAttributes.Directory) != 0) != dir) return -1;
                if (dir) { Directory.Delete(full, false); return 1; }
                length = new FileInfo(full).Length;
                File.Delete(full);
                return 1;
            }
            catch (FileNotFoundException) { return 0; }
            catch (DirectoryNotFoundException) { return 0; }
            catch { return -1; }
        }

        // ---------------- recycle bin ----------------
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct RB32 { public int cbSize; public long Size, Items; }
        [StructLayout(LayoutKind.Sequential, Pack = 8)] struct RB64 { public int cbSize; public long Size, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int Query32(string root, ref RB32 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int Query64(string root, ref RB64 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        static bool RecycleInfo(out long size, out long items)
        {
            size = items = 0;
            try
            {
                if (IntPtr.Size == 8)
                {
                    var i = new RB64 { cbSize = Marshal.SizeOf(typeof(RB64)) };
                    if (Query64(null, ref i) != 0) return false;
                    size = i.Size; items = i.Items;
                }
                else
                {
                    var i = new RB32 { cbSize = Marshal.SizeOf(typeof(RB32)) };
                    if (Query32(null, ref i) != 0) return false;
                    size = i.Size; items = i.Items;
                }
                return true;
            }
            catch { return false; }
        }

        // ---------------- registry ----------------
        public static readonly string[] RegCategories = { "r_mui", "r_run", "r_apppaths", "r_shared", "r_help" };

        public static List<RegIssue> ScanRegistry(ICollection<string> categories, bool admin)
        {
            var res = new List<RegIssue>();
            if (categories.Contains("r_mui"))
            {
                ScanValueNames(res, "r_mui", Registry.CurrentUser, "HKCU", @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", MuiPath);
                ScanValueNames(res, "r_mui", Registry.CurrentUser, "HKCU", @"Software\Microsoft\Windows\ShellNoRoam\MUICache", MuiPath);   // Windows XP
            }
            if (categories.Contains("r_run"))
            {
                ScanValueData(res, "r_run", Registry.CurrentUser, "HKCU", @"Software\Microsoft\Windows\CurrentVersion\Run");
                if (admin) ScanValueData(res, "r_run", Registry.LocalMachine, "HKLM", @"Software\Microsoft\Windows\CurrentVersion\Run");
            }
            if (categories.Contains("r_apppaths"))
            {
                ScanAppPaths(res, Registry.CurrentUser, "HKCU");
                if (admin) ScanAppPaths(res, Registry.LocalMachine, "HKLM");
            }
            if (categories.Contains("r_shared") && admin)
                ScanValueNames(res, "r_shared", Registry.LocalMachine, "HKLM", @"Software\Microsoft\Windows\CurrentVersion\SharedDLLs", delegate(string n) { return n; });
            if (categories.Contains("r_help") && admin)
                foreach (var key in new[] { @"Software\Microsoft\Windows\Help", @"Software\Microsoft\Windows\HTML Help" })
                    try
                    {
                        using (var k = Registry.LocalMachine.OpenSubKey(key))
                        {
                            if (k == null) continue;
                            foreach (var n in k.GetValueNames())
                            {
                                string dir = k.GetValue(n) as string;
                                if (string.IsNullOrEmpty(n) || string.IsNullOrEmpty(dir)) continue;
                                string p;
                                if (Missing(Path.Combine(dir, n), true, out p)) res.Add(new RegIssue { Category = "r_help", Hive = "HKLM", Key = key, Value = n, Path = p });
                            }
                        }
                    }
                    catch { }
            return res;
        }

        static string MuiPath(string name)
        {
            if (name.StartsWith("@") || name.Equals("LangID", StringComparison.OrdinalIgnoreCase)) return null;
            foreach (var suf in new[] { ".FriendlyAppName", ".ApplicationCompany" })
                if (name.EndsWith(suf, StringComparison.OrdinalIgnoreCase)) return name.Substring(0, name.Length - suf.Length);
            return name;
        }

        static void ScanValueNames(List<RegIssue> res, string cat, RegistryKey hive, string hiveName, string key, Func<string, string> pathOf)
        {
            try
            {
                using (var k = hive.OpenSubKey(key))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                    {
                        string raw = string.IsNullOrEmpty(n) ? null : pathOf(n);
                        string p;
                        if (raw != null && Missing(raw, true, out p)) res.Add(new RegIssue { Category = cat, Hive = hiveName, Key = key, Value = n, Path = p });
                    }
                }
            }
            catch { }
        }

        static void ScanValueData(List<RegIssue> res, string cat, RegistryKey hive, string hiveName, string key)
        {
            try
            {
                using (var k = hive.OpenSubKey(key))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                    {
                        string cmd = k.GetValue(n) as string, p;
                        if (string.IsNullOrEmpty(n) || string.IsNullOrEmpty(cmd)) continue;
                        if (Missing(cmd, false, out p)) res.Add(new RegIssue { Category = cat, Hive = hiveName, Key = key, Value = n, Path = p });
                    }
                }
            }
            catch { }
        }

        static void ScanAppPaths(List<RegIssue> res, RegistryKey hive, string hiveName)
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\App Paths";
            try
            {
                using (var k = hive.OpenSubKey(key))
                {
                    if (k == null) return;
                    foreach (var sub in k.GetSubKeyNames())
                        using (var s = k.OpenSubKey(sub))
                        {
                            string v = s == null ? null : s.GetValue("") as string, p;
                            if (!string.IsNullOrEmpty(v) && Missing(v, false, out p)) res.Add(new RegIssue { Category = "r_apppaths", Hive = hiveName, Key = key + "\\" + sub, Value = null, Path = p });
                        }
                }
            }
            catch { }
        }

        /// <summary>True only when we are sure: an absolute path on a ready, local fixed disk that has no such file or folder.</summary>
        static bool Missing(string raw, bool whole, out string path)
        {
            path = null;
            try
            {
                string s = Environment.ExpandEnvironmentVariables(raw.Trim());
                if (s.StartsWith("\""))
                {
                    int q = s.IndexOf('"', 1);
                    if (q < 0) return false;
                    s = s.Substring(1, q - 1);
                }
                else if (!whole)
                {
                    int i = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    if (i < 0) return false;
                    s = s.Substring(0, i + 4);
                }
                s = s.Trim();
                if (s.Length < 4 || s[1] != ':' || s[2] != '\\' || !char.IsLetter(s[0])) return false;
                if (s.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || s.IndexOfAny(new[] { '*', '?' }) >= 0) return false;
                var di = new DriveInfo(s.Substring(0, 1));
                if (di.DriveType != DriveType.Fixed || !di.IsReady) return false;
                if (File.Exists(s) || Directory.Exists(s)) return false;
                // a 32-bit view of System32 would hide 64-bit files: check the real folder too
                string sys32 = Path.Combine(WinDir, "System32");
                if (s.StartsWith(sys32, StringComparison.OrdinalIgnoreCase))
                {
                    string alt = Path.Combine(WinDir, "Sysnative") + s.Substring(sys32.Length);
                    if (File.Exists(alt)) return false;
                }
                path = s;
                return true;
            }
            catch { return false; }
        }

        /// <summary>Exports every key that will be changed into .reg files, then removes the listed entries.</summary>
        public static int FixRegistry(List<RegIssue> issues, out string backupDir, out string error)
        {
            error = null;
            backupDir = Path.Combine(Path.Combine(Env(Environment.SpecialFolder.Personal), "ScanKet Backup"), "Registry " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            try { Directory.CreateDirectory(backupDir); }
            catch (Exception ex) { error = ex.Message; return 0; }
            var exported = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            int n = 0, fixedCount = 0;
            foreach (var i in issues)
            {
                string full = i.Hive + "\\" + i.Key;
                bool ok;
                if (!exported.TryGetValue(full, out ok))
                {
                    string o;
                    string file = Path.Combine(backupDir, (++n).ToString("000") + ".reg");
                    ok = Shell.Run(Shell.Sys("reg.exe"), "export \"" + full + "\" \"" + file + "\" /y", 60000, out o) == 0 && File.Exists(file);
                    exported[full] = ok;
                    if (!ok && error == null) error = Lang.T("c_backup_fail") + ": " + full;
                }
                if (!ok) continue;   // no backup – no change
                try
                {
                    var hive = i.Hive == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
                    if (i.Value == null)
                    {
                        hive.DeleteSubKeyTree(i.Key);
                        fixedCount++;
                    }
                    else
                        using (var k = hive.OpenSubKey(i.Key, true))
                            if (k != null) { k.DeleteValue(i.Value, false); fixedCount++; }
                }
                catch (Exception ex) { if (error == null) error = ex.Message; }
            }
            return fixedCount;
        }
    }
}
