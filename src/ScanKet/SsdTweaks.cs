// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace ScanKet
{
    /// <summary>
    /// One reversible Windows setting that matters for an SSD. Only settings that are documented, can be switched
    /// back at any time and cannot stop Windows from booting are offered (unlike some old "SSD tweakers", ScanKet
    /// never turns off the page file, System Restore, the search index, Prefetch/SuperFetch or crash dumps:
    /// modern Windows already tunes those for SSDs and switching them off mostly hurts).
    /// </summary>
    public class SsdTweak
    {
        public string Id, Title, Desc;
        /// <summary>true = the SSD-friendly state is on.</summary>
        public bool Current;
        /// <summary>Recommended state, or null when it is a matter of taste (hibernation).</summary>
        public bool? Recommended;
        public Func<bool> Read;
        public Func<bool, string> Apply;   // returns an error text or null
    }

    public static class SsdTweaks
    {
        const string FsKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";

        static Version Os { get { return Environment.OSVersion.Version; } }
        public static bool HasTrim { get { return Os >= new Version(6, 1); } }      // Windows 7+
        public static bool HasRetrim { get { return Os >= new Version(6, 2); } }    // Windows 8+: defrag /L

        static object Reg(string key, string name)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(key)) return k == null ? null : k.GetValue(name);
            }
            catch { return null; }
        }

        static long Num(object v, long def)
        {
            if (v is int) return (uint)(int)v;
            if (v is long) return (long)v;
            long r;
            return v != null && long.TryParse(v.ToString(), out r) ? r : def;
        }

        static string Fsutil(string args)
        {
            string o;
            int rc = Shell.Run(Shell.Sys("fsutil.exe"), args, 30000, out o);
            return rc == 0 ? null : (o.Length > 0 ? o : "fsutil: " + rc);
        }

        public static bool TrimOn() { return Num(Reg(FsKey, "DisableDeleteNotification"), 0) == 0; }

        public static List<SsdTweak> For(string root)
        {
            var list = new List<SsdTweak>();
            string sysRoot = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System)) ?? "C:\\";
            bool system = string.Equals(sysRoot.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

            if (HasTrim)
                list.Add(new SsdTweak
                {
                    Id = "trim", Title = Lang.T("t_trim"), Desc = Lang.T("t_trim_d"), Recommended = true,
                    Read = TrimOn,
                    Apply = delegate(bool on) { return Fsutil("behavior set DisableDeleteNotify " + (on ? "0" : "1")); }
                });

            list.Add(new SsdTweak
            {
                Id = "lastaccess", Title = Lang.T("t_lastaccess"), Desc = Lang.T("t_lastaccess_d"), Recommended = true,
                Read = delegate { return (Num(Reg(FsKey, "NtfsDisableLastAccessUpdate"), Os.Major >= 6 ? 1 : 0) & 1) == 1; },
                Apply = delegate(bool on)
                {
                    // Windows 10 1803+ knows "system managed" (2); older systems use plain 0 / 1
                    string off = Os >= new Version(10, 0, 17134) ? "2" : "0";
                    return Fsutil("behavior set disablelastaccess " + (on ? "1" : off));
                }
            });

            if (system)
                list.Add(new SsdTweak
                {
                    Id = "hibernate", Title = Lang.T("t_hiber"), Desc = Lang.F("t_hiber_d", Theme.Size(HiberSize())), Recommended = null,
                    Read = delegate { return Num(Reg(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled"), 1) == 0; },
                    Apply = delegate(bool on)
                    {
                        string o;
                        int rc = Shell.Run(Shell.Sys("powercfg.exe"), (Os.Major >= 6 ? "-h " : "/hibernate ") + (on ? "off" : "on"), 30000, out o);
                        return rc == 0 ? null : o;
                    }
                });

            if (system && Os < new Version(6, 2))
            {
                // Windows XP / Vista / 7 only: boot-time file placement is pointless on an SSD
                list.Add(new SsdTweak
                {
                    Id = "bootopt", Title = Lang.T("t_bootopt"), Desc = Lang.T("t_bootopt_d"), Recommended = true,
                    Read = delegate { return string.Equals(Convert.ToString(Reg(@"SOFTWARE\Microsoft\Dfrg\BootOptimizeFunction", "Enable")), "N", StringComparison.OrdinalIgnoreCase); },
                    Apply = delegate(bool on) { return SetHklm(@"SOFTWARE\Microsoft\Dfrg\BootOptimizeFunction", "Enable", on ? "N" : "Y", RegistryValueKind.String); }
                });
                list.Add(new SsdTweak
                {
                    Id = "layout", Title = Lang.T("t_layout"), Desc = Lang.T("t_layout_d"), Recommended = true,
                    Read = delegate { return Num(Reg(@"SOFTWARE\Microsoft\Windows\CurrentVersion\OptimalLayout", "EnableAutoLayout"), 1) == 0; },
                    Apply = delegate(bool on) { return SetHklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\OptimalLayout", "EnableAutoLayout", on ? 0 : 1, RegistryValueKind.DWord); }
                });
            }
            foreach (var t in list) t.Current = t.Read();
            return list;
        }

        static string SetHklm(string key, string name, object value, RegistryValueKind kind)
        {
            try
            {
                using (var k = Registry.LocalMachine.CreateSubKey(key)) k.SetValue(name, value, kind);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static long HiberSize()
        {
            try
            {
                var f = new System.IO.FileInfo(System.IO.Path.Combine(System.IO.Path.GetPathRoot(Environment.SystemDirectory), "hiberfil.sys"));
                if (f.Exists) return f.Length;
            }
            catch { }
            try { return (long)new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory; } catch { return 0; }
        }

        /// <summary>Remembers the state before ScanKet first touched a setting, so "Restore" can bring it back.</summary>
        public static void SaveOriginal(SsdTweak t)
        {
            if (Settings.Get("ssdorig_" + t.Id, "") == "") { Settings.Set("ssdorig_" + t.Id, t.Current ? "1" : "0"); Settings.Save(); }
        }

        public static bool? Original(SsdTweak t)
        {
            string v = Settings.Get("ssdorig_" + t.Id, "");
            if (v == "") return null;
            return v == "1";
        }
    }
}
