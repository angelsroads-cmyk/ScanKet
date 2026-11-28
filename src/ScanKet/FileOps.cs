// ScanKet - © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using VbFs = Microsoft.VisualBasic.FileIO.FileSystem;
using Microsoft.VisualBasic.FileIO;

namespace ScanKet
{
    /// <summary>File and folder operations with safety checks.</summary>
    public static class FileOps
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize; public uint fMask; public IntPtr hwnd;
            public string lpVerb, lpFile, lpParameters, lpDirectory;
            public int nShow; public IntPtr hInstApp, lpIDList; public string lpClass;
            public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIcon, hProcess;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

        static string Norm(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant(); } catch { return (p ?? "").TrimEnd('\\').ToLowerInvariant(); }
        }

        /// <summary>Locations that must never be deleted, moved or renamed.</summary>
        public static bool IsProtected(string path)
        {
            string p = Norm(path);
            if (p.Length <= 2) return true;                                   // "c:" - drive root
            if (Path.GetPathRoot(path) != null && Norm(Path.GetPathRoot(path)) == p) return true;
            var list = new List<string>();
            Action<Environment.SpecialFolder> add = delegate(Environment.SpecialFolder f)
            {
                try { string s = Environment.GetFolderPath(f); if (!string.IsNullOrEmpty(s)) list.Add(Norm(s)); } catch { }
            };
            add(Environment.SpecialFolder.Windows);
            add(Environment.SpecialFolder.System);
            add(Environment.SpecialFolder.ProgramFiles);
            add(Environment.SpecialFolder.ProgramFilesX86);
            add(Environment.SpecialFolder.UserProfile);
            add(Environment.SpecialFolder.ApplicationData);
            add(Environment.SpecialFolder.LocalApplicationData);
            add(Environment.SpecialFolder.CommonApplicationData);
            add(Environment.SpecialFolder.Desktop);
            add(Environment.SpecialFolder.MyDocuments);
            string up = Environment.GetEnvironmentVariable("USERPROFILE");
            if (!string.IsNullOrEmpty(up)) list.Add(Norm(Path.Combine(Path.GetDirectoryName(up) ?? up, "")));
            foreach (var s in list)
            {
                if (p == s) return true;
                // anything inside the Windows folder is off-limits
            }
            string win = Norm(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (win.Length > 2 && (p == win || p.StartsWith(win + "\\"))) return true;
            string self = Norm(Path.GetDirectoryName(Application.ExecutablePath));
            if (p == self || self.StartsWith(p + "\\")) return true;          // the program's own folder or its parents
            string name = Path.GetFileName(p);
            if (name == "system volume information" || name == "$recycle.bin" || name == "pagefile.sys" || name == "hiberfil.sys" || name == "swapfile.sys") return true;
            return false;
        }

        static bool Guard(FsNode n, IWin32Window owner)
        {
            if (n == null || n.IsGroup) return false;
            if (n.Parent == null || IsProtected(n.FullPath))
            {
                NeonDialog.Info(owner, Lang.T("error"), Lang.F("protected", n.FullPath), Theme.Red);
                return false;
            }
            return true;
        }

        static bool Exists(FsNode n)
        {
            string p = n.FullPath;
            return n.IsDir ? Directory.Exists(p) : File.Exists(p);
        }

        static void Fail(IWin32Window owner, Exception ex)
        {
            if (ex is OperationCanceledException) return;
            NeonDialog.Info(owner, Lang.T("error"), ex.Message, Theme.Red);
        }

        public static void Open(FsNode n, IWin32Window owner)
        {
            try { Process.Start(new ProcessStartInfo(n.FullPath) { UseShellExecute = true }); }
            catch (Exception ex) { Fail(owner, ex); }
        }

        public static void ShowInExplorer(FsNode n, IWin32Window owner)
        {
            try
            {
                if (n.Parent == null) Process.Start("explorer.exe", "\"" + n.FullPath + "\"");
                else Process.Start("explorer.exe", "/select,\"" + n.FullPath + "\"");
            }
            catch (Exception ex) { Fail(owner, ex); }
        }

        public static void CommandPrompt(FsNode n, IWin32Window owner)
        {
            try
            {
                string dir = n.IsDir ? n.FullPath : Path.GetDirectoryName(n.FullPath);
                if (dir.Length == 2) dir += "\\";
                Process.Start(new ProcessStartInfo("cmd.exe") { WorkingDirectory = dir, UseShellExecute = true });
            }
            catch (Exception ex) { Fail(owner, ex); }
        }

        public static void CopyPath(FsNode n)
        {
            try { Clipboard.SetText(n.FullPath); } catch { }
        }

        public static void Properties(FsNode n, IWin32Window owner)
        {
            var info = new SHELLEXECUTEINFO();
            info.cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO));
            info.fMask = 0x0000000C; // SEE_MASK_INVOKEIDLIST
            info.lpVerb = "properties";
            info.lpFile = n.FullPath;
            info.nShow = 5;
            info.hwnd = owner != null ? owner.Handle : IntPtr.Zero;
            ShellExecuteEx(ref info);
        }

        /// <summary>Moves to Recycle Bin through the Windows shell (the shell shows its own confirmation).</summary>
        public static bool Recycle(FsNode n, IWin32Window owner)
        {
            if (!Guard(n, owner)) return false;
            try
            {
                if (n.IsDir) VbFs.DeleteDirectory(n.FullPath, UIOption.AllDialogs, RecycleOption.SendToRecycleBin);
                else VbFs.DeleteFile(n.FullPath, UIOption.AllDialogs, RecycleOption.SendToRecycleBin);
            }
            catch (Exception ex) { Fail(owner, ex); }
            return !Exists(n);
        }

        public static bool DeleteForever(FsNode n, IWin32Window owner)
        {
            if (!Guard(n, owner)) return false;
            if (!NeonDialog.Confirm(owner, Lang.T("m_delete").TrimEnd('…'), Lang.F("confirm_delete", n.FullPath), Theme.Red)) return false;
            try
            {
                if (n.IsDir) VbFs.DeleteDirectory(n.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.DeletePermanently);
                else VbFs.DeleteFile(n.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.DeletePermanently);
            }
            catch (Exception ex) { Fail(owner, ex); }
            return !Exists(n);
        }

        static string PickFolder(IWin32Window owner, string title)
        {
            using (var d = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true })
                return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
        }

        public static bool CopyTo(FsNode n, IWin32Window owner)
        {
            if (n == null || n.IsGroup) return false;
            string dest = PickFolder(owner, Lang.T("m_copyto"));
            if (dest == null) return false;
            try
            {
                string target = Path.Combine(dest, n.Name);
                if (n.IsDir) VbFs.CopyDirectory(n.FullPath, target, UIOption.AllDialogs);
                else VbFs.CopyFile(n.FullPath, target, UIOption.AllDialogs);
                return true;
            }
            catch (Exception ex) { Fail(owner, ex); return false; }
        }

        public static bool MoveTo(FsNode n, IWin32Window owner)
        {
            if (!Guard(n, owner)) return false;
            string dest = PickFolder(owner, Lang.T("m_moveto"));
            if (dest == null) return false;
            try
            {
                string target = Path.Combine(dest, n.Name);
                if (n.IsDir) VbFs.MoveDirectory(n.FullPath, target, UIOption.AllDialogs);
                else VbFs.MoveFile(n.FullPath, target, UIOption.AllDialogs);
            }
            catch (Exception ex) { Fail(owner, ex); }
            return !Exists(n);
        }

        public static bool Rename(FsNode n, IWin32Window owner)
        {
            if (!Guard(n, owner)) return false;
            string name = NeonDialog.Input(owner, Lang.T("m_rename").TrimEnd('…'), Lang.T("new_name"), n.Name);
            if (name == null) return false;
            name = name.Trim();
            if (name.Length == 0 || name == n.Name) return false;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
            {
                NeonDialog.Info(owner, Lang.T("error"), Lang.T("bad_name"), Theme.Red);
                return false;
            }
            try
            {
                string src = n.FullPath;
                string dst = Path.Combine(Path.GetDirectoryName(src), name);
                if (n.IsDir) Directory.Move(src, dst); else File.Move(src, dst);
                n.Name = name;
                return true;
            }
            catch (Exception ex) { Fail(owner, ex); return false; }
        }

        public static void Sha256(FsNode n, IWin32Window owner, Action<string> status)
        {
            if (n == null || n.IsDir || n.IsGroup) return;
            string path = n.FullPath;
            var form = owner as Form;
            status(Lang.T("calc") + " " + n.Name);
            var t = new Thread(delegate()
            {
                string result;
                try
                {
                    using (var fs = OpenRead(path))
                    using (var sha = SHA256.Create())
                    {
                        byte[] h = sha.ComputeHash(fs);
                        var sb = new StringBuilder();
                        foreach (byte b in h) sb.Append(b.ToString("x2"));
                        result = sb.ToString();
                    }
                }
                catch (Exception ex) { result = "! " + ex.Message; }
                if (form != null && !form.IsDisposed)
                    form.BeginInvoke((MethodInvoker)delegate
                    {
                        status(Lang.T("ready"));
                        NeonDialog.CopyText(owner, "SHA-256", n.Name + "\n\n" + result);
                    });
            });
            t.IsBackground = true;
            t.Start();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);

        /// <summary>.NET 4.0 FileStream rejects "\\?\" paths ("Illegal characters in path"),
        /// so long paths are opened through CreateFileW and wrapped in a FileStream.</summary>
        static FileStream OpenRead(string path)
        {
            if (path.Length < 248) return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20);
            var h = CreateFile(Scanner.LongPath(path), 0x80000000, 0x7, IntPtr.Zero, 3, 0x08000000 /* sequential scan */, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                h.Dispose();
                throw new IOException(new System.ComponentModel.Win32Exception(err).Message);
            }
            return new FileStream(h, FileAccess.Read, 1 << 20);
        }

        /// <summary>Windows tools for the quick buttons. All of them exist from XP to 11.</summary>
        public static void OpenSystem(string what, IWin32Window owner)
        {
            try
            {
                switch (what)
                {
                    case "pc": Process.Start("explorer.exe", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"); break;
                    case "apps": Process.Start("control.exe", "appwiz.cpl"); break;
                    case "mgmt": Process.Start(new ProcessStartInfo("compmgmt.msc") { UseShellExecute = true }); break;
                    case "bin": Process.Start("explorer.exe", "::{645FF040-5081-101B-9F08-00AA002F954E}"); break;
                    case "cleanmgr":
                        {
                            // %windir%\system32\cleanmgr.exe - Windows' own Disk Cleanup
                            string exe = Shell.Sys("cleanmgr.exe");
                            if (!File.Exists(exe)) throw new FileNotFoundException(exe);
                            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                            break;
                        }
                }
            }
            catch (System.ComponentModel.Win32Exception ex) { if (ex.NativeErrorCode != 1223) Fail(owner, ex); }  // 1223 = UAC cancelled
            catch (Exception ex) { Fail(owner, ex); }
        }

        static string Csv(string s)
        {
            s = s ?? "";
            // neutralise spreadsheet formula injection and quote
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static void ExportCsv(FsNode n, IWin32Window owner)
        {
            if (n == null || n.IsGroup) return;
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "ScanKet_" + MakeSafe(n.Name) + ".csv" })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    using (var w = new StreamWriter(d.FileName, false, new UTF8Encoding(true)))
                    {
                        w.WriteLine("Path;Type;Bytes;Size;Files;Folders;Modified");
                        var stack = new Stack<FsNode>();
                        stack.Push(n);
                        while (stack.Count > 0)
                        {
                            var x = stack.Pop();
                            // all folders and every file >= 1 MB (keeps reports readable)
                            if (x.IsDir || x.Size >= 1048576 || x.Parent == n)
                                w.WriteLine(string.Join(";", new[] {
                                    Csv(x.FullPath), x.IsDir ? "D" : "F", x.Size.ToString(), Csv(Theme.Size(x.Size)),
                                    x.Files.ToString(), x.Dirs.ToString(), x.Modified == DateTime.MinValue ? "" : x.Modified.ToString("yyyy-MM-dd HH:mm") }));
                            if (x.Children != null) for (int i = x.Children.Count - 1; i >= 0; i--) stack.Push(x.Children[i]);
                        }
                    }
                    NeonDialog.Info(owner, "CSV", Lang.F("csv_saved", d.FileName), Theme.Lime);
                }
                catch (Exception ex) { Fail(owner, ex); }
            }
        }

        static string MakeSafe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }
    }
}
