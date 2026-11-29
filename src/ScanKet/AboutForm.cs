// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>About window: description, rights, author's e-mail and a gentle "support the project" block
    /// (Bitcoin address with QR code, Spasibo Mir link for users in Russia).</summary>
    public class AboutForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly string about;
        readonly Bitmap qr;
        readonly TextBox addr;
        readonly NeonButton bCopy, bOk;
        readonly LinkLabel mail, spasibo;
        int textH, supTop, supH, supTextH;

        int W { get { return Theme.S(720); } }
        int Pad { get { return Theme.S(26); } }
        int QrSize { get { return Theme.S(168); } }

        public AboutForm()
        {
            about = Lang.F("about_text", Program.Version);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Font(9.5f);
            try { qr = new QrCode("bitcoin:" + Program.BtcAddress).ToBitmap(8); } catch { qr = null; }

            int inner = W - 2 * Pad;
            int supInner = inner - QrSize - Theme.S(52);
            using (var g = CreateGraphics())
            {
                textH = (int)Math.Ceiling(g.MeasureString(about, Theme.Font(10f), inner).Height) + Theme.S(2);
                supTextH = (int)Math.Ceiling(g.MeasureString(Lang.T("support_text"), Theme.Font(9.5f), supInner).Height) + Theme.S(2);
            }
            int y = Theme.S(62) + textH + Theme.S(6);

            mail = MakeLink("✉  " + Program.Email, Theme.Font(10.5f, true));
            mail.SetBounds(Pad, y, inner, mail.PreferredHeight);
            mail.LinkClicked += delegate
            {
                if (!Open("mailto:" + Program.Email + "?subject=ScanKet%20" + Program.Version))
                    try { Clipboard.SetText(Program.Email); mail.Text = "✓  " + Program.Email; } catch { }
            };
            y += mail.PreferredHeight + Theme.S(18);

            // ---- support block ----
            supTop = y;
            int sx = Pad + Theme.S(18);
            int sy = supTop + Theme.S(40) + supTextH + Theme.S(12);
            addr = new TextBox
            {
                Text = Program.BtcAddress, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.PanelHi, ForeColor = Theme.Text, Font = new Font("Consolas", 10.5f * 1f, FontStyle.Bold), TabStop = false
            };
            int bw = Theme.S(124);
            addr.SetBounds(sx, sy + Theme.S(22), supInner - bw - Theme.S(8), addr.PreferredHeight);
            bCopy = new NeonButton { Text = Lang.T("copy"), Accent = Theme.Orange, Width = bw, Height = Theme.S(34) };
            bCopy.SetBounds(addr.Right + Theme.S(8), addr.Top + (addr.Height - Theme.S(34)) / 2, bw, Theme.S(34));
            bCopy.Click += delegate
            {
                try { Clipboard.SetText(Program.BtcAddress); bCopy.Text = "✓ " + Lang.T("btc_copied"); } catch { }
            };
            int ly = addr.Bottom + Theme.S(16);
            spasibo = MakeLink("♥  " + Lang.T("spasibo"), Theme.Font(10f, true));
            spasibo.LinkColor = Theme.Pink; spasibo.VisitedLinkColor = Theme.Pink; spasibo.ActiveLinkColor = Theme.Cyan;
            int lh;
            using (var g = CreateGraphics()) lh = (int)Math.Ceiling(g.MeasureString(spasibo.Text, spasibo.Font, supInner).Height) + Theme.S(4);
            spasibo.SetBounds(sx, ly, supInner, lh);
            spasibo.LinkClicked += delegate { Open(Program.SpasiboUrl); };
            int contentBottom = Math.Max(spasibo.Bottom, supTop + Theme.S(40) + QrSize + Theme.S(26));
            supH = contentBottom - supTop + Theme.S(16);

            bOk = new NeonButton { Text = Lang.T("ok"), Primary = true, Accent = Theme.Pink, DialogResult = DialogResult.OK };
            int bottom = supTop + supH + Theme.S(16);
            bOk.SetBounds(W - Pad - Theme.S(124), bottom, Theme.S(124), Theme.S(38));
            ClientSize = new Size(W, bottom + Theme.S(38) + Theme.S(18));
            var bHistory = new NeonButton { Text = Lang.T("ver_history"), Icon = IconKind.Refresh, Accent = Theme.Cyan };
            bHistory.SetBounds(Pad, bottom, Theme.S(230), Theme.S(38));
            bHistory.Click += delegate { using (var f = new ChangelogForm()) f.ShowDialog(this); };
            Controls.AddRange(new Control[] { mail, addr, bCopy, spasibo, bHistory, bOk });
            AcceptButton = bOk; CancelButton = bOk;
        }

        LinkLabel MakeLink(string text, Font f)
        {
            return new LinkLabel
            {
                Text = text, AutoSize = false, BackColor = Color.Transparent, Font = f,
                LinkColor = Theme.Cyan, ActiveLinkColor = Theme.Pink, VisitedLinkColor = Theme.Cyan,
                LinkBehavior = LinkBehavior.HoverUnderline, Cursor = Cursors.Hand
            };
        }

        static bool Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); return true; }
            catch { return false; }
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); bOk.Focus(); addr.SelectionLength = 0; }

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
                Theme.Glow(g, path, Theme.Pink, 1.5f, 50);
            var logo = Theme.Font(17f, true);
            Theme.GlowText(g, "SCAN", logo, Theme.Pink, new PointF(Pad, Theme.Sf(14)), 100);
            float w1 = Theme.MeasureGlow(g, "SCAN", logo).Width;
            Theme.GlowText(g, "KET", logo, Theme.Cyan, new PointF(Pad + w1 + Theme.Sf(2), Theme.Sf(14)), 100);
            Theme.TextWrap(g, about, Theme.Font(10f), Theme.Text, new RectangleF(Pad, Theme.S(62), W - 2 * Pad, textH));

            // support block
            var sr = new Rectangle(Pad, supTop, W - 2 * Pad, supH);
            Theme.DrawPanel(g, sr, Theme.Orange, Lang.T("support_title"));
            Icons.Draw(g, IconKind.Heart, new RectangleF(sr.Right - Theme.Sf(34), sr.Y + Theme.Sf(9), Theme.Sf(20), Theme.Sf(20)), Theme.Pink);
            int supInner = W - 2 * Pad - QrSize - Theme.S(52);
            Theme.TextWrap(g, Lang.T("support_text"), Theme.Font(9.5f), Theme.Text, new RectangleF(sr.X + Theme.Sf(18), sr.Y + Theme.Sf(40), supInner, supTextH));
            Theme.Text1(g, "Bitcoin (BTC)", Theme.Font(9f, true), Theme.Orange, new RectangleF(addr.Left, addr.Top - Theme.Sf(22), addr.Width, Theme.Sf(20)));
            if (qr != null)
            {
                float qs = QrSize;
                var qrr = new RectangleF(sr.Right - qs - Theme.Sf(18), sr.Y + Theme.Sf(40), qs, qs);
                using (var p = Theme.Round(new RectangleF(qrr.X - 3, qrr.Y - 3, qrr.Width + 6, qrr.Height + 6), Theme.Sf(8)))
                {
                    using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
                    Theme.Glow(g, p, Theme.Orange, 1.2f, 50);
                }
                var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(qr, qrr);
                g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
                Theme.Text1(g, Lang.T("qr_hint"), Theme.Font(8f), Theme.TextDim, new RectangleF(qrr.X - Theme.Sf(20), qrr.Bottom + Theme.Sf(4), qrr.Width + Theme.Sf(40), Theme.Sf(18)), StringAlignment.Center);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && qr != null) qr.Dispose();
            base.Dispose(disposing);
        }
    }
}
