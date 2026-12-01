// Thicker crosshair for the CRT player only.
//
// L4D2's crosshair settings (cl_crosshair_thickness, _red, _alpha, ...) are shared by both
// splitscreen players: unlike the stick settings there is no player-2 copy (tested:
// "cl_crosshair_thickness2" is an unknown command). On the CRT output the game's 2-pixel lines
// are also scaled down to about 1 pixel. So the launcher looks at the centre of the CRT player's
// view on the hidden game display about 30 times a second, finds the game's own crosshair there
// (its four arms, at whatever gap and length the game draws them), and draws the same crosshair
// with thicker lines in a small click-through window over the CRT picture. When the game doesn't
// draw a crosshair (cutscenes, scoped, some menus) none is found, so the overlay hides as well.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class CrtCrosshair : Form
{
    public const int Reach = 120;                 // furthest arm end looked for, in game pixels (dynamic crosshair)
    // Captured square and rate. Each screen capture makes Windows read back the composed screen, which
    // isn't free (34 ms per capture was measured in one session), so with the game's static crosshair
    // (cl_crosshair_dynamic 0, arms end ~22 px from the centre) only a small square is read 4 times a
    // second - enough to follow the crosshair appearing and disappearing.
    readonly int S, interval, hideAfter;

    readonly object gate = new object();
    int srcCx, srcCy;                             // screen position of the view centre (lines straddle it)
    double sx = 0.5, sy = 0.5, dcx, dcy;          // CRT pixels per game pixel; CRT position of the view centre
    int thickness;                                // overlay line thickness, CRT pixels (0 = off)
    readonly int gameThick;
    readonly double[] u;                          // crosshair colour direction (for detection)
    readonly double threshold;
    readonly Color color;
    volatile bool stop;
    Thread worker;
    int armFrom, armTo;                           // shown arm span, game pixels from the centre
    bool shown;
    int hits, misses;
    public string Status = "not started";

    public CrtCrosshair(Color color, int alpha, int gameThickness, int thickness, bool dynamic)
    {
        this.color = color; this.thickness = thickness; gameThick = Math.Max(1, Math.Min(5, gameThickness));
        S = dynamic ? 2 * Reach + 16 : 112; interval = dynamic ? 100 : 250; hideAfter = dynamic ? 4 : 2;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(255, 0, 255); TransparencyKey = BackColor;
        Opacity = Math.Max(0.15, Math.Min(1.0, alpha / 255.0));
        Text = "L4D2 Splitscreen crosshair";
        u = Direction(color);
        // The game's crosshair is blended at cl_crosshair_alpha; a faint one changes the picture less.
        threshold = 6 + 0.06 * Math.Max(40, Math.Min(255, alpha));
    }

    static double[] Direction(Color c)
    {
        double r = c.R - 128, g = c.G - 128, b = c.B - 128, n = Math.Sqrt(r * r + g * g + b * b);
        if (n < 40) { r = g = b = 1; n = Math.Sqrt(3); }
        return new[] { b / n, g / n, r / n };      // BGR order, as in the captured pixels
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SetLayeredWindowAttributes(Handle, 0x00FF00FF, (byte)Math.Round(Opacity * 255), 0x1 | 0x2); // colour key magenta + alpha
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000 | 0x00000020; return cp; } // NOACTIVATE|TOOLWINDOW|LAYERED|TRANSPARENT
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; } // WM_MOUSEACTIVATE -> MA_NOACTIVATE
        base.WndProc(ref m);
    }

    // srcCentre*: screen coordinates of the centre of the CRT player's view on the game display.
    // dst*: where that view is shown on the CRT output (screen coordinates).
    Rectangle lastDst; int lastSrc;
    public void SetGeometry(int srcCentreX, int srcCentreY, int srcW, int srcH, Rectangle dst)
    {
        int key = srcCentreX * 7919 + srcCentreY * 31 + srcW * 3 + srcH;
        if (dst == lastDst && key == lastSrc) return;
        lastDst = dst; lastSrc = key;
        lock (gate)
        {
            srcCx = srcCentreX; srcCy = srcCentreY;
            sx = (double)dst.Width / srcW; sy = (double)dst.Height / srcH;
            dcx = dst.X + dst.Width / 2.0; dcy = dst.Y + dst.Height / 2.0;
        }
        int half = (int)Math.Ceiling(Reach * Math.Max(sx, sy)) + 20;
        SetWindowPos(Handle, new IntPtr(-1), (int)Math.Round(dcx) - half, (int)Math.Round(dcy) - half, 2 * half, 2 * half, 0x0010 | (shown ? 0x0040 : 0));
        Invalidate();
    }

    public int Thickness
    {
        get { return thickness; }
        set { thickness = Math.Max(0, Math.Min(15, value)); if (thickness == 0) HideNow(); Invalidate(); }
    }

    public void Start()
    {
        worker = new Thread(Loop) { IsBackground = true, Name = "CRT crosshair" };
        worker.Start();
    }

    public void Raise() { if (shown) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }

    protected override void OnFormClosed(FormClosedEventArgs e) { stop = true; base.OnFormClosed(e); }

    void HideNow() { if (shown) { ShowWindow(Handle, 0); shown = false; } }

    // ---- capture + detection (background thread) ------------------------------------------------
    void Loop()
    {
        var bmp = new Bitmap(S, S, PixelFormat.Format32bppRgb);
        var px = new byte[S * S * 4];
        int frames = 0; long ms = 0;
        var sw = new System.Diagnostics.Stopwatch();
        using (var g = Graphics.FromImage(bmp))
        {
            while (!stop)
            {
                int cx, cy; lock (gate) { cx = srcCx; cy = srcCy; }
                int from = -1, to = -1;
                if (thickness > 0 && (cx != 0 || cy != 0))
                {
                    sw.Restart();
                    try
                    {
                        g.CopyFromScreen(cx - S / 2, cy - S / 2, 0, 0, new Size(S, S), CopyPixelOperation.SourceCopy);
                        var bd = bmp.LockBits(new Rectangle(0, 0, S, S), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        Marshal.Copy(bd.Scan0, px, 0, px.Length);
                        bmp.UnlockBits(bd);
                        Detect(px, S, gameThick, u, threshold, out from, out to, null);
                    }
                    catch { from = -1; }
                    ms += sw.ElapsedMilliseconds; frames++;
                    if (frames == 60) { Status = "capture+detect " + (ms / (double)frames).ToString("0.0") + " ms per frame, every " + interval + " ms"; frames = 0; ms = 0; }
                }
                Decide(from, to);
                Thread.Sleep(interval);
            }
        }
        bmp.Dispose();
    }

    // Show after 2 captures with a crosshair, hide after 2 (static) / 4 (dynamic) without - no flicker
    // on a single bad capture.
    void Decide(int from, int to)
    {
        bool found = from >= 0;
        if (found) { hits++; misses = 0; } else { misses++; hits = 0; }
        bool want = shown ? misses < hideAfter : hits >= 2;
        bool moved = found && (Math.Abs(from - armFrom) > 1 || Math.Abs(to - armTo) > 1);
        if (want == shown && !(want && moved)) return;
        if (found) { armFrom = from; armTo = to; }
        try
        {
            BeginInvoke((Action)(() =>
            {
                if (want && thickness > 0)
                {
                    if (!shown) { ShowWindow(Handle, 4); shown = true; Raise(); }
                    Invalidate();
                }
                else HideNow();
            }));
        }
        catch { }
    }

    // Finds the game's crosshair in a captured square (BGRA, centre of the view at pixel boundary S/2).
    // For each of the four arms: along the arm, compare the pixels on the arm's line (t pixels thick,
    // straddling the centre) with the pixels a few rows/columns beside it, in the direction of the
    // crosshair colour. A run of such pixels is an arm. Accepted when at least 3 arms agree on where
    // they start and end (the game's crosshair is symmetric); returns that span in pixels from the centre.
    public static bool Detect(byte[] px, int size, int t, double[] u, double thr, out int from, out int to, double[][] boostOut)
    {
        from = to = -1;
        int c = size / 2, h = (t + 1) / 2, reach = Math.Min(Reach, c - h - 4);
        int kMin = h + 3;
        var starts = new List<int>(); var ends = new List<int>();
        for (int arm = 0; arm < 4; arm++)
        {
            var on = new bool[reach];
            double[] dbg = boostOut != null ? (boostOut[arm] = new double[reach]) : null;
            for (int k = kMin; k < reach; k++)
            {
                double l0 = 0, l1 = 0, l2 = 0, r0 = 0, r1 = 0, r2 = 0;
                for (int j = -h; j < h; j++) Add(px, size, arm, c, k, j, ref l0, ref l1, ref l2);
                Add(px, size, arm, c, k, -h - 3, ref r0, ref r1, ref r2);
                Add(px, size, arm, c, k, h + 2, ref r0, ref r1, ref r2);
                double n = 2 * h;
                double boost = (l0 / n - r0 / 2) * u[0] + (l1 / n - r1 / 2) * u[1] + (l2 / n - r2 / 2) * u[2];
                if (dbg != null) dbg[k] = boost;
                on[k] = boost > thr;
            }
            // longest run (a single missing pixel inside a run is bridged)
            int bestS = -1, bestE = -1, s = -1;
            for (int k = kMin; k <= reach; k++)
            {
                bool v = k < reach && (on[k] || (k + 1 < reach && on[k - 1] && on[k + 1]));
                if (v && s < 0) s = k;
                if (!v && s >= 0) { if (k - s > bestE - bestS) { bestS = s; bestE = k; } s = -1; }
            }
            if (bestS >= 0 && bestE - bestS >= 4) { starts.Add(bestS); ends.Add(bestE); }
        }
        if (starts.Count < 3) return false;
        int ms = Median(starts), me = Median(ends), agree = 0;
        for (int i = 0; i < starts.Count; i++) if (Math.Abs(starts[i] - ms) <= 3 && Math.Abs(ends[i] - me) <= 3) agree++;
        if (agree < 3) return false;
        from = ms; to = me;
        return true;
    }

    // Pixel k along an arm, offset j across it. arm: 0 right, 1 left, 2 down, 3 up.
    static void Add(byte[] px, int size, int arm, int c, int k, int j, ref double b, ref double g, ref double r)
    {
        int x, y;
        switch (arm)
        {
            case 0: x = c + k; y = c + j; break;
            case 1: x = c - 1 - k; y = c + j; break;
            case 2: x = c + j; y = c + k; break;
            default: x = c + j; y = c - 1 - k; break;
        }
        int i = (y * size + x) * 4;
        b += px[i]; g += px[i + 1]; r += px[i + 2];
    }

    static int Median(List<int> v) { var a = v.ToArray(); Array.Sort(a); return a[a.Length / 2]; }

    // ---- drawing --------------------------------------------------------------------------------
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!shown || thickness <= 0 || armTo <= armFrom) return;
        double lsx, lsy, lcx, lcy;
        lock (gate) { lsx = sx; lsy = sy; lcx = dcx - Left; lcy = dcy - Top; }
        int T = thickness;
        int top = (int)Math.Round(lcy - T / 2.0), left = (int)Math.Round(lcx - T / 2.0);
        int ax = (int)Math.Round(armFrom * lsx), bx = Math.Max(ax + 1, (int)Math.Round(armTo * lsx));
        int ay = (int)Math.Round(armFrom * lsy), by = Math.Max(ay + 1, (int)Math.Round(armTo * lsy));
        int ccx = (int)Math.Round(lcx), ccy = (int)Math.Round(lcy);
        using (var b = new SolidBrush(color.R == 255 && color.G == 0 && color.B == 255 ? Color.FromArgb(254, 0, 255) : color))
        {
            e.Graphics.FillRectangle(b, ccx + ax, top, bx - ax, T);      // right
            e.Graphics.FillRectangle(b, ccx - bx, top, bx - ax, T);      // left
            e.Graphics.FillRectangle(b, left, ccy + ay, T, by - ay);     // down
            e.Graphics.FillRectangle(b, left, ccy - by, T, by - ay);     // up
        }
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
}
