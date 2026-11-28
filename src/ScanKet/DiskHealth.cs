// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ScanKet
{
    public class SmartAttr
    {
        public int Id, Current, Worst, Threshold;
        public long Raw;
        public string Name;
        public bool Failing, Warn;
    }

    /// <summary>Physical disk identity and health (S.M.A.R.T. for ATA/SATA, health log for NVMe).</summary>
    public class DiskData
    {
        public int Number;
        public string Model = "", Serial = "", Firmware = "", Bus = "", Letters = "";
        public long Capacity;
        public int MediaKind;            // 0 unknown, 1 SSD, 2 HDD
        public bool IsNvme, SmartRead, NeedAdmin;
        public int Temperature = -1, Life = -1;
        public long PowerOnHours = -1, PowerCycles = -1, HostRead = -1, HostWritten = -1, UnsafeShutdowns = -1, MediaErrors = -1;
        public int Health;               // 0 unknown, 1 good, 2 caution, 3 bad
        public readonly List<SmartAttr> Attrs = new List<SmartAttr>();
        /// <summary>NVMe health log rows: name / value / warn (shown instead of the ATA attribute table).</summary>
        public readonly List<string[]> NvmeRows = new List<string[]>();
    }

    public enum VolumeKind { Unknown, Hdd, Ssd, Removable, Floppy, Optical, Network, Ram }

    /// <summary>Read-only disk health queries. Nothing is ever written to a disk.</summary>
    public static class DiskHealth
    {
        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, SHARE_RW = 3, OPEN_EXISTING = 3;
        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0;
        const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
        const uint SMART_RCV_DRIVE_DATA = 0x0007C088;
        const int ERROR_ACCESS_DENIED = 5;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);

        static SafeFileHandle Open(string path, uint access)
        {
            return CreateFile(path, access, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        }

        static bool Ioctl(SafeFileHandle h, uint code, byte[] inBuf, byte[] outBuf)
        {
            int ret;
            return DeviceIoControl(h, code, inBuf, inBuf == null ? 0 : inBuf.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero);
        }

        static string Ansi(byte[] b, int offset)
        {
            if (offset <= 0 || offset >= b.Length) return "";
            int end = offset;
            while (end < b.Length && b[end] != 0) end++;
            return Encoding.ASCII.GetString(b, offset, end - offset).Trim();
        }

        static readonly string[] BusNames =
        {
            "?", "SCSI", "ATAPI", "ATA", "IEEE 1394", "SSA", "Fibre Channel", "USB", "RAID", "iSCSI", "SAS", "SATA",
            "SD", "MMC", "Virtual", "Virtual (VHD)", "Storage Spaces", "NVMe", "SCM", "UFS"
        };

        /// <summary>Reads every physical disk. Safe to call from a background thread.</summary>
        public static List<DiskData> ReadAll()
        {
            var letters = new Dictionary<int, List<string>>();
            DriveInfo[] drives;
            try { drives = DriveInfo.GetDrives(); } catch { drives = new DriveInfo[0]; }
            foreach (var d in drives)
            {
                if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                string letter = d.Name.TrimEnd('\\');
                foreach (int n in DiskNumbers(letter))
                {
                    List<string> l;
                    if (!letters.TryGetValue(n, out l)) letters[n] = l = new List<string>();
                    l.Add(letter);
                }
            }
            var list = new List<DiskData>();
            int misses = 0;
            for (int i = 0; i < 64 && misses < 8; i++)
            {
                DiskData d = null;
                try { d = ReadDisk(i); } catch { }
                if (d == null) { misses++; continue; }
                misses = 0;
                List<string> l;
                if (letters.TryGetValue(i, out l)) d.Letters = string.Join(" ", l.ToArray());
                list.Add(d);
            }
            return list;
        }

        /// <summary>Physical disk numbers that hold a volume ("C:").</summary>
        public static List<int> DiskNumbers(string letter)
        {
            var res = new List<int>();
            try
            {
                using (var h = Open("\\\\.\\" + letter, 0))
                {
                    if (h.IsInvalid) return res;
                    var buf = new byte[8 + 24 * 16];
                    if (!Ioctl(h, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, buf)) return res;
                    int count = BitConverter.ToInt32(buf, 0);
                    for (int i = 0; i < count && i < 16; i++)
                    {
                        int n = BitConverter.ToInt32(buf, 8 + i * 24);
                        if (!res.Contains(n)) res.Add(n);
                    }
                }
            }
            catch { }
            return res;
        }

        /// <summary>What kind of storage a volume lives on – decides which optimization is allowed.</summary>
        public static VolumeKind Classify(string root, out string model)
        {
            model = "";
            DriveInfo di;
            try { di = new DriveInfo(root); } catch { return VolumeKind.Unknown; }
            switch (di.DriveType)
            {
                case DriveType.CDRom: return VolumeKind.Optical;
                case DriveType.Network: return VolumeKind.Network;
                case DriveType.Ram: return VolumeKind.Ram;
                case DriveType.Removable: return root.Length > 0 && (char.ToUpperInvariant(root[0]) == 'A' || char.ToUpperInvariant(root[0]) == 'B') ? VolumeKind.Floppy : VolumeKind.Removable;
                case DriveType.Fixed: break;
                default: return VolumeKind.Unknown;
            }
            var nums = DiskNumbers(root.TrimEnd('\\'));
            if (nums.Count != 1) return VolumeKind.Unknown;     // spanned / striped / virtual: do not guess
            using (var h = Open("\\\\.\\PhysicalDrive" + nums[0], 0))
            {
                if (h.IsInvalid) return VolumeKind.Unknown;
                var desc = new byte[1024];
                if (!Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, new byte[12], desc)) return VolumeKind.Unknown;
                int bus = BitConverter.ToInt32(desc, 28);
                string vendor = Ansi(desc, BitConverter.ToInt32(desc, 12)), product = Ansi(desc, BitConverter.ToInt32(desc, 16));
                model = (vendor.Length > 0 && vendor != "ATA" && vendor != "NVMe" && !product.StartsWith(vendor, StringComparison.OrdinalIgnoreCase) ? vendor + " " : "") + product;
                bool removable = desc[10] != 0;
                if (bus == 7 || bus == 4 || bus == 12 || bus == 13 || removable) return VolumeKind.Removable;  // USB, 1394, SD, MMC
                string id = (vendor + " " + product).ToUpperInvariant();
                if (id.Contains("RAM") || id.Contains("IMDISK") || id.Contains("VIRTUAL") || id.Contains("VHD") || id.Contains("VMWARE") || id.Contains("VBOX"))
                    return id.Contains("RAM") || id.Contains("IMDISK") ? VolumeKind.Ram : VolumeKind.Unknown;
                // only real physical buses: SCSI 1, ATA 3, SAS 10, SATA 11, NVMe 17 (RAID, virtual, Storage Spaces, unknown: no guessing)
                if (bus != 1 && bus != 3 && bus != 10 && bus != 11 && bus != 17) return VolumeKind.Unknown;
                if (product.Length == 0) return VolumeKind.Unknown;
                if (bus == 17) return VolumeKind.Ssd;   // NVMe
                // DEVICE_SEEK_PENALTY_DESCRIPTOR (PropertyId 7) and DEVICE_TRIM_DESCRIPTOR (PropertyId 8), Windows 7+
                var sp = new byte[12];
                BitConverter.GetBytes(7).CopyTo(sp, 0);
                var spo = new byte[12];
                bool seekKnown = Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, sp, spo) && BitConverter.ToInt32(spo, 4) >= 9;
                var tq = new byte[12];
                BitConverter.GetBytes(8).CopyTo(tq, 0);
                var to = new byte[12];
                bool trim = Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, tq, to) && BitConverter.ToInt32(to, 4) >= 9 && to[8] != 0;
                if (seekKnown && spo[8] != 0) return VolumeKind.Hdd;   // spinning disk (SMR hard disks may report TRIM too – still an HDD)
                if (seekKnown && (trim || bus == 3 || bus == 11)) return VolumeKind.Ssd;
                if (!seekKnown && trim) return VolumeKind.Ssd;
            }
            return VolumeKind.Unknown;   // Windows XP / Vista cannot tell – we never defragment on a guess
        }

        static DiskData ReadDisk(int n)
        {
            string path = "\\\\.\\PhysicalDrive" + n;
            var d = new DiskData { Number = n };
            using (var h = Open(path, 0))
            {
                if (h.IsInvalid) return null;
                // identity: STORAGE_DEVICE_DESCRIPTOR
                var desc = new byte[1024];
                if (Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, new byte[12], desc))
                {
                    string vendor = Ansi(desc, BitConverter.ToInt32(desc, 12));
                    string product = Ansi(desc, BitConverter.ToInt32(desc, 16));
                    d.Firmware = Ansi(desc, BitConverter.ToInt32(desc, 20));
                    d.Serial = CleanSerial(Ansi(desc, BitConverter.ToInt32(desc, 24)));
                    int bus = BitConverter.ToInt32(desc, 28);
                    d.Bus = bus >= 0 && bus < BusNames.Length ? BusNames[bus] : "?";
                    d.IsNvme = bus == 17;
                    bool addVendor = vendor.Length > 0 && vendor != "ATA" && vendor != "NVMe" && !product.StartsWith(vendor, StringComparison.OrdinalIgnoreCase);
                    d.Model = (addVendor ? vendor + " " : "") + product;
                }
                // SSD / HDD (Windows 7+): DEVICE_SEEK_PENALTY_DESCRIPTOR
                var sp = new byte[12];
                BitConverter.GetBytes(7).CopyTo(sp, 0);
                var spo = new byte[12];
                if (Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, sp, spo) && BitConverter.ToInt32(spo, 4) >= 9)
                    d.MediaKind = spo[8] != 0 ? 2 : 1;
                if (d.IsNvme) d.MediaKind = 1;
                // capacity: DISK_GEOMETRY_EX.DiskSize
                var geo = new byte[256];
                if (Ioctl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, geo)) d.Capacity = BitConverter.ToInt64(geo, 24);
                if (d.IsNvme && ReadNvme(h, d)) { Evaluate(d); return d; }
            }
            if (d.IsNvme)
            {
                // some drivers want read access for the health log
                using (var h = Open(path, GENERIC_READ | GENERIC_WRITE))
                {
                    if (h.IsInvalid) d.NeedAdmin = Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;
                    else ReadNvme(h, d);
                }
            }
            else if (d.Bus != "?" && d.Bus != "Virtual" && d.Bus != "Virtual (VHD)" && d.Bus != "Storage Spaces")
            {
                using (var h = Open(path, GENERIC_READ | GENERIC_WRITE))
                {
                    if (h.IsInvalid) d.NeedAdmin = Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;
                    else ReadAta(h, d, n);
                }
            }
            Evaluate(d);
            return d;
        }

        static string CleanSerial(string s)
        {
            // some ATA drivers return the serial as hex text of byte-swapped ASCII
            if (s.Length >= 16 && s.Length % 4 == 0)
            {
                bool hex = true;
                foreach (char c in s) if (!Uri.IsHexDigit(c)) { hex = false; break; }
                if (hex)
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i + 3 < s.Length; i += 4)
                    {
                        sb.Append((char)Convert.ToByte(s.Substring(i + 2, 2), 16));
                        sb.Append((char)Convert.ToByte(s.Substring(i, 2), 16));
                    }
                    string r = sb.ToString().Trim();
                    bool printable = r.Length > 0;
                    foreach (char c in r) if (c < 32 || c > 126) printable = false;
                    if (printable) return r;
                }
            }
            return s.Trim().TrimEnd('.');
        }

        // ---------------- ATA / SATA ----------------
        static byte[] SmartCmd(SafeFileHandle h, int drive, byte feature)
        {
            // SENDCMDINPARAMS (packed): cBufferSize, IDEREGS[8], bDriveNumber, bReserved[3], dwReserved[4], bBuffer[1]
            var inBuf = new byte[33];
            BitConverter.GetBytes(512).CopyTo(inBuf, 0);
            inBuf[4] = feature;          // bFeaturesReg
            inBuf[5] = 1;                // bSectorCountReg
            inBuf[6] = 1;                // bSectorNumberReg
            inBuf[7] = 0x4F;             // bCylLowReg   (SMART_CYL_LOW)
            inBuf[8] = 0xC2;             // bCylHighReg  (SMART_CYL_HI)
            inBuf[9] = (byte)(0xA0 | ((drive & 1) << 4));
            inBuf[10] = 0xB0;            // SMART_CMD
            inBuf[12] = (byte)drive;
            var outBuf = new byte[16 + 512];   // SENDCMDOUTPARAMS: cBufferSize, DRIVERSTATUS[12], bBuffer[512]
            if (!Ioctl(h, SMART_RCV_DRIVE_DATA, inBuf, outBuf)) return null;
            var data = new byte[512];
            Array.Copy(outBuf, 16, data, 0, 512);
            return data;
        }

        static void ReadAta(SafeFileHandle h, DiskData d, int n)
        {
            var values = SmartCmd(h, n, 0xD0);     // READ ATTRIBUTES
            if (values == null) return;
            var thresholds = SmartCmd(h, n, 0xD1); // READ THRESHOLDS
            var thr = new Dictionary<int, int>();
            if (thresholds != null)
                for (int i = 0; i < 30; i++)
                {
                    int o = 2 + i * 12;
                    if (thresholds[o] != 0) thr[thresholds[o]] = thresholds[o + 1];
                }
            for (int i = 0; i < 30; i++)
            {
                int o = 2 + i * 12;
                int id = values[o];
                if (id == 0) continue;
                long raw = 0;
                for (int k = 5; k >= 0; k--) raw = (raw << 8) | values[o + 5 + k];
                var a = new SmartAttr { Id = id, Current = values[o + 3], Worst = values[o + 4], Raw = raw, Name = AttrName(id) };
                int t;
                if (thr.TryGetValue(id, out t)) a.Threshold = t;
                a.Failing = a.Threshold > 0 && a.Current > 0 && a.Current < a.Threshold;
                a.Warn = (id == 0x05 || id == 0xC5 || id == 0xC6) && (raw & 0xFFFFFFFF) > 0;
                d.Attrs.Add(a);
            }
            d.SmartRead = d.Attrs.Count > 0;
            foreach (var a in d.Attrs)
            {
                long lo32 = a.Raw & 0xFFFFFFFF;
                switch (a.Id)
                {
                    case 0x09: d.PowerOnHours = lo32; break;
                    case 0x0C: d.PowerCycles = lo32; break;
                    case 0xC2: { int t = (int)(a.Raw & 0xFF); if (t > 0 && t < 120) d.Temperature = t; break; }
                    case 0xBE: { int t = (int)(a.Raw & 0xFF); if (d.Temperature < 0 && t > 0 && t < 120) d.Temperature = t; break; }
                    case 0xC0: case 0xAE: if (d.UnsafeShutdowns < 0) d.UnsafeShutdowns = lo32; break;
                }
            }
            if (d.MediaKind != 2)
                foreach (int id in new[] { 0xE7, 0xA9, 0xE9, 0xB1, 0xCA })
                {
                    var a = d.Attrs.Find(delegate(SmartAttr x) { return x.Id == id; });
                    if (a != null && a.Current > 0 && a.Current <= 100) { d.Life = a.Current; break; }
                }
        }

        static string AttrName(int id)
        {
            switch (id)
            {
                case 0x01: return "Read Error Rate";
                case 0x02: return "Throughput Performance";
                case 0x03: return "Spin-Up Time";
                case 0x04: return "Start/Stop Count";
                case 0x05: return "Reallocated Sectors Count";
                case 0x07: return "Seek Error Rate";
                case 0x08: return "Seek Time Performance";
                case 0x09: return "Power-On Hours";
                case 0x0A: return "Spin Retry Count";
                case 0x0B: return "Recalibration Retries";
                case 0x0C: return "Power Cycle Count";
                case 0x0D: return "Soft Read Error Rate";
                case 0x16: return "Current Helium Level";
                case 0xA5: return "Total Bad Block Count";
                case 0xA9: return "Remaining Life";
                case 0xAA: return "Available Reserved Space";
                case 0xAB: return "Program Fail Count";
                case 0xAC: return "Erase Fail Count";
                case 0xAD: return "Wear Leveling Count";
                case 0xAE: return "Unexpected Power Loss Count";
                case 0xAF: return "Power Loss Protection Failure";
                case 0xB1: return "Wear Range Delta / Wear Leveling";
                case 0xB3: return "Used Reserved Block Count";
                case 0xB4: return "Unused Reserved Block Count";
                case 0xB5: return "Program Fail Count";
                case 0xB6: return "Erase Fail Count";
                case 0xB7: return "SATA Downshift Error Count";
                case 0xB8: return "End-to-End Error";
                case 0xBB: return "Reported Uncorrectable Errors";
                case 0xBC: return "Command Timeout";
                case 0xBD: return "High Fly Writes";
                case 0xBE: return "Airflow Temperature";
                case 0xBF: return "G-Sense Error Rate";
                case 0xC0: return "Power-off Retract Count";
                case 0xC1: return "Load/Unload Cycle Count";
                case 0xC2: return "Temperature";
                case 0xC3: return "Hardware ECC Recovered";
                case 0xC4: return "Reallocation Event Count";
                case 0xC5: return "Current Pending Sector Count";
                case 0xC6: return "Uncorrectable Sector Count";
                case 0xC7: return "UltraDMA CRC Error Count";
                case 0xC8: return "Write Error Rate";
                case 0xCA: return "Percent Lifetime Remaining";
                case 0xCC: return "Soft ECC Correction";
                case 0xCE: return "Flying Height";
                case 0xD2: return "Vibration During Write";
                case 0xDC: return "Disk Shift";
                case 0xDD: return "G-Sense Error Rate";
                case 0xDE: return "Loaded Hours";
                case 0xDF: return "Load/Unload Retry Count";
                case 0xE0: return "Load Friction";
                case 0xE2: return "Load-in Time";
                case 0xE6: return "GMR Head Amplitude / Drive Life Protection";
                case 0xE7: return "SSD Life Left";
                case 0xE8: return "Available Reserved Space";
                case 0xE9: return "Media Wearout Indicator";
                case 0xEA: return "Average / Maximum Erase Count";
                case 0xEB: return "Good Block Count";
                case 0xF0: return "Head Flying Hours";
                case 0xF1: return "Total Host Writes";
                case 0xF2: return "Total Host Reads";
                case 0xF9: return "NAND Writes";
                case 0xFE: return "Free Fall Protection";
                default: return "Vendor Specific";
            }
        }

        // ---------------- NVMe (Windows 10+) ----------------
        static bool ReadNvme(SafeFileHandle h, DiskData d)
        {
            // STORAGE_PROPERTY_QUERY { PropertyId = StorageDeviceProtocolSpecificProperty (50), QueryType = 0 }
            // + STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes) + 512-byte SMART / Health Information log page (02h)
            var buf = new byte[8 + 40 + 512];
            BitConverter.GetBytes(50).CopyTo(buf, 0);
            BitConverter.GetBytes(3).CopyTo(buf, 8);    // ProtocolTypeNvme
            BitConverter.GetBytes(2).CopyTo(buf, 12);   // NVMeDataTypeLogPage
            BitConverter.GetBytes(2).CopyTo(buf, 16);   // NVME_LOG_PAGE_HEALTH_INFO
            BitConverter.GetBytes(40).CopyTo(buf, 24);  // ProtocolDataOffset
            BitConverter.GetBytes(512).CopyTo(buf, 28); // ProtocolDataLength
            var outBuf = new byte[buf.Length];
            if (!Ioctl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, outBuf)) return false;
            int off = 8 + BitConverter.ToInt32(outBuf, 8 + 16);
            int len = BitConverter.ToInt32(outBuf, 8 + 20);
            if (off < 8 || len < 200 || off + 200 > outBuf.Length) return false;
            var p = new byte[512];
            Array.Copy(outBuf, off, p, 0, Math.Min(512, outBuf.Length - off));

            int warning = p[0];
            int kelvin = p[1] | (p[2] << 8);
            int spare = p[3], spareThr = p[4], used = p[5];
            long unitsRead = Lo(p, 32), unitsWritten = Lo(p, 48);
            d.Temperature = kelvin > 0 ? kelvin - 273 : -1;
            d.Life = Math.Max(0, 100 - used);
            d.HostRead = unitsRead * 512000L;
            d.HostWritten = unitsWritten * 512000L;
            d.PowerCycles = Lo(p, 112);
            d.PowerOnHours = Lo(p, 128);
            d.UnsafeShutdowns = Lo(p, 144);
            d.MediaErrors = Lo(p, 160);
            long errLog = Lo(p, 176);
            d.SmartRead = true;
            d.NeedAdmin = false;

            Row(d, "Critical Warning", "0x" + warning.ToString("X2"), warning != 0);
            Row(d, "Composite Temperature", d.Temperature >= 0 ? d.Temperature + " °C" : "-", d.Temperature >= 70);
            Row(d, "Available Spare", spare + " %", spare < spareThr);
            Row(d, "Available Spare Threshold", spareThr + " %", false);
            Row(d, "Percentage Used", used + " %", used >= 90);
            Row(d, "Data Units Read", Theme.Count(unitsRead) + "  (" + Theme.Size(d.HostRead) + ")", false);
            Row(d, "Data Units Written", Theme.Count(unitsWritten) + "  (" + Theme.Size(d.HostWritten) + ")", false);
            Row(d, "Host Read Commands", Theme.Count(Lo(p, 64)), false);
            Row(d, "Host Write Commands", Theme.Count(Lo(p, 80)), false);
            Row(d, "Controller Busy Time", Theme.Count(Lo(p, 96)) + " min", false);
            Row(d, "Power Cycles", Theme.Count(d.PowerCycles), false);
            Row(d, "Power On Hours", Theme.Count(d.PowerOnHours), false);
            Row(d, "Unsafe Shutdowns", Theme.Count(d.UnsafeShutdowns), false);
            Row(d, "Media and Data Integrity Errors", Theme.Count(d.MediaErrors), d.MediaErrors > 0);
            Row(d, "Number of Error Information Log Entries", Theme.Count(errLog), false);
            Row(d, "Warning Composite Temperature Time", Theme.Count(BitConverter.ToUInt32(p, 192)) + " min", false);
            Row(d, "Critical Composite Temperature Time", Theme.Count(BitConverter.ToUInt32(p, 196)) + " min", BitConverter.ToUInt32(p, 196) > 0);
            for (int i = 0; i < 8; i++)
            {
                int k = p[200 + i * 2] | (p[201 + i * 2] << 8);
                if (k > 0) Row(d, "Temperature Sensor " + (i + 1), (k - 273) + " °C", false);
            }
            d.Attrs.Clear();
            if (warning != 0) d.Health = 3;
            return true;
        }

        static long Lo(byte[] p, int o)
        {
            long v = BitConverter.ToInt64(p, o);
            return v < 0 ? long.MaxValue : v;
        }

        static void Row(DiskData d, string name, string value, bool warn)
        {
            d.NvmeRows.Add(new[] { name, value, warn ? "1" : "" });
        }

        // ---------------- verdict (similar to well-known disk utilities) ----------------
        static void Evaluate(DiskData d)
        {
            if (!d.SmartRead) { d.Health = 0; return; }
            int h = 1;
            if (d.IsNvme)
            {
                foreach (var r in d.NvmeRows) if (r[2] == "1") h = Math.Max(h, 2);
                if (d.Health == 3) h = 3;
                if (d.Life >= 0 && d.Life <= 10) h = Math.Max(h, 2);
                if (d.Life == 0) h = 3;
            }
            else
            {
                foreach (var a in d.Attrs)
                {
                    if (a.Failing) h = 3;
                    else if (a.Warn) h = Math.Max(h, 2);
                }
                if (d.Life >= 0 && d.Life <= 10) h = Math.Max(h, 2);
            }
            d.Health = h;
        }
    }
}
