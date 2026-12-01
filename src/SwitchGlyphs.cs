// Controller button glyphs on the HUD, relabelled for the Switch Pro (session-only edit of
// materials/vgui/fonts/buttons_32.vtf in left4dead2\pak01, restored afterwards).
//
// Steam Input gives the game the Switch Pro as an Xbox pad by POSITION: the bottom face button is
// Xbox A, right = B, left = X, top = Y. The game then shows Xbox glyphs, so its "press A" hints
// would name a button the Switch Pro doesn't have in that place. This redraws the glyph sheet with
// the Switch Pro's own label for each position: A -> B (bottom), B -> A (right), X -> Y (left),
// Y -> X (top), LT/RT -> ZL/ZR, LB/RB -> L/R, Back -> minus, Start -> plus.
// The texture is 256x256 BGRA8888 with 9 mip levels (VTF 7.4); the edit keeps its exact size.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

static class SwitchGlyphs
{
    enum Kind { Face, Trigger, Bumper, Minus, Plus }
    struct Glyph { public Rectangle Search; public string Label; public Kind Kind; }

    // Search areas (in the 256x256 sheet) of the glyphs to replace; each glyph is found inside its
    // area by its non-transparent pixels and redrawn in that box.
    static readonly Glyph[] Glyphs =
    {
        new Glyph { Search = new Rectangle(0, 0, 32, 32),    Label = "B", Kind = Kind.Face },     // Xbox A  (bottom)
        new Glyph { Search = new Rectangle(32, 0, 32, 32),   Label = "A", Kind = Kind.Face },     // Xbox B  (right)
        new Glyph { Search = new Rectangle(64, 0, 32, 32),   Label = "Y", Kind = Kind.Face },     // Xbox X  (left)
        new Glyph { Search = new Rectangle(96, 0, 32, 32),   Label = "X", Kind = Kind.Face },     // Xbox Y  (top)
        new Glyph { Search = new Rectangle(224, 160, 32, 32), Label = "B", Kind = Kind.Face },    // second set (glossy)
        new Glyph { Search = new Rectangle(0, 192, 32, 32),  Label = "A", Kind = Kind.Face },
        new Glyph { Search = new Rectangle(32, 192, 32, 32), Label = "Y", Kind = Kind.Face },
        new Glyph { Search = new Rectangle(64, 192, 32, 32), Label = "X", Kind = Kind.Face },
        new Glyph { Search = new Rectangle(32, 32, 32, 32),  Label = "ZL", Kind = Kind.Trigger },  // LT
        new Glyph { Search = new Rectangle(64, 32, 32, 32),  Label = "ZR", Kind = Kind.Trigger },  // RT
        new Glyph { Search = new Rectangle(96, 32, 64, 32),  Label = "L", Kind = Kind.Bumper },    // LB
        new Glyph { Search = new Rectangle(160, 32, 58, 32), Label = "R", Kind = Kind.Bumper },    // RB
        new Glyph { Search = new Rectangle(218, 32, 38, 32), Label = "-", Kind = Kind.Minus },     // Back
        new Glyph { Search = new Rectangle(0, 64, 32, 32),   Label = "+", Kind = Kind.Plus },      // Start
    };

    // Our version has a neutral grey bottom-face glyph where the original's is green.
    public static bool IsOurs(byte[] vtf)
    {
        int top = TopMipOffset(vtf); if (top < 0) return false;
        int o = top + (16 * 256 + 16) * 4;   // centre of the first glyph
        int b = vtf[o], g = vtf[o + 1], r = vtf[o + 2];
        return Math.Abs(g - r) < 24 && Math.Abs(g - b) < 24;
    }

