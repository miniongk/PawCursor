using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

class Cat
{
    readonly Graphics g;
    readonly int coat;
    readonly bool ginger;
    readonly Color border;
    float speak;
    readonly Color fur, stripe, deep, eye, nose;
    static readonly Color white = Color.White, ink = Color.FromArgb(25, 21, 31);
    public Cat(Graphics target, int id)
    {
        g = target;
        coat = id;
        ginger = id == 1 || id >= 4;
        fur = C(new[] { 0x18161F, 0xF89939, 0xFFFDFC, 0xFFF1D3, 0xB9C7D4, 0xAF8050 }[id]);
        stripe = C(new[] { 0x34303D, 0xB94D1D, 0x91939B, 0x252434, 0x424955, 0x4A3026 }[id]);
        deep = C(new[] { 0x282531, 0xD66C23, 0xE4E1E3, 0xE9CE9F, 0x8896AD, 0x886144 }[id]);
        eye = C(new[] { 0xFFCD41, 0x56301F, 0x42B5AF, 0xF6BC44, 0xAECE70, 0xC0CE6C }[id]);
        nose = C(id == 0 ? 0xFF9B9F : id == 1 ? 0x743320 : 0xB85560);
        border = id == 2 ? C(0x777582) : id == 3 ? C(0x845940) : white;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }
    static Color C(int n)
    {
        return Color.FromArgb(255, Color.FromArgb(n));
    }
    void Dot(Color c, float x, float y, float rx, float ry)
    {
        using (var b = new SolidBrush(c))
            g.FillEllipse(b, x - rx, y - ry, 2 * rx, 2 * ry);
    }
    void Stroke(Color c, float w, params float[] coords)
    {
        using (var p = new GraphicsPath())
        {
            if (coords.Length == 8)
                p.AddBezier(coords[0], coords[1], coords[2], coords[3], coords[4], coords[5], coords[6], coords[7]);
            else
            for (int i = 2; i < coords.Length; i += 2)
                p.AddLine(coords[i - 2], coords[i - 1], coords[i], coords[i + 1]);
            Outline(p, c, w);
        }
    }
    void Outline(GraphicsPath p, Color c, float w)
    {
        using (var pen = new Pen(c, w))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawPath(pen, p);
        }
    }
    void Fill(GraphicsPath p, Color c)
    {
        using (var b = new SolidBrush(c))
            g.FillPath(b, p);
    }
    static float Sin(double d)
    {
        return (float)Math.Sin(d);
    }
    public static float PawAmount(double age, bool down)
    {
        // At pi, floating-point sine is still positive. Stop the animation explicitly.
        if (age < 0 || age >= .29)
            return down ? .7f : 0f;
        return Math.Max(down ? .7f : 0f, Sin(Math.PI * age / .29));
    }
    public static float Blink(double t)
    {
        double d = t % 3.2;
        return (float)Math.Max(0, 1 - Math.Abs(d - 1.66) / .115);
    }
    void Head(bool pointer, float blink, float gaze, float outline, bool asleep)
    {
        using (var h = new GraphicsPath())
        {
            if (pointer)
            {
                h.AddBezier(3, 3, 4, 2, 17, 11, 23, 17);
                h.AddBezier(23, 17, 27, 16, 31, 16, 34, 17);
                h.AddBezier(34, 17, 38, 13, 46, 5, 48, 7);
                h.AddBezier(48, 7, 50, 9, 49, 23, 50, 27);
            }
            else
            {
                h.AddBezier(3, 7, 5, 3, 15, 12, 20, 16);
                h.AddBezier(20, 16, 24, 15, 30, 15, 34, 16);
                h.AddBezier(34, 16, 38, 12, 47, 3, 49, 7);
                h.AddBezier(49, 7, 51, 11, 49, 22, 51, 27);
            }
            h.AddBezier(pointer ? 50 : 51, 27, 59, 48, 43, 55, 27, 55);
            h.AddBezier(27, 55, 12, 55, 2, 49, 2.5f, 36);
            h.AddBezier(2.5f, 36, 3, 25, .6f, 12, 3, pointer ? 3 : 7);
            h.CloseFigure();
            Outline(h, border, outline);
            Fill(h, fur);
            var mask = g.Save();
            g.SetClip(h);
            if (coat == 2)
            {
                using (var heart = new GraphicsPath())
                {
                    heart.AddBezier(26, 19, 22, 13.8f, 15, 18, 21, 23);
                    heart.AddLine(21, 23, 26, 27);
                    heart.AddLine(26, 27, 31, 23);
                    heart.AddBezier(31, 23, 37, 18, 30, 13.8f, 26, 19);
                    heart.CloseFigure();
                    Fill(heart, C(0x868A94));
                }
            }
            if (coat == 3)
            {
                Dot(stripe, 7, 16, 14, 18);
                Dot(stripe, 13, 25, 11, 12);
                Dot(C(0xF18D32), 42, 16, 13, 16);
                Dot(C(0xF18D32), 44, 27, 9, 12);
            }
            g.Restore(mask);
        }
        if (ginger)
        {
            Stroke(stripe, 3, 21, 19, 22, 22);
            Stroke(stripe, 3.7f, 27, 18, 27, 24);
            Stroke(stripe, 3, 33, 19, 32, 22);
            Stroke(stripe, 2.7f, 5, 39, 10, 40);
            Stroke(stripe, 2.7f, 49, 39, 44, 40);
            Dot(C(coat == 4 ? 0xEAF0F3 : 0xFFDBAD), 26, 44, 10, 6);
        }
        Stroke(ginger ? C(0xF26556) : C(0xBE7489), 2.4f, 8, 20, 7.5f, pointer ? 12 : 14, 13, 19);
        Stroke(ginger ? C(0xF26556) : C(0xBE7489), 2.4f, 40, 19, 45, 14, 44, 20);
        for (int i = 0; i < 2; i++)
        {
            float x = (i == 0 ? 16.5f : 36) + gaze * 2.5f;
            if (blink > .8f || asleep)
            {
                float y = asleep ? 38 : 31;
                Stroke(eye, 2.6f, x - 5, 34, x - 2, y, x + 2, y, x + 5, 34);
            }
            else
            {
                float k = 1 - blink;
                Dot(eye, x, 34, 6.35f, 7 * k);
                if (coat != 1)
                    Dot(ink, x + gaze * 1.15f, 34, 3.4f, 5 * k);
                Dot(white, x - 1.1f + gaze, 34 - 2.4f * k, 1.45f, 1.45f * k);
            }
        }
        float m = 26 + gaze * 3;
        if (speak > .08f)
        {
            Dot(C(0x70283D), m, 46, 4, 5 * speak);
            Dot(C(0xF36A81), m, 46 + 2 * speak, 2.6f, 2 * speak);
            Stroke(nose, 2.1f, m - 1.5f, 41, m, 42.2f, m + 1.5f, 41);
            return;
        }
        Stroke(nose, 2.1f, m - 1.5f, 41, m, 42.2f, m + 1.5f, 41);
        Stroke(coat != 0 ? C(0x6D4041) : C(0xE4D6C8), 1.5f, m - 4, 44, m - 2, 46, m, 44, m, 43);
        Stroke(coat != 0 ? C(0x6D4041) : C(0xE4D6C8), 1.5f, m, 43, m, 44, m + 2, 46, m + 4, 44);
    }
    public void Body(double t, float phase, float run, float nap, float left, float right, float roll, float love, float sit, float voice, float stretch, bool loading, bool dizzy)
    {
        speak = voice;
        float swing = Sin(phase) * run, lift = Math.Abs(swing) * 7, breath = Sin(t * 3.6);
        float y = 82 - 3 * sit - lift + nap * 8 + breath * 1.3f, wag = Sin(t * 4) * 11;
        float headY = 53 - 12 * sit - lift + 6 * stretch + nap * 34 + run * 10 + breath * 1.6f;
        float headX = 44 - run * 10 + nap * 3 + 9 * sit - 6 * stretch;
        Dot(Color.FromArgb(37, 30, 16, 10), 67, 106, 42 - run * 6, 5);
        var saved = g.Save();
        if (roll > 0)
        {
            g.TranslateTransform(67, 70 - 10 * Sin(roll * Math.PI));
            g.RotateTransform(360 * roll);
            g.TranslateTransform(-67, -70);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            bool edge = pass == 0;
            Color f = edge ? border : fur, d = edge ? border : deep;
            float w = edge ? 6 : 0;
            float endY = 65 + wag * (1 - sit) - 15 * run + 25 * nap + 32 * sit;
            Stroke(f, 10 + w, 81, y + 3, 104, 115 - lift, 135, 87 + wag, 120, endY);
            if (!edge)
                Dot(coat == 2 ? fur : coat >= 3 ? stripe : ginger ? C(0xFFF0C3) : C(0xFFCA48), 120, endY, 5, 5);
            if (!edge && coat >= 3)
                Stroke(stripe, 10, 120, endY, 122, endY + 5);
            Stroke(d, 13 + w, 78, y, 83 - 17 * swing, 100 - lift);
            Stroke(d, 13 + w, 53, y, 58 + 17 * swing, 99 - lift);
            Dot(f, 73, y, 26 + run * 7 + w / 2, 22 - nap * 6 + w / 2);
            Stroke(f, 36 + w, 51, y - 12 + nap * 12 - 14 * sit, 75, y + 1);
            Dot(f, 87, y + 6, 15 + w / 2, 16 - nap * 4 + w / 2);
            // A marking belongs to the torso. Limit its paint to the visible
            // body shapes, then draw the near legs and face over it.
            var bodyMask = g.Save();
            if (!edge && (coat == 3 || ginger))
            {
                using (var body = new GraphicsPath(FillMode.Winding))
                {
                    float rx = 26 + run * 7, ry = 22 - nap * 6;
                    body.AddEllipse(73 - rx, y - ry, 2 * rx, 2 * ry);
                    body.AddEllipse(72, y + 6 - (16 - nap * 4), 30, 32 - nap * 8);
                    g.SetClip(body, CombineMode.Intersect);
                }
            }
            if (!edge && coat == 3)
            {
                Dot(stripe, 86, y + 2, 13, 14);
                Dot(C(0xED8A3D), 68, y - 7, 12, 10);
                Dot(C(0xED8A3D), 77, y - 10, 8, 7);
                Dot(stripe, 93, y + 8, 7, 8);
            }
            if (!edge && ginger)
            {
                for (int k = 0; k < 3; k++)
                    Stroke(stripe, coat == 4 ? 5 : 3, 69 + k * 8, y - 17 + nap * 6 + k, 67 + k * 8, y - 10 + nap * 6 + k);
                if (coat == 4)
                {
                    Stroke(stripe, 4, 79, y + 9, 68, y - 8, 94, y - 11, 91, y + 4);
                    Dot(stripe, 83, y + 3, 4, 4);
                }
                if (coat == 5)
                    for (int k = 0; k < 3; k++)
                        Stroke(stripe, 2.8f, 75 + k * 7, y - 5, 71 + k * 7, y + 5);
            }
            g.Restore(bodyMask);
            Stroke(f, 14 + w, 86, y + 5, 91 + 16 * swing, 99 - 10 * Math.Max(0, -swing));
            if (!edge && nap < .2f)
                Stroke(C(0xEF5546), 5, 39 - run * 4, 71 - lift + run * 5, 49, 78 - lift, 63, 73 - lift, 67, 66 - lift + run * 3);
            if (!edge && nap < .2f)
                Dot(C(0xFFCA48), 55, 75 - lift, 4, 4);
            Stroke(f, 14 + w, 43, y - 3, 40 - 17 * swing - 17 * stretch, 99 - 10 * Math.Max(0, swing));
        }
        var face = g.Save();
        g.TranslateTransform(headX, headY);
        g.RotateTransform(-6 + nap * 15 - 6 * run + breath * 2);
        g.ScaleTransform(1.1f, 1.1f - .22f * nap);
        g.TranslateTransform(-27, -31);
        Head(false, Math.Max(nap, Blink(t)), -.58f, 4, nap > .7f);
        g.Restore(face);
        if (left > 0)
            Paw(left, 42, 12);
        if (right > 0)
            Paw(right, 62, 31);
        g.Restore(saved);
        if (loading || dizzy)
        {
            float cx = headX + 25, cy = Math.Max(10, headY - 32);
            for (int j = 0; j < 8; j++)
            {
                double a = t * 7 + j * Math.PI / 4;
                Dot(Color.FromArgb(55 + 28 * j, dizzy ? C(0xEF9841) : C(0x2689C7)),
                   cx + Sin(a) * 9, cy + Sin(a + 1.57) * 9, 2.9f, 2.9f);
            }
        }
        if (nap > .7f && !dizzy)
        {
            var zState = g.Save();
            using (var mat = g.Transform)
            if (mat.Elements[0] < 0)
            {
                g.TranslateTransform(85, 0);
                g.ScaleTransform(-1, 1);
            }
            for (int i = 0; i < 2; i++)
            {
                float xx = 33 + i * 12, yy = 48 - i * 14 + breath * 3;
                Stroke(white, 6, xx, yy, xx + 8, yy, xx + 1, yy + 8);
                Stroke(white, 6, xx + 1, yy + 8, xx + 9, yy + 8);
                Stroke(C(0x77738C), 2.8f, xx, yy, xx + 8, yy, xx + 1, yy + 8);
                Stroke(C(0x77738C), 2.8f, xx + 1, yy + 8, xx + 9, yy + 8);
            }
            g.Restore(zState);
        }
        if (love > 0)
        {
            var heart = g.Save();
            g.TranslateTransform(87, 14 + love * 17);
            using (var p = new GraphicsPath())
            {
                p.AddBezier(0, 8, -19, -3, -6, -13, 0, -5);
                p.AddBezier(0, -5, 6, -13, 19, -3, 0, 8);
                Outline(p, white, 4);
                Fill(p, C(0xF14B61));
            }
            g.Restore(heart);
        }
    }
    void Paw(float a, float x, float dest)
    {
        float tx = x + (dest - x) * a, ty = 99 - 14 * Sin(a * 3.14);
        Stroke(border, 19, x, 89, tx, ty);
        Stroke(deep, 14, x, 89, tx, ty);
        Dot(fur, tx, ty, 8, 8);
        Dot(C(0xFF9B9F), tx, ty + 1, 3.8f, 3);
        for (int j = -1; j <= 1; j++)
            Dot(C(0xFF9B9F), tx + j * 4, ty - 4 + Math.Abs(j), 1.35f, 1.35f);
    }
}
