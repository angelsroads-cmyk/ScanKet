// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("ScanKet Setup")]
[assembly: AssemblyProduct("ScanKet")]
[assembly: AssemblyDescription("ScanKet installer. Author: Igor Ketov, angelsroads@gmail.com")]
[assembly: AssemblyCompany("Igor Ketov")]
[assembly: AssemblyCopyright("© 2026 Igor Ketov. All rights reserved.")]
[assembly: AssemblyTrademark("ScanKet")]
[assembly: AssemblyVersion("1.3.2.0")]
[assembly: AssemblyFileVersion("1.3.2.0")]

namespace ScanKet
{
    public class InstallOptions
    {
        public bool Portable;
        public string Dir;
        public string Lang = "en";
        public bool Desktop = true, StartMenu = true, Yandex;
    }

    public static class Installer
    {
        public const string Version = "1.3.2";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ScanKet";
#if !CLEAN
        public const string YandexUrl = "https://redirect.appmetrica.yandex.com/serve/1183049761788276612?partner_id=831050&appmetrica_js_redirect=0&clid=15619760&banerid=1315619755&full=0";
#endif

        public static string DefaultDir(bool portable)
        {
            if (portable) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ScanKet Portable");
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), "ScanKet");
        }

#if CLEAN
        /// <summary>Clean build (ScanKet_Setup_x.exe, the main installer): no third-party offers at all, the code is not even compiled in.</summary>
        public static bool OfferAvailable { get { return false; } }
#else
        /// <summary>The Yandex Browser offer is shown only where the browser is supported (Windows 10/11).</summary>
        public static bool OfferAvailable { get { return Environment.OSVersion.Version.Major >= 10; } }
#endif

        static string AppSettingsPath
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScanKet"), "settings.ini"); }
        }

        public static bool IsRunningIn(string dir)
        {
            string target = Path.Combine(dir, "ScanKet.exe");
            foreach (var p in Process.GetProcessesByName("ScanKet"))
            {
                try { if (string.Equals(p.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase)) return true; }
                catch { return true; } // cannot inspect – be safe
                finally { p.Dispose(); }
            }
            return false;
        }

        public static string ValidateDir(string dir)
        {
            dir = (dir ?? "").Trim().Trim('"');
            if (dir.Length < 3 || !Path.IsPathRooted(dir) || dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            try { return Path.GetFullPath(dir).TrimEnd('\\'); } catch { return null; }
        }

        public static void Install(InstallOptions o, Action<int, string> progress)
        {
            string dir = ValidateDir(o.Dir);
            if (dir == null) throw new ArgumentException("Invalid folder: " + o.Dir);
            progress(5, dir);
            Directory.CreateDirectory(dir);

            // 1. program file (written to a temp name first, then swapped in)
            string exe = Path.Combine(dir, "ScanKet.exe");
            string tmp = exe + ".new";
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanKet.exe"))
            {
                if (s == null) throw new InvalidOperationException("Installer payload is missing.");
                using (var f = File.Create(tmp)) s.CopyTo(f);
            }
            if (File.Exists(exe)) File.Delete(exe);
            File.Move(tmp, exe);
            progress(40, exe);

            if (o.Portable)
            {
                WriteSetting(Path.Combine(dir, "portable.ini"), "lang", o.Lang);
                if (o.Desktop) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ScanKet Portable.lnk"), exe, dir);
                progress(100, "");
                return;
            }

            // 2. settings, uninstaller, registry, shortcuts
            string stalePortable = Path.Combine(dir, "portable.ini");
            if (File.Exists(stalePortable)) File.Delete(stalePortable);
            WriteSetting(AppSettingsPath, "lang", o.Lang);
            string uninst = Path.Combine(dir, "Uninstall.exe");
            string self = Application.ExecutablePath;
            // The uninstaller must never contain third-party offers: antivirus programs remove such files, and then
            // "Apps & features" cannot uninstall ScanKet. The -Yandex build carries the clean installer as a resource.
            using (var clean = Assembly.GetExecutingAssembly().GetManifestResourceStream("Uninstall.exe"))
            {
                if (clean != null) { using (var f = File.Create(uninst)) clean.CopyTo(f); }
                else if (!string.Equals(self, uninst, StringComparison.OrdinalIgnoreCase)) File.Copy(self, uninst, true);
            }
            progress(60, uninst);

            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "ScanKet");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Igor Ketov");
                k.SetValue("HelpLink", "mailto:angelsroads@gmail.com");
                k.SetValue("DisplayIcon", exe);
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + uninst + "\" /uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)((new FileInfo(exe).Length + new FileInfo(uninst).Length) / 1024), RegistryValueKind.DWord);
            }
            progress(75, "");
            if (o.StartMenu) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ScanKet.lnk"), exe, dir);
            if (o.Desktop) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ScanKet.lnk"), exe, dir);
            progress(100, "");
        }

        static void WriteSetting(string file, string key, string value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var sb = new StringBuilder();
            bool found = false;
            if (File.Exists(file))
                foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { sb.Append(key).Append('=').Append(value).Append("\r\n"); found = true; }
                    else if (line.Trim().Length > 0) sb.Append(line).Append("\r\n");
                }
            if (!found) sb.Append(key).Append('=').Append(value).Append("\r\n");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }

        static void Shortcut(string lnk, string target, string workDir)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "ScanKet – disk space analyzer" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.ReleaseComObject(sc);
            }
            finally { Marshal.ReleaseComObject(shell); }
        }

        // ======================= uninstall =======================
        public static void Uninstall(string dir)
        {
            dir = ValidateDir(dir);
            if (dir == null) return;
            // only remove files we put there; never delete the folder recursively
            foreach (var name in new[] { "ScanKet.exe", "Uninstall.exe", "portable.ini", "ScanKet.exe.new" })
            {
                string f = Path.Combine(dir, name);
                for (int i = 0; i < 10 && File.Exists(f); i++)
                {
                    try { File.Delete(f); } catch { Thread.Sleep(300); }
                }
            }
            try { if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); } catch { }
            foreach (var lnk in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ScanKet.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ScanKet.lnk") })
                try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey); } catch { }
            try
            {
                if (File.Exists(AppSettingsPath)) File.Delete(AppSettingsPath);
                string sd = Path.GetDirectoryName(AppSettingsPath);
                if (Directory.Exists(sd) && Directory.GetFileSystemEntries(sd).Length == 0) Directory.Delete(sd);
            }
            catch { }
        }

        public static string SavedLanguage()
        {
            try
            {
                if (File.Exists(AppSettingsPath))
                    foreach (var line in File.ReadAllLines(AppSettingsPath))
                        if (line.StartsWith("lang=", StringComparison.OrdinalIgnoreCase)) return line.Substring(5).Trim();
            }
            catch { }
            return null;
        }

        // ======================= Yandex Browser =======================
