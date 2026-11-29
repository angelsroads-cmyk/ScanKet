// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Confirmation before any deletion: shows exactly what goes away (path, size, files, folders, the largest
    /// contents), where it goes (Recycle Bin or nowhere), and needs an explicit click. "Cancel" is the default button,
    /// so an accidental Enter / Del / Space never deletes anything.</summary>
    public class DeleteDialog : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly FsNode node;
        readonly bool forever, noBin, big;
        readonly Color accent;
        readonly NeonButton bDelete, bCancel;
        readonly NeonCheck cSure;
        readonly List<FsNode> inside = new List<FsNode>();
        readonly int more;
        int listTop, noteTop, noteH;

        public static bool Ask(IWin32Window owner, FsNode n, bool forever)
        {
            using (var d = new DeleteDialog(n, forever))
            {
                if (owner == null) { d.StartPosition = FormStartPosition.CenterScreen; d.TopMost = true; }
                return d.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        /// <summary>True when the drive has no Recycle Bin (removable, network ...): "to Recycle Bin" is permanent there.</summary>
        public static bool NoRecycleBin(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(path)).DriveType != DriveType.Fixed; }
            catch { return true; }
        }

        DeleteDialog(FsNode n, bool forever)
        {
            node = n;
            noBin = NoRecycleBin(n.FullPath);
            this.forever = forever;
            big = n.Size >= 1L << 30 || n.Files >= 500;
            accent = forever || noBin ? Theme.Red : Theme.Orange;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Font(9.5f);

            if (n.IsDir && n.Children != null)
            {
                foreach (var c in n.Children) { if (inside.Count < 8) inside.Add(c); }
                more = Math.Max(0, n.Children.Count - inside.Count);
            }
            int W = Theme.S(620);
            listTop = Theme.S(170);
            int y = listTop;
            if (inside.Count > 0) y += Theme.S(26) + inside.Count * Theme.S(22) + (more > 0 ? Theme.S(22) : 0) + Theme.S(10);
            noteTop = y;
            using (var g = CreateGraphics())
                noteH = (int)Math.Ceiling(g.MeasureString(NoteText(), Theme.Font(9.5f), W - Theme.S(80)).Height) + Theme.S(24);
            y += noteH + Theme.S(12);

            if (big)
            {
                cSure = new NeonCheck { Accent = accent, Text = Lang.F("dc_sure", Theme.Size(n.Size)), BackColor = Color.Transparent };
                cSure.SetBounds(Theme.S(24), y, W - Theme.S(48), Theme.S(30));
                cSure.CheckedChanged += delegate { bDelete.Enabled = cSure.Checked; };
                Controls.Add(cSure);
                y += Theme.S(38);
            }
            y += Theme.S(4);
            int bh = Theme.S(40), bw = Theme.S(200);
            bCancel = new NeonButton { Text = Lang.T("cancel"), Primary = true, Accent = Theme.Cyan, DialogResult = DialogResult.Cancel };
            bDelete = new NeonButton { Text = Lang.T(forever || noBin ? "dc_btn_forever" : "dc_btn_recycle"), Icon = IconKind.Trash, Accent = accent };
            bCancel.SetBounds(W - Theme.S(24) - bw, y, bw, bh);
            bDelete.SetBounds(bCancel.Left - Theme.S(12) - bw, y, bw, bh);
            bDelete.Enabled = !big;
            bDelete.Click += delegate { DialogResult = DialogResult.Yes; };
            Controls.Add(bDelete); Controls.Add(bCancel);
            AcceptButton = bCancel;   // Enter = Cancel
            CancelButton = bCancel;
            ClientSize = new Size(W, y + bh + Theme.S(20));
        }

        string NoteText()
        {
            string s = forever ? Lang.T("dc_note_forever") : noBin ? Lang.T("dc_note_nobin") : Lang.T("dc_note_recycle");
            return s + "\n" + Lang.F("dc_note_log", FileOps.Pretty(DeleteLog.FilePath));
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); bCancel.Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            var r = ClientRectangle;
            using (var b = new LinearGradientBrush(r, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, r);
            using (var path = Theme.Round(new RectangleF(1.5f, 1.5f, r.Width - 3, r.Height - 3), Theme.Sf(10)))
                Theme.Glow(g, path, accent, 1.6f, 60);
            float x = Theme.Sf(24), w = r.Width - Theme.Sf(48);
            Icons.Draw(g, IconKind.Trash, new RectangleF(x, Theme.Sf(18), Theme.Sf(26), Theme.Sf(26)), accent);
            Theme.GlowText(g, Lang.T(forever || noBin ? "dc_title_forever" : "dc_title_recycle"), Theme.Font(13f, true), accent, new PointF(x + Theme.Sf(36), Theme.Sf(16)), 80);

            // what
            var box = new RectangleF(x, Theme.Sf(60), w, Theme.Sf(96));
            using (var p = Theme.Round(box, Theme.Sf(8)))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.A(accent, 120), 1.2f)) g.DrawPath(pen, p);
            }
            float ix = box.X + Theme.Sf(14);
            Icons.Draw(g, node.IsDir ? IconKind.Folder : IconKind.Info, new RectangleF(ix, box.Y + Theme.Sf(12), Theme.Sf(22), Theme.Sf(22)), node.IsDir ? Theme.Yellow : Theme.Cyan);
            Theme.Text1(g, Lang.T(node.IsDir ? "lg_dir" : "lg_file") + ":  " + node.Name, Theme.Font(11f, true), Theme.Hi,
                new RectangleF(ix + Theme.Sf(32), box.Y + Theme.Sf(8), box.Width - Theme.Sf(60), Theme.Sf(28)));
            Theme.Text1(g, node.FullPath, Theme.Font(8.5f), Theme.TextDim, new RectangleF(ix, box.Y + Theme.Sf(38), box.Width - Theme.Sf(28), Theme.Sf(20)));
            string stats = Theme.Size(node.Size);
            if (node.IsDir) stats += "  ·  " + Lang.F("dc_files", Theme.Count(node.Files)) + "  ·  " + Lang.F("dc_dirs", Theme.Count(node.Dirs));
            DateTime m = node.Modified;
            if (m != DateTime.MinValue) stats += "  ·  " + m.ToString("g");
            Theme.Text1(g, stats, Theme.Font(10f, true), accent, new RectangleF(ix, box.Y + Theme.Sf(62), box.Width - Theme.Sf(28), Theme.Sf(24)));

            // largest contents
            if (inside.Count > 0)
            {
                float y = listTop;
                Theme.Text1(g, Lang.T("dc_inside"), Theme.Font(9f, true), Theme.Cyan, new RectangleF(x, y, w, Theme.Sf(24)));
                y += Theme.Sf(26);
                foreach (var c in inside)
                {
                    if (c.IsDir) Icons.Draw(g, IconKind.Folder, new RectangleF(x + Theme.Sf(8), y + Theme.Sf(3), Theme.Sf(16), Theme.Sf(16)), Theme.Yellow);
                    Theme.Text1(g, c.Name, Theme.Font(9f), Theme.Text, new RectangleF(x + Theme.Sf(30), y, w * 0.72f - Theme.Sf(22), Theme.Sf(22)));
                    Theme.Text1(g, Theme.Size(c.Size), Theme.Font(9f, true), Theme.TextDim, new RectangleF(x + w * 0.72f, y, w * 0.28f - Theme.Sf(4), Theme.Sf(22)), StringAlignment.Far);
                    y += Theme.Sf(22);
                }
                if (more > 0) Theme.Text1(g, Lang.F("dc_more", Theme.Count(more)), Theme.Font(9f), Theme.TextDim, new RectangleF(x + Theme.Sf(8), y, w, Theme.Sf(22)));
            }

            // where it goes
            var nr = new RectangleF(x, noteTop, w, noteH);
            using (var p = Theme.Round(nr, Theme.Sf(8)))
            using (var b = new SolidBrush(Theme.A(accent, Theme.Light ? 30 : 38))) g.FillPath(b, p);
            Theme.TextWrap(g, NoteText(), Theme.Font(9.5f), Theme.Text, new RectangleF(nr.X + Theme.Sf(14), nr.Y + Theme.Sf(10), nr.Width - Theme.Sf(28), nr.Height - Theme.Sf(14)));
        }
    }

    /// <summary>Journal of every deletion made from ScanKet: date, mode, result, size and the list of removed files.</summary>
    public static class DeleteLog
    {
        const int MaxFiles = 5000;
        const long MaxBytes = 8L * 1024 * 1024;

        public static string FilePath
        {
            get
            {
                string dir = Path.GetDirectoryName(Settings.FilePath ?? "");
                if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScanKet");
                return Path.Combine(dir, "ScanKet_deletions.log");
            }
        }

        public static void Write(FsNode n, string mode, bool ok, string error)
        {
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    string old = path + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                }
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\t').Append(mode).Append('\t').Append(ok ? "OK" : "FAILED")
                  .Append('\t').Append(Theme.Size(n.Size)).Append(" (").Append(n.Size).Append(" B)");
                if (n.IsDir) sb.Append('\t').Append(n.Files).Append(" files, ").Append(n.Dirs).Append(" folders");
                sb.Append('\t').Append(n.FullPath);
                if (!string.IsNullOrEmpty(error)) sb.Append("\t").Append(error.Replace('\r', ' ').Replace('\n', ' '));
                sb.Append("\r\n");
                if (ok && n.IsDir)
                {
                    int count = 0; long rest = 0;
                    var stack = new Stack<FsNode>();
                    stack.Push(n);
                    while (stack.Count > 0)
                    {
                        var x = stack.Pop();
                        if (x.Children != null) { for (int i = x.Children.Count - 1; i >= 0; i--) stack.Push(x.Children[i]); continue; }
                        if (x.IsGroup) continue;
                        if (count < MaxFiles) { sb.Append("\t\t").Append(x.Size).Append('\t').Append(x.FullPath).Append("\r\n"); count++; }
                        else rest++;
                    }
                    if (rest > 0) sb.Append("\t\t... +").Append(rest).Append(" files\r\n");
                }
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        /// <summary>Appends ready text (used by the duplicate finder).</summary>
        public static void WriteText(string text)
        {
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, text, new UTF8Encoding(true));
            }
            catch { }
        }

        /// <summary>Opens the journal in the default text editor (creates an empty one first).</summary>
        public static void Open(IWin32Window owner)
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, "# ScanKet – deletion journal / журнал удалений\r\n", new UTF8Encoding(true));
                }
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { NeonDialog.Info(owner, Lang.T("error"), ex.Message, Theme.Red); }
        }
    }
}
