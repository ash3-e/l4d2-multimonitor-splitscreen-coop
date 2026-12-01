// Minimal Valve Texture Format (VTF 7.x) decoder: largest mip of frame 0, common formats.
// Used by the campaign picker to show the game's own posters and title art (read from the
// user's installed game files at runtime; nothing is copied into this project).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

static class Vtf
{
    public static Bitmap Decode(byte[] d)
    {
        if (d == null || d.Length < 80 || d[0] != 'V' || d[1] != 'T' || d[2] != 'F') return null;
        uint minor = BitConverter.ToUInt32(d, 8);
        int headerSize = BitConverter.ToInt32(d, 12);
        int w = BitConverter.ToUInt16(d, 16), h = BitConverter.ToUInt16(d, 18);
        uint flags = BitConverter.ToUInt32(d, 20);
        int frames = Math.Max(1, (int)BitConverter.ToUInt16(d, 24));
        int fmt = BitConverter.ToInt32(d, 52);
        int mips = d[56];
        int lowFmt = BitConverter.ToInt32(d, 57);
        int lowW = d[61], lowH = d[62];
        int depth = minor >= 2 ? Math.Max(1, (int)BitConverter.ToUInt16(d, 63)) : 1;
        int faces = (flags & 0x4000) != 0 ? 6 : 1;   // envmap

        long dataStart;
        if (minor >= 3)
        {
            int n = BitConverter.ToInt32(d, 68);
            dataStart = -1;
            for (int i = 0; i < n; i++)
            {
                int o = 80 + i * 8;
                if (d[o] == 0x30 && d[o + 1] == 0 && d[o + 2] == 0) dataStart = BitConverter.ToUInt32(d, o + 4);
            }
            if (dataStart < 0) return null;
        }
        else
        {
            dataStart = headerSize + (lowFmt >= 0 && lowW > 0 ? Size(lowFmt, lowW, lowH) : 0);
        }
        // High-res data is stored smallest mip first; skip to mip 0.
        long off = dataStart;
        for (int m = mips - 1; m >= 1; m--)
            off += (long)Size(fmt, Math.Max(1, w >> m), Math.Max(1, h >> m)) * frames * faces * depth;
        if (off + Size(fmt, w, h) > d.Length) return null;
        return ToBitmap(d, (int)off, fmt, w, h);
    }

