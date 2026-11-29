// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ScanKet
{
    /// <summary>How a drive is connected: SATA generation (from the drive's own IDENTIFY data) or PCIe speed and lanes
    /// (from Windows' device properties for NVMe). Read-only, nothing is sent to the drive except IDENTIFY.</summary>
    public class LinkInfo
    {
        public string Kind = "";          // "SATA", "PCIe", "USB", ""
        public string Current = "", Best = "";
        public double CurrentMBps, BestMBps;   // usable bandwidth of the current / best link
        public bool Slower;               // the link runs below what the drive supports
        public bool NeedAdmin;            // SATA IDENTIFY needs administrator rights on older Windows
        public int Rpm = -1;              // 0 = SSD, >1 = HDD spindle speed, -1 = unknown
        public int PcieGen;               // for the reference class
        public string Typical = "";       // typical sequential read for this class of drive
        public double TypicalLow, TypicalHigh;
    }

    public static class DiskLink
    {
        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, SHARE_RW = 3, OPEN_EXISTING = 3;
        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
        const uint SMART_RCV_DRIVE_DATA = 0x0007C088;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);

        static bool Ioctl(SafeFileHandle h, uint code, byte[] inBuf, byte[] outBuf)
        {
            int ret;
            return DeviceIoControl(h, code, inBuf, inBuf == null ? 0 : inBuf.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero);
        }

        // usable MB/s of one SATA link (8b/10b) and of one PCIe lane (Gen1–2 8b/10b, Gen3+ 128b/130b)
        static readonly double[] SataMBps = { 0, 150, 300, 600 };
        static readonly string[] SataNames = { "?", "SATA I (1.5 Gb/s)", "SATA II (3 Gb/s)", "SATA III (6 Gb/s)" };
        static readonly double[] LaneMBps = { 0, 250, 500, 985, 1969, 3938, 7877 };

        public static LinkInfo Read(string root)
        {
            var li = new LinkInfo();
            try
            {
                var nums = DiskHealth.DiskNumbers(root.TrimEnd('\\'));
                if (nums.Count != 1) return li;
                int n = nums[0];
                string path = "\\\\.\\PhysicalDrive" + n;
                int bus = -1;
                using (var h = CreateFile(path, 0, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return li;
                    var desc = new byte[1024];
                    if (Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, new byte[12], desc)) bus = BitConverter.ToInt32(desc, 28);
                    if (bus == 3 || bus == 11)          // ATA / SATA
                    {
                        var id = IdentifyProtocol(h);
                        if (id == null)
                            using (var hw = CreateFile(path, GENERIC_READ | GENERIC_WRITE, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                            {
                                if (hw.IsInvalid) li.NeedAdmin = true;
                                else id = IdentifySmart(hw, n);
                            }
                        if (id != null) FromIdentify(li, id);
                        else if (li.NeedAdmin) li.Kind = "SATA";
                    }
                }
                if (bus == 17) FromPci(li, n);          // NVMe
                else if (bus == 7) li.Kind = "USB";
            }
            catch { }
            Classify(li);
            return li;
        }

        static ushort W(byte[] id, int word) { return BitConverter.ToUInt16(id, word * 2); }

        static void FromIdentify(LinkInfo li, byte[] id)
        {
            li.Kind = "SATA";
            int rot = W(id, 217);
            li.Rpm = rot == 1 ? 0 : rot >= 0x0401 && rot <= 0xFFFE ? rot : -1;
            ushort caps = W(id, 76), caps2 = W(id, 77);
            if (caps == 0 || caps == 0xFFFF) return;       // not a SATA device (PATA or a bridge that hides it)
            int best = (caps & 8) != 0 ? 3 : (caps & 4) != 0 ? 2 : (caps & 2) != 0 ? 1 : 0;
            int cur = caps2 == 0xFFFF ? 0 : (caps2 >> 1) & 7;
            if (best > 0) { li.Best = SataNames[best]; li.BestMBps = SataMBps[best]; }
            if (cur >= 1 && cur <= 3) { li.Current = SataNames[cur]; li.CurrentMBps = SataMBps[cur]; }
            li.Slower = cur >= 1 && best > cur;
        }

        /// <summary>ATA IDENTIFY DEVICE through the storage stack (Windows 10+, usually without administrator rights).</summary>
        static byte[] IdentifyProtocol(SafeFileHandle h)
        {
            var buf = new byte[8 + 40 + 512];
            BitConverter.GetBytes(50).CopyTo(buf, 0);   // StorageDeviceProtocolSpecificProperty
            BitConverter.GetBytes(2).CopyTo(buf, 8);    // ProtocolTypeAta
            BitConverter.GetBytes(1).CopyTo(buf, 12);   // AtaDataTypeIdentify
            BitConverter.GetBytes(40).CopyTo(buf, 24);
            BitConverter.GetBytes(512).CopyTo(buf, 28);
            var outBuf = new byte[buf.Length];
            if (!Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, outBuf)) return null;
            int off = 8 + BitConverter.ToInt32(outBuf, 8 + 16);
            if (off < 8 || off + 512 > outBuf.Length) return null;
            var id = new byte[512];
            Array.Copy(outBuf, off, id, 0, 512);
            return W(id, 0) == 0 && W(id, 1) == 0 ? null : id;
        }

        /// <summary>The classic way (XP – 11, administrator): SMART_RCV_DRIVE_DATA with the IDENTIFY command.</summary>
        static byte[] IdentifySmart(SafeFileHandle h, int drive)
        {
            var inBuf = new byte[33];
            BitConverter.GetBytes(512).CopyTo(inBuf, 0);
            inBuf[5] = 1; inBuf[6] = 1;
            inBuf[9] = (byte)(0xA0 | ((drive & 1) << 4));
            inBuf[10] = 0xEC;                            // IDENTIFY DEVICE
            inBuf[12] = (byte)drive;
            var outBuf = new byte[16 + 512];
            if (!Ioctl(h, SMART_RCV_DRIVE_DATA, inBuf, outBuf)) return null;
            var id = new byte[512];
            Array.Copy(outBuf, 16, id, 0, 512);
            return W(id, 0) == 0 && W(id, 1) == 0 ? null : id;
        }

        // ---------------- PCIe (NVMe) through the device tree ----------------
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY { public Guid fmtid; public int pid; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid cls, IntPtr enumerator, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid cls, int index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, ref SP_DEVINFO_DATA info);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_Parent(out int parent, int devInst, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_DevNode_PropertyW")]
        static extern int CM_Get_DevNode_Property(int devInst, ref DEVPROPKEY key, out int type, byte[] buf, ref int size, int flags);

        static readonly Guid DiskInterface = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
        static readonly Guid PciProps = new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");

        static int DevProp(int dev, int pid)
        {
            var key = new DEVPROPKEY { fmtid = PciProps, pid = pid };
            var buf = new byte[4]; int size = 4, type;
            try { return CM_Get_DevNode_Property(dev, ref key, out type, buf, ref size, 0) == 0 && size >= 4 ? BitConverter.ToInt32(buf, 0) : -1; }
            catch { return -1; }   // Windows XP: no such function
        }

        static void FromPci(LinkInfo li, int diskNumber)
        {
            li.Kind = "PCIe"; li.Rpm = 0;
            int dev = DiskDevInst(diskNumber);
            for (int i = 0; dev != 0 && i < 6; i++)
            {
                int cs = DevProp(dev, 9), cw = DevProp(dev, 10), ms = DevProp(dev, 11), mw = DevProp(dev, 12);
                if (cs > 0 && cw > 0)
                {
                    if (ms <= 0) ms = cs;
                    if (mw <= 0) mw = cw;
                    li.PcieGen = ms;
                    li.Current = Pcie(cs, cw); li.CurrentMBps = Bw(cs, cw);
                    li.Best = Pcie(ms, mw); li.BestMBps = Bw(ms, mw);
                    li.Slower = cs < ms || cw < mw;
                    return;
                }
                int p;
                if (CM_Get_Parent(out p, dev, 0) != 0) break;
                dev = p;
            }
        }

        static string Pcie(int gen, int lanes) { return "PCIe " + gen + ".0 ×" + lanes; }
        static double Bw(int gen, int lanes) { return gen > 0 && gen < LaneMBps.Length ? LaneMBps[gen] * lanes : 0; }

        static int DiskDevInst(int diskNumber)
        {
            var cls = DiskInterface;
            IntPtr set = SetupDiGetClassDevs(ref cls, IntPtr.Zero, IntPtr.Zero, 0x12);   // DIGCF_PRESENT | DIGCF_DEVICEINTERFACE
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return 0;
            try
            {
                for (int i = 0; i < 64; i++)
                {
                    var ifd = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref cls, i, ref ifd)) break;
                    var info = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    int req;
                    SetupDiGetDeviceInterfaceDetail(set, ref ifd, IntPtr.Zero, 0, out req, ref info);
                    if (req <= 0) continue;
                    IntPtr det = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);   // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref ifd, det, req, out req, ref info)) continue;
                        string devPath = Marshal.PtrToStringUni(new IntPtr(det.ToInt64() + 4));
                        using (var h = CreateFile(devPath, 0, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                        {
                            if (h.IsInvalid) continue;
                            var sdn = new byte[12];
                            if (Ioctl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, sdn) && BitConverter.ToInt32(sdn, 4) == diskNumber) return info.DevInst;
                        }
                    }
                    finally { Marshal.FreeHGlobal(det); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return 0;
        }

        // ---------------- typical speed of the class (built in, no internet) ----------------
        static void Classify(LinkInfo li)
        {
            double lo = 0, hi = 0; string cls = "";
            if (li.Kind == "PCIe")
            {
                switch (li.PcieGen)
                {
                    case 1: case 2: lo = 700; hi = 1600; cls = "NVMe PCIe 2.0"; break;
                    case 3: lo = 1700; hi = 3500; cls = "NVMe PCIe 3.0"; break;
                    case 4: lo = 3500; hi = 7400; cls = "NVMe PCIe 4.0"; break;
                    case 5: case 6: lo = 9000; hi = 14500; cls = "NVMe PCIe 5.0"; break;
                }
            }
            else if (li.Kind == "SATA")
            {
                if (li.Rpm == 0) { lo = 450; hi = 560; cls = "SATA SSD"; }
                else if (li.Rpm > 0 && li.Rpm < 6000) { lo = 90; hi = 180; cls = "HDD " + li.Rpm + " rpm"; }
                else if (li.Rpm >= 6000 && li.Rpm < 9000) { lo = 150; hi = 280; cls = "HDD " + li.Rpm + " rpm"; }
                else if (li.Rpm >= 9000) { lo = 200; hi = 300; cls = "HDD " + li.Rpm + " rpm"; }
            }
            li.TypicalLow = lo; li.TypicalHigh = hi; li.Typical = cls;
        }
    }
}
