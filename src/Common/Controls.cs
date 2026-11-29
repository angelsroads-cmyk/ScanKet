// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Base for flicker-free custom-drawn controls.</summary>
    public class NeonControl : Control
    {
        public NeonControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
        }
    }

    public class NeonButton : NeonControl, IButtonControl
    {
        public IconKind Icon;
        public Color Accent = Theme.Cyan;
        public bool Primary;
        public bool Toggle;
        bool isChecked, hover, down;
        DialogResult result = DialogResult.None;

        public NeonButton()
        {
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, false);
        }

        public bool Checked { get { return isChecked; } set { isChecked = value; Invalidate(); } }
        public DialogResult DialogResult { get { return result; } set { result = value; } }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            if (Toggle) Checked = !Checked;
            base.OnClick(e);
            if (result != DialogResult.None)
            {
                var f = FindForm();
                if (f != null) f.DialogResult = result;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            var r = new RectangleF(Theme.Sf(2.5f), Theme.Sf(2.5f), Width - Theme.Sf(5), Height - Theme.Sf(5));
            if (down) r.Inflate(-1, -1);
            Color ac = Enabled ? Accent : Theme.Border;
            using (var path = Theme.Round(r, Theme.Sf(7)))
            {
                Color fill;
                if (Primary && Enabled) fill = Theme.A(ac, hover ? 120 : 85);
                else if (Checked) fill = Theme.A(ac, 60);
                else if (hover && Enabled) fill = Theme.A(ac, 38);
                else fill = Theme.PanelHi;
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (Enabled && (hover || Checked || Primary)) Theme.Glow(g, path, ac, 1.4f, hover ? 70 : 45);
                else using (var pen = new Pen(Theme.A(ac, Enabled ? 150 : 90), 1)) g.DrawPath(pen, path);
            }
            Color fg = Enabled ? (Checked || Primary ? Theme.Hi : Theme.Text) : Theme.TextDim;
            Color ic = Enabled ? (hover || Checked ? Theme.Hi : Accent) : Theme.TextDim;
            bool hasText = !string.IsNullOrEmpty(Text);
            if (Icon != IconKind.None && !hasText)
            {
                float s = Math.Min(r.Width, r.Height) * 0.62f;
                Icons.Draw(g, Icon, new RectangleF(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s), ic);
            }
            else
            {
                float x = r.X + Theme.Sf(10);
                if (Icon != IconKind.None)
                {
                    float s = Math.Min(r.Height * 0.6f, Theme.Sf(18));
                    Icons.Draw(g, Icon, new RectangleF(x, r.Y + (r.Height - s) / 2, s, s), ic);
                    x += s + Theme.Sf(8);
                    Theme.Text1(g, Text, Theme.Font(9.5f, Primary), fg, new RectangleF(x, r.Y, r.Right - x - Theme.Sf(6), r.Height));
                }
                else
                    Theme.Text1(g, Text, Theme.Font(9.5f, Primary), fg, r, StringAlignment.Center);
            }
        }
    }

    public class NeonCheck : NeonControl
    {
        public bool Radio;
        public string Group = "";
        public string Description;
        public Color Accent = Theme.Pink;
        bool isChecked, hover;
        public event EventHandler CheckedChanged;

        public NeonCheck() { Cursor = Cursors.Hand; }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                if (value && Radio && Parent != null)
                    foreach (Control c in Parent.Controls)
                    {
                        var o = c as NeonCheck;
                        if (o != null && o != this && o.Radio && o.Group == Group) o.Checked = false;
                    }
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = Radio ? true : !Checked;
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            if (BackColor.A == 255) g.Clear(BackColor);   // transparent: parent background shows through
            float box = Theme.Sf(18);
            var br = new RectangleF(Theme.Sf(4), Theme.Sf(5), box, box);
            Color ac = Enabled ? Accent : Theme.Border;
            using (var path = new GraphicsPath())
            {
                if (Radio) path.AddEllipse(br); else { using (var rp = Theme.Round(br, Theme.Sf(4))) path.AddPath(rp, false); }
                using (var b = new SolidBrush(isChecked ? Theme.A(ac, 70) : Theme.PanelHi)) g.FillPath(b, path);
                if (isChecked || hover) Theme.Glow(g, path, ac, 1.5f, 60);
                else using (var pen = new Pen(Theme.A(ac, 160), 1.2f)) g.DrawPath(pen, path);
            }
            if (isChecked)
            {
                if (Radio)
                {
                    var inner = br; inner.Inflate(-box * 0.28f, -box * 0.28f);
                    using (var b = new SolidBrush(Theme.Hi)) g.FillEllipse(b, inner);
                }
                else Icons.Draw(g, IconKind.Check, br, Theme.Hi);
            }
            float x = br.Right + Theme.Sf(10);
            Color fg = Enabled ? Theme.Text : Theme.TextDim;
            Theme.Text1(g, Text, Theme.Font(10f, true), fg, new RectangleF(x, 0, Width - x, Theme.Sf(28)));
            if (!string.IsNullOrEmpty(Description))
                Theme.TextWrap(g, Description, Theme.Font(8.5f), Theme.TextDim, new RectangleF(x, Theme.Sf(27), Width - x - Theme.Sf(4), Height - Theme.Sf(27)));
        }
    }

    /// <summary>Borderless neon message / confirm / input dialog.</summary>
    public class NeonDialog : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        string title, message;
        Color accent;
        TextBox input;
        int msgTop, msgH;

        NeonDialog(string title, string message, Color accent, bool withInput, string initial)
        {
            this.title = title; this.message = message ?? ""; this.accent = accent;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            // no size grip: WinForms hit-tests it with unsigned coordinates, so on a monitor left of / above the
            // primary one (negative coordinates) every click in a maximized dialog was eaten as "resize corner"
            SizeGripStyle = SizeGripStyle.Hide;
            BackColor = Theme.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Theme.Font(9.5f);
            int w = Theme.S(this.message.Length > 420 ? 640 : 480);
            int innerW = w - Theme.S(48);
            using (var g = CreateGraphics())
                msgH = (int)Math.Ceiling(g.MeasureString(this.message, Theme.Font(10f), innerW).Height) + Theme.S(4);
            msgH = Math.Min(msgH, Theme.S(420));
            msgTop = Theme.S(58);
            int y = msgTop + msgH + Theme.S(10);
            if (withInput)
            {
                input = new TextBox
                {
                    Text = initial ?? "", BackColor = Theme.PanelHi, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                    Font = Theme.Font(10.5f), Left = Theme.S(24), Top = y, Width = innerW
                };
                Controls.Add(input);
                y += input.Height + Theme.S(12);
            }
            ClientSize = new Size(w, y + Theme.S(58));
        }

        public NeonButton AddButton(string text, DialogResult res, bool primary, int index, int count)
        {
            int bw = Theme.S(124), bh = Theme.S(38), gap = Theme.S(10);
            var b = new NeonButton { Text = text, DialogResult = res, Primary = primary, Accent = primary ? accent : Theme.Cyan, Width = bw, Height = bh };
            b.Left = ClientSize.Width - Theme.S(24) - (count - index) * bw - (count - index - 1) * gap;
            b.Top = ClientSize.Height - bh - Theme.S(16);
            Controls.Add(b);
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (input != null) { input.Focus(); input.SelectAll(); }
        }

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
                Theme.Glow(g, path, accent, 1.5f, 50);
            Theme.GlowText(g, title, Theme.Font(13f, true), accent, new PointF(Theme.Sf(24), Theme.Sf(18)), 80);
            Theme.TextWrap(g, message, Theme.Font(10f), Theme.Text, new RectangleF(Theme.S(24), msgTop, r.Width - Theme.S(48), msgH));
        }

        static void Prepare(NeonDialog d, IWin32Window owner)
        {
            if (owner == null) { d.StartPosition = FormStartPosition.CenterScreen; d.ShowInTaskbar = true; d.TopMost = true; }
        }

        public static void Info(IWin32Window owner, string title, string text, Color accent)
        {
            using (var d = new NeonDialog(title, text, accent, false, null))
            {
                var ok = d.AddButton(Lang.T("ok"), DialogResult.OK, true, 0, 1);
                d.AcceptButton = ok; d.CancelButton = ok;
                Prepare(d, owner);
                d.ShowDialog(owner);
            }
        }

        /// <summary>Message with a clickable link (e.g. mailto:) at the bottom left, next to OK.</summary>
        public static void InfoLink(IWin32Window owner, string title, string text, Color accent, string linkText, string url)
        {
            InfoLink(owner, title, text, accent, linkText, url, null);
        }

        /// <summary>Same, but the link runs an action instead of opening a URL.</summary>
        public static void InfoLink(IWin32Window owner, string title, string text, Color accent, string linkText, string url, Action onClick)
        {
            using (var d = new NeonDialog(title, text, accent, false, null))
            {
                var ok = d.AddButton(Lang.T("ok"), DialogResult.OK, true, 0, 1);
                d.AcceptButton = ok; d.CancelButton = ok;
                var link = new LinkLabel
                {
                    Text = (onClick != null ? "»  " : "✉  ") + linkText, AutoSize = true, BackColor = Color.Transparent, Font = Theme.Font(10.5f, true),
                    LinkColor = Theme.Cyan, ActiveLinkColor = Theme.Pink, VisitedLinkColor = Theme.Cyan, LinkBehavior = LinkBehavior.HoverUnderline,
                    Cursor = Cursors.Hand
                };
                link.Left = Theme.S(24);
                d.Controls.Add(link);
                link.Top = ok.Top + (ok.Height - link.PreferredHeight) / 2;
                link.LinkClicked += delegate
                {
                    if (onClick != null) { onClick(); return; }
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch
                    {
                        // no mail program registered: copy the address instead
                        try { Clipboard.SetText(linkText); link.Text = "✓  " + linkText; } catch { }
                    }
                };
                Prepare(d, owner);
                d.ShowDialog(owner);
            }
        }

        /// <summary>"Saved" message with "Open folder" (shows the file in Explorer) and, when safe, "Open file".</summary>
        public static void Saved(IWin32Window owner, string title, string text, string path, bool canOpenFile)
        {
            using (var d = new NeonDialog(title, text, Theme.Lime, false, null))
            {
                d.ClientSize = new Size(Math.Max(d.ClientSize.Width, Theme.S(640)), d.ClientSize.Height);
                int bh = Theme.S(38), gap = Theme.S(10), y = d.ClientSize.Height - bh - Theme.S(16);
                var ok = new NeonButton { Text = Lang.T("ok"), DialogResult = DialogResult.OK, Primary = true, Accent = Theme.Lime };
                ok.SetBounds(d.ClientSize.Width - Theme.S(24) - Theme.S(110), y, Theme.S(110), bh);
                d.Controls.Add(ok);
                int x = Theme.S(24);
                var folder = new NeonButton { Text = Lang.T("open_folder"), Icon = IconKind.Folder, Accent = Theme.Cyan };
                folder.SetBounds(x, y, Theme.S(200), bh);
                folder.Click += delegate
                {
                    try
                    {
                        if (Directory.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                        else System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
                    }
                    catch (Exception ex) { Info(d, Lang.T("error"), ex.Message, Theme.Red); }
                };
                d.Controls.Add(folder);
                if (canOpenFile && File.Exists(path))
                {
                    var file = new NeonButton { Text = Lang.T("open_file"), Icon = IconKind.Check, Accent = Theme.Lime };
                    file.SetBounds(folder.Right + gap, y, Theme.S(200), bh);
                    file.Click += delegate
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); d.Close(); }
                        catch (Exception ex) { Info(d, Lang.T("error"), ex.Message, Theme.Red); }
                    };
                    d.Controls.Add(file);
                }
                d.AcceptButton = ok; d.CancelButton = ok;
                Prepare(d, owner);
                d.ShowDialog(owner);
            }
        }

        /// <summary>Risky confirmation: "Cancel" is the default button; with checkText the action button stays disabled
        /// until the user ticks the box.</summary>
        public static bool ConfirmCheck(IWin32Window owner, string title, string text, Color accent, string checkText, string yesText)
        {
            using (var d = new NeonDialog(title, text, accent, false, null))
            {
                if (checkText != null) d.ClientSize = new Size(d.ClientSize.Width, d.ClientSize.Height + Theme.S(44));
                var yes = d.AddButton(yesText, DialogResult.Yes, false, 0, 2);
                yes.Accent = accent;
                var no = d.AddButton(Lang.T("cancel"), DialogResult.No, true, 1, 2);
                no.Accent = Theme.Cyan;
                if (checkText != null)
                {
                    var c = new NeonCheck { Text = checkText, Accent = accent, BackColor = Color.Transparent };
                    c.SetBounds(Theme.S(24), yes.Top - Theme.S(46), d.ClientSize.Width - Theme.S(48), Theme.S(30));
                    yes.Enabled = false;
                    c.CheckedChanged += delegate { yes.Enabled = c.Checked; };
                    d.Controls.Add(c);
                }
                d.AcceptButton = no; d.CancelButton = no;   // Enter / Esc = Cancel
                Prepare(d, owner);
                d.Shown += delegate { no.Focus(); };
                return d.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        public static bool Confirm(IWin32Window owner, string title, string text, Color accent)
        {
            using (var d = new NeonDialog(title, text, accent, false, null))
            {
                var yes = d.AddButton(Lang.T("yes"), DialogResult.Yes, true, 0, 2);
                var no = d.AddButton(Lang.T("no"), DialogResult.No, false, 1, 2);
                d.AcceptButton = no; d.CancelButton = no; // safe default
                Prepare(d, owner);
                return d.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        public static string Input(IWin32Window owner, string title, string prompt, string initial)
        {
            using (var d = new NeonDialog(title, prompt, Theme.Cyan, true, initial))
            {
                var ok = d.AddButton(Lang.T("ok"), DialogResult.OK, true, 0, 2);
                var cancel = d.AddButton(Lang.T("cancel"), DialogResult.Cancel, false, 1, 2);
                d.AcceptButton = ok; d.CancelButton = cancel;
                Prepare(d, owner);
                return d.ShowDialog(owner) == DialogResult.OK ? d.input.Text : null;
            }
        }

        public static void CopyText(IWin32Window owner, string title, string text)
        {
            using (var d = new NeonDialog(title, text, Theme.Cyan, false, null))
            {
                var copy = d.AddButton(Lang.T("copy"), DialogResult.None, true, 0, 2);
                var close = d.AddButton(Lang.T("close"), DialogResult.Cancel, false, 1, 2);
                copy.Click += delegate
                {
                    try { Clipboard.SetText(text); copy.Text = "✓"; } catch { }
                };
                d.CancelButton = close;
                Prepare(d, owner);
                d.ShowDialog(owner);
            }
        }
    }
}
