using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Translucent anti-aliased radial pie menu summoned directly at the cursor.
// Rendered entirely in pure C# GDI+ via UpdateLayeredWindow (no system chrome).
sealed class RadialMenu : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int size, width, height;
        public short planes, depth;
        public int format, length, x, y, used, important;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte op, flags, opacity, alpha;
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint mode);

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x80; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
            return p;
        }
    }

    const float LogicalSize = 484f;
    const float CenterX = 242f, CenterY = 218f;
    const float InnerR = 48f, MainR0 = 54f, MainR1 = 122f;
    const float SubR0 = 130f, SubR1 = 198f;
    const float QuitY = 446f, QuitW = 142f, QuitH = 30f;

    public sealed class State
    {
        public int Coat, Size, VolumeIndex, Lang;
        public bool Yarn, Paused;
        public float Dpi;
    }

    public event Action<int> CoatPicked;
    public event Action<string> ActionPicked;
    public event Action SizeCycled;
    public event Action VolumeCycled;
    public event Action YarnToggled;
    public event Action<int> LangPicked;
    public event Action PauseToggled;
    public event Action QuitRequested;

    readonly Timer anim = new Timer();
    IntPtr dc, dib, previous;
    Bitmap bitmap;
    int pxSize;
    float dpi = 1f;
    Point origin;
    State current = new State { Dpi = 1f };

    // Expanded outer sub-ring (strictly alternating sectors so diagonal mouse movement
    // toward outer sub-items never accidentally triggers a neighboring expandable sector):
    //   0 = Coats (top-right), 2 = Languages (bottom-right), 4 = Actions (left)
    int expanded = 0;
    // Hover hit target: -1 none, 0..5 main sector, 100..115 sub item, 200 center, 201 quit pill
    int hover = -1;
    double openProgress = 1, subProgress = 1;
    bool dark;

    static readonly string[] SubActionKeys = { "wash", "knead", "swats3", "meow", "roll", "purr360", "spinFall", "sleep" };
    static readonly int[] VolValues = { 0, 15, 35, 65, 100 };

    public RadialMenu()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        anim.Interval = 15;
        anim.Tick += OnAnimate;
    }

    static bool DetectDarkTheme()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object val = key.GetValue("AppsUseLightTheme");
                    if (val is int) return ((int)val) == 0;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    void EnsureSurface(float scaleDpi)
    {
        dpi = Math.Max(1f, scaleDpi);
        int n = (int)Math.Ceiling(LogicalSize * dpi);
        if (n == pxSize && bitmap != null) return;
        ReleaseSurface();
        pxSize = n;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var h = new Header { size = 40, width = n, height = -n, planes = 1, depth = 32 };
        IntPtr pixels;
        dib = CreateDIBSection(dc, ref h, 0, out pixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) throw new Win32Exception();
        previous = SelectObject(dc, dib);
        bitmap = new Bitmap(n, n, n * 4, PixelFormat.Format32bppPArgb, pixels);
        Size = new Size(n, n);
    }

    void ReleaseSurface()
    {
        if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, previous);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            anim.Stop();
            anim.Dispose();
            ReleaseSurface();
        }
        base.Dispose(disposing);
    }

    public void SyncState(State s)
    {
        current = s;
        if (Visible) Redraw();
    }

    public void OpenAt(Point cursorScreen, Rectangle workArea, State s)
    {
        current = s;
        dark = DetectDarkTheme();
        EnsureSurface(s.Dpi);
        int x = (int)Math.Round(cursorScreen.X - CenterX * dpi);
        int y = (int)Math.Round(cursorScreen.Y - CenterY * dpi);
        int pad = (int)Math.Round(8 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - pxSize - pad, x));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - pxSize - pad, y));
        origin = new Point(x, y);
        Location = origin;
        hover = -1;
        expanded = 0;
        openProgress = 0.08;
        subProgress = 0.0;
        Redraw();
        if (!Visible) Show();
        Activate();
        anim.Start();
    }

    public void Dismiss()
    {
        anim.Stop();
        if (Visible) Hide();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Dismiss();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Dismiss();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    void OnAnimate(object sender, EventArgs e)
    {
        bool changed = false;
        if (openProgress < 1)
        {
            openProgress = Math.Min(1, openProgress + 0.14);
            changed = true;
        }
        if (expanded >= 0 && subProgress < 1)
        {
            subProgress = Math.Min(1, subProgress + 0.16);
            changed = true;
        }
        if (changed) Redraw();
        else anim.Stop();
    }

    // Geometry helper: angle in degrees where 0 = top (12 o'clock), clockwise positive.
    static PointF Polar(float cx, float cy, float r, double deg)
    {
        double rad = (deg - 90.0) * Math.PI / 180.0;
        return new PointF(cx + (float)(r * Math.Cos(rad)), cy + (float)(r * Math.Sin(rad)));
    }

    static GraphicsPath CreateSectorPath(float cx, float cy, float rIn, float rOut, float startDeg, float sweepDeg)
    {
        var path = new GraphicsPath();
        float gdiStart = startDeg - 90f;
        path.AddArc(cx - rOut, cy - rOut, rOut * 2, rOut * 2, gdiStart, sweepDeg);
        path.AddArc(cx - rIn, cy - rIn, rIn * 2, rIn * 2, gdiStart + sweepDeg, -sweepDeg);
        path.CloseFigure();
        return path;
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    void GetSubRingSpec(int mode, out int count, out float startDeg, out float stepDeg)
    {
        if (mode == 0) { count = 7; startDeg = -54f; stepDeg = 24.5f; }
        else if (mode == 2) { count = Locale.Count; startDeg = 76f; stepDeg = 20.4f; }
        else if (mode == 4) { count = SubActionKeys.Length; startDeg = 186f; stepDeg = 20.8f; }
        else { count = 0; startDeg = 0; stepDeg = 0; }
    }

    static double NormalizeDeg(double deg)
    {
        deg %= 360.0;
        if (deg < 0) deg += 360.0;
        return deg;
    }

    int HitTest(Point clientPt)
    {
        float lx = clientPt.X / dpi, ly = clientPt.Y / dpi;
        var quitRect = new RectangleF(CenterX - QuitW * .5f, QuitY - QuitH * .5f, QuitW, QuitH);
        if (quitRect.Contains(lx, ly)) return 201;

        float dx = lx - CenterX, dy = ly - CenterY;
        float r = (float)Math.Sqrt(dx * dx + dy * dy);
        if (r <= InnerR) return 200;

        double deg = NormalizeDeg(Math.Atan2(dy, dx) * 180.0 / Math.PI + 90.0);
        if (r >= MainR0 && r <= MainR1)
        {
            int idx = (int)(deg / 60.0) % 6;
            double local = deg - idx * 60.0;
            if (local >= 1.5 && local <= 58.5) return idx;
            return -1;
        }
        if (expanded >= 0 && r >= SubR0 - 4 && r <= SubR1 + 4)
        {
            int count; float startDeg, stepDeg;
            GetSubRingSpec(expanded, out count, out startDeg, out stepDeg);
            for (int i = 0; i < count; i++)
            {
                double a0 = NormalizeDeg(startDeg + i * stepDeg);
                double diff = NormalizeDeg(deg - a0);
                if (diff >= 0.8 && diff <= stepDeg - 2.2) return 100 + i;
            }
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit == 0 || hit == 2 || hit == 4)
        {
            if (expanded != hit)
            {
                expanded = hit;
                subProgress = 0.15;
                anim.Start();
            }
        }
        if (hit != hover)
        {
            hover = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Redraw();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != -1) { hover = -1; Redraw(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right) { Dismiss(); return; }
        if (e.Button != MouseButtons.Left) return;

        int hit = HitTest(e.Location);
        if (hit < 0) { Dismiss(); return; }
        if (hit == 200) { if (PauseToggled != null) PauseToggled(); return; }
        if (hit == 201) { Dismiss(); if (QuitRequested != null) QuitRequested(); return; }
        if (hit == 0 || hit == 2 || hit == 4)
        {
            expanded = expanded == hit ? -1 : hit;
            subProgress = expanded >= 0 ? 0.15 : 0;
            if (expanded >= 0) anim.Start();
            Redraw();
            return;
        }
        if (hit == 1) { if (SizeCycled != null) SizeCycled(); return; }
        if (hit == 3) { if (VolumeCycled != null) VolumeCycled(); return; }
        if (hit == 5) { if (YarnToggled != null) YarnToggled(); return; }
        if (hit >= 100 && expanded >= 0)
        {
            int idx = hit - 100;
            if (expanded == 0 && idx < 7)
            {
                if (CoatPicked != null) CoatPicked(idx);
            }
            else if (expanded == 2 && idx < Locale.Count)
            {
                if (LangPicked != null) LangPicked(idx);
            }
            else if (expanded == 4 && idx < SubActionKeys.Length)
            {
                Dismiss();
                if (ActionPicked != null) ActionPicked(SubActionKeys[idx]);
            }
        }
    }

    // Miniature vector cat avatar matching all 7 real PawCursor coats.
    static void DrawMiniCat(Graphics g, float cx, float cy, float size, int coat)
    {
        Color[] furs = { Color.FromArgb(29,26,41), Color.FromArgb(255,157,73), Color.FromArgb(255,253,248), Color.FromArgb(255,241,216), Color.FromArgb(200,207,216), Color.FromArgb(192,144,107), Color.FromArgb(245,223,192) };
        Color[] marks = { Color.FromArgb(13,11,23), Color.FromArgb(193,91,39), Color.FromArgb(134,138,148), Color.FromArgb(50,43,55), Color.FromArgb(66,72,85), Color.FromArgb(77,48,39), Color.FromArgb(66,45,50) };
        Color[] eyes = { Color.FromArgb(255,204,83), Color.FromArgb(255,237,175), Color.FromArgb(85,200,197), Color.FromArgb(230,186,80), Color.FromArgb(175,212,92), Color.FromArgb(190,214,100), Color.FromArgb(93,202,250) };
        Color[] rims = { Color.FromArgb(244,244,240), Color.FromArgb(255,245,234), Color.FromArgb(130,124,145), Color.FromArgb(139,105,91), Color.FromArgb(88,98,114), Color.FromArgb(107,71,53), Color.FromArgb(137,103,96) };

        var st = g.Save();
        g.TranslateTransform(cx, cy);
        float s = size / 64f;
        g.ScaleTransform(s, s);
        g.TranslateTransform(-32f, -34f);

        Color fur = furs[coat], mark = marks[coat], eye = eyes[coat], rim = rims[coat];
        Color apricot = Color.FromArgb(244, 140, 69);
        Color earL = coat == 6 ? mark : coat == 3 ? mark : fur;
        Color earR = coat == 6 ? mark : coat == 3 ? apricot : fur;

        PointF[] leftEar = { new PointF(15, 29), new PointF(14, 11), new PointF(28, 20) };
        PointF[] rightEar = { new PointF(49, 29), new PointF(50, 11), new PointF(36, 20) };

        using (var rimPen = new Pen(rim, 3.2f) { LineJoin = LineJoin.Round })
        {
            using (var bL = new SolidBrush(earL)) { g.FillPolygon(bL, leftEar); g.DrawPolygon(rimPen, leftEar); }
            using (var bR = new SolidBrush(earR)) { g.FillPolygon(bR, rightEar); g.DrawPolygon(rimPen, rightEar); }
            using (var bF = new SolidBrush(fur)) { g.FillEllipse(bF, 12, 19, 40, 34); g.DrawEllipse(rimPen, 12, 19, 40, 34); }
        }
        // Inner ear pink
        using (var pink = new SolidBrush(Color.FromArgb(185, 255, 152, 162)))
        {
            g.FillPolygon(pink, new[] { new PointF(17.5f, 25), new PointF(16.8f, 15.5f), new PointF(25, 21.5f) });
            g.FillPolygon(pink, new[] { new PointF(46.5f, 25), new PointF(47.2f, 15.5f), new PointF(39, 21.5f) });
        }

        // Coat markings
        if (coat == 6) // Siamese mask
        {
            using (var m = new SolidBrush(Color.FromArgb(236, mark)))
                g.FillEllipse(m, 18.5f, 27f, 27f, 19f);
        }
        else if (coat == 3) // Calico patches
        {
            using (var clip = new GraphicsPath())
            {
                clip.AddEllipse(12, 19, 40, 34);
                var st2 = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (var b1 = new SolidBrush(mark)) g.FillEllipse(b1, 8, 13, 25, 22);
                using (var b2 = new SolidBrush(apricot)) g.FillEllipse(b2, 33, 13, 24, 21);
                g.Restore(st2);
            }
        }
        else if (coat == 2) // White grey heart
        {
            using (var h = new GraphicsPath())
            {
                h.AddBezier(32, 32, 26, 28, 25.5f, 22.5f, 29, 22.5f);
                h.AddBezier(29, 22.5f, 31, 22.5f, 32, 24.5f, 32, 25.5f);
                h.AddBezier(32, 25.5f, 32, 24.5f, 33, 22.5f, 35, 22.5f);
                h.AddBezier(35, 22.5f, 38.5f, 22.5f, 38, 28, 32, 32);
                using (var br = new SolidBrush(mark)) g.FillPath(br, h);
            }
        }
        else if (coat == 1 || coat == 4 || coat == 5) // Tabby forehead M
        {
            using (var pen = new Pen(mark, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, 28.5f, 21, 29.5f, 27);
                g.DrawLine(pen, 32, 20, 32, 27);
                g.DrawLine(pen, 35.5f, 21, 34.5f, 27);
            }
        }

        // Sparkling eyes
        using (var irisB = new SolidBrush(eye))
        using (var pupB = new SolidBrush(Color.FromArgb(22, 18, 30)))
        using (var hiB = new SolidBrush(Color.White))
        {
            g.FillEllipse(irisB, 19.2f, 30.8f, 9.6f, 9.6f);
            g.FillEllipse(irisB, 35.2f, 30.8f, 9.6f, 9.6f);
            g.FillEllipse(pupB, 20.8f, 32.4f, 6.4f, 6.4f);
            g.FillEllipse(pupB, 36.8f, 32.4f, 6.4f, 6.4f);
            g.FillEllipse(hiB, 21.6f, 32.8f, 2.8f, 2.8f);
            g.FillEllipse(hiB, 37.6f, 32.8f, 2.8f, 2.8f);
        }

        // Blush & cute nose
        using (var bl = new SolidBrush(Color.FromArgb(125, 255, 138, 152)))
        {
            g.FillEllipse(bl, 15, 39.2f, 6.4f, 3.6f);
            g.FillEllipse(bl, 42.6f, 39.2f, 6.4f, 3.6f);
        }
        using (var nb = new SolidBrush(coat == 0 || coat == 6 ? Color.FromArgb(252, 166, 161) : Color.FromArgb(181, 101, 98)))
            g.FillPolygon(nb, new[] { new PointF(30, 39.2f), new PointF(34, 39.2f), new PointF(32, 41.6f) });

        g.Restore(st);
    }

    // Crisp custom vector icons for the 6 main sectors (zero emoji font glitches).
    void DrawSectorIcon(Graphics g, int sector, float x, float y, Color ink, bool active)
    {
        using (var pen = new Pen(ink, 1.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var fill = new SolidBrush(ink))
        {
            switch (sector)
            {
                case 0: // Coat: mini cat face
                    DrawMiniCat(g, x, y + 1, 22, current.Coat);
                    break;
                case 1: // Size: diagonal expand arrows
                    g.DrawLine(pen, x - 5.5f, y + 5.5f, x + 5.5f, y - 5.5f);
                    g.DrawLine(pen, x + 1f, y - 5.5f, x + 5.5f, y - 5.5f);
                    g.DrawLine(pen, x + 5.5f, y - 5.5f, x + 5.5f, y - 1f);
                    g.DrawLine(pen, x - 1f, y + 5.5f, x - 5.5f, y + 5.5f);
                    g.DrawLine(pen, x - 5.5f, y + 5.5f, x - 5.5f, y + 1f);
                    break;
                case 2: // Globe (Language)
                    g.DrawEllipse(pen, x - 7, y - 7, 14, 14);
                    g.DrawEllipse(pen, x - 3.4f, y - 7, 6.8f, 14);
                    g.DrawLine(pen, x - 6.8f, y, x + 6.8f, y);
                    break;
                case 3: // Volume: speaker + waves or mute X
                    g.FillPolygon(fill, new[] { new PointF(x - 7, y - 3), new PointF(x - 3.2f, y - 3), new PointF(x + 1, y - 6.5f), new PointF(x + 1, y + 6.5f), new PointF(x - 3.2f, y + 3), new PointF(x - 7, y + 3) });
                    if (current.VolumeIndex == 0)
                    {
                        g.DrawLine(pen, x + 3.5f, y - 3, x + 8.5f, y + 3);
                        g.DrawLine(pen, x + 8.5f, y - 3, x + 3.5f, y + 3);
                    }
                    else
                    {
                        g.DrawArc(pen, x - 1, y - 4.5f, 7, 9, -55, 110);
                        if (current.VolumeIndex >= 3)
                            g.DrawArc(pen, x - 2, y - 7f, 11, 14, -55, 110);
                    }
                    break;
                case 4: // Actions: cute paw print
                    g.FillEllipse(fill, x - 5.2f, y - 0.5f, 10.4f, 7.6f);
                    g.FillEllipse(fill, x - 7.4f, y - 6.0f, 3.8f, 4.4f);
                    g.FillEllipse(fill, x - 2.0f, y - 8.2f, 4.0f, 4.6f);
                    g.FillEllipse(fill, x + 3.6f, y - 6.0f, 3.8f, 4.4f);
                    break;
                case 5: // Yarn ball
                    Color yarnCol = active ? ink : Color.FromArgb(236, 92, 138);
                    using (var yp = new Pen(yarnCol, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawEllipse(yp, x - 6.5f, y - 6.5f, 13, 13);
                        g.DrawArc(yp, x - 5.5f, y - 4f, 11, 7, 15, 150);
                        g.DrawArc(yp, x - 4.5f, y - 6.5f, 9, 12, 200, 140);
                        g.DrawBezier(yp, x + 4.5f, y + 4.5f, x + 8.5f, y + 7.5f, x + 9.5f, y + 2, x + 12, y + 5);
                    }
                    break;
            }
        }
    }

    static double EaseOutBack(double t)
    {
        t = Ease.Limit(t);
        double u = 1 - t;
        return 1 - u * u * u;
    }

    public void RenderTo(Graphics g, bool darkMode)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        Locale loc = Locale.Get(current.Lang);
        double pop = 0.84 + 0.16 * EaseOutBack(openProgress);
        double subPop = EaseOutBack(subProgress);
        int masterAlpha = (int)Math.Round(255 * Ease.Limit(openProgress * 1.6));

        // Adaptive palette (warm cream porcelain in Light mode, velvety charcoal in Dark mode).
        Color cardBg = darkMode ? Color.FromArgb(238, 34, 32, 40) : Color.FromArgb(244, 252, 250, 246);
        Color cardHover = darkMode ? Color.FromArgb(248, 52, 48, 62) : Color.FromArgb(252, 255, 246, 236);
        Color subBg = darkMode ? Color.FromArgb(236, 42, 39, 50) : Color.FromArgb(246, 255, 254, 252);
        Color accent = darkMode ? Color.FromArgb(245, 242, 152, 73) : Color.FromArgb(245, 235, 128, 56);
        Color accentSoft = darkMode ? Color.FromArgb(242, 74, 54, 42) : Color.FromArgb(248, 255, 237, 218);
        Color border = darkMode ? Color.FromArgb(165, 86, 80, 98) : Color.FromArgb(175, 216, 206, 196);
        Color ink = darkMode ? Color.FromArgb(242, 244, 241, 238) : Color.FromArgb(240, 48, 41, 38);
        Color muted = darkMode ? Color.FromArgb(190, 174, 168, 182) : Color.FromArgb(190, 118, 108, 102);

        var st = g.Save();
        g.TranslateTransform(CenterX, CenterY);
        g.ScaleTransform((float)pop, (float)pop);
        g.TranslateTransform(-CenterX, -CenterY);

        // Soft diffused halo shadow under main ring
        for (int s = 5; s >= 1; s--)
        {
            int a = (darkMode ? 12 : 9) * (6 - s) * masterAlpha / 255;
            using (var sh = new SolidBrush(Color.FromArgb(a, 24, 18, 16)))
                g.FillEllipse(sh, CenterX - MainR1 - s * 2.5f, CenterY - MainR1 - s * 2.0f + 4, (MainR1 + s * 2.5f) * 2, (MainR1 + s * 2.0f) * 2);
        }

        // 1. Expanded outer sub-ring
        if (expanded >= 0 && subPop > 0.02)
        {
            int count; float startDeg, stepDeg;
            GetSubRingSpec(expanded, out count, out startDeg, out stepDeg);
            float r0 = SubR0 - (float)((1 - subPop) * 14);
            float r1 = SubR1 - (float)((1 - subPop) * 14);
            float sweep = stepDeg - 2.4f;
            using (var subFont = new Font("Microsoft YaHei UI", 8.1f, FontStyle.Bold, GraphicsUnit.Point))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (int i = 0; i < count; i++)
                {
                    float a0 = startDeg + i * stepDeg + 1.2f;
                    bool isHover = hover == 100 + i;
                    bool isSelected = (expanded == 0 && i == current.Coat) || (expanded == 2 && i == current.Lang);
                    Color fillC = isSelected ? accent : isHover ? accentSoft : subBg;
                    Color textC = isSelected ? Color.White : ink;

                    using (var path = CreateSectorPath(CenterX, CenterY, r0, r1, a0, sweep))
                    {
                        using (var sh = new SolidBrush(Color.FromArgb(darkMode ? 45 : 22, 20, 16, 14)))
                        {
                            var ms = g.Save(); g.TranslateTransform(0, 2.5f); g.FillPath(sh, path); g.Restore(ms);
                        }
                        using (var br = new SolidBrush(fillC)) g.FillPath(br, path);
                        using (var pn = new Pen(isSelected || isHover ? accent : border, isSelected ? 1.8f : 1.15f)) g.DrawPath(pn, path);
                    }

                    PointF mid = Polar(CenterX, CenterY, (r0 + r1) * .5f, a0 + sweep * .5f);
                    if (expanded == 0)
                    {
                        DrawMiniCat(g, mid.X, mid.Y - 7f, 26, i);
                        string shortName = loc.CoatShort[i];
                        using (var tb = new SolidBrush(textC))
                            g.DrawString(shortName, subFont, tb, new RectangleF(mid.X - 31, mid.Y + 6.5f, 62, 16), fmt);
                    }
                    else if (expanded == 4)
                    {
                        string lbl = loc.QuickActions[i];
                        using (var tb = new SolidBrush(textC))
                            g.DrawString(lbl, subFont, tb, new RectangleF(mid.X - 30, mid.Y - 11, 60, 22), fmt);
                    }
                    else if (expanded == 2)
                    {
                        string lbl = Locale.ShortNames[i];
                        using (var tb = new SolidBrush(textC))
                            g.DrawString(lbl, subFont, tb, new RectangleF(mid.X - 28, mid.Y - 11, 56, 22), fmt);
                    }
                }
            }
        }

        // 2. Main 6 sectors (alternating expandable: 0 Coat, 2 Language, 4 Actions)
        string[] mainLabels =
        {
            loc.CoatMenuShort,
            loc.Sizes[current.Size],
            Locale.ShortNames[current.Lang],
            VolValues[current.VolumeIndex] == 0 ? loc.Mute : VolValues[current.VolumeIndex] + "%",
            loc.ActionMenuShort,
            loc.YarnShort
        };

        using (var mainFont = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point))
        using (var fmt = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * 60f + 1.8f, sweep = 56.4f;
                bool isExpanded = expanded == i;
                bool isHover = hover == i;
                bool isYarnOn = i == 5 && current.Yarn;
                Color fillC = isExpanded ? accent : isHover ? cardHover : isYarnOn ? accentSoft : cardBg;
                Color textC = isExpanded ? Color.White : ink;

                using (var path = CreateSectorPath(CenterX, CenterY, MainR0, MainR1, a0, sweep))
                using (var br = new SolidBrush(fillC))
                using (var pn = new Pen(isExpanded || isHover ? accent : border, isExpanded ? 1.8f : 1.2f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pn, path);
                }

                PointF mid = Polar(CenterX, CenterY, (MainR0 + MainR1) * .5f, a0 + sweep * .5f);
                DrawSectorIcon(g, i, mid.X, mid.Y - 9.5f, textC, isExpanded);
                using (var tb = new SolidBrush(textC))
                    g.DrawString(mainLabels[i], mainFont, tb, new RectangleF(mid.X - 36, mid.Y + 4.5f, 72, 17), fmt);

                // Micro indicator dots for Size (1: 3 dots) and Volume (3: 5 dots)
                if (i == 1 || i == 3)
                {
                    int total = i == 1 ? 3 : 5;
                    int val = i == 1 ? current.Size + 1 : current.VolumeIndex;
                    float dotSpan = (total - 1) * 6.5f;
                    for (int d = 0; d < total; d++)
                    {
                        bool lit = i == 1 ? d < val : (val > 0 && d < val);
                        using (var db = new SolidBrush(lit ? accent : Color.FromArgb(95, muted)))
                            g.FillEllipse(db, mid.X - dotSpan * .5f + d * 6.5f - 2f, mid.Y + 21.5f, 4f, 4f);
                    }
                }
            }
        }

        // 3. Center cat medallion (Click = Pause / Resume)
        bool centerHover = hover == 200;
        Color centerFill = current.Paused ? accentSoft : centerHover ? cardHover : cardBg;
        using (var br = new SolidBrush(centerFill))
        using (var pn = new Pen(current.Paused || centerHover ? accent : border, 2.2f))
        {
            g.FillEllipse(br, CenterX - InnerR, CenterY - InnerR, InnerR * 2, InnerR * 2);
            g.DrawEllipse(pn, CenterX - InnerR, CenterY - InnerR, InnerR * 2, InnerR * 2);
        }
        DrawMiniCat(g, CenterX, CenterY - 8f, 46, current.Coat);
        using (var cFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point))
        using (var tb = new SolidBrush(current.Paused ? accent : muted))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            string status = current.Paused ? loc.ResumeShort : loc.PauseShort;
            g.DrawString(status, cFont, tb, new RectangleF(CenterX - 38, CenterY + 17f, 76, 16), fmt);
        }

        g.Restore(st);

        // 4. Bottom Quit + Hotkey pill
        var qRect = new RectangleF(CenterX - QuitW * .5f, QuitY - QuitH * .5f, QuitW, QuitH);
        bool quitHover = hover == 201;
        using (var qp = RoundedRect(qRect, 15f))
        {
            using (var sh = new SolidBrush(Color.FromArgb(darkMode ? 55 : 26, 20, 16, 14)))
            {
                var ms = g.Save(); g.TranslateTransform(0, 2.5f); g.FillPath(sh, qp); g.Restore(ms);
            }
            using (var qb = new SolidBrush(quitHover ? Color.FromArgb(240, 224, 78, 78) : cardBg))
                g.FillPath(qb, qp);
            using (var qpen = new Pen(quitHover ? Color.FromArgb(240, 224, 78, 78) : border, 1.2f))
                g.DrawPath(qpen, qp);
        }
        // Power icon + Quit label + Alt+P hint
        Color qInk = quitHover ? Color.White : ink;
        float px = qRect.X + 18, py = QuitY;
        using (var pp = new Pen(qInk, 1.65f) { StartCap = LineCap.Round })
        {
            g.DrawArc(pp, px - 5.2f, py - 5.2f, 10.4f, 10.4f, -55, 290);
            g.DrawLine(pp, px, py - 6.6f, px, py - 1.2f);
        }
        using (var qFont = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold, GraphicsUnit.Point))
        using (var hFont = new Font("Segoe UI", 7.8f, FontStyle.Regular, GraphicsUnit.Point))
        using (var qb = new SolidBrush(qInk))
        using (var hb = new SolidBrush(quitHover ? Color.FromArgb(220, 255, 255, 255) : muted))
        using (var fmtL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        using (var fmtR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(loc.Quit, qFont, qb, new RectangleF(qRect.X + 29, qRect.Y, 56, qRect.Height), fmtL);
            g.DrawString("Alt+P", hFont, hb, new RectangleF(qRect.Right - 48, qRect.Y, 38, qRect.Height), fmtR);
        }
    }

    void Redraw()
    {
        if (bitmap == null || dc == IntPtr.Zero) return;
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.ScaleTransform(dpi, dpi);
            RenderTo(g, dark);
        }
        var size = new Size(pxSize, pxSize);
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2);
    }

    // Headless render helper for automated testing and visual inspection.
    public Bitmap Snapshot(State s, int expandedSector, bool darkMode)
    {
        current = s;
        expanded = expandedSector;
        openProgress = 1;
        subProgress = 1;
        hover = -1;
        int n = (int)Math.Ceiling(LogicalSize * Math.Max(1f, s.Dpi));
        var bmp = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.ScaleTransform(Math.Max(1f, s.Dpi), Math.Max(1f, s.Dpi));
            RenderTo(g, darkMode);
        }
        return bmp;
    }
}