    static int Size(int fmt, int w, int h)
    {
        int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4);
        switch (fmt)
        {
            case 13: case 20: return bw * bh * 8;            // DXT1
            case 14: case 15: return bw * bh * 16;           // DXT3, DXT5
            case 0: case 1: case 11: case 12: case 16: return w * h * 4;
            case 2: case 3: case 9: case 10: return w * h * 3;
            case 4: case 6: case 17: case 18: case 19: case 21: case 22: return w * h * 2;
            case 5: case 7: case 8: return w * h;
            case 24: case 25: return w * h * 8;
            default: return w * h * 4;
        }
    }

    static Bitmap ToBitmap(byte[] d, int off, int fmt, int w, int h)
    {
        var px = new int[w * h];   // ARGB
        switch (fmt)
        {
            case 13: case 20: Dxt(d, off, w, h, px, 1); break;
            case 14: Dxt(d, off, w, h, px, 3); break;
            case 15: Dxt(d, off, w, h, px, 5); break;
            default:
                for (int i = 0; i < w * h; i++)
                {
                    int r = 0, g = 0, b = 0, a = 255, o;
                    switch (fmt)
                    {
                        case 0: o = off + i * 4; r = d[o]; g = d[o + 1]; b = d[o + 2]; a = d[o + 3]; break;            // RGBA8888
                        case 1: o = off + i * 4; a = d[o]; b = d[o + 1]; g = d[o + 2]; r = d[o + 3]; break;            // ABGR8888
                        case 11: o = off + i * 4; a = d[o]; r = d[o + 1]; g = d[o + 2]; b = d[o + 3]; break;           // ARGB8888
                        case 12: o = off + i * 4; b = d[o]; g = d[o + 1]; r = d[o + 2]; a = d[o + 3]; break;           // BGRA8888
                        case 16: o = off + i * 4; b = d[o]; g = d[o + 1]; r = d[o + 2]; break;                         // BGRX8888
                        case 2: case 9: o = off + i * 3; r = d[o]; g = d[o + 1]; b = d[o + 2]; break;                  // RGB888
                        case 3: case 10: o = off + i * 3; b = d[o]; g = d[o + 1]; r = d[o + 2]; break;                 // BGR888
                        case 5: r = g = b = d[off + i]; break;                                                          // I8
                        case 6: o = off + i * 2; r = g = b = d[o]; a = d[o + 1]; break;                                 // IA88
                        case 8: a = d[off + i]; r = g = b = 255; break;                                                 // A8
                        default: r = g = b = 128; break;
                    }
                    px[i] = (a << 24) | (r << 16) | (g << 8) | b;
                }
                break;
        }
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, bd.Scan0 + y * bd.Stride, w);
        bmp.UnlockBits(bd);
        return bmp;
    }

    static void Dxt(byte[] d, int off, int w, int h, int[] px, int kind)
    {
        int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4);
        int bs = kind == 1 ? 8 : 16;
        var colors = new int[4];
        var alpha = new int[16];
        for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int o = off + (by * bw + bx) * bs;
                if (o + bs > d.Length) return;
                for (int i = 0; i < 16; i++) alpha[i] = 255;
                if (kind == 3)
                {
                    for (int i = 0; i < 16; i++) { int v = (d[o + i / 2] >> ((i & 1) * 4)) & 0xF; alpha[i] = v * 17; }
                    o += 8;
                }
                else if (kind == 5)
                {
                    int a0 = d[o], a1 = d[o + 1];
                    var pal = new int[8]; pal[0] = a0; pal[1] = a1;
                    if (a0 > a1) for (int i = 1; i < 7; i++) pal[i + 1] = ((7 - i) * a0 + i * a1) / 7;
                    else { for (int i = 1; i < 5; i++) pal[i + 1] = ((5 - i) * a0 + i * a1) / 5; pal[6] = 0; pal[7] = 255; }
                    ulong bits = 0; for (int i = 0; i < 6; i++) bits |= (ulong)d[o + 2 + i] << (8 * i);
                    for (int i = 0; i < 16; i++) alpha[i] = pal[(int)((bits >> (3 * i)) & 7)];
                    o += 8;
                }
                int c0 = d[o] | (d[o + 1] << 8), c1 = d[o + 2] | (d[o + 3] << 8);
                int r0 = (c0 >> 11) * 255 / 31, g0 = ((c0 >> 5) & 63) * 255 / 63, b0 = (c0 & 31) * 255 / 31;
                int r1 = (c1 >> 11) * 255 / 31, g1 = ((c1 >> 5) & 63) * 255 / 63, b1 = (c1 & 31) * 255 / 31;
                colors[0] = Rgb(r0, g0, b0); colors[1] = Rgb(r1, g1, b1);
                bool fourColor = kind != 1 || c0 > c1;
                if (fourColor)
                {
                    colors[2] = Rgb((2 * r0 + r1) / 3, (2 * g0 + g1) / 3, (2 * b0 + b1) / 3);
                    colors[3] = Rgb((r0 + 2 * r1) / 3, (g0 + 2 * g1) / 3, (b0 + 2 * b1) / 3);
                }
                else { colors[2] = Rgb((r0 + r1) / 2, (g0 + g1) / 2, (b0 + b1) / 2); colors[3] = -1; }
                uint idx = BitConverter.ToUInt32(d, o + 4);
                for (int i = 0; i < 16; i++)
                {
                    int x = bx * 4 + (i & 3), y = by * 4 + (i >> 2);
                    if (x >= w || y >= h) continue;
                    int c = (int)((idx >> (2 * i)) & 3);
                    int a = alpha[i];
                    int rgb = colors[c];
                    if (rgb == -1) { rgb = 0; a = 0; }
                    px[y * w + x] = (a << 24) | (rgb & 0xFFFFFF);
                }
            }
    }

    static int Rgb(int r, int g, int b) { return (r << 16) | (g << 8) | b; }
}