#if CLEAN
        public static bool InstallYandex(Action<int, string> progress) { return false; }
#else
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class WINTRUST_FILE_INFO
        {
            public uint cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO));
            public string pcwszFilePath;
            public IntPtr hFile = IntPtr.Zero;
            public IntPtr pgKnownSubject = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        class WINTRUST_DATA
        {
            public uint cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
            public IntPtr pPolicyCallbackData = IntPtr.Zero;
            public IntPtr pSIPClientData = IntPtr.Zero;
            public uint dwUIChoice = 2;          // WTD_UI_NONE
            public uint fdwRevocationChecks = 0;
            public uint dwUnionChoice = 1;       // WTD_CHOICE_FILE
            public IntPtr pFile;
            public uint dwStateAction = 0;
            public IntPtr hWVTStateData = IntPtr.Zero;
            public IntPtr pwszURLReference = IntPtr.Zero;
            public uint dwProvFlags = 0;
            public uint dwUIContext = 0;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, WINTRUST_DATA data);

        /// <summary>True when the file has a valid Authenticode signature issued to Yandex.</summary>
        static bool IsSignedByYandex(string file)
        {
            var fi = new WINTRUST_FILE_INFO { pcwszFilePath = file };
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fi, pFile, false);
                var data = new WINTRUST_DATA { pFile = pFile };
                int r = WinVerifyTrust(new IntPtr(-1), new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), data);
                if (r != 0) return false;
                var cert = X509Certificate.CreateFromSignedFile(file);
                return cert.Subject.IndexOf("YANDEX", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
            finally { Marshal.DestroyStructure(pFile, typeof(WINTRUST_FILE_INFO)); Marshal.FreeHGlobal(pFile); }
        }

        /// <summary>Downloads the official Yandex Browser installer via the partner link, verifies the signature and starts it.
        /// Returns false if it had to fall back to opening the link in the default browser.</summary>
        public static bool InstallYandex(Action<int, string> progress)
        {
            try
            {
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 768 | 192); } catch { }
                string dir = Path.Combine(Path.GetTempPath(), "ScanKet_Yandex");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "Yandex.exe");
                var req = (HttpWebRequest)WebRequest.Create(YandexUrl);
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";
                req.AllowAutoRedirect = true;
                req.MaximumAutomaticRedirections = 10;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var f = File.Create(file))
                {
                    long total = resp.ContentLength, done = 0;
                    var buf = new byte[81920];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        f.Write(buf, 0, n); done += n;
                        if (done > 300L * 1024 * 1024) throw new IOException("too large");
                        if (total > 0) progress((int)(done * 100 / total), null);
                    }
                }
                byte[] head = new byte[2];
                using (var f = File.OpenRead(file)) f.Read(head, 0, 2);
                if (head[0] != 'M' || head[1] != 'Z' || new FileInfo(file).Length < 100 * 1024 || !IsSignedByYandex(file))
                {
                    try { File.Delete(file); } catch { }
                    throw new InvalidDataException("not a signed Yandex installer");
                }
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = dir });
                return true;
            }
            catch
            {
                try { Process.Start(new ProcessStartInfo(YandexUrl) { UseShellExecute = true }); } catch { }
                return false;
            }
        }
#endif
    }
}
