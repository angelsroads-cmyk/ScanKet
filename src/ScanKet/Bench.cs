// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScanKet
{
    /// <summary>One benchmark pattern, e.g. SEQ1M Q8T1 or RND4K Q32T1.</summary>
    public class BenchTest
    {
        public bool Seq;
        public int Block, Queue, Threads;
        public BenchTest(bool seq, int block, int queue, int threads) { Seq = seq; Block = block; Queue = queue; Threads = threads; }
        public string Label
        {
            get
            {
                string b = Block >= 1048576 ? (Block / 1048576) + "M" : (Block / 1024) + "K";
                return (Seq ? "SEQ" : "RND") + b + " Q" + Queue + "T" + Threads;
            }
        }
    }

    public class BenchResult
    {
        public double MBps, Iops, LatUs;     // MB = 1 000 000 bytes, as in other benchmarks
        public long Bytes, Ios;
        public double Seconds;
    }

    /// <summary>Direct (uncached) disk I/O benchmark: overlapped I/O, FILE_FLAG_NO_BUFFERING, real queue depth and threads.
    /// Works on Windows XP and later, no administrator rights needed (it uses a temporary file).</summary>
    public static class DiskBench
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, int n, IntPtr read, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, IntPtr buf, int n, IntPtr written, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetOverlappedResult(IntPtr h, IntPtr ovl, out uint n, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool initial, IntPtr name);
        [DllImport("kernel32.dll")] static extern bool ResetEvent(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForMultipleObjects(uint n, IntPtr[] handles, bool all, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool CancelIo(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);

        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint SHARE_ALL = 7, OPEN_EXISTING = 3;
        const uint FLAG_OVERLAPPED = 0x40000000, FLAG_NO_BUFFERING = 0x20000000, FLAG_WRITE_THROUGH = 0x80000000, FLAG_SEQUENTIAL = 0x08000000;
        const int ERROR_IO_PENDING = 997;
        static readonly IntPtr INVALID = new IntPtr(-1);
        static readonly int OvlSize = IntPtr.Size == 8 ? 32 : 20;
        static readonly int OvlOffset = 2 * IntPtr.Size, OvlEvent = 2 * IntPtr.Size + 8;

        public static readonly BenchTest[] Default = {
            new BenchTest(true, 1048576, 8, 1), new BenchTest(true, 1048576, 1, 1),
            new BenchTest(false, 4096, 32, 1), new BenchTest(false, 4096, 1, 1) };
        public static readonly BenchTest[] Nvme = {
            new BenchTest(true, 1048576, 8, 1), new BenchTest(true, 131072, 32, 1),
            new BenchTest(false, 4096, 32, 16), new BenchTest(false, 4096, 1, 1) };
        public static readonly BenchTest[] Peak = { new BenchTest(true, 1048576, 8, 1), new BenchTest(false, 4096, 32, 16) };
        public static readonly BenchTest[] Real = { new BenchTest(true, 1048576, 1, 1), new BenchTest(false, 4096, 1, 1) };

        /// <summary>Runs one pattern on an existing file for the given time. size is the part of the file used.</summary>
        public static BenchResult Run(string file, long size, bool write, BenchTest t, double seconds, Func<bool> cancel)
        {
            int n = Math.Max(1, t.Threads);
            var bytes = new long[n]; var ios = new long[n]; var lat = new long[n]; var secs = new double[n];
            var errors = new Exception[n];
            var threads = new Thread[n];
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                threads[i] = new Thread(delegate()
                {
                    try { Worker(file, size, write, t, seconds, idx, n, cancel, out bytes[idx], out ios[idx], out lat[idx], out secs[idx]); }
                    catch (Exception ex) { errors[idx] = ex; }
                });
                threads[i].IsBackground = true;
                threads[i].Start();
            }
            foreach (var th in threads) th.Join();
            foreach (var e in errors) if (e != null) throw e;
            var r = new BenchResult();
            long latSum = 0;
            for (int i = 0; i < n; i++) { r.Bytes += bytes[i]; r.Ios += ios[i]; latSum += lat[i]; r.Seconds = Math.Max(r.Seconds, secs[i]); }
            if (r.Seconds > 0)
            {
                r.MBps = r.Bytes / 1e6 / r.Seconds;
                r.Iops = r.Ios / r.Seconds;
            }
            if (r.Ios > 0) r.LatUs = latSum / (double)r.Ios / Stopwatch.Frequency * 1e6;
            return r;
        }

        static void Worker(string file, long size, bool write, BenchTest t, double seconds, int index, int threads, Func<bool> cancel,
            out long bytes, out long ios, out long latency, out double elapsed)
        {
            bytes = 0; ios = 0; latency = 0; elapsed = 0;
            uint flags = FLAG_OVERLAPPED | FLAG_NO_BUFFERING | (write ? FLAG_WRITE_THROUGH : 0) | (t.Seq ? FLAG_SEQUENTIAL : 0);
            IntPtr h = CreateFileW(file, GENERIC_READ | (write ? GENERIC_WRITE : 0), SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, flags, IntPtr.Zero);
            if (h == INVALID) throw new Win32Exception(Marshal.GetLastWin32Error());
            int q = Math.Max(1, Math.Min(64, t.Queue));
            var bufs = new IntPtr[q]; var ovls = new IntPtr[q]; var events = new IntPtr[q]; var started = new long[q];
            long blocks = Math.Max(1, size / t.Block);
            long seqPos = blocks * index / threads;
            var rnd = new Random(Environment.TickCount ^ (index * 7919) ^ t.Block);
            try
            {
                byte[] fill = null;
                if (write) { fill = new byte[t.Block]; new Random(index + 17).NextBytes(fill); }
                for (int i = 0; i < q; i++)
                {
                    bufs[i] = VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)t.Block, 0x3000, 0x04);
                    if (bufs[i] == IntPtr.Zero) throw new OutOfMemoryException();
                    if (write) Marshal.Copy(fill, 0, bufs[i], t.Block);
                    ovls[i] = Marshal.AllocHGlobal(OvlSize);
                    for (int k = 0; k < OvlSize; k++) Marshal.WriteByte(ovls[i], k, 0);
                    events[i] = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
                    Marshal.WriteIntPtr(ovls[i], OvlEvent, events[i]);
                }
                var sw = Stopwatch.StartNew();
                long end = (long)(seconds * Stopwatch.Frequency);
                Action<int> issue = delegate(int i)
                {
                    long blk = t.Seq ? (seqPos++ % blocks) : (long)(rnd.NextDouble() * blocks);
                    if (blk >= blocks) blk = blocks - 1;
                    long off = blk * t.Block;
                    Marshal.WriteInt32(ovls[i], OvlOffset, (int)(off & 0xFFFFFFFF));
                    Marshal.WriteInt32(ovls[i], OvlOffset + 4, (int)(off >> 32));
                    started[i] = sw.ElapsedTicks;
                    bool ok = write ? WriteFile(h, bufs[i], t.Block, IntPtr.Zero, ovls[i]) : ReadFile(h, bufs[i], t.Block, IntPtr.Zero, ovls[i]);
                    if (!ok)
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (e != ERROR_IO_PENDING) throw new Win32Exception(e);
                    }
                };
                for (int i = 0; i < q; i++) issue(i);
                int active = q;
                bool stop = false;
                while (active > 0)
                {
                    uint w = WaitForMultipleObjects((uint)q, events, false, 3000);
                    if (w == 0x102) { if (cancel()) CancelIo(h); continue; }   // timeout
                    if (w >= q) throw new Win32Exception(Marshal.GetLastWin32Error());
                    int i = (int)w;
                    uint done;
                    bool ok = GetOverlappedResult(h, ovls[i], out done, false);
                    ResetEvent(events[i]);
                    long now = sw.ElapsedTicks;
                    if (!ok)
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (e != 995) throw new Win32Exception(e);   // 995 = cancelled by CancelIo
                        active--; stop = true; continue;
                    }
                    bytes += done; ios++; latency += now - started[i];
                    if (!stop && now < end && !cancel()) issue(i);
                    else { active--; stop = true; }
                }
                elapsed = sw.ElapsedTicks / (double)Stopwatch.Frequency;
            }
            finally
            {
                CancelIo(h);
                CloseHandle(h);
                for (int i = 0; i < q; i++)
                {
                    if (events[i] != IntPtr.Zero) CloseHandle(events[i]);
                    if (ovls[i] != IntPtr.Zero) Marshal.FreeHGlobal(ovls[i]);
                    if (bufs[i] != IntPtr.Zero) VirtualFree(bufs[i], UIntPtr.Zero, 0x8000);
                }
            }
        }

        // ---------------- test file ----------------
        /// <summary>Creates the test file filled with random (incompressible) data. Returns its path.</summary>
        public static string Prepare(string root, long size, Action<int> progress, Func<bool> cancel, out string createdDir)
        {
            createdDir = null;
            string dir = Path.Combine(root, "ScanKetBench");
            try
            {
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); createdDir = dir; }
                string probe = Path.Combine(dir, "probe.tmp");
                File.WriteAllText(probe, "x"); File.Delete(probe);
            }
            catch
            {
                // no right to create a folder in the drive root (e.g. C:\ without admin): use the TEMP folder on the same drive
                string tmp = Path.GetTempPath();
                if (!string.Equals(Path.GetPathRoot(tmp), root, StringComparison.OrdinalIgnoreCase)) throw;
                dir = Path.Combine(tmp, "ScanKetBench");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); createdDir = dir; }
            }
            string file = Path.Combine(dir, "ScanKet_bench_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            const int chunk = 1048576;
            var buf = new byte[chunk];
            var rnd = new Random();
            rnd.NextBytes(buf);
            try
            {
                using (var fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
                {
                    fs.SetLength(size);
                    fs.Position = 0;
                    long done = 0;
                    while (done < size)
                    {
                        if (cancel()) throw new OperationCanceledException();
                        // change a few bytes per chunk so no two chunks are equal (no deduplication / compression gains)
                        for (int k = 0; k < 64; k++) buf[rnd.Next(chunk)] = (byte)rnd.Next(256);
                        int n = (int)Math.Min(chunk, size - done);
                        fs.Write(buf, 0, n);
                        done += n;
                        if (progress != null) progress((int)(done * 100 / size));
                    }
                }
            }
            catch
            {
                Cleanup(file, createdDir);
                throw;
            }
            return file;
        }

        public static void Cleanup(string file, string createdDir)
        {
            try { if (file != null && File.Exists(file)) File.Delete(file); } catch { }
            try { if (createdDir != null && Directory.Exists(createdDir) && Directory.GetFileSystemEntries(createdDir).Length == 0) Directory.Delete(createdDir); } catch { }
        }

        // ---------------- quick read check after a scan ----------------
        /// <summary>Reads the largest files found by the scan directly from the disk (no cache) for about 1.5 s.
        /// Returns false when nothing suitable could be read.</summary>
        public static bool QuickRead(IList<FsNode> largest, out double seqMBps, out double rndMBps)
        {
            seqMBps = 0; rndMBps = 0;
            foreach (var n in largest)
            {
                if (n.Size < 32L * 1048576) break;   // sorted by size: the rest is smaller
                string name = n.Name.ToLowerInvariant();
                if (name == "pagefile.sys" || name == "hiberfil.sys" || name == "swapfile.sys") continue;
                string path = n.FullPath;
                try
                {
                    long size = Math.Min(n.Size, 4L * 1073741824) / 1048576 * 1048576;
                    Func<bool> never = delegate { return false; };
                    var seq = Run(path, size, false, new BenchTest(true, 1048576, 8, 1), 1.0, never);
                    var rnd = Run(path, size, false, new BenchTest(false, 4096, 1, 1), 0.5, never);
                    if (seq.Ios == 0) continue;
                    seqMBps = seq.MBps; rndMBps = rnd.MBps;
                    return true;
                }
                catch { }
            }
            return false;
        }
    }
}
