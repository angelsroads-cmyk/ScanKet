// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Per-row data of a neon table: optional check box, colour and payload.</summary>
    public class RowTag
    {
        public bool HasCheck, Check = true, Bold;
        public Color? Color;
        public object Data;
    }

    /// <summary>Owner-drawn ListView in the ScanKet style; rows may carry a check box in the first column.</summary>
    public static class NeonList
    {
        public static ListView Create()
        {
            var list = new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None,
                BackColor = Theme.Panel, ForeColor = Theme.Text, OwnerDraw = true, Font = Theme.Font(9f),
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (var b = new SolidBrush(Theme.PanelHi)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var pen = new Pen(Theme.Pink)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Theme.Text1(e.Graphics, e.Header.Text, Theme.Font(8.5f, true), Theme.Cyan, new RectangleF(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    e.Header.TextAlign == HorizontalAlignment.Right ? StringAlignment.Far : StringAlignment.Near);
            };
            Decorate(list);
            list.DrawItem += delegate { };
            list.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e) { DrawCell(list, e); };
            list.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                var hit = list.HitTest(e.Location);
                if (hit.Item == null) return;
                var t = hit.Item.Tag as RowTag;
                if (t != null && t.HasCheck && e.X < hit.Item.Bounds.X + Theme.S(28))
                {
                    t.Check = !t.Check;
                    list.Invalidate(hit.Item.Bounds);
                    if (CheckChanged != null) CheckChanged(list);
                }
            };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Space) return;
                foreach (ListViewItem it in list.SelectedItems)
                {
                    var t = it.Tag as RowTag;
                    if (t != null && t.HasCheck) t.Check = !t.Check;
                }
                list.Invalidate();
                if (CheckChanged != null) CheckChanged(list);
                e.Handled = true;
            };
            return list;
        }

        public static event Action<ListView> CheckChanged;

        /// <summary>Theme the parts Windows draws itself: header strip right of the last column and the scroll bar.</summary>
        public static void Decorate(ListView list)
        {
            HeaderFill.Attach(list);
            NeonScroll.Attach(list);
        }

        static void DrawCell(ListView list, DrawListViewSubItemEventArgs e)
        {
            var g = e.Graphics;
            var t = e.Item.Tag as RowTag;
            Color bg = e.Item.Selected ? Theme.Sel : (e.ItemIndex % 2 == 0 ? Theme.Panel : Theme.PanelHi);
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            float x = e.Bounds.X + Theme.Sf(6);
            if (e.ColumnIndex == 0 && t != null && t.HasCheck)
            {
                Theme.Smooth(g);
                float box = Math.Min(Theme.Sf(15), e.Bounds.Height - 4);
                var br = new RectangleF(x, e.Bounds.Y + (e.Bounds.Height - box) / 2, box, box);
                using (var p = Theme.Round(br, Theme.Sf(3)))
                {
                    using (var b = new SolidBrush(t.Check ? Theme.A(Theme.Pink, 80) : Theme.PanelHi)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.A(Theme.Pink, 200), 1.2f)) g.DrawPath(pen, p);
                }
                if (t.Check) Icons.Draw(g, IconKind.Check, br, Theme.Hi);
                x += box + Theme.Sf(8);
            }
            Color fg = t != null && t.Color.HasValue ? t.Color.Value : (e.ColumnIndex == 0 ? Theme.Cyan : Theme.Text);
            var al = list.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? StringAlignment.Far : StringAlignment.Near;
            Theme.Text1(g, e.SubItem.Text, Theme.Font(9f, t != null && t.Bold), fg, new RectangleF(x, e.Bounds.Y, e.Bounds.Right - x - Theme.Sf(6), e.Bounds.Height), al);
        }

        /// <summary>Column 'fill' takes whatever width is left so the table always fills its frame.</summary>
        public static void Fit(ListView list, int fill)
        {
            int n = list.Columns.Count;
            if (n == 0 || fill < 0 || fill >= n) return;
            int used = 0;
            for (int i = 0; i < n; i++) if (i != fill) used += list.Columns[i].Width;
            // reserve room for the scroll bar only when the rows do not fit
            bool scroll = false;
            try
            {
                // GetItemRect needs a created window handle (a list that was never shown has none yet)
                if (list.IsHandleCreated && list.Items.Count > 0)
                    scroll = (long)list.GetItemRect(0).Height * (list.Items.Count + 1) > list.ClientSize.Height;
                else scroll = list.Items.Count * (long)Theme.S(20) > list.ClientSize.Height;
            }
            catch { scroll = true; }
            int sb = scroll ? SystemInformation.VerticalScrollBarWidth + 2 : 2;
            list.Columns[fill].Width = Math.Max(Theme.S(120), list.ClientSize.Width - used - sb);
        }
    }

    /// <summary>Neon vertical scroll bar laid over the native one of a ListView / RichTextBox / scrollable Panel.
    /// The native bar keeps working underneath (keyboard, wheel); this one shows the position and takes the mouse.</summary>
    public class NeonScroll : NeonControl
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SCROLLINFO { public uint cbSize, fMask; public int nMin, nMax; public uint nPage; public int nPos, nTrackPos; }
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SCROLLINFO si);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);

        readonly Control target;
        readonly Timer timer = new Timer { Interval = 120 };
        int min, max, page, pos, headerH;
        bool hover, drag;
        float dragOffset;

        /// <summary>Adds the bar as soon as the control has a parent.</summary>
        public static void Attach(Control target)
        {
            if (target.Parent != null) { Create(target); return; }
            EventHandler h = null;
            h = delegate { if (target.Parent == null) return; target.ParentChanged -= h; Create(target); };
            target.ParentChanged += h;
        }

        static void Create(Control target)
        {
            var s = new NeonScroll(target);
            target.Parent.Controls.Add(s);
            s.BringToFront();
            s.Sync();
        }

        NeonScroll(Control target)
        {
            this.target = target;
            Visible = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, false);
            timer.Tick += delegate { Sync(); };
            timer.Start();
            EventHandler sync = delegate { Sync(); };
            target.LocationChanged += sync; target.SizeChanged += sync; target.VisibleChanged += sync;
            target.Disposed += delegate { timer.Stop(); try { if (Parent != null) Parent.Controls.Remove(this); } catch { } Dispose(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

        void Sync()
        {
            if (target.IsDisposed || !target.IsHandleCreated) { if (Visible) Visible = false; return; }
            int style = GetWindowLong(target.Handle, -16);
            bool has = target.Visible && (style & 0x200000) != 0;              // WS_VSCROLL
            if (!has) { if (Visible) Visible = false; return; }
            var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf(typeof(SCROLLINFO)), fMask = 0x17 };
            if (!GetScrollInfo(target.Handle, 1, ref si)) { if (Visible) Visible = false; return; }
            int hbar = (style & 0x100000) != 0 ? SystemInformation.HorizontalScrollBarHeight : 0;   // WS_HSCROLL
            int w = SystemInformation.VerticalScrollBarWidth;
            var b = new Rectangle(target.Right - w, target.Top, w, target.Height - hbar);
            if (Bounds != b) Bounds = b;
            int hh = 0;
            var lv = target as ListView;
            if (lv != null && lv.View == View.Details && lv.HeaderStyle != ColumnHeaderStyle.None)
            {
                IntPtr hdr = SendMessage(lv.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero);   // LVM_GETHEADER
                RECT r;
                if (hdr != IntPtr.Zero && GetWindowRect(hdr, out r)) hh = r.B - r.T;
            }
            bool changed = si.nMin != min || si.nMax != max || (int)si.nPage != page || si.nPos != pos || hh != headerH;
            min = si.nMin; max = si.nMax; page = (int)si.nPage; pos = si.nPos; headerH = hh;
            if (!Visible) { Visible = true; BringToFront(); }
            if (changed) Invalidate();
        }

        RectangleF Track { get { float t = headerH + Theme.Sf(2); return new RectangleF(0, t, Width, Height - t - Theme.Sf(2)); } }

        RectangleF Thumb
        {
            get
            {
                var tr = Track;
                int range = Math.Max(1, max - min + 1);
                float len = Math.Max(Theme.Sf(24), tr.Height * Math.Min(1f, page / (float)range));
                int span = Math.Max(1, range - page);
                float top = tr.Y + (tr.Height - len) * Math.Max(0, Math.Min(1, (pos - min) / (float)span));
                return new RectangleF(Theme.Sf(3), top, Width - Theme.Sf(6), len);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            Color back = target.BackColor.A == 255 ? target.BackColor : Theme.Panel;
            g.Clear(back);
            if (headerH > 0)
                using (var b = new SolidBrush(Theme.PanelHi)) g.FillRectangle(b, 0, 0, Width, headerH);
            if (headerH > 0)
                using (var pen = new Pen(Theme.Pink)) g.DrawLine(pen, 0, headerH - 1, Width, headerH - 1);
            var tr = Track;
            using (var p = Theme.Round(new RectangleF(Width / 2f - Theme.Sf(1.5f), tr.Y, Theme.Sf(3), tr.Height), Theme.Sf(1.5f)))
            using (var b = new SolidBrush(Theme.A(Theme.Purple, 60))) g.FillPath(b, p);
            var th = Thumb;
            Color c = drag ? Theme.Pink : hover ? Theme.Cyan : Theme.A(Theme.Cyan, 200);
            using (var p = Theme.Round(th, Math.Min(th.Width, th.Height) / 2))
            {
                using (var b = new LinearGradientBrush(th, Theme.A(Theme.Pink, hover || drag ? 210 : 150), Theme.A(Theme.Cyan, hover || drag ? 210 : 150), LinearGradientMode.Vertical))
                    g.FillPath(b, p);
                Theme.Glow(g, p, c, 1.1f, hover || drag ? 80 : 45);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var th = Thumb;
            if (th.Contains(e.Location)) { drag = true; dragOffset = e.Y - th.Y; Capture = true; Invalidate(); return; }
            if (e.Y < headerH) return;
            ScrollTo(e.Y < th.Y ? pos - Math.Max(1, page) : pos + Math.Max(1, page));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!drag) return;
            var tr = Track; var th = Thumb;
            float free = Math.Max(1, tr.Height - th.Height);
            float f = Math.Max(0, Math.Min(1, (e.Y - dragOffset - tr.Y) / free));
            int range = max - min + 1;
            ScrollTo(min + (int)Math.Round(f * Math.Max(0, range - page)));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (drag) { drag = false; Capture = false; Invalidate(); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            ScrollTo(pos - Math.Sign(e.Delta) * lines);
        }

        void ScrollTo(int p)
        {
            int last = Math.Max(min, max - Math.Max(0, page - 1));
            p = Math.Max(min, Math.Min(last, p));
            if (p == pos) return;
            var lv = target as ListView;
            var sc = target as ScrollableControl;
            if (lv != null)
            {
                int ih = Theme.S(18);
                try { if (lv.Items.Count > 0) ih = lv.GetItemRect(0).Height; } catch { }
                SendMessage(lv.Handle, 0x1014, IntPtr.Zero, (IntPtr)((p - pos) * ih));   // LVM_SCROLL: pixels
            }
            else if (sc != null) sc.AutoScrollPosition = new Point(-sc.AutoScrollPosition.X, p);
            else
            {
                SendMessage(target.Handle, 0x115, (IntPtr)((p << 16) | 4), IntPtr.Zero);   // WM_VSCROLL, SB_THUMBPOSITION
                SendMessage(target.Handle, 0x115, (IntPtr)8, IntPtr.Zero);                 // SB_ENDSCROLL
            }
            Sync();
        }
    }

    /// <summary>Paints the empty part of a ListView header (right of the last column) in the theme colour –
    /// otherwise Windows leaves a white strip there.</summary>
    public class HeaderFill : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);

        public static void Attach(ListView lv)
        {
            EventHandler h = delegate
            {
                IntPtr hdr = SendMessage(lv.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero);   // LVM_GETHEADER
                if (hdr != IntPtr.Zero) new HeaderFill().AssignHandle(hdr);
            };
            if (lv.IsHandleCreated) h(lv, EventArgs.Empty); else lv.HandleCreated += h;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0F) Fill();            // WM_PAINT
            else if (m.Msg == 0x82) ReleaseHandle(); // WM_NCDESTROY
        }

        void Fill()
        {
            try
            {
                RECT rc;
                GetClientRect(Handle, out rc);
                int n = (int)SendMessage(Handle, 0x1200, IntPtr.Zero, IntPtr.Zero);   // HDM_GETITEMCOUNT
                int right = 0;
                for (int i = 0; i < n; i++)
                {
                    var r = new RECT();
                    SendMessage(Handle, 0x1207, (IntPtr)i, ref r);                    // HDM_GETITEMRECT
                    right = Math.Max(right, r.R);
                }
                if (right >= rc.R) return;
                using (var g = Graphics.FromHwnd(Handle))
                {
                    using (var b = new SolidBrush(Theme.PanelHi)) g.FillRectangle(b, right, 0, rc.R - right, rc.B);
                    using (var pen = new Pen(Theme.Pink)) g.DrawLine(pen, right, rc.B - 1, rc.R, rc.B - 1);
                }
            }
            catch { }
        }
    }

    /// <summary>Copy table rows to the clipboard (tab-separated, pastes straight into Excel) and save tables as CSV.</summary>
    public static class TableExport
    {
        static string Cell(ListViewItem it, int col)
        {
            string s = col < it.SubItems.Count ? it.SubItems[col].Text : "";
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        /// <summary>Selected rows (all rows when nothing is selected) with the header line, tab-separated.</summary>
        public static int Copy(ListView list)
        {
            var rows = new List<ListViewItem>();
            foreach (ListViewItem it in list.SelectedItems) rows.Add(it);
            if (rows.Count == 0) foreach (ListViewItem it in list.Items) rows.Add(it);
            if (rows.Count == 0) return 0;
            rows.Sort(delegate(ListViewItem a, ListViewItem b) { return a.Index.CompareTo(b.Index); });
            var sb = new StringBuilder();
            for (int c = 0; c < list.Columns.Count; c++) sb.Append(c > 0 ? "\t" : "").Append(list.Columns[c].Text);
            sb.Append("\r\n");
            foreach (var it in rows)
            {
                for (int c = 0; c < list.Columns.Count; c++) sb.Append(c > 0 ? "\t" : "").Append(Cell(it, c));
                sb.Append("\r\n");
            }
            try { Clipboard.SetText(sb.ToString()); } catch { return 0; }
            return rows.Count;
        }

        static string Csv(string s)
        {
            s = s ?? "";
            // neutralise spreadsheet formula injection and quote
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Saves all rows to a CSV file (";" separator, UTF-8 with BOM – opens correctly in Excel).</summary>
        public static void SaveCsv(ListView list, IWin32Window owner, string fileName)
        {
            if (list.Items.Count == 0) return;
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = fileName + "_" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv" })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    var sb = new StringBuilder();
                    for (int c = 0; c < list.Columns.Count; c++) sb.Append(c > 0 ? ";" : "").Append(Csv(list.Columns[c].Text));
                    sb.Append("\r\n");
                    foreach (ListViewItem it in list.Items)
                    {
                        for (int c = 0; c < list.Columns.Count; c++) sb.Append(c > 0 ? ";" : "").Append(Csv(Cell(it, c)));
                        sb.Append("\r\n");
                    }
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                    NeonDialog.Saved(owner, "CSV", Lang.F("csv_saved", d.FileName), d.FileName, true);
                }
                catch (Exception ex) { NeonDialog.Info(owner, Lang.T("error"), ex.Message, Theme.Red); }
            }
        }

        /// <summary>Ctrl+C / Ctrl+A and a right-click menu (copy, select all, save CSV) for any table.</summary>
        public static void Attach(ListView list, IWin32Window owner, string fileName, Action<int> copied)
        {
            list.MultiSelect = true;
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C) { int n = Copy(list); if (copied != null) copied(n); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.A) { foreach (ListViewItem it in list.Items) it.Selected = true; e.Handled = true; }
            };
            var m = new ContextMenuStrip { Renderer = new NeonRenderer(), Font = Theme.Font(9.5f), ShowImageMargin = false };
            var copy = new ToolStripMenuItem(Lang.T("tbl_copy")) { ForeColor = Theme.Text, ShortcutKeyDisplayString = "Ctrl+C" };
            copy.Click += delegate { int n = Copy(list); if (copied != null) copied(n); };
            var all = new ToolStripMenuItem(Lang.T("tbl_select_all")) { ForeColor = Theme.Text, ShortcutKeyDisplayString = "Ctrl+A" };
            all.Click += delegate { foreach (ListViewItem it in list.Items) it.Selected = true; };
            var csv = new ToolStripMenuItem(Lang.T("tbl_csv")) { ForeColor = Theme.Text };
            csv.Click += delegate { SaveCsv(list, owner, fileName); };
            m.Items.AddRange(new ToolStripItem[] { copy, all, new ToolStripSeparator(), csv });
            m.Opening += delegate { copy.Enabled = all.Enabled = csv.Enabled = list.Items.Count > 0; };
            list.ContextMenuStrip = m;
        }
    }

    /// <summary>Runs a Windows console tool hidden and returns its exit code and output.</summary>
    public static class Shell
    {
        public static int Run(string exe, string args, int timeoutMs, out string output)
        {
            output = "";
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } output = "timeout"; return -1; }
                    output = (o + "\n" + err).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception ex) { output = ex.Message; return -1; }
        }

        public static string Sys(string exe)
        {
            // a 32-bit process on 64-bit Windows must use Sysnative to reach the real tools
            string sys = Environment.SystemDirectory;
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            {
                string native = System.IO.Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows", "Sysnative");
                if (System.IO.Directory.Exists(native)) sys = native;
            }
            return System.IO.Path.Combine(sys, exe);
        }
    }
}
