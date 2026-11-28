// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace ScanKet
{
    /// <summary>Minimal QR code encoder (ISO/IEC 18004): byte mode, error correction level M, versions 1–10.
    /// Enough for payment addresses and links; no external libraries needed.</summary>
    public class QrCode
    {
        // level M, index = version (0 unused)
        static readonly int[] EccPerBlock = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] NumBlocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
        const int FormatEcc = 0;   // level M

        public readonly int Version, Size;
        bool[,] modules, isFunc;   // [y, x]

        public bool this[int x, int y] { get { return modules[y, x]; } }

        public QrCode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text ?? "");
            int ver = 1;
            for (; ver <= 10; ver++)
            {
                int cap = DataCodewords(ver) * 8;
                int need = 4 + (ver < 10 ? 8 : 16) + data.Length * 8;
                if (need <= cap) break;
            }
            if (ver > 10) throw new ArgumentException("text too long for QR");
            Version = ver; Size = ver * 4 + 17;
            modules = new bool[Size, Size]; isFunc = new bool[Size, Size];

            // ---- bit stream ----
            var bits = new List<bool>();
            Action<int, int> put = delegate(int val, int len) { for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); };
            put(4, 4);
            put(data.Length, ver < 10 ? 8 : 16);
            foreach (byte b in data) put(b, 8);
            int capBits = DataCodewords(ver) * 8;
            put(0, Math.Min(4, capBits - bits.Count));
            put(0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capBits; pad ^= 0xEC ^ 0x11) put(pad, 8);
            var cw = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) cw[i >> 3] |= (byte)(0x80 >> (i & 7));

            byte[] all = AddEcc(cw, ver);
            DrawFunctionPatterns();
            DrawCodewords(all);
            // choose the mask with the lowest penalty
            int best = 0, bestPen = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(m); DrawFormat(m);
                int p = Penalty();
                if (p < bestPen) { bestPen = p; best = m; }
                ApplyMask(m);   // XOR again = undo
            }
            ApplyMask(best); DrawFormat(best);
        }

        static int RawModules(int ver)
        {
            int r = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int na = ver / 7 + 2;
                r -= (25 * na - 10) * na - 55;
                if (ver >= 7) r -= 36;
            }
            return r;
        }

        static int DataCodewords(int ver) { return RawModules(ver) / 8 - EccPerBlock[ver] * NumBlocks[ver]; }

        // ---- Reed-Solomon over GF(256), polynomial 0x11D ----
        static int Mul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z & 0xFF;
        }

        static byte[] Divisor(int degree)
        {
            var r = new byte[degree];
            r[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    r[j] = (byte)Mul(r[j], root);
                    if (j + 1 < degree) r[j] ^= r[j + 1];
                }
                root = Mul(root, 2);
            }
            return r;
        }

        static byte[] Remainder(byte[] data, int off, int len, byte[] div)
        {
            var r = new byte[div.Length];
            for (int k = 0; k < len; k++)
            {
                int f = data[off + k] ^ r[0];
                Array.Copy(r, 1, r, 0, r.Length - 1);
                r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= (byte)Mul(div[i], f);
            }
            return r;
        }

        static byte[] AddEcc(byte[] data, int ver)
        {
            int nb = NumBlocks[ver], ecc = EccPerBlock[ver];
            int raw = RawModules(ver) / 8;
            int numShort = nb - raw % nb;
            int shortLen = raw / nb;
            var div = Divisor(ecc);
            var blocks = new List<byte[]>();
            int k = 0;
            for (int i = 0; i < nb; i++)
            {
                int dl = shortLen - ecc + (i < numShort ? 0 : 1);
                var blk = new byte[shortLen + 1];
                Array.Copy(data, k, blk, 0, dl);
                var e = Remainder(data, k, dl, div);
                k += dl;
                // short blocks keep a dummy byte at index dl so all blocks line up for interleaving
                int pos = i < numShort ? dl + 1 : dl;
                Array.Copy(e, 0, blk, pos, ecc);
                blocks.Add(blk);
            }
            var res = new List<byte>();
            for (int i = 0; i < shortLen + 1; i++)
                for (int j = 0; j < nb; j++)
                    if (i != shortLen - ecc || j >= numShort) res.Add(blocks[j][i]);
            return res.ToArray();
        }

        // ---- drawing ----
        void SetF(int x, int y, bool dark) { modules[y, x] = dark; isFunc[y, x] = true; }

        void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++) { SetF(6, i, i % 2 == 0); SetF(i, 6, i % 2 == 0); }
            Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
            int[] al = AlignPos();
            int n = al.Length;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == n - 1) || (i == n - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            SetF(al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            DrawFormat(0);
            if (Version >= 7)
            {
                int rem = Version;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = Version << 12 | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool b = ((bits >> i) & 1) != 0;
                    int a = Size - 11 + i % 3, c = i / 3;
                    SetF(a, c, b); SetF(c, a, b);
                }
            }
        }

        void Finder(int x, int y)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int xx = x + dx, yy = y + dy;
                    if (xx >= 0 && xx < Size && yy >= 0 && yy < Size) SetF(xx, yy, d != 2 && d != 4);
                }
        }

        int[] AlignPos()
        {
            if (Version == 1) return new int[0];
            int n = Version / 7 + 2;
            int step = (Version * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
            var r = new int[n];
            r[0] = 6;
            for (int i = n - 1, pos = Size - 7; i >= 1; i--, pos -= step) r[i] = pos;
            return r;
        }

        void DrawFormat(int mask)
        {
            int data = FormatEcc << 3 | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            Func<int, bool> bit = delegate(int i) { return ((bits >> i) & 1) != 0; };
            for (int i = 0; i <= 5; i++) SetF(8, i, bit(i));
            SetF(8, 7, bit(6)); SetF(8, 8, bit(7)); SetF(7, 8, bit(8));
            for (int i = 9; i < 15; i++) SetF(14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) SetF(Size - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) SetF(8, Size - 15 + i, bit(i));
            SetF(8, Size - 8, true);
        }

        void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!isFunc[y, x] && i < data.Length * 8)
                        {
                            modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        void ApplyMask(int m)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (isFunc[y, x]) continue;
                    bool inv;
                    switch (m)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = x * y % 2 + x * y % 3 == 0; break;
                        case 6: inv = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (inv) modules[y, x] = !modules[y, x];
                }
        }

        /// <summary>Simplified penalty (runs, 2×2 blocks, finder-like patterns, dark balance) – only used to pick a good mask.</summary>
        int Penalty()
        {
            int p = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < Size; a++)
                {
                    int run = 1;
                    for (int b = 1; b < Size; b++)
                    {
                        bool cur = pass == 0 ? modules[a, b] : modules[b, a];
                        bool prev = pass == 0 ? modules[a, b - 1] : modules[b - 1, a];
                        if (cur == prev) { run++; if (run == 5) p += 3; else if (run > 5) p++; }
                        else run = 1;
                        if (b >= 6)
                        {
                            // 1:1:3:1:1 dark-light-dark pattern
                            bool ok = true;
                            bool[] pat = { true, false, true, true, true, false, true };
                            for (int k = 0; k < 7 && ok; k++)
                                ok = (pass == 0 ? modules[a, b - 6 + k] : modules[b - 6 + k, a]) == pat[k];
                            if (ok) p += 40;
                        }
                    }
                }
            int dark = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (modules[y, x]) dark++;
                    if (x < Size - 1 && y < Size - 1)
                    {
                        bool c = modules[y, x];
                        if (c == modules[y, x + 1] && c == modules[y + 1, x] && c == modules[y + 1, x + 1]) p += 3;
                    }
                }
            int total = Size * Size;
            int kk = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            p += Math.Max(0, kk) * 10;
            return p;
        }

        /// <summary>Black-on-white bitmap with the standard 4-module quiet zone.</summary>
        public Bitmap ToBitmap(int scale)
        {
            int q = 4, n = (Size + 2 * q) * scale;
            var bmp = new Bitmap(n, n);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var b = new SolidBrush(Color.Black))
                    for (int y = 0; y < Size; y++)
                        for (int x = 0; x < Size; x++)
                            if (modules[y, x]) g.FillRectangle(b, (x + q) * scale, (y + q) * scale, scale, scale);
            }
            return bmp;
        }
    }
}
