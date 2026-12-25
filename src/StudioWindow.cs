using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// PawCursor Studio — modern frameless control panel with a live 60fps 3D kitten stage.
// Drawn purely with C# GDI+ (double-buffered, DPI-aware, automatic Light/Dark theme).
sealed class StudioWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    const float LogicalW = 668f, LogicalH = 446f;
    const float TitleH = 48f, LeftW = 260f;

    public sealed class State
    {
        public int Coat, Size, VolumeIndex, Lang;
        public bool Yarn, Paused;
        public float Dpi;
    }

    public event Action<int> CoatPicked;
    public event Action<string> ActionPicked;
    public event Action<int> SizePicked;
    public event Action<int> VolumePicked;
    public event Action YarnToggled;
    public event Action<int> LangPicked;
    public event Action PauseToggled;
    public event Action QuitRequested;

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag;
        public int Index;
    }

    static readonly string[] ActionKeys =
    {
        "wash", "knead", "swats3", "meow",
        "pawLeft", "pawRight", "pawBoth", "roll",
        "purr360", "spinFall", "sleep", "wake"
    };
    static readonly int[] VolLevels = { 0, 15, 35, 65, 100 };

    readonly Timer stageTimer = new Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Kitten previewKitten = new Kitten();
    readonly List<HitZone> zones = new List<HitZone>();
    Cat previewCat;
    State current = new State { Dpi = 1f };

    float dpi = 1f;
    bool dark;
    int activeTab; // 0 = Appearance, 1 = Actions, 2 = Audio & Language
    string hoverTag = "";
    int hoverIndex = -1;
    double lastTick;
    string queuedPreviewDemo = "";
    int queuedPreviewPress;
    PointF stagePointer = new PointF(124, 158);
    bool stageReset = true;
    string currentActionLabel = "";

    public StudioWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        Text = "PawCursor Studio";

        stageTimer.Interval = 16;
        stageTimer.Tick += OnStageTick;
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

    void ApplyDwmFrame()
    {
        if (!IsHandleCreated) return;
        try
        {
            int corner = 2; // DWMWCP_ROUND (Windows 11 native rounded corners + shadow)
            DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
            int border = dark ? 0x00464050 : 0x00C8BEB4;
            DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
        }
        catch (Exception) { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmFrame();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stageTimer.Stop();
            stageTimer.Dispose();
            if (previewCat != null) { previewCat.Dispose(); previewCat = null; }
        }
        base.Dispose(disposing);
    }

    public void SyncState(State s)
    {
        current = s;
        if (Visible) Invalidate();
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        current = s;
        dark = DetectDarkTheme();
        dpi = Math.Max(1f, s.Dpi);
        int w = (int)Math.Ceiling(LogicalW * dpi);
        int h = (int)Math.Ceiling(LogicalH * dpi);
        Size = new Size(w, h);
        if (previewCat == null) previewCat = new Cat(2);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        // Position gently near the cursor on large monitors while staying fully inside workArea.
        int cx = cursorScreen.X - w / 2, cy = cursorScreen.Y - h / 2;
        int pad = (int)Math.Round(16 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - w - pad, (x + cx * 2) / 3));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - h - pad, (y + cy * 2) / 3));
        Location = new Point(x, y);

        hoverTag = ""; hoverIndex = -1;
        stageReset = true;
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        if (!Visible) Show();
        Activate();
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        stageTimer.Stop();
        if (Visible) Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            HidePanel();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    void OnStageTick(object sender, EventArgs e)
    {
        if (!Visible) { stageTimer.Stop(); return; }
        double now = watch.Elapsed.TotalSeconds;
        double dt = Math.Max(.008, Math.Min(.05, now - lastTick));
        lastTick = now;
        StepPreview(now, dt);
        Invalidate();
    }

    void StepPreview(double now, double dt)
    {
        var f = new FrameInput
        {
            time = now,
            dt = dt,
            x = stagePointer.X,
            y = stagePointer.Y,
            width = 240,
            height = 240,
            unit = 1.16,
            press = queuedPreviewPress,
            demo = queuedPreviewDemo,
            reset = stageReset
        };
        queuedPreviewDemo = "";
        queuedPreviewPress = 0;
        stageReset = false;
        previewKitten.Step(f);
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

    static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color border, float penW)
    {
        using (var path = RoundedRect(r, radius))
        {
            if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            if (border.A > 0 && penW > 0) using (var pn = new Pen(border, penW)) g.DrawPath(pn, path);
        }
    }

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
        Color earL = coat == 6 || coat == 3 ? mark : fur;
        Color earR = coat == 6 ? mark : coat == 3 ? apricot : fur;

        PointF[] leftEar = { new PointF(15, 29), new PointF(14, 11), new PointF(28, 20) };
        PointF[] rightEar = { new PointF(49, 29), new PointF(50, 11), new PointF(36, 20) };

        using (var rimPen = new Pen(rim, 3.2f) { LineJoin = LineJoin.Round })
        {
            using (var bL = new SolidBrush(earL)) { g.FillPolygon(bL, leftEar); g.DrawPolygon(rimPen, leftEar); }
            using (var bR = new SolidBrush(earR)) { g.FillPolygon(bR, rightEar); g.DrawPolygon(rimPen, rightEar); }
            using (var bF = new SolidBrush(fur)) { g.FillEllipse(bF, 12, 19, 40, 34); g.DrawEllipse(rimPen, 12, 19, 40, 34); }
        }
        using (var pink = new SolidBrush(Color.FromArgb(185, 255, 152, 162)))
        {
            g.FillPolygon(pink, new[] { new PointF(17.5f, 25), new PointF(16.8f, 15.5f), new PointF(25, 21.5f) });
            g.FillPolygon(pink, new[] { new PointF(46.5f, 25), new PointF(47.2f, 15.5f), new PointF(39, 21.5f) });
        }
        if (coat == 6)
        {
            using (var m = new SolidBrush(Color.FromArgb(236, mark)))
                g.FillEllipse(m, 18.5f, 27f, 27f, 19f);
        }
        else if (coat == 3)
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
        else if (coat == 2)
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
        else if (coat == 1 || coat == 4 || coat == 5)
        {
            using (var pen = new Pen(mark, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, 28.5f, 21, 29.5f, 27);
                g.DrawLine(pen, 32, 20, 32, 27);
                g.DrawLine(pen, 35.5f, 21, 34.5f, 27);
            }
        }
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
        using (var bl = new SolidBrush(Color.FromArgb(125, 255, 138, 152)))
        {
            g.FillEllipse(bl, 15, 39.2f, 6.4f, 3.6f);
            g.FillEllipse(bl, 42.6f, 39.2f, 6.4f, 3.6f);
        }
        using (var nb = new SolidBrush(coat == 0 || coat == 6 ? Color.FromArgb(252, 166, 161) : Color.FromArgb(181, 101, 98)))
            g.FillPolygon(nb, new[] { new PointF(30, 39.2f), new PointF(34, 39.2f), new PointF(32, 41.6f) });

        g.Restore(st);
    }

    static void DrawPawIcon(Graphics g, float x, float y, Color ink, float scale)
    {
        using (var br = new SolidBrush(ink))
        {
            g.FillEllipse(br, x - 4.8f * scale, y - 0.6f * scale, 9.6f * scale, 7.0f * scale);
            g.FillEllipse(br, x - 6.8f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
            g.FillEllipse(br, x - 1.8f * scale, y - 7.6f * scale, 3.6f * scale, 4.2f * scale);
            g.FillEllipse(br, x + 3.2f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
        }
    }

    void AddZone(RectangleF r, string tag, int index)
    {
        zones.Add(new HitZone { Rect = r, Tag = tag, Index = index });
    }

    bool IsHover(string tag, int index)
    {
        return hoverTag == tag && hoverIndex == index;
    }

    public void RenderTo(Graphics g, bool darkMode, bool recordZones)
    {
        if (recordZones) zones.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        Locale loc = Locale.Get(current.Lang);

        // Warm porcelain Light palette / Cozy obsidian Dark palette
        Color bg = darkMode ? Color.FromArgb(26, 25, 32) : Color.FromArgb(248, 246, 241);
        Color titleBg = darkMode ? Color.FromArgb(34, 32, 42) : Color.FromArgb(255, 253, 250);
        Color stagePane = darkMode ? Color.FromArgb(30, 28, 37) : Color.FromArgb(242, 239, 233);
        Color card = darkMode ? Color.FromArgb(40, 38, 49) : Color.FromArgb(255, 254, 252);
        Color cardHover = darkMode ? Color.FromArgb(52, 49, 64) : Color.FromArgb(255, 247, 239);
        Color border = darkMode ? Color.FromArgb(66, 62, 78) : Color.FromArgb(224, 217, 208);
        Color accent = darkMode ? Color.FromArgb(242, 152, 74) : Color.FromArgb(234, 126, 54);
        Color accentSoft = darkMode ? Color.FromArgb(66, 48, 38) : Color.FromArgb(255, 240, 224);
        Color ink = darkMode ? Color.FromArgb(242, 239, 236) : Color.FromArgb(44, 38, 35);
        Color muted = darkMode ? Color.FromArgb(164, 158, 174) : Color.FromArgb(120, 110, 102);
        Color danger = Color.FromArgb(222, 78, 78);

        using (var bgB = new SolidBrush(bg)) g.FillRectangle(bgB, 0, 0, LogicalW, LogicalH);

        // 1. Top Title Bar
        using (var tb = new SolidBrush(titleBg)) g.FillRectangle(tb, 0, 0, LogicalW, TitleH);
        using (var sep = new Pen(border, 1f)) g.DrawLine(sep, 0, TitleH, LogicalW, TitleH);

        DrawPawIcon(g, 24, TitleH * .5f + 1, accent, 1.05f);
        using (var titleFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point))
        using (var badgeFont = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
        using (var btnFont = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold, GraphicsUnit.Point))
        using (var inkB = new SolidBrush(ink))
        using (var mutedB = new SolidBrush(muted))
        using (var fmtL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(loc.StudioTitle, titleFont, inkB, new RectangleF(40, 0, 180, TitleH), fmtL);

            // Alt+P badge
            var badgeR = new RectangleF(192, 14, 46, 20);
            FillRound(g, badgeR, 6f, stagePane, border, 1f);
            g.DrawString("Alt+P", badgeFont, mutedB, badgeR, fmtC);

            // Pause/Resume pill button
            var pauseR = new RectangleF(LogicalW - 148, 10, 96, 28);
            bool pHov = IsHover("pause", 0);
            FillRound(g, pauseR, 14f, current.Paused ? accent : pHov ? cardHover : bg, current.Paused || pHov ? accent : border, 1.1f);
            using (var pb = new SolidBrush(current.Paused ? Color.White : ink))
                g.DrawString(current.Paused ? loc.Resume : loc.Pause, btnFont, pb, pauseR, fmtC);
            if (recordZones) AddZone(pauseR, "pause", 0);

            // Hide (X) button
            var closeR = new RectangleF(LogicalW - 42, 10, 28, 28);
            bool cHov = IsHover("hide", 0);
            FillRound(g, closeR, 8f, cHov ? cardHover : Color.Transparent, cHov ? border : Color.Transparent, 1f);
            using (var cp = new Pen(cHov ? ink : muted, 1.6f) { StartCap = LineCap.Round })
            {
                g.DrawLine(cp, closeR.X + 9, closeR.Y + 9, closeR.Right - 9, closeR.Bottom - 9);
                g.DrawLine(cp, closeR.Right - 9, closeR.Y + 9, closeR.X + 9, closeR.Bottom - 9);
            }
            if (recordZones) AddZone(closeR, "hide", 0);
        }

        // 2. Left Live Interactive Stage Pane
        using (var sp = new SolidBrush(stagePane)) g.FillRectangle(sp, 0, TitleH + 1, LeftW, LogicalH - TitleH - 1);
        using (var sep = new Pen(border, 1f)) g.DrawLine(sep, LeftW, TitleH, LeftW, LogicalH);

        using (var secFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
        using (var nameFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point))
        using (var subFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point))
        using (var chipFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point))
        using (var inkB = new SolidBrush(ink))
        using (var mutedB = new SolidBrush(muted))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(loc.StageTitle, secFont, mutedB, new RectangleF(18, TitleH + 12, LeftW - 36, 18));

            // Live 3D Cat Stage Card
            var stageR = new RectangleF(18, TitleH + 36, LeftW - 36, 214);
            FillRound(g, stageR, 16f, card, border, 1.15f);
            if (recordZones) AddZone(stageR, "stage", 0);

            if (previewCat == null) previewCat = new Cat(2);
            if (stageReset) StepPreview(1.0, .016);
            using (var clip = RoundedRect(stageR, 16f))
            {
                var st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                g.TranslateTransform(stageR.X + stageR.Width * .5f, stageR.Y + stageR.Height * .73f);
                g.ScaleTransform(1.22f, 1.22f);
                previewCat.Draw(g, current.Coat, previewKitten.pose, watch.Elapsed.TotalSeconds);
                g.Restore(st);
            }

            // Current Coat Name & Status
            g.DrawString(loc.Coats[current.Coat], nameFont, inkB, new RectangleF(16, stageR.Bottom + 10, LeftW - 32, 22), fmtC);
            string statusLine = !string.IsNullOrEmpty(currentActionLabel) ? currentActionLabel : (current.Paused ? loc.PausedNote : loc.RunningNote);
            g.DrawString(statusLine, subFont, mutedB, new RectangleF(16, stageR.Bottom + 32, LeftW - 32, 18), fmtC);

            // 3 Quick Stage Demo Chips (Wash, Knead, 3 Swats)
            float chipY = stageR.Bottom + 58, chipW = (LeftW - 36 - 12) / 3f;
            using (var tinyChipFont = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Bold, GraphicsUnit.Point))
            for (int i = 0; i < 3; i++)
            {
                var cr = new RectangleF(18 + i * (chipW + 6), chipY, chipW, 28);
                bool hov = IsHover("quick", i);
                FillRound(g, cr, 9f, hov ? accentSoft : card, hov ? accent : border, 1.1f);
                using (var cb = new SolidBrush(hov ? accent : ink))
                    g.DrawString(loc.StudioActions[i], tinyChipFont, cb, cr, fmtC);
                if (recordZones) AddZone(cr, "quick", i);
            }

            // Bottom Quit Button
            var quitR = new RectangleF(18, LogicalH - 44, LeftW - 36, 30);
            bool qHov = IsHover("quit", 0);
            FillRound(g, quitR, 10f, qHov ? danger : card, qHov ? danger : border, 1.1f);
            Color qInk = qHov ? Color.White : muted;
            using (var qp = new Pen(qInk, 1.55f) { StartCap = LineCap.Round })
            {
                float qx = quitR.X + 40, qy = quitR.Y + quitR.Height * .5f;
                g.DrawArc(qp, qx - 5, qy - 5, 10, 10, -55, 290);
                g.DrawLine(qp, qx, qy - 6.2f, qx, qy - 1);
            }
            using (var qb = new SolidBrush(qInk))
                g.DrawString(loc.Quit, chipFont, qb, new RectangleF(quitR.X + 16, quitR.Y, quitR.Width - 16, quitR.Height), fmtC);
            if (recordZones) AddZone(quitR, "quit", 0);
        }

        // 3. Right Tabbed Control Area
        float rx = LeftW + 20, rw = LogicalW - LeftW - 40;
        var tabBarR = new RectangleF(rx, TitleH + 14, rw, 36);
        FillRound(g, tabBarR, 12f, stagePane, border, 1f);

        string[] tabLabels = { loc.TabLook, loc.TabActions, loc.TabSettings };
        float tabW = (rw - 8) / 3f;
        using (var tabFont = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point))
        using (var secFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
        using (var itemFont = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point))
        using (var noteFont = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular, GraphicsUnit.Point))
        using (var inkB = new SolidBrush(ink))
        using (var mutedB = new SolidBrush(muted))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var fmtL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        {
            for (int i = 0; i < 3; i++)
            {
                var tr = new RectangleF(tabBarR.X + 4 + i * tabW, tabBarR.Y + 4, tabW, 28);
                bool active = activeTab == i, hov = IsHover("tab", i);
                if (active) FillRound(g, tr, 9f, accent, accent, 0);
                else if (hov) FillRound(g, tr, 9f, cardHover, Color.Transparent, 0);
                using (var tb = new SolidBrush(active ? Color.White : hov ? ink : muted))
                    g.DrawString(tabLabels[i], tabFont, tb, tr, fmtC);
                if (recordZones) AddZone(tr, "tab", i);
            }

            float contentY = tabBarR.Bottom + 16;

            if (activeTab == 0)
            {
                // Tab 0: 7 Coats 2-col Grid + Size 3-segment selector
                g.DrawString(loc.CoatSection, secFont, mutedB, new RectangleF(rx, contentY, rw, 18));
                float cy = contentY + 24, cw = (rw - 10) / 2f, ch = 46f;
                for (int i = 0; i < 7; i++)
                {
                    int col = i % 2, row = i / 2;
                    var cr = new RectangleF(rx + col * (cw + 10), cy + row * (ch + 8), cw, ch);
                    bool sel = current.Coat == i, hov = IsHover("coat", i);
                    FillRound(g, cr, 12f, sel ? accentSoft : hov ? cardHover : card, sel ? accent : hov ? accent : border, sel ? 1.8f : 1.05f);
                    DrawMiniCat(g, cr.X + 24, cr.Y + ch * .5f, 32, i);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                        g.DrawString(loc.Coats[i], itemFont, tb, new RectangleF(cr.X + 46, cr.Y, cr.Width - 52, ch), fmtL);
                    if (recordZones) AddZone(cr, "coat", i);
                }

                // 8th symmetric slot: Surprise / Random Coat button
                var randR = new RectangleF(rx + (cw + 10), cy + 3 * (ch + 8), cw, ch);
                bool rHov = IsHover("randomCoat", 0);
                FillRound(g, randR, 12f, rHov ? accentSoft : stagePane, rHov ? accent : border, rHov ? 1.5f : 1.05f);
                // Crisp vector 5-dot die icon
                float dx = randR.X + 24, dy = randR.Y + ch * .5f;
                Color dCol = rHov ? accent : muted;
                using (var dp = new Pen(dCol, 1.6f))
                using (var dr = RoundedRect(new RectangleF(dx - 8.5f, dy - 8.5f, 17, 17), 4f))
                    g.DrawPath(dp, dr);
                using (var db = new SolidBrush(dCol))
                {
                    g.FillEllipse(db, dx - 5.2f, dy - 5.2f, 2.8f, 2.8f);
                    g.FillEllipse(db, dx + 2.4f, dy - 5.2f, 2.8f, 2.8f);
                    g.FillEllipse(db, dx - 1.4f, dy - 1.4f, 2.8f, 2.8f);
                    g.FillEllipse(db, dx - 5.2f, dy + 2.4f, 2.8f, 2.8f);
                    g.FillEllipse(db, dx + 2.4f, dy + 2.4f, 2.8f, 2.8f);
                }
                using (var tb = new SolidBrush(rHov ? accent : muted))
                    g.DrawString(loc.RandomCoat, itemFont, tb, new RectangleF(randR.X + 46, randR.Y, randR.Width - 52, ch), fmtL);
                if (recordZones) AddZone(randR, "randomCoat", 0);

                // Size Selector at bottom of Tab 0
                float sy = LogicalH - 76;
                using (var sep = new Pen(border, 1f)) g.DrawLine(sep, rx, sy - 10, rx + rw, sy - 10);
                g.DrawString(loc.SizeSection, secFont, mutedB, new RectangleF(rx, sy, rw, 18));
                var sizeBarR = new RectangleF(rx, sy + 24, rw, 36);
                FillRound(g, sizeBarR, 11f, stagePane, border, 1f);
                float sw = (rw - 8) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    var sr = new RectangleF(sizeBarR.X + 4 + i * sw, sizeBarR.Y + 4, sw, 28);
                    bool sel = current.Size == i, hov = IsHover("size", i);
                    if (sel) FillRound(g, sr, 8f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 8f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(loc.Sizes[i], itemFont, sb, sr, fmtC);
                    if (recordZones) AddZone(sr, "size", i);
                }
            }
            else if (activeTab == 1)
            {
                // Tab 1: 12 Action Preview Buttons (2 cols x 6 rows)
                float ay = contentY, aw = (rw - 10) / 2f, ah = 44f;
                for (int i = 0; i < ActionKeys.Length; i++)
                {
                    int col = i % 2, row = i / 2;
                    var ar = new RectangleF(rx + col * (aw + 10), ay + row * (ah + 8), aw, ah);
                    bool hov = IsHover("action", i);
                    FillRound(g, ar, 12f, hov ? accentSoft : card, hov ? accent : border, hov ? 1.5f : 1.05f);
                    // Play triangle icon on left
                    Color pCol = hov ? accent : muted;
                    using (var pb = new SolidBrush(pCol))
                        g.FillPolygon(pb, new[] { new PointF(ar.X + 16, ar.Y + ah * .5f - 5), new PointF(ar.X + 16, ar.Y + ah * .5f + 5), new PointF(ar.X + 25, ar.Y + ah * .5f) });
                    using (var tb = new SolidBrush(hov ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                        g.DrawString(loc.StudioActions[i], itemFont, tb, new RectangleF(ar.X + 34, ar.Y, ar.Width - 40, ah), fmtL);
                    if (recordZones) AddZone(ar, "action", i);
                }
            }
            else
            {
                // Tab 2: Volume + Yarn Toggle + 5 Languages + Hotkey Hint
                // Volume card
                var volCard = new RectangleF(rx, contentY, rw, 84);
                FillRound(g, volCard, 13f, card, border, 1.05f);
                g.DrawString(loc.VolumeSection, secFont, mutedB, new RectangleF(volCard.X + 14, volCard.Y + 10, 160, 18));
                string volText = VolLevels[current.VolumeIndex] == 0 ? loc.Mute : VolLevels[current.VolumeIndex] + "%";
                using (var fmtR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                    g.DrawString(volText, itemFont, inkB, new RectangleF(volCard.Right - 94, volCard.Y + 10, 80, 18), fmtR);

                float vw = (rw - 28 - 24) / 5f;
                for (int i = 0; i < 5; i++)
                {
                    var vr = new RectangleF(volCard.X + 14 + i * (vw + 6), volCard.Y + 38, vw, 32);
                    bool sel = current.VolumeIndex == i, hov = IsHover("vol", i);
                    FillRound(g, vr, 9f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    string lbl = i == 0 ? loc.Mute : VolLevels[i] + "%";
                    using (var vb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(lbl, noteFont, vb, vr, fmtC);
                    if (recordZones) AddZone(vr, "vol", i);
                }

                // Yarn toggle card
                var yarnCard = new RectangleF(rx, volCard.Bottom + 12, rw, 52);
                bool yHov = IsHover("yarn", 0);
                FillRound(g, yarnCard, 13f, yHov ? cardHover : card, yHov ? accent : border, 1.05f);
                using (var yp = new Pen(Color.FromArgb(236, 92, 138), 1.8f) { StartCap = LineCap.Round })
                {
                    float yx = yarnCard.X + 24, yy = yarnCard.Y + 26;
                    g.DrawEllipse(yp, yx - 7, yy - 7, 14, 14);
                    g.DrawArc(yp, yx - 5.5f, yy - 4, 11, 7, 15, 150);
                    g.DrawBezier(yp, yx + 5, yy + 5, yx + 9, yy + 8, yx + 10, yy + 2, yx + 13, yy + 5);
                }
                g.DrawString(loc.YarnLabel, itemFont, inkB, new RectangleF(yarnCard.X + 46, yarnCard.Y, rw - 110, yarnCard.Height), fmtL);
                var togR = new RectangleF(yarnCard.Right - 56, yarnCard.Y + 14, 42, 24);
                FillRound(g, togR, 12f, current.Yarn ? accent : border, Color.Transparent, 0);
                float knobX = current.Yarn ? togR.Right - 21 : togR.X + 3;
                using (var kb = new SolidBrush(Color.White))
                    g.FillEllipse(kb, knobX, togR.Y + 3, 18, 18);
                if (recordZones) AddZone(yarnCard, "yarn", 0);

                // Language card
                var langCard = new RectangleF(rx, yarnCard.Bottom + 12, rw, 98);
                FillRound(g, langCard, 13f, card, border, 1.05f);
                g.DrawString(loc.LanguageSection, secFont, mutedB, new RectangleF(langCard.X + 14, langCard.Y + 10, 200, 18));
                float lw = (rw - 28 - 12) / 3f;
                for (int i = 0; i < Locale.Count; i++)
                {
                    int col = i % 3, row = i / 3;
                    var lr = new RectangleF(langCard.X + 14 + col * (lw + 6), langCard.Y + 34 + row * 30, lw, 25);
                    bool sel = current.Lang == i, hov = IsHover("lang", i);
                    FillRound(g, lr, 8f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    using (var lb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(Locale.NativeNames[i], noteFont, lb, lr, fmtC);
                    if (recordZones) AddZone(lr, "lang", i);
                }

                // Hotkey tip note
                var tipR = new RectangleF(rx, langCard.Bottom + 12, rw, 44);
                FillRound(g, tipR, 11f, stagePane, border, 1f);
                g.DrawString(loc.HotkeyHint, noteFont, mutedB, new RectangleF(tipR.X + 12, tipR.Y + 6, tipR.Width - 24, tipR.Height - 10));
            }
        }

        // Subtle outer hairline border for Win10 / fallback crispness
        using (var outP = new Pen(border, 1f))
            g.DrawRectangle(outP, 0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.ScaleTransform(dpi, dpi);
        RenderTo(e.Graphics, dark, true);
    }

    bool FindZone(Point clientPt, out string tag, out int idx)
    {
        float lx = clientPt.X / dpi, ly = clientPt.Y / dpi;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            if (zones[i].Rect.Contains(lx, ly))
            {
                tag = zones[i].Tag;
                idx = zones[i].Index;
                return true;
            }
        }
        tag = ""; idx = -1;
        return false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
        if (tag == "stage")
        {
            float lx = e.X / dpi, ly = e.Y / dpi;
            stagePointer = new PointF(Math.Max(30, Math.Min(210, (lx - 18) * 1.1f)), Math.Max(40, Math.Min(210, (ly - (TitleH + 36)) * 1.1f)));
        }
        if (tag != hoverTag || idx != hoverIndex)
        {
            hoverTag = tag; hoverIndex = idx;
            Cursor = tag != "" && tag != "stage" ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverTag != "") { hoverTag = ""; hoverIndex = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
        if (tag == "" && e.Y / dpi <= TitleH)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0); // WM_NCLBUTTONDOWN HTCAPTION drag
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        if (!FindZone(e.Location, out tag, out idx)) return;

        Locale loc = Locale.Get(current.Lang);
        if (tag == "hide") { HidePanel(); return; }
        if (tag == "pause") { if (PauseToggled != null) PauseToggled(); return; }
        if (tag == "quit") { HidePanel(); if (QuitRequested != null) QuitRequested(); return; }
        if (tag == "tab") { activeTab = idx; Invalidate(); return; }
        if (tag == "stage") { queuedPreviewPress = 1; currentActionLabel = loc.StudioActions[4]; return; }
        if (tag == "coat") { if (CoatPicked != null) CoatPicked(idx); currentActionLabel = ""; return; }
        if (tag == "randomCoat")
        {
            int next = (current.Coat + 1 + new Random(Environment.TickCount).Next(6)) % 7;
            if (CoatPicked != null) CoatPicked(next);
            currentActionLabel = "";
            return;
        }
        if (tag == "size") { if (SizePicked != null) SizePicked(idx); return; }
        if (tag == "vol") { if (VolumePicked != null) VolumePicked(idx); return; }
        if (tag == "yarn") { if (YarnToggled != null) YarnToggled(); return; }
        if (tag == "lang") { if (LangPicked != null) LangPicked(idx); return; }
        if (tag == "quick" || tag == "action")
        {
            string key = ActionKeys[idx];
            currentActionLabel = loc.StudioActions[idx];
            if (key == "swats3") queuedPreviewPress = 3;
            else queuedPreviewDemo = key;
            if (ActionPicked != null) ActionPicked(key);
            Invalidate();
        }
    }

    // Headless render helper for automated verification and visual inspection.
    public Bitmap Snapshot(State s, int tab, bool darkMode)
    {
        current = s;
        activeTab = tab;
        hoverTag = ""; hoverIndex = -1;
        if (previewCat == null) previewCat = new Cat(2);
        stageReset = true;
        StepPreview(1.0, .016);
        float sc = Math.Max(1f, s.Dpi);
        var bmp = new Bitmap((int)Math.Ceiling(LogicalW * sc), (int)Math.Ceiling(LogicalH * sc), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.ScaleTransform(sc, sc);
            RenderTo(g, darkMode, false);
        }
        return bmp;
    }
}
