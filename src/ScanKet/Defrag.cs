// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ScanKet
{
    public class FragFile
    {
        public string Path;
        public long Size, Clusters;
        public int Fragments;
        public bool Done, Failed;
        /// <summary>{lcn, length, vcn}</summary>
        public List<long[]> Extents;
    }

    /// <summary>
    /// File-level defragmenter for NTFS hard disks. Data is moved only through FSCTL_MOVE_FILE -
    /// the documented Windows defragmentation API where the file system itself copies the clusters and
    /// switches the file over atomically, so a power loss or a stop never leaves a file half-written.
    /// Never used for SSD, USB, memory cards, floppy or optical drives.
    /// </summary>
    public class DefragEngine
    {
        const uint GENERIC_READ = 0x80000000, SHARE_ALL = 7, OPEN_EXISTING = 3;
        const uint FILE_READ_ATTRIBUTES = 0x80, SYNCHRONIZE = 0x100000;
        const uint FLAG_BACKUP = 0x02000000, FLAG_OPEN_REPARSE = 0x00200000;
        const uint FSCTL_GET_VOLUME_BITMAP = 0x0009006F, FSCTL_GET_RETRIEVAL_POINTERS = 0x00090073;
        const uint FSCTL_MOVE_FILE = 0x00090074, FSCTL_GET_NTFS_VOLUME_DATA = 0x00090064;
        const int ERROR_MORE_DATA = 234, ERROR_HANDLE_EOF = 38;
        public const int Cells = 16384;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileW(string name, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]   // FILETIME is 4-byte aligned
        struct WIN32_FIND_DATA
        {
            public uint Attr; public long Created, Accessed, Written; public uint SizeHigh, SizeLow, R0, R1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
        }

        public readonly string Root, Filter;
        public volatile bool Cancel;
        public volatile int Phase;               // 0 idle, 1 map, 2 files, 3 defrag, 4 done
        public volatile string Current = "";
        public string Error;                      // "admin", "fs", or a message
        public long TotalClusters, FreeClusters, BytesPerCluster = 4096;
        public long Files, FragFiles, Fragments, FragBytes, Moved, Failed, ToMove;
        public readonly float[] Used = new float[Cells];
        /// <summary>0 nothing, 1 fragmented, 2 defragmented, 3 MFT, 4 working</summary>
        public readonly byte[] Mark = new byte[Cells];
        public readonly List<FragFile> Fragmented = new List<FragFile>();

        byte[] bitmap;
        long mftStart = -1, mftEnd = -1, zoneStart = -1, zoneEnd = -1;
        SafeFileHandle vol;

        public DefragEngine(string root, string filter)
        {
            Root = root.TrimEnd('\\') + "\\";
            Filter = string.IsNullOrEmpty(filter) ? null : filter.TrimEnd('\\');
        }

        public double FragPercent
        {
            get
            {
                long used = (TotalClusters - FreeClusters) * BytesPerCluster;
                return used > 0 ? Math.Min(100.0, 100.0 * FragBytes / used) : 0;
            }
        }

        public void Close() { if (vol != null) vol.Dispose(); vol = null; }

        // ---------------- analysis ----------------
        public bool Analyze()
        {
            Phase = 1;
            if (!OpenVolume()) { Phase = 4; return false; }
            if (!ReadBitmap()) { Phase = 4; return false; }
            Phase = 2;
            Walk(Filter ?? Root.TrimEnd('\\'));
            lock (Fragmented) Fragmented.Sort(delegate(FragFile a, FragFile b) { int c = b.Fragments.CompareTo(a.Fragments); return c != 0 ? c : b.Size.CompareTo(a.Size); });
            Phase = 4;
            return true;
        }

        bool OpenVolume()
        {
            if (vol != null) return true;
            vol = CreateFile("\\\\.\\" + Root.TrimEnd('\\'), GENERIC_READ, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (vol.IsInvalid)
            {
                Error = Marshal.GetLastWin32Error() == 5 ? "admin" : new System.ComponentModel.Win32Exception().Message;
                vol = null;
                return false;
            }
            var nd = new byte[128];
            int ret;
            if (!DeviceIoControl(vol, FSCTL_GET_NTFS_VOLUME_DATA, null, 0, nd, nd.Length, out ret, IntPtr.Zero))
            {
                Error = "fs";   // not NTFS
                return false;
            }
            BytesPerCluster = BitConverter.ToUInt32(nd, 44);
            mftStart = BitConverter.ToInt64(nd, 64);
            long mftBytes = BitConverter.ToInt64(nd, 56);
            mftEnd = mftStart + (mftBytes + BytesPerCluster - 1) / BytesPerCluster;
            zoneStart = BitConverter.ToInt64(nd, 80);
            zoneEnd = BitConverter.ToInt64(nd, 88);
            return true;
        }

        bool ReadBitmap()
        {
            var inb = new byte[8];
            var outb = new byte[16 + (1 << 20)];
            long start = 0;
            bitmap = null;
            while (!Cancel)
            {
                BitConverter.GetBytes(start).CopyTo(inb, 0);
                int ret;
                bool ok = DeviceIoControl(vol, FSCTL_GET_VOLUME_BITMAP, inb, 8, outb, outb.Length, out ret, IntPtr.Zero);
                int err = ok ? 0 : Marshal.GetLastWin32Error();
                if (!ok && err != ERROR_MORE_DATA) { Error = new System.ComponentModel.Win32Exception(err).Message; return false; }
                long sLcn = BitConverter.ToInt64(outb, 0), bits = BitConverter.ToInt64(outb, 8);
                if (bitmap == null)
                {
                    TotalClusters = sLcn + bits;
                    bitmap = new byte[(TotalClusters + 7) / 8];
                }
                int bytes = (int)Math.Min(ret - 16, (bits + 7) / 8);
                if (bytes <= 0) break;
                Buffer.BlockCopy(outb, 16, bitmap, (int)(sLcn / 8), (int)Math.Min(bytes, bitmap.Length - sLcn / 8));
                start = sLcn + (long)bytes * 8;
                if (ok || start >= TotalClusters) break;
            }
            if (bitmap == null) return false;
            long used = 0;
            for (int i = 0; i < bitmap.Length; i++) used += Pop[bitmap[i]];
            FreeClusters = Math.Max(0, TotalClusters - used);
            RecalcCells(0, TotalClusters);
            if (mftStart >= 0) MarkRange(mftStart, mftEnd - mftStart, 3);
            return true;
        }

        static readonly byte[] Pop = MakePop();
        static byte[] MakePop() { var p = new byte[256]; for (int i = 0; i < 256; i++) { int c = 0, v = i; while (v != 0) { c += v & 1; v >>= 1; } p[i] = (byte)c; } return p; }

        long PerCell { get { return Math.Max(1, (TotalClusters + Cells - 1) / Cells); } }

        void RecalcCells(long lcn, long len)
        {
            if (bitmap == null || TotalClusters == 0) return;
            long pc = PerCell;
            int c0 = (int)Math.Min(Cells - 1, lcn / pc), c1 = (int)Math.Min(Cells - 1, (lcn + Math.Max(1, len) - 1) / pc);
            for (int c = c0; c <= c1; c++)
            {
                long a = c * pc, b = Math.Min(TotalClusters, a + pc), n = 0;
                if (a >= b) { Used[c] = 0; continue; }
                long i = a;
                while (i < b && (i & 7) != 0) { if (Bit(i)) n++; i++; }
                while (i + 8 <= b) { n += Pop[bitmap[i >> 3]]; i += 8; }
                while (i < b) { if (Bit(i)) n++; i++; }
                Used[c] = (float)n / (b - a);
            }
        }

        void MarkRange(long lcn, long len, byte m)
        {
            if (TotalClusters == 0 || len <= 0) return;
            long pc = PerCell;
            int c0 = (int)Math.Min(Cells - 1, lcn / pc), c1 = (int)Math.Min(Cells - 1, (lcn + len - 1) / pc);
            for (int c = c0; c <= c1; c++)
                if (Mark[c] != 3 || m == 3) Mark[c] = m;
        }

        bool Bit(long i) { return (bitmap[i >> 3] & (1 << (int)(i & 7))) != 0; }
        void SetBits(long lcn, long len, bool v)
        {
            for (long i = lcn; i < lcn + len && i < TotalClusters; i++)
            {
                if (v) bitmap[i >> 3] |= (byte)(1 << (int)(i & 7));
                else bitmap[i >> 3] &= (byte)~(1 << (int)(i & 7));
            }
        }

        static string Long(string p) { return p.StartsWith("\\\\") ? p : "\\\\?\\" + p; }

        void Walk(string top)
        {
            var stack = new Stack<string>();
            if (File.Exists(top)) { Inspect(top, -1); return; }
            stack.Push(top);
            while (stack.Count > 0 && !Cancel)
            {
                string dir = stack.Pop();
                WIN32_FIND_DATA fd;
                IntPtr h = FindFirstFileW(Long(dir) + "\\*", out fd);
                if (h == new IntPtr(-1)) continue;
                try
                {
                    do
                    {
                        if (fd.Name == "." || fd.Name == "..") continue;
                        string p = dir + "\\" + fd.Name;
                        if ((fd.Attr & 0x10) != 0)
                        {
                            if ((fd.Attr & 0x400) == 0) stack.Push(p);   // never follow junctions / symlinks
                        }
                        else if ((fd.Attr & 0x400) == 0)
                            Inspect(p, ((long)fd.SizeHigh << 32) | fd.SizeLow);
                    } while (!Cancel && FindNextFileW(h, out fd));
                }
                finally { FindClose(h); }
            }
        }

        void Inspect(string path, long size)
        {
            Files++;
            if ((Files & 127) == 0) Current = path;
            using (var h = CreateFile(Long(path), FILE_READ_ATTRIBUTES | SYNCHRONIZE, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FLAG_BACKUP | FLAG_OPEN_REPARSE, IntPtr.Zero))
            {
                if (h.IsInvalid) return;
                bool virt;
                var ext = GetExtents(h, out virt);
                if (ext == null || ext.Count < 2 || virt) return;   // resident, contiguous, sparse or compressed: leave alone
                int frags = CountFragments(ext);
                if (frags < 2) return;
                long clusters = 0;
                foreach (var e in ext) clusters += e[1];
                if (size < 0) size = clusters * BytesPerCluster;
                var f = new FragFile { Path = path, Size = size, Clusters = clusters, Fragments = frags, Extents = ext };
                lock (Fragmented) Fragmented.Add(f);
                FragFiles++;
                Fragments += frags;
                FragBytes += size;
                foreach (var e in ext) MarkRange(e[0], e[1], 1);
            }
        }

        static int CountFragments(List<long[]> ext)
        {
            int n = 0;
            long next = -1;
            foreach (var e in ext) { if (e[0] != next) n++; next = e[0] + e[1]; }
            return n;
        }

        static List<long[]> GetExtents(SafeFileHandle h, out bool virt)
        {
            virt = false;
            var res = new List<long[]>();
            var inb = new byte[8];
            var outb = new byte[16 + 16 * 512];
            long vcn = 0;
            for (int guard = 0; guard < 100000; guard++)
            {
                BitConverter.GetBytes(vcn).CopyTo(inb, 0);
                int ret;
                bool ok = DeviceIoControl(h, FSCTL_GET_RETRIEVAL_POINTERS, inb, 8, outb, outb.Length, out ret, IntPtr.Zero);
                int err = ok ? 0 : Marshal.GetLastWin32Error();
                if (!ok && err != ERROR_MORE_DATA) return err == ERROR_HANDLE_EOF ? res : null;
                int cnt = BitConverter.ToInt32(outb, 0);
                long prev = BitConverter.ToInt64(outb, 8);
                for (int i = 0; i < cnt; i++)
                {
                    long next = BitConverter.ToInt64(outb, 16 + i * 16), lcn = BitConverter.ToInt64(outb, 24 + i * 16);
                    if (lcn < 0) virt = true; else res.Add(new[] { lcn, next - prev, prev });
                    prev = next;
                }
                vcn = prev;
                if (ok || cnt == 0) break;
            }
            return res;
        }

        // ---------------- defragmentation ----------------
        List<long[]> runs;

        void BuildRuns()
        {
            runs = new List<long[]>();
            long i = 0, minRun = 16;
            while (i < TotalClusters)
            {
                if ((i & 7) == 0 && i + 8 <= TotalClusters && bitmap[i >> 3] == 0xFF) { i += 8; continue; }
                if (Bit(i)) { i++; continue; }
                long s = i;
                while (i < TotalClusters)
                {
                    if ((i & 7) == 0 && i + 8 <= TotalClusters && bitmap[i >> 3] == 0) { i += 8; continue; }
                    if (Bit(i)) break;
                    i++;
                }
                AddRun(s, Math.Min(i, TotalClusters) - s, minRun);
            }
        }

        void AddRun(long s, long len, long min)
        {
            // keep the MFT and its reserved zone free for NTFS itself
            foreach (var z in new[] { new[] { mftStart, mftEnd }, new[] { zoneStart, zoneEnd } })
            {
                if (z[0] < 0 || z[1] <= z[0]) continue;
                if (s < z[1] && s + len > z[0])
                {
                    if (s < z[0]) AddRun(s, z[0] - s, min);
                    if (s + len > z[1]) AddRun(z[1], s + len - z[1], min);
                    return;
                }
            }
            if (len >= min) runs.Add(new[] { s, len });
        }

        long TakeRun(long clusters)
        {
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i][1] < clusters) continue;
                long at = runs[i][0];
                runs[i][0] += clusters; runs[i][1] -= clusters;
                if (runs[i][1] < 16) runs.RemoveAt(i);
                return at;
            }
            return -1;
        }

        /// <summary>Moves each listed file into one contiguous free area. Returns false if the volume could not be opened.</summary>
        public bool Defragment(List<FragFile> files)
        {
            Phase = 3;
            Moved = Failed = 0;
            ToMove = files.Count;
            if (!OpenVolume() || bitmap == null) { Phase = 4; return false; }
            BuildRuns();
            foreach (var f in files)
            {
                if (Cancel) break;
                if (f.Done) { Moved++; continue; }
                Current = f.Path;
                bool ok = false;
                for (int attempt = 0; attempt < 3 && !ok && !Cancel; attempt++)
                {
                    long target = TakeRun(f.Clusters);
                    if (target < 0) break;   // no contiguous gap big enough
                    MarkRange(target, f.Clusters, 4);
                    ok = MoveFile(f, target);
                    MarkRange(target, f.Clusters, ok ? (byte)2 : (byte)0);
                    if (!ok) { RecalcCells(target, f.Clusters); continue; }
                }
                if (ok) Moved++; else { Failed++; f.Failed = true; }
            }
            Phase = 4;
            return true;
        }

        bool MoveFile(FragFile f, long target)
        {
            using (var h = CreateFile(Long(f.Path), FILE_READ_ATTRIBUTES | SYNCHRONIZE, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FLAG_BACKUP | FLAG_OPEN_REPARSE, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                bool virt;
                var ext = GetExtents(h, out virt);
                if (ext == null || virt) return false;
                long clusters = 0;
                foreach (var e in ext) clusters += e[1];
                if (clusters != f.Clusters) return false;   // file changed since analysis: skip it
                var buf = new byte[32];
                BitConverter.GetBytes(h.DangerousGetHandle().ToInt64()).CopyTo(buf, 0);
                if (IntPtr.Size == 4) Array.Clear(buf, 4, 4);
                foreach (var e in ext)
                {
                    long done = 0;
                    while (done < e[1])
                    {
                        if (Cancel) return false;
                        long n = Math.Min(e[1] - done, 16384);   // small steps keep Stop responsive
                        long vcn = e[2] + done;
                        BitConverter.GetBytes(vcn).CopyTo(buf, 8);
                        BitConverter.GetBytes(target + vcn).CopyTo(buf, 16);
                        BitConverter.GetBytes((uint)n).CopyTo(buf, 24);
                        int ret;
                        if (!DeviceIoControl(vol, FSCTL_MOVE_FILE, buf, buf.Length, null, 0, out ret, IntPtr.Zero)) return false;
                        done += n;
                    }
                }
                var after = GetExtents(h, out virt);
                if (after == null || CountFragments(after) > 1) return false;
                // update the in-memory map: old clusters are free, the new run is taken
                foreach (var e in ext) { SetBits(e[0], e[1], false); MarkRange(e[0], e[1], 0); RecalcCells(e[0], e[1]); }
                foreach (var e in after) { SetBits(e[0], e[1], true); RecalcCells(e[0], e[1]); }
                f.Extents = after;
                f.Fragments = 1;
                f.Done = true;
                FragBytes = Math.Max(0, FragBytes - f.Size);
                return true;
            }
        }
    }
}
