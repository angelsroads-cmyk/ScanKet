// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
// Draws the ScanKet logo (synthwave sunset sun) and writes a multi-size .ico.
// 16/24/32/48 are stored as 32-bit BMP (works on Windows XP), 256 as PNG (Vista+).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    /// <summary>Synthwave sunset sun (the same drawing as next to the SCANKET logo):
    /// yellow-to-pink disc with transparent horizontal cuts in its lower half.</summary>
    static Bitmap Draw(int s)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            bool small = s <= 32;
            float c = s / 2f, R = small ? s / 2f - 0.5f : s / 2f * 0.86f;
            var disc = new RectangleF(c - R, c - R, 2 * R, 2 * R);
            if (!small)
                using (var p = new GraphicsPath())
                {
                    p.AddEllipse(disc);
                    for (int i = 4; i >= 1; i--)
                        using (var pen = new Pen(Color.FromArgb(28 + 10 * (4 - i), 255, 45, 149), s * 0.022f * i)) g.DrawPath(pen, p);
                }
            using (var b = new LinearGradientBrush(new RectangleF(disc.X, disc.Y - 1, disc.Width, disc.Height + 2), Color.Yellow, Color.Pink, LinearGradientMode.Vertical))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(255, 236, 60), Color.FromArgb(255, 160, 0), Color.FromArgb(255, 70, 110), Color.FromArgb(255, 30, 150) },
                    Positions = new[] { 0f, 0.42f, 0.72f, 1f }
                };
                g.FillEllipse(b, disc);
            }
            // horizontal cuts, growing thicker towards the horizon
            g.CompositingMode = CompositingMode.SourceCopy;
            g.SmoothingMode = SmoothingMode.None;
            int n = s <= 16 ? 2 : s <= 32 ? 3 : 4;
            using (var clear = new SolidBrush(Color.Transparent))
                for (int i = 0; i < n; i++)
                {
                    int k = i + (4 - n);
                    float top = c + R * (0.02f + k * 0.235f);
                    float th = R * (0.06f + k * 0.04f);
                    if (s <= 48) { top = (float)Math.Round(top); th = Math.Max(1, (float)Math.Round(th)); }
                    g.FillRectangle(clear, 0, top, s, th);
                }
        }
        return bmp;
    }

    static byte[] Dib(Bitmap b)
    {
        int s = b.Width;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        int maskRow = ((s + 31) / 32) * 4;
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        var data = b.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new byte[s * s * 4];
        for (int y = 0; y < s; y++)
            System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + y * data.Stride), px, y * s * 4, s * 4);
        b.UnlockBits(data);
        for (int y = s - 1; y >= 0; y--) w.Write(px, y * s * 4, s * 4);
        w.Write(new byte[maskRow * s]);
        return ms.ToArray();
    }

    static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 256 };
        var blobs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
            using (var b = Draw(sizes[i]))
            {
                if (sizes[i] == 256) { var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); blobs[i] = ms.ToArray(); b.Save(Path.ChangeExtension(args[0], ".png"), ImageFormat.Png); }
                else blobs[i] = Dib(b);
            }
        using (var w = new BinaryWriter(File.Create(args[0])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(blobs[i].Length); w.Write(offset); offset += blobs[i].Length;
            }
            foreach (var bl in blobs) w.Write(bl);
        }
    }
}
