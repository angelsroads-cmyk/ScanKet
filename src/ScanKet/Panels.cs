// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    // ======================= drive list =======================
    public class DriveList : NeonControl
    {
        class Item
        {
            public string Path, Letter, Label, Fs;
            public DriveType Type;
            public long Total, Free;
            public bool Ready;
            public Rectangle Bounds;
        }

        List<Item> items = new List<Item>();
        int hover = -1, scroll;
        public string Active;
        public event Action<string> DriveClicked;
        public event Action<string> DriveDoubleClicked;
        public event Action<string, Point> DriveContext;
        public event Action HealthClicked;
        Rectangle healthBtn;
        bool healthHover;
        readonly ToolTip tip = new ToolTip();

        public void Reload()
        {
            var t = new Thread(delegate()
            {
                var list = new List<Item>();
                DriveInfo[] drives;
                try { drives = DriveInfo.GetDrives(); } catch { drives = new DriveInfo[0]; }
                foreach (var d in drives)
                {
                    var it = new Item { Path = d.Name, Letter = d.Name.TrimEnd('\\'), Type = d.DriveType };
                    try
                    {
                        it.Ready = d.IsReady;
                        if (it.Ready)
                        {
                            it.Label = d.VolumeLabel; it.Fs = d.DriveFormat;
                            it.Total = d.TotalSize; it.Free = d.TotalFreeSpace;
                        }
                    }
                    catch { it.Ready = false; }
                    list.Add(it);
                }
                try { BeginInvoke((MethodInvoker)delegate { items = list; Invalidate(); }); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static string TypeName(DriveType t)
        {
            switch (t)
            {
                case DriveType.Removable: return Lang.T("d_removable");
                case DriveType.CDRom: return Lang.T("d_cd");
                case DriveType.Network: return Lang.T("d_net");
                case DriveType.Ram: return Lang.T("d_ram");
                default: return Lang.T("d_fixed");
            }
        }

        static IconKind TypeIcon(DriveType t)
        {
            switch (t)
            {
                case DriveType.Removable: return IconKind.Usb;
                case DriveType.CDRom: return IconKind.Cd;
                case DriveType.Network: return IconKind.Net;
                case DriveType.Ram: return IconKind.Ram;
                default: return IconKind.Hdd;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            Theme.DrawPanel(g, new Rectangle(0, 0, Width, Height), Theme.Cyan, Lang.T("drives"));
            if (HealthClicked != null)
            {
                healthBtn = new Rectangle(Width - Theme.S(36), Theme.S(5), Theme.S(28), Theme.S(26));
                if (healthHover) using (var b = new SolidBrush(Theme.A(Theme.Lime, 40))) g.FillRectangle(b, healthBtn);
                Icons.Draw(g, IconKind.Pulse, new RectangleF(healthBtn.X + Theme.Sf(4), healthBtn.Y + Theme.Sf(4), Theme.Sf(20), Theme.Sf(18)), Theme.Lime);
            }
            var clip = new Rectangle(Theme.S(6), Theme.S(34), Width - Theme.S(12), Height - Theme.S(40));
            g.SetClip(clip);
            int ih = Theme.S(62), y = clip.Y - scroll;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                it.Bounds = new Rectangle(clip.X, y, clip.Width, ih - Theme.S(6));
                DrawItem(g, it, i == hover, it.Path == Active);
                y += ih;
            }
            g.ResetClip();
        }

        void DrawItem(Graphics g, Item it, bool hov, bool active)
        {
            var r = it.Bounds;
            Color ac = active ? Theme.Pink : Theme.Cyan;
            using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(7)))
            {
                using (var b = new SolidBrush(active ? Theme.A(Theme.Pink, 40) : hov ? Theme.A(Theme.Cyan, 26) : Theme.A(Theme.Bg, 120))) g.FillPath(b, p);
                if (active || hov) Theme.Glow(g, p, ac, 1.2f, 40);
            }
            float ic = Theme.Sf(26);
            Icons.Draw(g, TypeIcon(it.Type), new RectangleF(r.X + Theme.Sf(8), r.Y + Theme.Sf(8), ic, ic), it.Ready ? ac : Theme.TextDim);
            float tx = r.X + Theme.Sf(42);
            string title = it.Letter + "  " + (string.IsNullOrEmpty(it.Label) ? TypeName(it.Type) : it.Label);
            Theme.Text1(g, title, Theme.Font(9.5f, true), it.Ready ? Theme.Text : Theme.TextDim, new RectangleF(tx, r.Y + Theme.Sf(4), r.Right - tx - Theme.Sf(50), Theme.Sf(20)));
            Theme.Text1(g, it.Ready ? it.Fs : "", Theme.Font(7.5f, true), Theme.Orange, new RectangleF(r.Right - Theme.Sf(56), r.Y + Theme.Sf(5), Theme.Sf(50), Theme.Sf(18)), StringAlignment.Far);
            if (!it.Ready)
            {
                Theme.Text1(g, Lang.T("not_ready"), Theme.Font(8f), Theme.TextDim, new RectangleF(tx, r.Y + Theme.Sf(24), r.Right - tx, Theme.Sf(18)));
                return;
            }
            float used = it.Total > 0 ? (float)(it.Total - it.Free) / it.Total : 0;
            var bar = new RectangleF(tx, r.Y + Theme.Sf(27), r.Right - tx - Theme.Sf(10), Theme.Sf(6));
            using (var b = new SolidBrush(Theme.A(Theme.Purple, 50))) g.FillRectangle(b, bar);
            if (used > 0)
            {
                var fill = new RectangleF(bar.X, bar.Y, Math.Max(2, bar.Width * used), bar.Height);
                Color c2 = used > 0.9f ? Theme.Red : Theme.Pink;
                using (var b = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Theme.Cyan, c2, 0f)) g.FillRectangle(b, fill);
            }
            Theme.Text1(g, Theme.Size(it.Free) + " / " + Theme.Size(it.Total), Theme.Font(7.5f), Theme.TextDim, new RectangleF(tx, r.Y + Theme.Sf(35), r.Right - tx, Theme.Sf(16)));
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < items.Count; i++) if (items[i].Bounds.Contains(p) && p.Y > Theme.S(34)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            bool hh = HealthClicked != null && healthBtn.Contains(e.Location);
            if (i != hover || hh != healthHover)
            {
                hover = i; Cursor = i >= 0 || hh ? Cursors.Hand : Cursors.Default;
                if (hh != healthHover) { healthHover = hh; tip.SetToolTip(this, hh ? Lang.T("health") : null); }
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; healthHover = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && HealthClicked != null && healthBtn.Contains(e.Location)) { HealthClicked(); return; }
            int i = IndexAt(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left && DriveClicked != null) DriveClicked(items[i].Path);
            if (i >= 0 && e.Button == MouseButtons.Right && DriveContext != null) DriveContext(items[i].Path, e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = IndexAt(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left && items[i].Ready && DriveDoubleClicked != null) DriveDoubleClicked(items[i].Path);
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int total = items.Count * Theme.S(62), view = Height - Theme.S(40);
            scroll = Math.Max(0, Math.Min(Math.Max(0, total - view), scroll - e.Delta / 2));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
    }

    // ======================= breadcrumb =======================
    public class Breadcrumb : NeonControl
    {
        FsNode node;
        readonly List<KeyValuePair<RectangleF, FsNode>> hits = new List<KeyValuePair<RectangleF, FsNode>>();
        int hover = -1;
        public event Action<FsNode> NodeClicked;

        public FsNode Node { get { return node; } set { node = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            hits.Clear();
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Sf(7)))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            if (node == null) return;
            var chain = new List<FsNode>();
            for (var n = node; n != null; n = n.Parent) chain.Insert(0, n);
            var font = Theme.Font(9f, true);
            float sep = Theme.Sf(18), x = Theme.Sf(10), avail = Width - Theme.Sf(20);
            var widths = new List<float>();
            foreach (var n in chain) widths.Add(Math.Min(g.MeasureString(Label(n), font).Width + Theme.Sf(6), Theme.Sf(220)));
            int first = 0;
            float total = 0; foreach (var w in widths) total += w + sep;
            while (total > avail && first < chain.Count - 1) { total -= widths[first] + sep; first++; }
            if (first > 0) { Theme.Text1(g, "…", font, Theme.TextDim, new RectangleF(x, 0, Theme.Sf(16), Height)); x += Theme.Sf(16); }
            for (int i = first; i < chain.Count; i++)
            {
                var r = new RectangleF(x, Theme.Sf(4), widths[i], Height - Theme.Sf(8));
                bool last = i == chain.Count - 1;
                if (hits.Count == hover && !last)
                    using (var b = new SolidBrush(Theme.A(Theme.Cyan, 35))) g.FillRectangle(b, r);
                hits.Add(new KeyValuePair<RectangleF, FsNode>(r, chain[i]));
                Theme.Text1(g, Label(chain[i]), font, last ? Theme.Pink : Theme.Cyan, r, StringAlignment.Center);
                x += widths[i];
                if (!last) { Icons.Draw(g, IconKind.Forward, new RectangleF(x + Theme.Sf(3), Height / 2f - Theme.Sf(6), Theme.Sf(12), Theme.Sf(12)), Theme.TextDim); x += sep; }
            }
        }

        static string Label(FsNode n) { return n.Parent == null ? n.FullPath : n.Name; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1;
            for (int i = 0; i < hits.Count; i++) if (hits[i].Key.Contains(e.Location)) h = i;
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            foreach (var h in hits)
                if (h.Key.Contains(e.Location) && h.Value != node && NodeClicked != null) { NodeClicked(h.Value); return; }
        }
    }

    // ======================= stat tile =======================
    public class StatTile : NeonControl
    {
        public string Title = "", Value = "", Unit = "", Sub = "";
        public Color Accent = Theme.Cyan;
        public float Bar = -1;

        public void Set(string value, string unit, string sub, float bar)
        {
            Value = value; Unit = unit; Sub = sub; Bar = bar; Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            Theme.DrawPanel(g, new Rectangle(0, 0, Width, Height), Accent, Title);
            float x = Theme.Sf(14), y = Theme.Sf(30);
            // digits grow and shrink with the tile and always fit its width
            float below = Theme.Sf(8) + (Bar >= 0 ? Theme.Sf(8) : 0) + Theme.Sf(18);
            float h = Math.Max(Theme.Sf(10), Math.Min(Height - y - below, Theme.Sf(70)));
            float perH = Math.Max(0.1f, SevenSeg.Measure(Value, 1f));
            Font uf = null; float uw = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                float pt = Math.Max(7f, Math.Min(16f, h / Theme.Scale * 0.33f));
                uf = Theme.Font((float)Math.Round(pt * 2) / 2f, true);
                uw = string.IsNullOrEmpty(Unit) ? 0 : Theme.MeasureGlow(g, Unit, uf).Width + Theme.Sf(6);
                float fit = (Width - 2 * x - uw - Theme.Sf(4)) / perH;
                if (fit >= h) break;
                h = Math.Max(Theme.Sf(8), fit);
            }
            float w = SevenSeg.Draw(g, Value, x, y, h, Accent);
            if (!string.IsNullOrEmpty(Unit))
            {
                float uh = uf.GetHeight(g);
                Theme.GlowText(g, Unit, uf, Theme.Light ? Accent : Theme.Mix(Accent, Color.White, 0.3f), new PointF(x + w + Theme.Sf(4), y + h - uh * 0.92f), 50);
            }
            float sy = y + h + Theme.Sf(8);
            if (Bar >= 0)
            {
                var bar = new RectangleF(x, sy, Width - 2 * x, Theme.Sf(5));
                using (var b = new SolidBrush(Theme.A(Accent, 40))) g.FillRectangle(b, bar);
                using (var b = new SolidBrush(Accent)) g.FillRectangle(b, bar.X, bar.Y, Math.Max(1, bar.Width * Math.Min(1, Bar)), bar.Height);
                sy += Theme.Sf(8);
            }
            Theme.Text1(g, Sub, Theme.Font(8f), Theme.TextDim, new RectangleF(x, sy, Width - 2 * x, Theme.Sf(16)));
        }
    }

    // ======================= info panel =======================
    public class InfoPanel : NeonControl
    {
        FsNode item, view;
        FsNode typesFor;
        List<Scanner.ExtStat> types = new List<Scanner.ExtStat>();
        readonly List<KeyValuePair<RectangleF, FsNode>> rows = new List<KeyValuePair<RectangleF, FsNode>>();
        int hover = -1;
        public event Action<FsNode> RowClicked;
        public event Action<FsNode, Point> RowContext;

        public void SetView(FsNode v) { view = v; Invalidate(); }
        public void SetItem(FsNode n) { item = n; Invalidate(); }
        public void InvalidateTypes() { typesFor = null; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            rows.Clear();
            int gap = Theme.S(10);
            int infoH = Theme.S(222);
            int rest = Height - infoH - 2 * gap;
            int topH = (int)(rest * 0.55f);
            var rInfo = new Rectangle(0, 0, Width, infoH);
            var rTop = new Rectangle(0, infoH + gap, Width, topH);
            var rTypes = new Rectangle(0, infoH + gap + topH + gap, Width, Height - (infoH + gap + topH + gap));
            DrawInfo(g, rInfo);
            if (rTop.Height > Theme.S(60)) DrawTop(g, rTop);
            if (rTypes.Height > Theme.S(60)) DrawTypes(g, rTypes);
        }

        void DrawInfo(Graphics g, Rectangle r)
        {
            Theme.DrawPanel(g, r, Theme.Pink, Lang.T("info"));
            var n = item ?? view;
            if (n == null) return;
            float x = r.X + Theme.Sf(14), w = r.Width - Theme.Sf(28), y = r.Y + Theme.Sf(32);
            string name = n.Parent == null ? n.FullPath : n.Name;
            Theme.Text1(g, name, Theme.Font(11f, true), Theme.Text, new RectangleF(x, y, w, Theme.Sf(22)));
            y += Theme.Sf(22);
            string type = n.IsGroup ? Lang.T("files") : n.IsLink ? Lang.T("link") : n.IsDir ? (n.Parent == null ? Lang.T("folder") : Lang.T("folder")) : Lang.T("file") + (n.Extension.Length > 0 ? " " + n.Extension.ToUpperInvariant().TrimStart('.') : "");
            Theme.Text1(g, type, Theme.Font(8.5f, true), Theme.Orange, new RectangleF(x, y, w, Theme.Sf(18)));
            y += Theme.Sf(22);
            string num, unit;
            Theme.SplitSize(n.Size, out num, out unit);
            float dw = SevenSeg.Draw(g, num, x, y, Theme.Sf(28), Theme.Cyan);
            Theme.GlowText(g, unit, Theme.Font(10f, true), Theme.Cyan, new PointF(x + dw + Theme.Sf(4), y + Theme.Sf(12)), 50);
            y += Theme.Sf(38);
            if (n.IsDir || n.IsGroup)
            {
                Theme.Text1(g, Theme.Count(n.Files) + " " + Lang.T("files").ToLowerInvariant() + (n.IsDir ? "  ·  " + Theme.Count(n.Dirs) + " " + Lang.T("folders").ToLowerInvariant() : ""),
                    Theme.Font(8.5f), Theme.Text, new RectangleF(x, y, w, Theme.Sf(18)));
                y += Theme.Sf(19);
            }
            {
                // size on the disk: shown when it differs much (sparse, compressed, cloud-only files) or in the advanced mode
                long alloc = n.Alloc;
                if (n.IsGroup && n.GroupItems != null) { alloc = 0; foreach (var gi in n.GroupItems) alloc += gi.Alloc; }
                long diff = Math.Abs(alloc - n.Size);
                bool big = diff > 10L * 1024 * 1024 && diff > n.Size / 10;
                if (AppMode.Advanced || big)
                {
                    string t = Lang.F("ondisk", Theme.Size(alloc));
                    if (alloc < n.Size && big) t += "  ·  " + Lang.T("ondisk_less");
                    Theme.Text1(g, t, Theme.Font(8.5f, big), big ? (alloc < n.Size ? Theme.Lime : Theme.Orange) : Theme.TextDim, new RectangleF(x, y, w, Theme.Sf(18)));
                    y += Theme.Sf(19);
                }
            }
            if (n.Modified != DateTime.MinValue)
            {
                Theme.Text1(g, Lang.T("modified") + ": " + n.Modified.ToString("g"), Theme.Font(8.5f), Theme.TextDim, new RectangleF(x, y, w, Theme.Sf(18)));
                y += Theme.Sf(19);
            }
            if (n.Parent != null && n.Parent.Size > 0)
            {
                float pct = (float)n.Size / n.Parent.Size;
                var bar = new RectangleF(x, y + Theme.Sf(5), w * 0.45f, Theme.Sf(6));
                using (var b = new SolidBrush(Theme.A(Theme.Pink, 45))) g.FillRectangle(b, bar);
                using (var b = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Theme.Pink, Theme.Orange, 0f))
                    g.FillRectangle(b, bar.X, bar.Y, Math.Max(1, bar.Width * pct), bar.Height);
                Theme.Text1(g, (pct * 100).ToString("0.0") + "% " + Lang.T("share"), Theme.Font(8f), Theme.TextDim, new RectangleF(bar.Right + Theme.Sf(8), y, w - bar.Width - Theme.Sf(8), Theme.Sf(16)));
                y += Theme.Sf(19);
            }
            Theme.TextWrap(g, n.FullPath, Theme.Font(7.5f), Theme.TextDim, new RectangleF(x, y, w, r.Bottom - y - Theme.Sf(6)));
        }

        void DrawRow(Graphics g, RectangleF rr, FsNode n, string label, string right, float frac, Color c)
        {
            int idx = rows.Count;
            rows.Add(new KeyValuePair<RectangleF, FsNode>(rr, n));
            if (idx == hover && n != null)
                using (var b = new SolidBrush(Theme.A(c, 35))) g.FillRectangle(b, rr);
            using (var b = new SolidBrush(Theme.A(c, 45))) g.FillRectangle(b, rr.X, rr.Bottom - Theme.Sf(3), rr.Width * Math.Max(0.01f, frac), Theme.Sf(3));
            using (var b = new SolidBrush(c)) g.FillEllipse(b, rr.X + Theme.Sf(2), rr.Y + rr.Height / 2 - Theme.Sf(4), Theme.Sf(7), Theme.Sf(7));
            float rw = Theme.Sf(78);
            Theme.Text1(g, label, Theme.Font(8.5f), Theme.Text, new RectangleF(rr.X + Theme.Sf(14), rr.Y, rr.Width - rw - Theme.Sf(16), rr.Height));
            Theme.Text1(g, right, Theme.Font(8.5f, true), c, new RectangleF(rr.Right - rw, rr.Y, rw, rr.Height), StringAlignment.Far);
        }

        void DrawTop(Graphics g, Rectangle r)
        {
            Theme.DrawPanel(g, r, Theme.Cyan, Lang.T("largest"));
            if (view == null || view.Children == null) return;
            float x = r.X + Theme.Sf(10), w = r.Width - Theme.Sf(20), y = r.Y + Theme.Sf(32), rh = Theme.Sf(24);
            int count = 0;
            foreach (var c in view.Children)
            {
                if (y + rh > r.Bottom - Theme.Sf(6)) break;
                float frac = view.Size > 0 ? (float)c.Size / view.Size : 0;
                DrawRow(g, new RectangleF(x, y, w, rh), c, (c.IsDir ? "▸ " : "") + c.Name, Theme.Size(c.Size), frac, Theme.Neon(count * 0.13));
                y += rh + Theme.Sf(2); count++;
            }
        }

        void DrawTypes(Graphics g, Rectangle r)
        {
            Theme.DrawPanel(g, r, Theme.Orange, Lang.T("types"));
            if (view == null) return;
            if (typesFor != view) { types = Scanner.Extensions(view); typesFor = view; }
            float x = r.X + Theme.Sf(10), w = r.Width - Theme.Sf(20), y = r.Y + Theme.Sf(32), rh = Theme.Sf(24);
            int i = 0;
            foreach (var t in types)
            {
                if (y + rh > r.Bottom - Theme.Sf(6)) break;
                float frac = view.Size > 0 ? (float)t.Size / view.Size : 0;
                string label = (t.Ext.Length > 0 ? t.Ext : Lang.T("no_ext")) + "  ×" + Theme.Count(t.Count);
                DrawRow(g, new RectangleF(x, y, w, rh), null, label, Theme.Size(t.Size), frac, Theme.Neon(0.55 + i * 0.11));
                y += rh + Theme.Sf(2); i++;
            }
        }

        int RowAt(Point p)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Value != null && rows[i].Key.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = RowAt(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = RowAt(e.Location);
            if (i < 0) return;
            if (e.Button == MouseButtons.Left && RowClicked != null) RowClicked(rows[i].Value);
            if (e.Button == MouseButtons.Right && RowContext != null) RowContext(rows[i].Value, e.Location);
        }
    }

    // ======================= status bar =======================
    public class NeonStatus : NeonControl
    {
        string left = "", right = "";
        public void Set(string l, string r) { left = l ?? ""; if (r != null) right = r; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Theme.Panel);
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, Width + 1, 2), Theme.Pink, Theme.Cyan, 0f)) g.FillRectangle(b, 0, 0, Width, 1);
            var f = Theme.Font(8.5f);
            // the hint on the right gets all the room the status text does not need
            float pad = Theme.Sf(10);
            float lw = Math.Min(g.MeasureString(left, f).Width + pad, Width * 0.6f);
            float rw = Width - lw - 3 * pad;
            // a path (while scanning) is shortened in the middle, any other message at the end
            var trim = left.IndexOf('\\') >= 0 ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter;
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = trim, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Theme.Text))
                g.DrawString(left, f, b, new RectangleF(pad, 0, lw, Height), sf);
            using (var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(right, f, b, new RectangleF(Width - pad - rw, 0, rw, Height), sf);
        }
    }

    // ======================= menu colours =======================
    public class NeonColors : ProfessionalColorTable
    {
        static Color Sel { get { return Theme.Sel; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Theme.Pink; } }
        public override Color MenuItemBorder { get { return Theme.Pink; } }
        public override Color MenuItemSelected { get { return Sel; } }
        public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
        public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
        public override Color MenuItemPressedGradientBegin { get { return Sel; } }
        public override Color MenuItemPressedGradientEnd { get { return Sel; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Panel; } }
        public override Color CheckBackground { get { return Theme.A(Theme.Pink, 80); } }
        public override Color CheckSelectedBackground { get { return Theme.A(Theme.Pink, 120); } }
    }

    public class NeonRenderer : ToolStripProfessionalRenderer
    {
        public NeonRenderer() : base(new NeonColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled) e.TextColor = Theme.TextDim;
            else if (e.Item.Selected) e.TextColor = Theme.Hi;
            else if (e.Item.ForeColor == Theme.Orange || e.Item.ForeColor == Theme.Red) e.TextColor = e.Item.ForeColor;
            else e.TextColor = Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Cyan;
            base.OnRenderArrow(e);
        }
    }

    // ======================= list dialog =======================
    public class ListDialog : Form
    {
        public readonly ListView List;
        readonly string title;

        public ListDialog(string title, string[] columns, int[] widths)
        {
            this.title = title;
            Text = "ScanKet – " + title;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(820), Theme.S(540));
            MinimumSize = new Size(Theme.S(480), Theme.S(320));
            ShowInTaskbar = false;
            // no size grip: WinForms hit-tests it with unsigned coordinates, so on a monitor left of / above the
            // primary one (negative coordinates) every click in a maximized dialog was eaten as "resize corner"
            SizeGripStyle = SizeGripStyle.Hide;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            DoubleBuffered = true;
            List = new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None,
                BackColor = Theme.Panel, ForeColor = Theme.Text, OwnerDraw = true, Font = Theme.Font(9.5f), MultiSelect = false
            };
            for (int i = 0; i < columns.Length; i++) List.Columns.Add(columns[i], Theme.S(widths[i]));
            List.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (var b = new SolidBrush(Theme.PanelHi)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var pen = new Pen(Theme.Pink)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Theme.Text1(e.Graphics, e.Header.Text, Theme.Font(9f, true), Theme.Cyan, new RectangleF(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height));
            };
            NeonList.Decorate(List);
            TableExport.Attach(List, this, "ScanKet_list", null);
            List.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            List.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
            Controls.Add(List);
            Padding = new Padding(Theme.S(12), Theme.S(48), Theme.S(12), Theme.S(12));
            List.Dock = DockStyle.Fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new LinearGradientBrush(ClientRectangle, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            Theme.GlowText(g, title, Theme.Font(13f, true), Theme.Pink, new PointF(Theme.Sf(14), Theme.Sf(12)), 80);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }
}
