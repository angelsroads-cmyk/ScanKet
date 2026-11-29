// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>Interactive neon sunburst (ring) chart of a folder tree.</summary>
    public class SunburstView : NeonControl
    {
        class Seg
        {
            public FsNode Node;
            public int Depth;
            public float Start, Sweep;
            public Color Color;
            public GraphicsPath Path;
        }

        const float MinSweep = 0.4f;      // degrees: smaller items are merged
        const float SmallFileSweep = 1.6f; // degrees: "summarize" threshold for files

        FsNode root;
        int maxDepth = 6;
        bool summarize = true;
        List<Seg>[] rings = new List<Seg>[0];
        int usedDepth = 1;
        PointF center;
        float rCenter, ringW, rOuter;
        Bitmap cache;
        Seg hover;
        bool hoverCenter;
        Point mouse;
        FsNode selected;

        // animation
        readonly Timer timer = new Timer { Interval = 16 };
        DateTime animStart;
        float anim = 1f;

        // scanning state
        public bool Scanning;
        public long ScanFiles, ScanBytes;
        public string ScanPath = "";
        /// <summary>Expected bytes of the running scan (used space of the drive, or the size found last time); 0 = unknown.</summary>
        public long ScanTotal;
        public bool ScanTotalFromLast;
        /// <summary>Files found by the previous scan of the same path: the time estimate is based on files, not bytes (bytes come unevenly). 0 = no estimate.</summary>
        public long ScanFilesTotal;      // the expectation comes from the previous scan, not from the drive
        public DateTime ScanStart = DateTime.Now;
        /// <summary>Warning shown over the chart, e.g. "the scan was stopped: the proportions are not exact". null = none.</summary>
        public string Notice;
        /// <summary>Text of the empty chart instead of "choose a drive" (e.g. after a drive was picked).</summary>
        public string EmptyHint;
        /// <summary>Search result: matches and the folders leading to them stay bright, the rest is dimmed. null = no search.</summary>
        public HashSet<FsNode> Marked, Hits;
        public Color NoticeColor = Color.Orange;
        float radar;

        public event Action<FsNode> HoverChanged;
        public event Action<FsNode> Drill;
        public event Action CenterClicked;
        public event Action<FsNode> SelectedChanged;
        public event Action<FsNode, Point> ContextRequested;
        public event Action<int> DepthChanged;

        public SunburstView()
        {
            timer.Tick += OnTick;
        }

        /// <summary>Re-colours everything after a theme switch.</summary>
        public void ThemeChanged()
        {
            BackColor = Theme.Bg;
            Geometry();
            RenderCache();
            Invalidate();
        }

        public FsNode Root { get { return root; } }
        public FsNode Selected { get { return selected; } }
        public int MaxDepth { get { return maxDepth; } }

        public bool Summarize
        {
            get { return summarize; }
            set { summarize = value; Rebuild(false); }
        }

        public void SetDepth(int d)
        {
            d = Math.Max(2, Math.Min(12, d));
            if (d == maxDepth) return;
            maxDepth = d;
            Rebuild(false);
            if (DepthChanged != null) DepthChanged(d);
        }

        public void SetRoot(FsNode node, bool animate)
        {
            root = node;
            selected = null;
            Rebuild(animate);
        }

        public void Select(FsNode n)
        {
            selected = n;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(n);
        }

        public void StartScanAnimation() { Scanning = true; timer.Start(); Invalidate(); }
        public void StopScanAnimation() { Scanning = false; if (anim >= 1) timer.Stop(); Invalidate(); }

        void OnTick(object s, EventArgs e)
        {
            if (Scanning) radar = (radar + 4f) % 360f;
            if (anim < 1f)
            {
                float t = (float)((DateTime.Now - animStart).TotalMilliseconds / 420.0);
                anim = t >= 1 ? 1 : 1 - (1 - t) * (1 - t) * (1 - t);
                if (anim >= 1) { RenderCache(); if (!Scanning) timer.Stop(); }
            }
            else if (!Scanning) timer.Stop();
            Invalidate();
        }

        // ---------------- layout ----------------
        public void Rebuild(bool animate)
        {
            if (rings != null) foreach (var r in rings) if (r != null) foreach (var s in r) s.Path.Dispose();
            rings = new List<Seg>[maxDepth];
            for (int i = 0; i < maxDepth; i++) rings[i] = new List<Seg>();
            hover = null;
            usedDepth = 1;
            if (root != null && root.Size > 0) AddChildren(root, 0, -90f, 360f);
            for (int i = 0; i < maxDepth; i++) if (rings[i].Count > 0) usedDepth = i + 1;
            Geometry();
            if (animate) { anim = 0; animStart = DateTime.Now; timer.Start(); }
            else anim = 1;
            RenderCache();
            Invalidate();
        }

        void AddChildren(FsNode node, int depth, float start, float sweep)
        {
            if (depth >= maxDepth || node.Children == null || node.Size <= 0) return;
            float a = start;
            List<FsNode> rest = null;
            long restSize = 0;
            foreach (var c in node.Children)
            {
                float sw = (float)(sweep * ((double)c.Size / node.Size));
                bool tiny = sw < MinSweep;
                bool smallFile = summarize && !c.IsDir && sw < SmallFileSweep;
                if (tiny || smallFile)
                {
                    if (rest == null) rest = new List<FsNode>();
                    rest.Add(c); restSize += c.Size;
                    continue;
                }
                rings[depth].Add(new Seg { Node = c, Depth = depth, Start = a, Sweep = sw });
                if (c.IsDir) AddChildren(c, depth + 1, a, sw);
                a += sw;
            }
            if (rest != null && restSize > 0)
            {
                float sw = (float)(sweep * ((double)restSize / node.Size));
                if (sw >= 0.15f)
                {
                    long files = 0;
                    foreach (var r in rest) files += r.Files;
                    var g = new FsNode { IsGroup = true, Parent = node, Size = restSize, Files = files, GroupItems = rest, Name = Lang.F("group", Theme.Count(rest.Count)) };
                    rings[depth].Add(new Seg { Node = g, Depth = depth, Start = a, Sweep = sw });
                }
            }
        }

        void Geometry()
        {
            center = new PointF(Width / 2f, Height / 2f);
            float R = Math.Min(Width, Height) / 2f - Theme.Sf(16);
            if (R < 40) R = 40;
            rOuter = R;
            rCenter = R * (usedDepth <= 3 ? 0.30f : 0.24f);
            ringW = (R - rCenter) / Math.Max(1, usedDepth);
            foreach (var ring in rings)
                foreach (var s in ring)
                {
                    if (s.Path != null) s.Path.Dispose();
                    float r1 = rCenter + s.Depth * ringW + 1.2f, r2 = rCenter + (s.Depth + 1) * ringW;
                    s.Path = Sector(r1, r2, s.Start, s.Sweep);
                    double mid = (s.Start + s.Sweep / 2 + 90) / 360.0;
                    Color c = Theme.Neon(mid);
                    if (s.Node.IsGroup) c = Theme.Mix(c, Theme.Bg, 0.65f);
                    else if (!s.Node.IsDir) c = Theme.Mix(c, Color.White, 0.12f);   // files: bright neon outline, dark glass fill (see FillOf)
                    else c = Theme.Mix(c, Color.White, Math.Min(0.4f, s.Depth * 0.07f));
                    if (s.Node.IsLink) c = Theme.Mix(c, Theme.Bg, 0.7f);
                    s.Color = c;
                }
        }

        GraphicsPath Sector(float r1, float r2, float start, float sweep)
        {
            var p = new GraphicsPath();
            float cx = center.X, cy = center.Y;
            if (sweep >= 359.9f)
            {
                p.AddEllipse(cx - r2, cy - r2, 2 * r2, 2 * r2);
                p.AddEllipse(cx - r1, cy - r1, 2 * r1, 2 * r1);
                return p;
            }
            p.AddArc(cx - r2, cy - r2, 2 * r2, 2 * r2, start, sweep);
            p.AddArc(cx - r1, cy - r1, 2 * r1, 2 * r1, start + sweep, -sweep);
            p.CloseFigure();
            return p;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 10 || Height < 10) return;
            Geometry();
            RenderCache();
            Invalidate();
        }

        // ---------------- rendering ----------------
        void RenderCache()
        {
            if (Width < 10 || Height < 10) return;
            if (cache != null) cache.Dispose();
            cache = new Bitmap(Width, Height);
            using (var g = Graphics.FromImage(cache))
            {
                Theme.Smooth(g);
                DrawBackground(g);
                DrawSegments(g);
            }
        }

        void DrawBackground(Graphics g)
        {
            g.Clear(BackColor);
            float R = rOuter + Theme.Sf(12);
            // radar grid
            using (var pen = new Pen(Theme.A(Theme.Purple, 28), 1))
            {
                for (int i = 1; i <= 4; i++) { float r = R * i / 4f; g.DrawEllipse(pen, center.X - r, center.Y - r, 2 * r, 2 * r); }
                for (int a = 0; a < 360; a += 30)
                {
                    double rad = a * Math.PI / 180;
                    g.DrawLine(pen, center.X, center.Y, center.X + (float)Math.Cos(rad) * R, center.Y + (float)Math.Sin(rad) * R);
                }
            }
            // outer neon ring
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(center.X - R, center.Y - R, 2 * R, 2 * R);
                using (var br = new LinearGradientBrush(new RectangleF(center.X - R, center.Y - R, 2 * R, 2 * R), Theme.Pink, Theme.Cyan, 45f))
                {
                    for (int i = 3; i >= 1; i--)
                        using (var pen = new Pen(Theme.A(i == 1 ? Theme.Pink : Theme.Purple, 30 / i), Theme.Sf(i * 3))) g.DrawPath(pen, path);
                    using (var pen = new Pen(br, Theme.Sf(1.6f))) g.DrawPath(pen, path);
                }
            }
        }

        void DrawSegments(Graphics g)
        {
            // Folders: solid glowing blocks with a bright "lip" on the outer edge (there is more inside).
            // Files: neon tubes – dark glass inside, a glowing outline of their own colour.
            // Grouped small files: dim, hatched.
            foreach (var ring in rings)
                foreach (var s in ring)
                {
                    using (var b = new SolidBrush(FillOf(s))) g.FillPath(b, s.Path);
                    if (s.Node.IsGroup)
                        using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Theme.A(Theme.Hi, Theme.Light ? 50 : 40), Color.Transparent)) g.FillPath(hb, s.Path);
                }
            using (var border = new Pen(Theme.A(Theme.Bg, 200), 1f))
                foreach (var ring in rings)
                    foreach (var s in ring)
                    {
                        if (IsFile(s.Node))
                        {
                            if (s.Sweep < 0.5f) continue;
                            using (var glow = new Pen(Theme.A(s.Color, Theme.Light ? 40 : 60), Theme.Sf(3.2f)) { LineJoin = LineJoin.Round }) g.DrawPath(glow, s.Path);
                            using (var pen = new Pen(FileLine(s.Color), Theme.Sf(1.3f)) { LineJoin = LineJoin.Round }) g.DrawPath(pen, s.Path);
                        }
                        else
                        {
                            if (s.Sweep > 1.2f) g.DrawPath(border, s.Path);
                            if (!s.Node.IsGroup && s.Sweep >= 1.5f) DrawLip(g, s);
                        }
                    }
        }

        static bool IsFile(FsNode n) { return !n.IsDir && !n.IsGroup; }

        static Color FillOf(Seg s)
        {
            if (!IsFile(s.Node)) return s.Color;
            return Theme.Mix(s.Color, Theme.Bg, Theme.Light ? 0.5f : 0.66f);   // dark glass
        }

        static Color FileLine(Color c) { return Theme.Light ? Theme.Mix(c, Color.Black, 0.2f) : Theme.Mix(c, Color.White, 0.2f); }

        /// <summary>Bright arc along the outer edge of a folder, a little inside so neighbours do not cover it.</summary>
        void DrawLip(Graphics g, Seg s)
        {
            float r = rCenter + (s.Depth + 1) * ringW - Theme.Sf(2.6f);
            if (r <= 0) return;
            float inset = Math.Min(s.Sweep * 0.2f, 0.9f);
            using (var p = new GraphicsPath())
            {
                if (s.Sweep >= 359.9f) p.AddEllipse(center.X - r, center.Y - r, 2 * r, 2 * r);
                else p.AddArc(center.X - r, center.Y - r, 2 * r, 2 * r, s.Start + inset, s.Sweep - 2 * inset);
                Color lip = Theme.Light ? Theme.Mix(s.Color, Color.Black, 0.25f) : Theme.Mix(s.Color, Color.White, 0.55f);
                using (var glow = new Pen(Theme.A(lip, 70), Theme.Sf(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawPath(glow, p);
                using (var pen = new Pen(lip, Theme.Sf(2.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawPath(pen, p);
            }
        }

        /// <summary>Small key in the bottom-left corner: folder / file / grouped small files.</summary>
        void DrawLegend(Graphics g)
        {
            var f = Theme.Font(8f);
            float x = Theme.Sf(6), y = Height - Theme.Sf(66), sw = Theme.Sf(22), sh = Theme.Sf(13), rowH = Theme.Sf(20);
            Color c = Theme.Neon(0.62);
            // folder
            var r1 = new RectangleF(x, y + (rowH - sh) / 2, sw, sh);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r1);
            Color lip = Theme.Light ? Theme.Mix(c, Color.Black, 0.25f) : Theme.Mix(c, Color.White, 0.55f);
            using (var pen = new Pen(lip, Theme.Sf(2.4f))) g.DrawLine(pen, r1.X + 1, r1.Y + Theme.Sf(1.6f), r1.Right - 1, r1.Y + Theme.Sf(1.6f));
            Theme.Text1(g, Lang.T("lg_dir"), f, Theme.TextDim, new RectangleF(x + sw + Theme.Sf(8), y, Theme.Sf(160), rowH));
            // file
            y += rowH;
            var r2 = new RectangleF(x + 1, y + (rowH - sh) / 2, sw - 2, sh);
            using (var b = new SolidBrush(Theme.Mix(c, Theme.Bg, Theme.Light ? 0.5f : 0.66f))) g.FillRectangle(b, r2);
            using (var pen = new Pen(FileLine(c), Theme.Sf(1.3f))) g.DrawRectangle(pen, r2.X, r2.Y, r2.Width, r2.Height);
            Theme.Text1(g, Lang.T("lg_file"), f, Theme.TextDim, new RectangleF(x + sw + Theme.Sf(8), y, Theme.Sf(160), rowH));
            // grouped small files
            y += rowH;
            var r3 = new RectangleF(x, y + (rowH - sh) / 2, sw, sh);
            using (var b = new SolidBrush(Theme.Mix(c, Theme.Bg, 0.65f))) g.FillRectangle(b, r3);
            using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Theme.A(Theme.Hi, Theme.Light ? 50 : 40), Color.Transparent)) g.FillRectangle(hb, r3);
            Theme.Text1(g, Lang.T("lg_group"), f, Theme.TextDim, new RectangleF(x + sw + Theme.Sf(8), y, Theme.Sf(160), rowH));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            if (Scanning) { DrawBackgroundIfNeeded(g); DrawRadar(g); return; }
            if (root == null) { DrawBackgroundIfNeeded(g); DrawEmpty(g); return; }

            if (anim < 1f)
            {
                DrawBackground(g);
                var st = g.Save();
                g.TranslateTransform(center.X, center.Y);
                g.RotateTransform((1 - anim) * -40f);
                g.ScaleTransform(0.35f + 0.65f * anim, 0.35f + 0.65f * anim);
                g.TranslateTransform(-center.X, -center.Y);
                DrawSegments(g);
                g.Restore(st);
            }
            else if (cache != null) g.DrawImageUnscaled(cache, 0, 0);

            if (anim >= 1f && Marked != null)
            {
                using (var dim = new SolidBrush(Theme.A(Theme.Bg, Theme.Light ? 200 : 185)))
                    foreach (var ring in rings)
                        foreach (var sg in ring)
                        {
                            bool on = Marked.Contains(sg.Node);
                            if (!on && sg.Node.IsGroup && sg.Node.GroupItems != null)
                                foreach (var gi in sg.Node.GroupItems) if (Marked.Contains(gi)) { on = true; break; }
                            if (!on) g.FillPath(dim, sg.Path);
                            else if (Hits != null && Hits.Contains(sg.Node)) Theme.Glow(g, sg.Path, Theme.Yellow, Theme.Sf(1.4f), 80);
                        }
            }
            if (anim >= 1f)
            {
                if (selected != null) { var s = Find(selected); if (s != null) Highlight(g, s, Theme.Yellow, false); }
                if (hover != null) Highlight(g, hover, Theme.Hi, true);
            }
            DrawCenter(g);
            if (Height > Theme.Sf(240)) DrawLegend(g);
            DrawNotice(g);
            if (hover != null && anim >= 1f) DrawTip(g, hover.Node);
        }

        /// <summary>Short form of the notice for the collapsed chip, e.g. "Incomplete scan: ≈27%".</summary>
        public string NoticeShort;
        public bool NoticeCollapsed;
        RectangleF noticeRect;

        /// <summary>The notice never covers the chart: it sits in the free strip left of the circle as a tall narrow
        /// block; when that strip is too narrow (or the user collapsed it) it becomes a small chip that opens on click.</summary>
        void DrawNotice(Graphics g)
        {
            noticeRect = RectangleF.Empty;
            if (string.IsNullOrEmpty(Notice)) return;
            float m = Theme.Sf(8);
            float free = center.X - rOuter - 2 * m;
            var f = Theme.Font(8.5f, true);
            // NoticeCollapsed is the user's toggle: with room at the side the block is open by default, without room the chip is
            bool room = free >= Theme.Sf(170);
            if (room && !NoticeCollapsed)
            {
                float w = Math.Min(free, Theme.Sf(300));
                float th = g.MeasureString(Notice, f, (int)(w - Theme.Sf(22))).Height;
                var r = new RectangleF(m, m, w, th + Theme.Sf(48));
                using (var p = Theme.Round(r, Theme.Sf(8)))
                {
                    using (var bb = new SolidBrush(Theme.A(Theme.Bg, 230))) g.FillPath(bb, p);
                    Theme.Glow(g, p, NoticeColor, 1.2f, 60);
                }
                Theme.Text1(g, "⚠  " + (NoticeShort ?? ""), Theme.Font(9.5f, true), NoticeColor, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(6), w - Theme.Sf(20), Theme.Sf(22)));
                Theme.TextWrap(g, Notice, f, Theme.Text, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(30), w - Theme.Sf(20), th + Theme.Sf(4)));
                Theme.Text1(g, "▴", Theme.Font(9f, true), Theme.TextDim, new RectangleF(r.Right - Theme.Sf(24), r.Y + Theme.Sf(5), Theme.Sf(18), Theme.Sf(20)), StringAlignment.Center);
                noticeRect = r;
                return;
            }
            if (!room && NoticeCollapsed)
            {
                // no room at the side: the opened notice is an overlay the user asked for, closed by another click
                float w = Math.Min(Width - 2 * m, Theme.Sf(520));
                float th = g.MeasureString(Notice, f, (int)(w - Theme.Sf(22))).Height;
                var r = new RectangleF(m, m, w, th + Theme.Sf(48));
                using (var p = Theme.Round(r, Theme.Sf(8)))
                {
                    using (var bb = new SolidBrush(Theme.A(Theme.Bg, 240))) g.FillPath(bb, p);
                    Theme.Glow(g, p, NoticeColor, 1.2f, 60);
                }
                Theme.Text1(g, "⚠  " + (NoticeShort ?? ""), Theme.Font(9.5f, true), NoticeColor, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(6), w - Theme.Sf(20), Theme.Sf(22)));
                Theme.TextWrap(g, Notice, f, Theme.Text, new RectangleF(r.X + Theme.Sf(10), r.Y + Theme.Sf(30), w - Theme.Sf(20), th + Theme.Sf(4)));
                Theme.Text1(g, "▴", Theme.Font(9f, true), Theme.TextDim, new RectangleF(r.Right - Theme.Sf(24), r.Y + Theme.Sf(5), Theme.Sf(18), Theme.Sf(20)), StringAlignment.Center);
                noticeRect = r;
                return;
            }
            string chip = "⚠  " + (NoticeShort ?? "") + "  ▾";
            var cf = Theme.Font(9f, true);
            float cw = Math.Min(Width - 2 * m, g.MeasureString(chip, cf).Width + Theme.Sf(20));
            var cr = new RectangleF(m, m, cw, Theme.Sf(28));
            using (var p = Theme.Round(cr, Theme.Sf(14)))
            {
                using (var bb = new SolidBrush(Theme.A(Theme.Bg, 230))) g.FillPath(bb, p);
                Theme.Glow(g, p, NoticeColor, 1.2f, 60);
            }
            Theme.Text1(g, chip, cf, NoticeColor, cr, StringAlignment.Center);
            noticeRect = cr;
        }

        /// <summary>A click on the notice opens or collapses it.</summary>
        bool NoticeClick(Point p)
        {
            if (noticeRect.IsEmpty || !noticeRect.Contains(p)) return false;
            NoticeCollapsed = !NoticeCollapsed;
            Invalidate();
            return true;
        }

        /// <summary>Share of the expected bytes already scanned (0..0.99 while scanning), or -1 when unknown.</summary>
        public float ScanProgress
        {
            get { return ScanTotal > 0 ? Math.Min(0.99f, (float)ScanBytes / ScanTotal) : -1f; }
        }

        void DrawBackgroundIfNeeded(Graphics g)
        {
            if (cache != null && root == null) g.DrawImageUnscaled(cache, 0, 0);
            else DrawBackground(g);
        }

        Seg Find(FsNode n)
        {
            foreach (var r in rings) foreach (var s in r) if (s.Node == n) return s;
            return null;
        }

        void Highlight(Graphics g, Seg s, Color c, bool fill)
        {
            if (fill) using (var b = new SolidBrush(Theme.A(Color.White, 60))) g.FillPath(b, s.Path);
            Theme.Glow(g, s.Path, c, Theme.Sf(1.6f), 90);
        }

        void DrawCenter(Graphics g)
        {
            float r = rCenter - Theme.Sf(4);
            var rect = new RectangleF(center.X - r, center.Y - r, 2 * r, 2 * r);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterColor = Theme.PanelHi;
                    pg.SurroundColors = new[] { Theme.Bg };
                    g.FillPath(pg, path);
                }
                Theme.Glow(g, path, hoverCenter ? Theme.Pink : Theme.Cyan, Theme.Sf(1.5f), hoverCenter ? 110 : 60);
            }
            if (root == null) return;
            string num, unit;
            Theme.SplitSize(root.Size, out num, out unit);
            float dh = Math.Max(Theme.Sf(12), Math.Min(r * 0.42f, Theme.Sf(54)));
            float nw = SevenSeg.Measure(num, dh);
            SevenSeg.Draw(g, num, center.X - nw / 2, center.Y - dh / 2, dh, Theme.Cyan);
            var fName = Theme.Font(Math.Max(7f, Math.Min(12f, r / 9f)), true);
            string name = root.Parent == null ? root.FullPath : root.Name;
            Theme.Text1(g, name, fName, Theme.Pink, new RectangleF(center.X - r * 0.85f, center.Y - dh / 2 - r * 0.34f, r * 1.7f, r * 0.3f), StringAlignment.Center);
            var fUnit = Theme.Font(Math.Max(7f, Math.Min(11f, r / 10f)), true);
            string bottom = hoverCenter && root.Parent != null ? Lang.T("up_hint") : unit;
            Theme.Text1(g, bottom, fUnit, hoverCenter ? Theme.Pink : Theme.Orange, new RectangleF(center.X - r * 0.8f, center.Y + dh / 2 + r * 0.04f, r * 1.6f, r * 0.28f), StringAlignment.Center);
        }

        void DrawTip(Graphics g, FsNode n)
        {
            string l1 = n.IsGroup ? n.Name : n.Name;
            string l2 = Theme.Size(n.Size);
            double pct = root != null && root.Size > 0 ? 100.0 * n.Size / root.Size : 0;
            l2 += "  ·  " + pct.ToString("0.0") + "%";
            if (n.IsDir || n.IsGroup) l2 += "  ·  " + Theme.Count(n.Files) + " " + Lang.T("files").ToLowerInvariant();
            var f1 = Theme.Font(9.5f, true); var f2 = Theme.Font(8.5f);
            SizeF s1 = g.MeasureString(l1, f1), s2 = g.MeasureString(l2, f2);
            float w = Math.Min(Math.Max(s1.Width, s2.Width) + Theme.Sf(20), Theme.Sf(380)), h = s1.Height + s2.Height + Theme.Sf(14);
            float x = mouse.X + Theme.Sf(18), y = mouse.Y + Theme.Sf(16);
            if (x + w > Width - 4) x = mouse.X - w - Theme.Sf(10);
            if (y + h > Height - 4) y = mouse.Y - h - Theme.Sf(10);
            var r = new RectangleF(x, y, w, h);
            using (var p = Theme.Round(r, Theme.Sf(7)))
            {
                using (var b = new SolidBrush(Theme.A(Theme.Bg, 235))) g.FillPath(b, p);
                Theme.Glow(g, p, hover != null ? hover.Color : Theme.Cyan, 1.2f, 50);
            }
            Theme.Text1(g, l1, f1, Theme.Text, new RectangleF(x + Theme.Sf(10), y + Theme.Sf(6), w - Theme.Sf(20), s1.Height));
            Theme.Text1(g, l2, f2, Theme.Cyan, new RectangleF(x + Theme.Sf(10), y + Theme.Sf(7) + s1.Height, w - Theme.Sf(20), s2.Height));
        }

        void DrawRadar(Graphics g)
        {
            float R = rOuter;
            for (int i = 0; i < 40; i++)
            {
                using (var b = new SolidBrush(Theme.A(Theme.Pink, (int)(70 * (1 - i / 40f)))))
                    g.FillPie(b, center.X - R, center.Y - R, 2 * R, 2 * R, radar - i * 1.6f - 1.6f, 1.7f);
            }
            float a = (float)(radar * Math.PI / 180);
            using (var pen = new Pen(Theme.Cyan, Theme.Sf(2)))
                g.DrawLine(pen, center.X, center.Y, center.X + (float)Math.Cos(a) * R, center.Y + (float)Math.Sin(a) * R);
            float r = Math.Max(rCenter, R * 0.36f);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(center.X - r, center.Y - r, 2 * r, 2 * r);
                using (var b = new SolidBrush(Theme.A(Theme.Bg, 230))) g.FillPath(b, path);
                Theme.Glow(g, path, Theme.Cyan, 1.5f, 70);
            }
            string num, unit;
            Theme.SplitSize(ScanBytes, out num, out unit);
            float dh = Math.Max(Theme.Sf(12), Math.Min(r * 0.32f, Theme.Sf(44)));
            float w = SevenSeg.Measure(num, dh);
            SevenSeg.Draw(g, num, center.X - w / 2, center.Y - dh * 0.9f, dh, Theme.Cyan);
            Theme.Text1(g, unit, Theme.Font(10f, true), Theme.Orange, new RectangleF(center.X - r, center.Y + dh * 0.2f, 2 * r, Theme.Sf(20)), StringAlignment.Center);
            string files = Theme.Count(ScanFiles);
            float fh = dh * 0.5f, fw = SevenSeg.Measure(files, fh);
            SevenSeg.Draw(g, files, center.X - fw / 2, center.Y + dh * 0.2f + Theme.Sf(24), fh, Theme.Pink);
            Theme.Text1(g, Lang.T("scanning"), Theme.Font(9f, true), Theme.TextDim, new RectangleF(center.X - r, center.Y - dh * 0.9f - Theme.Sf(26), 2 * r, Theme.Sf(20)), StringAlignment.Center);

            // progress ring around the center disc + the share in words under it
            float pr = ScanProgress;
            float rr = r + Theme.Sf(12), thick = Theme.Sf(9);
            var ring = new RectangleF(center.X - rr, center.Y - rr, 2 * rr, 2 * rr);
            using (var pen = new Pen(Theme.A(Theme.Purple, 70), thick)) g.DrawEllipse(pen, ring);
            if (pr >= 0)
            {
                using (var pen = new Pen(Theme.Lime, thick) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    if (pr > 0.003f) g.DrawArc(pen, ring, -90, 360 * pr);
                using (var pen = new Pen(Theme.A(Theme.Lime, 60), thick + Theme.Sf(6)))
                    if (pr > 0.003f) g.DrawArc(pen, ring, -90, 360 * pr);
            }
            else
            {
                // unknown total: a running arc, so it is still clear that work goes on
                using (var pen = new Pen(Theme.Lime, thick) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, ring, radar * 2 - 90, 50);
            }
            string l1, l2 = null;
            if (pr >= 0)
            {
                l1 = Lang.F(ScanTotalFromLast ? "scan_pct_last" : "scan_pct", ((int)(pr * 100)).ToString());
                double el = (DateTime.Now - ScanStart).TotalSeconds;
                float pf = ScanFilesTotal > 0 ? Math.Min(0.99f, (float)ScanFiles / ScanFilesTotal) : -1f;
                if (pf > 0.04f && el > 4)
                {
                    double left = el * (1 - pf) / pf;
                    l2 = Lang.F("scan_left", left >= 90 ? Lang.F("scan_min", Math.Ceiling(left / 60)) : Lang.F("scan_sec", Math.Max(5, Math.Round(left / 5) * 5)));
                }
            }
            else l1 = Lang.T("scan_pct_unknown");
            l2 = (l2 != null ? l2 + "  ·  " : "") + Lang.T("scan_stop_hint");
            float ty = center.Y + rr + thick + Theme.Sf(10);
            var f1 = Theme.Font(11f, true); var f2 = Theme.Font(8.5f);
            float tw = Math.Min(Width - Theme.Sf(16), Math.Max(g.MeasureString(l1, f1).Width, g.MeasureString(l2, f2).Width) + Theme.Sf(28));
            using (var p = Theme.Round(new RectangleF(center.X - tw / 2, ty, tw, Theme.Sf(46)), Theme.Sf(10)))
            using (var b = new SolidBrush(Theme.A(Theme.Bg, 215))) g.FillPath(b, p);
            Theme.Text1(g, l1, f1, Theme.Lime, new RectangleF(center.X - tw / 2, ty + Theme.Sf(3), tw, Theme.Sf(22)), StringAlignment.Center);
            Theme.Text1(g, l2, f2, Theme.TextDim, new RectangleF(center.X - tw / 2, ty + Theme.Sf(24), tw, Theme.Sf(18)), StringAlignment.Center);
        }

        void DrawEmpty(Graphics g)
        {
            float r = rCenter;
            // the text may be wider than the small center disc: use the width of the whole chart (or of the control)
            float w = Math.Min(Width - Theme.Sf(16), Math.Max(r * 3.2f, rOuter * 1.7f));
            float x = center.X - w / 2, y = center.Y + Theme.Sf(2);
            string t1 = EmptyHint ?? Lang.T("start_hint"), t2 = Lang.T("drop_hint");
            // soft backdrop under the text (drawn first, so the center ring stays on top) – grid lines do not cross the letters
            var f1 = Theme.Font(10f, true); var f2 = Theme.Font(8.5f);
            float bw = Math.Min(w, Math.Max(g.MeasureString(t1, f1).Width, g.MeasureString(t2, f2).Width) + Theme.Sf(24));
            using (var p = Theme.Round(new RectangleF(center.X - bw / 2, y - Theme.Sf(3), bw, Theme.Sf(48)), Theme.Sf(10)))
            using (var b = new SolidBrush(Theme.A(Theme.Bg, 200))) g.FillPath(b, p);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(center.X - r, center.Y - r, 2 * r, 2 * r);
                using (var b = new SolidBrush(Theme.A(Theme.Bg, 230))) g.FillPath(b, path);
                Theme.Glow(g, path, Theme.Pink, 1.5f, 70);
            }
            Icons.Draw(g, IconKind.Hdd, new RectangleF(center.X - r * 0.3f, center.Y - r * 0.62f, r * 0.6f, r * 0.6f), Theme.Cyan);
            float h1 = Theme.TextFit(g, t1, 10f, 7f, true, Theme.Text, new RectangleF(x, y, w, Theme.Sf(40)));
            Theme.TextFit(g, t2, 8.5f, 6.5f, false, Theme.TextDim, new RectangleF(x, y + h1 + Theme.Sf(2), w, Theme.Sf(36)));
        }

        // ---------------- input ----------------
        Seg HitTest(Point p, out bool onCenter)
        {
            onCenter = false;
            float dx = p.X - center.X, dy = p.Y - center.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d < rCenter) { onCenter = true; return null; }
            int depth = (int)((d - rCenter) / ringW);
            if (depth < 0 || depth >= rings.Length) return null;
            float ang = (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
            if (ang < -90) ang += 360;
            foreach (var s in rings[depth]) if (ang >= s.Start && ang < s.Start + s.Sweep) return s;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (Scanning || root == null) return;
            bool c;
            var s = HitTest(e.Location, out c);
            bool changed = s != hover || c != hoverCenter;
            hover = s; hoverCenter = c;
            Cursor = s != null || (c && root.Parent != null) ? Cursors.Hand : Cursors.Default;
            if (changed && HoverChanged != null) HoverChanged(s != null ? s.Node : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null || hoverCenter)
            {
                hover = null; hoverCenter = false;
                if (HoverChanged != null) HoverChanged(null);
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !Scanning && NoticeClick(e.Location)) return;
            base.OnMouseClick(e);
            if (Scanning || root == null) return;
            bool c;
            var s = HitTest(e.Location, out c);
            if (e.Button == MouseButtons.Left)
            {
                if (c) { if (CenterClicked != null) CenterClicked(); return; }
                if (s == null) return;
                if (s.Node.IsDir && !s.Node.IsLink && s.Node.Children != null && s.Node.Children.Count > 0) { if (Drill != null) Drill(s.Node); }
                else Select(s.Node);
            }
            else if (e.Button == MouseButtons.Right)
            {
                FsNode n = s != null ? s.Node : (c ? root : null);
                if (n != null && ContextRequested != null) ContextRequested(n, e.Location);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            bool c;
            var s = HitTest(e.Location, out c);
            if (e.Button == MouseButtons.Left && s != null && !s.Node.IsDir && !s.Node.IsGroup)
                FileOps.Open(s.Node, FindForm());
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SetDepth(maxDepth + (e.Delta > 0 ? 1 : -1));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); if (cache != null) cache.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
