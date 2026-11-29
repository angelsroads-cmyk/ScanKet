// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace ScanKet
{
    /// <summary>Original "neon sunset" look: deep night purple, hot pink, orange, cyan. No third-party brand assets.</summary>
    public static class Theme
    {
        public static Color Bg, Bg2, Panel, PanelHi, Border, Sel;
        public static Color Pink, Cyan, Orange, Yellow, Purple, Lime, Red;
        public static Color Text, TextDim;
        /// <summary>Text/icon colour on top of a filled accent (white at night, deep ink by day).</summary>
        public static Color Hi;
        public static bool Light;

        static Theme() { SetLight(false); }

        /// <summary>Night (neon) or day (sunrise) palette. Controls must be repainted afterwards.</summary>
        public static void SetLight(bool light)
        {
            Light = light;
            if (!light)
            {
                Bg = Color.FromArgb(11, 6, 26); Bg2 = Color.FromArgb(26, 10, 52);
                Panel = Color.FromArgb(19, 12, 42); PanelHi = Color.FromArgb(32, 20, 66);
                Border = Color.FromArgb(62, 42, 112); Sel = Color.FromArgb(80, 28, 92);
                Pink = Color.FromArgb(255, 45, 149); Cyan = Color.FromArgb(0, 229, 255);
                Orange = Color.FromArgb(255, 138, 0); Yellow = Color.FromArgb(255, 214, 10);
                Purple = Color.FromArgb(170, 90, 255); Lime = Color.FromArgb(80, 255, 120);
                Red = Color.FromArgb(255, 60, 80);
                Text = Color.FromArgb(238, 232, 255); TextDim = Color.FromArgb(150, 140, 195);
                Hi = Color.White;
            }
            else
            {
                Bg = Color.FromArgb(246, 240, 252); Bg2 = Color.FromArgb(255, 226, 238);
                Panel = Color.FromArgb(255, 255, 255); PanelHi = Color.FromArgb(250, 245, 255);
                Border = Color.FromArgb(214, 196, 238); Sel = Color.FromArgb(255, 214, 236);
                Pink = Color.FromArgb(222, 0, 118); Cyan = Color.FromArgb(0, 140, 186);
                Orange = Color.FromArgb(222, 98, 0); Yellow = Color.FromArgb(196, 140, 0);
                Purple = Color.FromArgb(122, 52, 222); Lime = Color.FromArgb(16, 150, 70);
                Red = Color.FromArgb(214, 24, 56);
                Text = Color.FromArgb(34, 20, 62); TextDim = Color.FromArgb(112, 96, 146);
                Hi = Color.FromArgb(34, 20, 62);
            }
        }

        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static float Sf(float v) { return v * Scale; }

        // ---------------- fonts ----------------
        static HashSet<string> installed;
        static string family;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        static bool Has(string name)
        {
            if (installed == null)
            {
                installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (var ifc = new InstalledFontCollection())
                        foreach (var f in ifc.Families) installed.Add(f.Name);
                }
                catch { }
            }
            return installed.Contains(name);
        }

        public static string Family
        {
            get
            {
                if (family == null)
                {
                    string[] list = Lang.Code == "zh"
                        ? new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "Segoe UI", "Tahoma" }
                        : Lang.Code == "ko"
                        ? new[] { "Malgun Gothic", "Gulim", "Dotum", "Segoe UI", "Tahoma" }
                        : new[] { "Segoe UI", "Tahoma", "Arial" };
                    family = FontFamily.GenericSansSerif.Name;
                    foreach (var n in list) if (Has(n)) { family = n; break; }
                }
                return family;
            }
        }

        /// <summary>Font in points (system DPI already applies to points).</summary>
        public static Font Font(float pt, bool bold = false)
        {
            string key = Family + "|" + pt.ToString(CultureInfo.InvariantCulture) + "|" + bold;
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(Family, pt, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
                fonts[key] = f;
            }
            return f;
        }

        /// <summary>Forget cached fonts after a language change. Old Font objects are NOT disposed:
        /// controls may still reference them (disposing caused ArgumentException in Font.ToLogFont). GC frees them.</summary>
        public static void ResetFonts()
        {
            family = null;
            fonts.Clear();
        }

        // ---------------- helpers ----------------
        public static Color A(Color c, int alpha) { return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B); }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static readonly Color[] Stops =
        {
            Color.FromArgb(255, 45, 149),  // hot pink
            Color.FromArgb(255, 90, 60),   // coral
            Color.FromArgb(255, 160, 0),   // sunset orange
            Color.FromArgb(255, 220, 40),  // yellow
            Color.FromArgb(70, 255, 140),  // mint
            Color.FromArgb(0, 225, 255),   // cyan
            Color.FromArgb(60, 120, 255),  // electric blue
            Color.FromArgb(170, 80, 255),  // violet
            Color.FromArgb(255, 45, 149),  // back to pink
        };

        /// <summary>Neon palette around the circle, t in [0,1).</summary>
        public static Color Neon(double t)
        {
            t = t - Math.Floor(t);
            double p = t * (Stops.Length - 1);
            int i = (int)p;
            if (i >= Stops.Length - 1) i = Stops.Length - 2;
            var c = Mix(Stops[i], Stops[i + 1], (float)(p - i));
            return Light ? Mix(c, Color.FromArgb(48, 0, 70), 0.2f) : c;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        /// <summary>Neon glow around a path: several translucent wide strokes.</summary>
        public static void Glow(Graphics g, GraphicsPath path, Color c, float width, int strength = 60)
        {
            for (int i = 4; i >= 1; i--)
            {
                using (var pen = new Pen(A(c, strength / i), width + Sf(i * 2.5f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
            }
            using (var pen = new Pen(c, width)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
        }

        /// <summary>Draws a dark glass panel with neon accent line on top and an optional title.</summary>
        public static void DrawPanel(Graphics g, Rectangle r, Color accent, string title)
        {
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (var path = Round(rf, Sf(10)))
            {
                using (var br = new LinearGradientBrush(r, PanelHi, Panel, LinearGradientMode.Vertical))
                    g.FillPath(br, path);
                using (var pen = new Pen(Border, 1)) g.DrawPath(pen, path);
            }
            float x1 = r.X + Sf(14), x2 = r.Right - Sf(14);
            if (x2 > x1)
            {
                using (var br = new LinearGradientBrush(new PointF(x1, 0), new PointF(x2 + 1, 0), accent, A(accent, 0)))
                {
                    using (var pen = new Pen(br, Sf(2))) g.DrawLine(pen, x1, r.Y + 1, x2, r.Y + 1);
                }
            }
            if (!string.IsNullOrEmpty(title))
                GlowText(g, title, Font(8.5f, true), accent, new PointF(r.X + Sf(14), r.Y + Sf(9)), 70);
        }

        /// <summary>Text with a soft neon halo (path based).</summary>
        public static void GlowText(Graphics g, string text, Font font, Color c, PointF pt, int glow = 90)
        {
            if (string.IsNullOrEmpty(text)) return;
            float em = font.SizeInPoints * g.DpiY / 72f;
            using (var path = new GraphicsPath())
            {
                try { path.AddString(text, font.FontFamily, (int)font.Style, em, pt, StringFormat.GenericTypographic); }
                catch { using (var b = new SolidBrush(c)) g.DrawString(text, font, b, pt); return; }
                var old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (glow > 0)
                {
                    for (int i = 3; i >= 1; i--)
                        using (var pen = new Pen(A(c, glow / (i + 1)), Sf(i * 2.2f))) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
                }
                using (var b = new SolidBrush(c)) g.FillPath(b, path);
                g.SmoothingMode = old;
            }
        }

        public static SizeF MeasureGlow(Graphics g, string text, Font font)
        {
            return g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
        }

        public static void Text1(Graphics g, string text, Font font, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center)
        {
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                sf.Alignment = h; sf.LineAlignment = v;
                sf.Trimming = StringTrimming.EllipsisPath;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, b, r, sf);
            }
        }

        /// <summary>Centered text that never gets cut: shrinks the font down to minPt, then wraps onto two lines.
        /// Returns the height actually used.</summary>
        public static float TextFit(Graphics g, string text, float maxPt, float minPt, bool bold, Color c, RectangleF r)
        {
            text = text ?? "";
            Font f = Font(maxPt, bold);
            for (float pt = maxPt; pt >= minPt; pt -= 0.5f)
            {
                f = Font(pt, bold);
                if (g.MeasureString(text, f).Width <= r.Width) break;
            }
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.EllipsisWord;
                SizeF s = g.MeasureString(text, f, (int)Math.Max(1, r.Width), sf);
                float h = Math.Min(s.Height, f.GetHeight(g) * 2.05f);
                g.DrawString(text, f, b, new RectangleF(r.X, r.Y, r.Width, h), sf);
                return h;
            }
        }

        public static void TextWrap(Graphics g, string text, Font font, Color c, RectangleF r)
        {
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text ?? "", font, b, r, sf);
            }
        }

        // ---------------- formatting ----------------
        public static void SplitSize(long bytes, out string number, out string unit)
        {
            string[] u = { "u_b", "u_kb", "u_mb", "u_gb", "u_tb" };
            double v = bytes; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            if (i == 0) number = bytes.ToString(CultureInfo.CurrentCulture);
            else number = v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00", CultureInfo.CurrentCulture);
            unit = Lang.T(u[i]);
        }

        public static string Size(long bytes)
        {
            string n, u; SplitSize(bytes, out n, out u); return n + " " + u;
        }

        public static string Count(long n) { return n.ToString("#,0", CultureInfo.CurrentCulture); }
    }

    /// <summary>Electronic seven-segment digits with neon glow.</summary>
    public static class SevenSeg
    {
        // bits: a b c d e f g
        static int Mask(char ch)
        {
            switch (ch)
            {
                case '0': return 0x3F; case '1': return 0x06; case '2': return 0x5B; case '3': return 0x4F;
                case '4': return 0x66; case '5': return 0x6D; case '6': return 0x7D; case '7': return 0x07;
                case '8': return 0x7F; case '9': return 0x6F; case '-': return 0x40;
                default: return 0;
            }
        }

        static bool IsDot(char ch) { return ch == '.' || ch == ',' || ch == ':'; }

        static string Clean(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (char.IsDigit(ch) || ch == '-' || ch == '.' || ch == ',' || ch == ':') sb.Append(ch);
                else if (ch == ' ' || ch == ' ' || ch == ' ') sb.Append(' ');
            }
            return sb.ToString();
        }

        public static float Measure(string s, float h)
        {
            s = Clean(s);
            float w = 0;
            foreach (char ch in s) w += Advance(ch, h);
            return w;
        }

        static float Advance(char ch, float h)
        {
            if (IsDot(ch)) return h * 0.24f;
            if (ch == ' ') return h * 0.28f;
            return h * 0.56f + h * 0.14f;
        }

        public static float Draw(Graphics g, string s, float x, float y, float h, Color c, bool dimSegments = true)
        {
            s = Clean(s);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float w = h * 0.56f, t = h * 0.12f, gap = t * 0.18f, slant = 0.09f;
            float baseY = y + h;
            float cx = x;
            using (var lit = new GraphicsPath())
            using (var dim = new GraphicsPath())
            {
                foreach (char ch in s)
                {
                    if (IsDot(ch))
                    {
                        float d = t * 1.1f;
                        if (ch == ':')
                        {
                            AddPoly(lit, Sk(new[] { new PointF(cx, y + h * 0.3f), new PointF(cx + d, y + h * 0.3f), new PointF(cx + d, y + h * 0.3f + d), new PointF(cx, y + h * 0.3f + d) }, baseY, slant));
                            AddPoly(lit, Sk(new[] { new PointF(cx, y + h * 0.65f), new PointF(cx + d, y + h * 0.65f), new PointF(cx + d, y + h * 0.65f + d), new PointF(cx, y + h * 0.65f + d) }, baseY, slant));
                        }
                        else
                            AddPoly(lit, Sk(new[] { new PointF(cx, baseY - d), new PointF(cx + d, baseY - d), new PointF(cx + d, baseY), new PointF(cx, baseY) }, baseY, slant));
                        cx += Advance(ch, h);
                        continue;
                    }
                    if (ch == ' ') { cx += Advance(ch, h); continue; }
                    int m = Mask(ch);
                    float x1 = cx + t / 2 + gap, x2 = cx + w - t / 2 - gap;
                    float yT = y + t / 2, yM = y + h / 2, yB = y + h - t / 2;
                    float xl = cx + t / 2, xr = cx + w - t / 2;
                    PointF[][] seg =
                    {
                        H(x1, x2, yT, t), V(xr, yT + gap, yM - gap, t), V(xr, yM + gap, yB - gap, t),
                        H(x1, x2, yB, t), V(xl, yM + gap, yB - gap, t), V(xl, yT + gap, yM - gap, t), H(x1, x2, yM, t)
                    };
                    for (int i = 0; i < 7; i++)
                        AddPoly(((m >> i) & 1) != 0 ? lit : dim, Sk(seg[i], baseY, slant));
                    cx += Advance(ch, h);
                }
                if (dimSegments)
                    using (var b = new SolidBrush(Theme.A(c, 22))) g.FillPath(b, dim);
                for (int i = 3; i >= 1; i--)
                    using (var pen = new Pen(Theme.A(c, 34 / i + 10), t * 0.55f * i)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, lit); }
                using (var b = new SolidBrush(c)) g.FillPath(b, lit);
                if (!Theme.Light) using (var b = new SolidBrush(Theme.A(Color.White, 70))) g.FillPath(b, lit);
            }
            g.SmoothingMode = old;
            return cx - x;
        }

        static PointF[] H(float x1, float x2, float cy, float t)
        {
            return new[] { new PointF(x1, cy), new PointF(x1 + t / 2, cy - t / 2), new PointF(x2 - t / 2, cy - t / 2), new PointF(x2, cy), new PointF(x2 - t / 2, cy + t / 2), new PointF(x1 + t / 2, cy + t / 2) };
        }

        static PointF[] V(float cx, float y1, float y2, float t)
        {
            return new[] { new PointF(cx, y1), new PointF(cx + t / 2, y1 + t / 2), new PointF(cx + t / 2, y2 - t / 2), new PointF(cx, y2), new PointF(cx - t / 2, y2 - t / 2), new PointF(cx - t / 2, y1 + t / 2) };
        }

        static PointF[] Sk(PointF[] p, float baseY, float slant)
        {
            for (int i = 0; i < p.Length; i++) p[i] = new PointF(p[i].X + (baseY - p[i].Y) * slant, p[i].Y);
            return p;
        }

        static void AddPoly(GraphicsPath path, PointF[] pts) { path.AddPolygon(pts); path.CloseFigure(); }
    }

    public enum IconKind
    {
        None, Back, Forward, Up, Home, Refresh, Stop, Trash, Sigma, Minus, Plus, Folder, Globe, Shield, Info,
        Hdd, Usb, Cd, Net, Ram, Close, Check, Computer, Apps, Gear, Bin, Sun, Moon, Pulse, Broom, Defrag, Bolt, DiskClean, Speed, Heart, History, Twins, Box, Delta, Play
    }

    /// <summary>Simple vector icons drawn with neon strokes (no image files needed).</summary>
    public static class Icons
    {
        public static void Draw(Graphics g, IconKind k, RectangleF r, Color c)
        {
            if (k == IconKind.None) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(r.Width, r.Height);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, u = s / 16f;
            using (var path = new GraphicsPath())
            {
                switch (k)
                {
                    case IconKind.Back: path.AddLines(new[] { P(cx + 3 * u, cy - 6 * u), P(cx - 3 * u, cy), P(cx + 3 * u, cy + 6 * u) }); break;
                    case IconKind.Forward: path.AddLines(new[] { P(cx - 3 * u, cy - 6 * u), P(cx + 3 * u, cy), P(cx - 3 * u, cy + 6 * u) }); break;
                    case IconKind.Up:
                        path.AddLines(new[] { P(cx - 6 * u, cy - 0 * u), P(cx, cy - 6 * u), P(cx + 6 * u, cy) });
                        path.StartFigure(); path.AddLine(cx, cy - 6 * u, cx, cy + 6 * u); break;
                    case IconKind.Home:
                        path.AddLines(new[] { P(cx - 7 * u, cy - 1 * u), P(cx, cy - 7 * u), P(cx + 7 * u, cy - 1 * u) });
                        path.StartFigure(); path.AddLines(new[] { P(cx - 5 * u, cy - 3 * u), P(cx - 5 * u, cy + 6 * u), P(cx + 5 * u, cy + 6 * u), P(cx + 5 * u, cy - 3 * u) }); break;
                    case IconKind.Refresh:
                        path.AddArc(cx - 6 * u, cy - 6 * u, 12 * u, 12 * u, -60, 300);
                        path.StartFigure(); path.AddLines(new[] { P(cx + 2 * u, cy - 9 * u), P(cx + 4.5f * u, cy - 5.6f * u), P(cx + 0.5f * u, cy - 3.8f * u) }); break;
                    case IconKind.Stop: path.AddRectangle(new RectangleF(cx - 5 * u, cy - 5 * u, 10 * u, 10 * u)); break;
                    case IconKind.Trash:
                        path.AddLine(cx - 7 * u, cy - 5 * u, cx + 7 * u, cy - 5 * u);
                        path.StartFigure(); path.AddLines(new[] { P(cx - 2.5f * u, cy - 5 * u), P(cx - 2.5f * u, cy - 7 * u), P(cx + 2.5f * u, cy - 7 * u), P(cx + 2.5f * u, cy - 5 * u) });
                        path.StartFigure(); path.AddLines(new[] { P(cx - 5 * u, cy - 5 * u), P(cx - 4 * u, cy + 7 * u), P(cx + 4 * u, cy + 7 * u), P(cx + 5 * u, cy - 5 * u) });
                        path.StartFigure(); path.AddLine(cx - 1.5f * u, cy - 2 * u, cx - 1.5f * u, cy + 4 * u);
                        path.StartFigure(); path.AddLine(cx + 1.5f * u, cy - 2 * u, cx + 1.5f * u, cy + 4 * u); break;
                    case IconKind.Sigma: path.AddLines(new[] { P(cx + 5 * u, cy - 6 * u), P(cx - 5 * u, cy - 6 * u), P(cx + 1 * u, cy), P(cx - 5 * u, cy + 6 * u), P(cx + 5 * u, cy + 6 * u) }); break;
                    case IconKind.Minus: path.AddLine(cx - 6 * u, cy, cx + 6 * u, cy); break;
                    case IconKind.Plus: path.AddLine(cx - 6 * u, cy, cx + 6 * u, cy); path.StartFigure(); path.AddLine(cx, cy - 6 * u, cx, cy + 6 * u); break;
                    case IconKind.Folder:
                        path.AddLines(new[] { P(cx - 7 * u, cy + 6 * u), P(cx - 7 * u, cy - 6 * u), P(cx - 2 * u, cy - 6 * u), P(cx, cy - 4 * u), P(cx + 7 * u, cy - 4 * u), P(cx + 7 * u, cy + 6 * u) });
                        path.CloseFigure(); break;
                    case IconKind.Globe:
                        path.AddEllipse(cx - 7 * u, cy - 7 * u, 14 * u, 14 * u);
                        path.AddEllipse(cx - 3 * u, cy - 7 * u, 6 * u, 14 * u);
                        path.StartFigure(); path.AddLine(cx - 7 * u, cy, cx + 7 * u, cy); break;
                    case IconKind.Shield:
                        path.AddLines(new[] { P(cx, cy - 7 * u), P(cx + 6 * u, cy - 5 * u), P(cx + 6 * u, cy), P(cx, cy + 7 * u), P(cx - 6 * u, cy), P(cx - 6 * u, cy - 5 * u) });
                        path.CloseFigure(); break;
                    case IconKind.Info:
                        path.AddEllipse(cx - 7 * u, cy - 7 * u, 14 * u, 14 * u);
                        path.StartFigure(); path.AddLine(cx, cy - 1 * u, cx, cy + 4 * u);
                        path.AddEllipse(cx - 0.6f * u, cy - 4.6f * u, 1.2f * u, 1.2f * u); break;
                    case IconKind.Hdd:
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy - 4 * u, 14 * u, 8 * u));
                        path.AddEllipse(cx + 3 * u, cy - 1 * u, 2 * u, 2 * u);
                        path.StartFigure(); path.AddLine(cx - 5 * u, cy, cx, cy); break;
                    case IconKind.Usb:
                        path.AddRectangle(new RectangleF(cx - 4 * u, cy - 2 * u, 8 * u, 9 * u));
                        path.AddRectangle(new RectangleF(cx - 2.5f * u, cy - 7 * u, 5 * u, 5 * u)); break;
                    case IconKind.Cd:
                        path.AddEllipse(cx - 7 * u, cy - 7 * u, 14 * u, 14 * u);
                        path.AddEllipse(cx - 2 * u, cy - 2 * u, 4 * u, 4 * u); break;
                    case IconKind.Net:
                        path.AddRectangle(new RectangleF(cx - 6 * u, cy - 7 * u, 12 * u, 7 * u));
                        path.StartFigure(); path.AddLine(cx, cy, cx, cy + 5 * u);
                        path.StartFigure(); path.AddLine(cx - 7 * u, cy + 5 * u, cx + 7 * u, cy + 5 * u); break;
                    case IconKind.Ram:
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy - 4 * u, 14 * u, 7 * u));
                        for (int i = -2; i <= 2; i++) { path.StartFigure(); path.AddLine(cx + i * 2.6f * u, cy + 3 * u, cx + i * 2.6f * u, cy + 6 * u); }
                        break;
                    case IconKind.Close:
                        path.AddLine(cx - 5 * u, cy - 5 * u, cx + 5 * u, cy + 5 * u);
                        path.StartFigure(); path.AddLine(cx + 5 * u, cy - 5 * u, cx - 5 * u, cy + 5 * u); break;
                    case IconKind.Check: path.AddLines(new[] { P(cx - 6 * u, cy), P(cx - 2 * u, cy + 4 * u), P(cx + 6 * u, cy - 5 * u) }); break;
                    case IconKind.Computer:
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy - 6 * u, 14 * u, 9.5f * u));
                        path.StartFigure(); path.AddLine(cx, cy + 3.5f * u, cx, cy + 6 * u);
                        path.StartFigure(); path.AddLine(cx - 4 * u, cy + 6.5f * u, cx + 4 * u, cy + 6.5f * u); break;
                    case IconKind.Apps:
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy - 7 * u, 6 * u, 6 * u));
                        path.AddRectangle(new RectangleF(cx + 1 * u, cy + 1 * u, 6 * u, 6 * u));
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy + 1 * u, 6 * u, 6 * u));
                        path.StartFigure(); path.AddLine(cx + 4 * u, cy - 7.5f * u, cx + 4 * u, cy - 0.5f * u);
                        path.StartFigure(); path.AddLine(cx + 0.5f * u, cy - 4 * u, cx + 7.5f * u, cy - 4 * u); break;
                    case IconKind.Gear:
                        path.AddEllipse(cx - 4.2f * u, cy - 4.2f * u, 8.4f * u, 8.4f * u);
                        path.AddEllipse(cx - 1.6f * u, cy - 1.6f * u, 3.2f * u, 3.2f * u);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float c1 = (float)Math.Cos(a), s1 = (float)Math.Sin(a);
                            path.StartFigure(); path.AddLine(cx + c1 * 4.4f * u, cy + s1 * 4.4f * u, cx + c1 * 7 * u, cy + s1 * 7 * u);
                        }
                        break;
                    case IconKind.Bin:
                        path.AddLines(new[] { P(cx - 5.5f * u, cy - 4 * u), P(cx - 4 * u, cy + 7 * u), P(cx + 4 * u, cy + 7 * u), P(cx + 5.5f * u, cy - 4 * u) });
                        path.CloseFigure();
                        path.StartFigure(); path.AddLine(cx - 7 * u, cy - 6.5f * u, cx + 7 * u, cy - 6.5f * u);
                        path.StartFigure(); path.AddArc(cx - 2.6f * u, cy - 1.4f * u, 5.2f * u, 5.2f * u, 200, 250);
                        path.StartFigure(); path.AddLines(new[] { P(cx - 3.4f * u, cy - 0.6f * u), P(cx - 2.4f * u, cy + 1.6f * u), P(cx - 0.4f * u, cy + 0.2f * u) }); break;
                    case IconKind.Sun:
                        path.AddEllipse(cx - 3.5f * u, cy - 3.5f * u, 7 * u, 7 * u);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float c1 = (float)Math.Cos(a), s1 = (float)Math.Sin(a);
                            path.StartFigure(); path.AddLine(cx + c1 * 5.4f * u, cy + s1 * 5.4f * u, cx + c1 * 7.4f * u, cy + s1 * 7.4f * u);
                        }
                        break;
                    case IconKind.Moon:
                        // crescent: circle r=6.5 at centre minus circle r=5.5 at (+3,-3); arcs meet at their intersections
                        path.AddArc(cx - 6.5f * u, cy - 6.5f * u, 13 * u, 13 * u, 12.05f, 245.9f);
                        path.AddArc(cx - 2.5f * u, cy - 8.5f * u, 11 * u, 11 * u, 217.6f, -165.2f);
                        path.CloseFigure(); break;
                    case IconKind.Pulse:
                        path.AddLines(new[] { P(cx - 7.5f * u, cy), P(cx - 4 * u, cy), P(cx - 2 * u, cy - 5 * u), P(cx + 0.5f * u, cy + 6 * u), P(cx + 2.8f * u, cy - 2 * u), P(cx + 4 * u, cy), P(cx + 7.5f * u, cy) }); break;
                    case IconKind.Speed:
                        // speedometer: arc, ticks, needle
                        path.AddArc(cx - 7.5f * u, cy - 6 * u, 15 * u, 15 * u, 160, 220);
                        path.StartFigure(); path.AddLine(cx - 4.6f * u, cy - 1.2f * u, cx - 3.4f * u, cy - 0.4f * u);
                        path.StartFigure(); path.AddLine(cx, cy - 4 * u, cx, cy - 2.6f * u);
                        path.StartFigure(); path.AddLine(cx + 4.6f * u, cy - 1.2f * u, cx + 3.4f * u, cy - 0.4f * u);
                        path.StartFigure(); path.AddLine(cx, cy + 1.5f * u, cx + 4 * u, cy - 2.5f * u);
                        path.StartFigure(); path.AddEllipse(cx - 1.2f * u, cy + 0.3f * u, 2.4f * u, 2.4f * u); break;
                    case IconKind.History:
                        // clock with a "back in time" arrow
                        path.AddArc(cx - 7 * u, cy - 7 * u, 14 * u, 14 * u, 200, 300);
                        path.StartFigure(); path.AddLines(new[] { P(cx - 8.2f * u, cy - 5.5f * u), P(cx - 6.4f * u, cy - 2.2f * u), P(cx - 3.2f * u, cy - 4.2f * u) });
                        path.StartFigure(); path.AddLines(new[] { P(cx, cy - 4 * u), P(cx, cy), P(cx + 3 * u, cy + 2 * u) }); break;
                    case IconKind.Twins:
                        // two identical sheets, the back one offset
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy - 7.5f * u, 9 * u, 11 * u));
                        path.StartFigure(); path.AddRectangle(new RectangleF(cx - 2 * u, cy - 3.5f * u, 9 * u, 11 * u));
                        path.StartFigure(); path.AddLine(cx, cy, cx + 5 * u, cy);
                        path.StartFigure(); path.AddLine(cx, cy + 3 * u, cx + 5 * u, cy + 3 * u); break;
                    case IconKind.Delta:
                        // a "delta" triangle with a small rising arrow: what changed
                        path.AddPolygon(new[] { P(cx - 1.5f * u, cy - 7 * u), P(cx - 8 * u, cy + 6.5f * u), P(cx + 5 * u, cy + 6.5f * u) });
                        path.StartFigure(); path.AddLine(cx + 6.5f * u, cy + 1 * u, cx + 6.5f * u, cy - 7 * u);
                        path.StartFigure(); path.AddLines(new[] { P(cx + 4 * u, cy - 4.5f * u), P(cx + 6.5f * u, cy - 7 * u), P(cx + 9 * u, cy - 4.5f * u) }); break;
                    case IconKind.Play:
                        path.AddPolygon(new[] { P(cx - 4.5f * u, cy - 7 * u), P(cx + 6.5f * u, cy), P(cx - 4.5f * u, cy + 7 * u) }); break;
                    case IconKind.Box:
                        // archive box: lid, body, handle slot
                        path.AddRectangle(new RectangleF(cx - 8 * u, cy - 7 * u, 16 * u, 4.5f * u));
                        path.StartFigure(); path.AddRectangle(new RectangleF(cx - 6.8f * u, cy - 2.5f * u, 13.6f * u, 9.5f * u));
                        path.StartFigure(); path.AddLine(cx - 2.5f * u, cy + 0.8f * u, cx + 2.5f * u, cy + 0.8f * u); break;
                    case IconKind.Heart:
                        path.AddBezier(P(cx, cy + 6.5f * u), P(cx - 9 * u, cy), P(cx - 6 * u, cy - 8 * u), P(cx, cy - 3.5f * u));
                        path.AddBezier(P(cx, cy - 3.5f * u), P(cx + 6 * u, cy - 8 * u), P(cx + 9 * u, cy), P(cx, cy + 6.5f * u));
                        path.CloseFigure(); break;
                    case IconKind.Broom:
                        // handle + bristle fan + sparkle
                        path.AddLine(cx + 6.5f * u, cy - 7.5f * u, cx - 0.5f * u, cy - 0.5f * u);
                        path.StartFigure(); path.AddLines(new[] { P(cx - 1.5f * u, cy - 2.5f * u), P(cx + 1.5f * u, cy + 0.5f * u), P(cx - 1 * u, cy + 7 * u), P(cx - 7.5f * u, cy + 0.5f * u) });
                        path.CloseFigure();
                        path.StartFigure(); path.AddLine(cx - 4.2f * u, cy + 3.8f * u, cx - 2 * u, cy + 1.5f * u);
                        path.StartFigure(); path.AddLine(cx - 6 * u, cy - 6 * u, cx - 6 * u, cy - 3 * u);
                        path.StartFigure(); path.AddLine(cx - 7.5f * u, cy - 4.5f * u, cx - 4.5f * u, cy - 4.5f * u); break;
                    case IconKind.Defrag:
                        for (int yy = 0; yy < 3; yy++)
                            for (int xx = 0; xx < 3; xx++)
                                if (!(yy == 2 && xx == 2)) path.AddRectangle(new RectangleF(cx - 7 * u + xx * 5 * u, cy - 7 * u + yy * 5 * u, 4 * u, 4 * u));
                        break;
                    case IconKind.DiskClean:
                        // hard disk with a sparkle above it
                        path.AddRectangle(new RectangleF(cx - 7 * u, cy + 0.5f * u, 14 * u, 6.5f * u));
                        path.AddEllipse(cx + 3.2f * u, cy + 2.8f * u, 1.8f * u, 1.8f * u);
                        path.StartFigure(); path.AddLine(cx - 5 * u, cy + 3.7f * u, cx - 0.5f * u, cy + 3.7f * u);
                        path.StartFigure(); path.AddLine(cx, cy - 7.5f * u, cx, cy - 2 * u);
                        path.StartFigure(); path.AddLine(cx - 2.75f * u, cy - 4.75f * u, cx + 2.75f * u, cy - 4.75f * u);
                        path.StartFigure(); path.AddLine(cx + 5 * u, cy - 7 * u, cx + 5 * u, cy - 5 * u);
                        path.StartFigure(); path.AddLine(cx + 4 * u, cy - 6 * u, cx + 6 * u, cy - 6 * u); break;
                    case IconKind.Bolt:
                        path.AddLines(new[] { P(cx + 2 * u, cy - 7.5f * u), P(cx - 5 * u, cy + 1 * u), P(cx - 0.5f * u, cy + 1 * u), P(cx - 2 * u, cy + 7.5f * u), P(cx + 5 * u, cy - 1 * u), P(cx + 0.5f * u, cy - 1 * u) });
                        path.CloseFigure(); break;
                }
                float w = Math.Max(1.2f, 1.7f * u);
                using (var pen = new Pen(Theme.A(c, 50), w * 3)) { pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
                using (var pen = new Pen(c, w)) { pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
            }
            g.SmoothingMode = old;
        }

        static PointF P(float x, float y) { return new PointF(x, y); }
    }
}