    public static byte[] Make(byte[] vtf, out string err)
    {
        err = null;
        if (vtf.Length < 80 || vtf[0] != 'V' || vtf[1] != 'T' || vtf[2] != 'F') { err = "not a VTF"; return null; }
        int w = BitConverter.ToUInt16(vtf, 16), h = BitConverter.ToUInt16(vtf, 18), fmt = BitConverter.ToInt32(vtf, 52), mips = vtf[56];
        if (w != 256 || h != 256 || fmt != 12 || BitConverter.ToUInt16(vtf, 24) != 1) { err = "unexpected format " + w + "x" + h + " fmt " + fmt; return null; }
        int top = TopMipOffset(vtf);
        if (top < 0 || top + w * h * 4 > vtf.Length) { err = "image data not found"; return null; }

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        CopyIn(bmp, vtf, top);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.CompositingMode = CompositingMode.SourceCopy;
            foreach (var gl in Glyphs)
            {
                Rectangle box = Bounds(bmp, gl.Search);
                if (box.Width < 6 || box.Height < 6) continue;
                using (var clear = new SolidBrush(Color.FromArgb(0, 0, 0, 0))) g.FillRectangle(clear, gl.Search);
                g.CompositingMode = CompositingMode.SourceOver;
                Draw(g, gl, box);
                g.CompositingMode = CompositingMode.SourceCopy;
            }
        }
        var outv = (byte[])vtf.Clone();
        // Mip levels: stored smallest first, the full-size image last.
        var level = bmp;
        for (int m = 0; m < mips; m++)
        {
            int mw = Math.Max(1, w >> m), mh = Math.Max(1, h >> m);
            if (m > 0) level = Half(level, mw, mh);
            int off = top - MipBytesAbove(w, h, m, mips);
            CopyOut(level, outv, off);
        }
        bmp.Dispose();
        return outv;
    }

    static void Draw(Graphics g, Glyph gl, Rectangle box)
    {
        // Square-ish box for round buttons, centred in the old glyph's box.
        float s = Math.Min(box.Width, box.Height);
        var round = new RectangleF(box.X + (box.Width - s) / 2f + 0.5f, box.Y + (box.Height - s) / 2f + 0.5f, s - 1f, s - 1f);
        using (var dark = new SolidBrush(Color.FromArgb(255, 38, 38, 42)))
        using (var ring = new Pen(Color.FromArgb(255, 200, 200, 205), Math.Max(1.2f, s / 14f)))
        using (var white = new SolidBrush(Color.FromArgb(255, 245, 245, 245)))
        using (var black = new SolidBrush(Color.FromArgb(255, 25, 25, 25)))
        {
            switch (gl.Kind)
            {
                case Kind.Face:
                    g.FillEllipse(dark, round); g.DrawEllipse(ring, round);
                    Text(g, gl.Label, round, white, s * 0.62f);
                    break;
                case Kind.Minus:
                case Kind.Plus:
                    g.FillEllipse(dark, round); g.DrawEllipse(ring, round);
                    float t = Math.Max(2f, s / 8f), len = s * 0.5f;
                    float cx = round.X + round.Width / 2f, cy = round.Y + round.Height / 2f;
                    g.FillRectangle(white, cx - len / 2f, cy - t / 2f, len, t);
                    if (gl.Kind == Kind.Plus) g.FillRectangle(white, cx - t / 2f, cy - len / 2f, t, len);
                    break;
                default:   // triggers and bumpers: light rounded tab, dark label (like the originals)
                    var r = new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1f, box.Height - 1f);
                    using (var path = Rounded(r, Math.Min(r.Height, r.Width) * 0.3f))
                    using (var light = new SolidBrush(Color.FromArgb(255, 235, 235, 235)))
                    using (var edge = new Pen(Color.FromArgb(255, 40, 40, 44), Math.Max(1.2f, r.Height / 14f)))
                    {
                        g.FillPath(light, path); g.DrawPath(edge, path);
                    }
                    Text(g, gl.Label, r, black, Math.Min(r.Height * 0.62f, r.Width / (gl.Label.Length * 0.68f)));
                    break;
            }
        }
    }

    static void Text(Graphics g, string s, RectangleF r, Brush b, float px)
    {
        using (var f = new Font("Arial", Math.Max(5f, px), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            var rr = new RectangleF(r.X - 4, r.Y + px * 0.04f, r.Width + 8, r.Height);
            g.DrawString(s, f, b, rr, sf);
        }
    }

    static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    // Bounding box of the visible pixels inside an area.
    static Rectangle Bounds(Bitmap b, Rectangle a)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = a.Top; y < a.Bottom; y++)
            for (int x = a.Left; x < a.Right; x++)
                if (b.GetPixel(x, y).A > 40) { if (x < x0) x0 = x; if (y < y0) y0 = y; if (x > x1) x1 = x; if (y > y1) y1 = y; }
        return x1 < 0 ? Rectangle.Empty : Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
    }

    // Box-filtered half-size image (alpha-weighted, so transparent edges don't darken).
    static Bitmap Half(Bitmap src, int w, int h)
    {
        var s = Raw(src); int sw = src.Width, sh = src.Height;
        var d = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double a = 0, r = 0, g = 0, bl = 0; int n = 0;
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int sx = Math.Min(sw - 1, x * 2 + dx), sy = Math.Min(sh - 1, y * 2 + dy), o = (sy * sw + sx) * 4;
                        double pa = s[o + 3]; a += pa; bl += s[o] * pa; g += s[o + 1] * pa; r += s[o + 2] * pa; n++;
                    }
                int q = (y * w + x) * 4;
                if (a > 0) { d[q] = (byte)Math.Round(bl / a); d[q + 1] = (byte)Math.Round(g / a); d[q + 2] = (byte)Math.Round(r / a); }
                d[q + 3] = (byte)Math.Round(a / n);
            }
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++) Marshal.Copy(d, y * w * 4, bd.Scan0 + y * bd.Stride, w * 4);
        b.UnlockBits(bd);
        return b;
    }

    static byte[] Raw(Bitmap b)
    {
        var d = new byte[b.Width * b.Height * 4];
        var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < b.Height; y++) Marshal.Copy(bd.Scan0 + y * bd.Stride, d, y * b.Width * 4, b.Width * 4);
        b.UnlockBits(bd);
        return d;
    }

    static void CopyIn(Bitmap b, byte[] src, int off)
    {
        var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < b.Height; y++) Marshal.Copy(src, off + y * b.Width * 4, bd.Scan0 + y * bd.Stride, b.Width * 4);
        b.UnlockBits(bd);
    }

    static void CopyOut(Bitmap b, byte[] dst, int off)
    {
        var raw = Raw(b);
        Array.Copy(raw, 0, dst, off, raw.Length);
    }

    // Bytes of the mip levels stored between level m and the full-size image (levels 1..m-1 come
    // after level m, smallest first, so level m starts this many bytes before level 0).
    static int MipBytesAbove(int w, int h, int m, int mips)
    {
        int sum = 0;
        for (int k = 1; k <= m; k++) sum += Math.Max(1, w >> k) * Math.Max(1, h >> k) * 4;
        // level m starts at top - (sizes of levels 1..m)
        return sum;
    }

    // Offset of the full-size (level 0) image: after all smaller levels.
    static int TopMipOffset(byte[] v)
    {
        if (v.Length < 80) return -1;
        uint ver = BitConverter.ToUInt32(v, 8);
        int w = BitConverter.ToUInt16(v, 16), h = BitConverter.ToUInt16(v, 18), mips = v[56];
        int data = -1;
        if (ver >= 3)
        {
            int n = BitConverter.ToInt32(v, 68);
            for (int i = 0; i < n && 80 + i * 8 + 8 <= v.Length; i++)
            {
                int o = 80 + i * 8;
                if (v[o] == 0x30 && v[o + 1] == 0 && v[o + 2] == 0) data = BitConverter.ToInt32(v, o + 4);
            }
        }
        if (data < 0) return -1;
        int smaller = 0;
        for (int k = 1; k < mips; k++) smaller += Math.Max(1, w >> k) * Math.Max(1, h >> k) * 4;
        return data + smaller;
    }
}
