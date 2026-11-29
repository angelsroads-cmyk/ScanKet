// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Machine-readable reports (JSON) and the headless mode for scripts, schedulers and monitoring:
    /// ScanKet.exe /report:D:\ /out:report.json [/top:50] [/depth:3]  (or /out:report.csv). Exit code 0 = ok.</summary>
    public static class Reports
    {
        static string J(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }

        static string Iso(FsNode n) { return n.Modified == DateTime.MinValue ? "null" : J(n.Modified.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)); }

        static void Node(StringBuilder sb, FsNode n, int depth, int maxDepth, string ind)
        {
            sb.Append(ind).Append("{\"name\": ").Append(J(n.Parent == null ? n.FullPath : n.Name))
              .Append(", \"path\": ").Append(J(n.FullPath))
              .Append(", \"type\": ").Append(J(n.IsLink ? "link" : n.IsDir ? "dir" : "file"))
              .Append(", \"bytes\": ").Append(n.Size).Append(", \"allocated\": ").Append(n.Alloc)
              .Append(", \"files\": ").Append(n.Files).Append(", \"dirs\": ").Append(n.Dirs)
              .Append(", \"modified\": ").Append(Iso(n));
            if (n.Denied) sb.Append(", \"denied\": true");
            if (n.IsDir && n.Children != null && n.Children.Count > 0 && depth < maxDepth)
            {
                sb.Append(", \"children\": [\n");
                // folders, and files of at least 1 MB, keep the report readable
                var kids = new List<FsNode>();
                foreach (var c in n.Children) if (c.IsDir || c.Size >= 1048576) kids.Add(c);
                for (int i = 0; i < kids.Count; i++)
                {
                    Node(sb, kids[i], depth + 1, maxDepth, ind + "  ");
                    sb.Append(i < kids.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(ind).Append("]");
            }
            sb.Append("}");
        }

        public static string Json(FsNode root, int maxDepth, int top)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"tool\": \"ScanKet\", \"version\": ").Append(J(Program.Version))
              .Append(", \"created\": ").Append(J(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)))
              .Append(", \"computer\": ").Append(J(Environment.MachineName)).Append(",\n");
            sb.Append("  \"root\": ").Append(J(root.FullPath)).Append(", \"bytes\": ").Append(root.Size).Append(", \"allocated\": ").Append(root.Alloc)
              .Append(", \"files\": ").Append(root.Files).Append(", \"dirs\": ").Append(root.Dirs).Append(",\n");
            try
            {
                string vol = Path.GetPathRoot(root.FullPath);
                var di = new DriveInfo(vol);
                if (di.IsReady) sb.Append("  \"volume\": {\"name\": ").Append(J(vol)).Append(", \"label\": ").Append(J(di.VolumeLabel)).Append(", \"fs\": ").Append(J(di.DriveFormat))
                    .Append(", \"total\": ").Append(di.TotalSize).Append(", \"free\": ").Append(di.TotalFreeSpace).Append("},\n");
            }
            catch { }
            sb.Append("  \"largest_files\": [\n");
            var big = Scanner.LargestFiles(root, top);
            for (int i = 0; i < big.Count; i++)
                sb.Append("    {\"path\": ").Append(J(big[i].FullPath)).Append(", \"bytes\": ").Append(big[i].Size).Append(", \"allocated\": ").Append(big[i].Alloc)
                  .Append(", \"modified\": ").Append(Iso(big[i])).Append(i < big.Count - 1 ? "},\n" : "}\n");
            sb.Append("  ],\n  \"tree\":\n");
            Node(sb, root, 0, maxDepth, "  ");
            sb.Append("\n}\n");
            return sb.ToString();
        }

        public static void SaveJson(FsNode n, IWin32Window owner)
        {
            if (n == null || n.IsGroup) return;
            string safe = n.Name; foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            using (var d = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "ScanKet_" + (safe.Length > 40 ? safe.Substring(0, 40) : safe) + ".json" })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, Json(n, 4, 200), new UTF8Encoding(false));
                    NeonDialog.Saved(owner, "JSON", Lang.F("csv_saved", d.FileName), d.FileName, true);
                }
                catch (Exception ex) { NeonDialog.Info(owner, Lang.T("error"), ex.Message, Theme.Red); }
            }
        }

        /// <summary>Headless run: scan, write the report, exit. Returns the process exit code.</summary>
        public static int Headless(string[] args)
        {
            string path = null, outFile = null; int top = 50, depth = 3;
            foreach (var a in args)
            {
                string lo = a.ToLowerInvariant();
                if (lo.StartsWith("/report:")) path = a.Substring(8).Trim('"');
                else if (lo.StartsWith("/out:")) outFile = a.Substring(5).Trim('"');
                else if (lo.StartsWith("/top:")) int.TryParse(a.Substring(5), out top);
                else if (lo.StartsWith("/depth:")) int.TryParse(a.Substring(7), out depth);
            }
            if (string.IsNullOrEmpty(path)) return 2;
            if (path.StartsWith("@")) { try { path = Fleet.ReadList(path.Substring(1), null); } catch { return 3; } if (path.Length == 0) return 3; }
            try
            {
                foreach (var part in path.Split('|')) if (!Directory.Exists(part)) return 3;
                var sc = new Scanner();
                var root = sc.Scan(path);
                string text;
                if (outFile != null && outFile.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    var sb = new StringBuilder("path;type;bytes;allocated;files;dirs;modified\r\n");
                    var stack = new Stack<FsNode>(); stack.Push(root);
                    while (stack.Count > 0)
                    {
                        var x = stack.Pop();
                        if (x.IsDir || x.Size >= 1048576)
                            sb.Append('"').Append(x.FullPath.Replace("\"", "\"\"")).Append("\";").Append(x.IsDir ? "D" : "F").Append(';').Append(x.Size).Append(';').Append(x.Alloc)
                              .Append(';').Append(x.Files).Append(';').Append(x.Dirs).Append(';').Append(x.Modified == DateTime.MinValue ? "" : x.Modified.ToString("s")).Append("\r\n");
                        if (x.Children != null) foreach (var c in x.Children) stack.Push(c);
                    }
                    text = sb.ToString();
                }
                else text = Json(root, depth, top);
                if (string.IsNullOrEmpty(outFile)) outFile = Path.Combine(Environment.CurrentDirectory, "ScanKet_report.json");
                File.WriteAllText(outFile, text, new UTF8Encoding(false));
                return sc.Errors > 0 ? 1 : 0;   // 1 = done, but some folders were not readable
            }
            catch { return 4; }
        }

        // ---------------- owner and permissions ----------------
        public static void ShowAccess(FsNode n, IWin32Window owner)
        {
            if (n == null || n.IsGroup) return;
            string path = n.FullPath;
            var sb = new StringBuilder();
            try
            {
                FileSystemSecurity sec = n.IsDir ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
                string ownerName;
                try { ownerName = sec.GetOwner(typeof(NTAccount)).Value; } catch { ownerName = sec.GetOwner(typeof(SecurityIdentifier)).Value; }
                sb.Append(Lang.T("acl_owner")).Append(": ").Append(ownerName).Append("\n");
                sb.Append(Lang.T("acl_inherit")).Append(": ").Append(sec.AreAccessRulesProtected ? Lang.T("acl_off") : Lang.T("acl_on")).Append("\n\n");
                foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(NTAccount)))
                {
                    sb.Append(r.AccessControlType == AccessControlType.Allow ? "✔ " : "✖ ").Append(r.IdentityReference.Value)
                      .Append(" – ").Append(Rights(r.FileSystemRights));
                    if (r.IsInherited) sb.Append("  (").Append(Lang.T("acl_inherited")).Append(")");
                    sb.Append("\n");
                }
            }
            catch (Exception ex) { sb.Append(Lang.T("error")).Append(": ").Append(ex.Message); }
            NeonDialog.CopyText(owner, Lang.T("m_access") .TrimEnd('…') + " – " + n.Name, path + "\n\n" + sb.ToString());
        }

        static string Rights(FileSystemRights r)
        {
            if ((r & FileSystemRights.FullControl) == FileSystemRights.FullControl) return Lang.T("acl_full");
            if ((r & FileSystemRights.Modify) == FileSystemRights.Modify) return Lang.T("acl_modify");
            if ((r & FileSystemRights.ReadAndExecute) == FileSystemRights.ReadAndExecute) return Lang.T("acl_read");
            return r.ToString();
        }
    }
}
