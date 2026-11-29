// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("ScanKet – Disk space analyzer")]
[assembly: System.Reflection.AssemblyProduct("ScanKet")]
[assembly: System.Reflection.AssemblyDescription("Disk space analyzer. Author: Igor Ketov, angelsroads@gmail.com")]
[assembly: System.Reflection.AssemblyCompany("Igor Ketov")]
[assembly: System.Reflection.AssemblyCopyright("© 2026 Igor Ketov. All rights reserved.")]
[assembly: System.Reflection.AssemblyTrademark("ScanKet")]
[assembly: System.Reflection.AssemblyVersion("1.4.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.1.0")]

namespace ScanKet
{
    /// <summary>Simple key=value settings. Portable mode: settings live next to the exe (portable.ini).</summary>
    public static class Settings
    {
        static readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string FilePath;
        public static bool Portable;

        public static void Load()
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string portable = Path.Combine(dir, "portable.ini");
            if (File.Exists(portable)) { Portable = true; FilePath = portable; }
            else FilePath = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScanKet"), "settings.ini");
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var sb = new StringBuilder();
                foreach (var kv in values) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static string Get(string key, string def) { string v; return values.TryGetValue(key, out v) && v.Length > 0 ? v : def; }
        public static int GetInt(string key, int def) { int v; return int.TryParse(Get(key, ""), out v) ? v : def; }
        public static void Set(string key, object value) { values[key] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }
    }

    static class Program
    {
        public const string Version = "1.4.1";
        public const string Email = "angelsroads@gmail.com";
        public const string BtcAddress = "1CJxmubVycbZM7AofLgFz6E7oCiKajqhg5";
        public const string SpasiboUrl = "https://spasibomir.ru/pay/35492";

        [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            // no "insert disk" system dialogs for empty floppy / CD drives
            SetErrorMode(0x0001 | 0x8000);
            try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { Report(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Report(e.ExceptionObject as Exception); };

            Settings.Load();
            Lang.Code = Settings.Get("lang", Lang.DetectSystem());
            Theme.SetLight(Settings.Get("theme", "dark") == "light");
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);

            // headless report for scripts and schedulers: no window, the exit code tells the result
            if (args.Length > 0 && args[0].StartsWith("/report:", StringComparison.OrdinalIgnoreCase)) { Environment.Exit(Reports.Headless(args)); return; }
            if (args.Length > 0 && args[0].StartsWith("/snapshot:", StringComparison.OrdinalIgnoreCase)) { Environment.Exit(Fleet.HeadlessSnapshot(args[0].Substring(10).Trim('"'))); return; }
            if (args.Length > 0 && args[0].Equals("/growth", StringComparison.OrdinalIgnoreCase)) { Environment.Exit(Fleet.HeadlessGrowth(args)); return; }
            string start = args.Length > 0 ? args[0] : null;
            Application.Run(new MainForm(start));
        }

        static void Report(Exception ex)
        {
            if (ex == null) return;
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "ScanKet_error.log"),
                    DateTime.Now.ToString("s") + " " + ex + "\r\n\r\n", Encoding.UTF8);
            }
            catch { }
            try { NeonDialog.Info(null, Lang.T("error"), ex.Message, Theme.Red); } catch { }
        }
    }
}
