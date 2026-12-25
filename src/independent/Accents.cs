using System;
using System.Drawing;
using System.Drawing.Drawing2D;

sealed partial class Cat
{
    static void Shadow(Graphics g, Motion m)
    {
        float width = (float)(16 + 11 * Math.Abs(S(m.yaw)));
        var state = g.Save();
        g.TranslateTransform(0, -1);
        for (int i = 0; i < 8; i++)
        {
            float rx = width + i * 1.3f, ry = 5 + i * .75f;
            using (var ink = new SolidBrush(Color.FromArgb(3, 37, 34, 32)))
                g.FillEllipse(ink, -rx, -ry, rx * 2, ry * 2);
        }
        g.Restore(state);
    }
    static void Letter(Graphics g, Pen p, float x, float y, float size)
    {
        g.DrawLines(p, new[] { new PointF(x, y), new PointF(x + size, y), new PointF(x, y + size), new PointF(x + size, y + size) });
    }
    void Accents(Graphics g, Motion m)
    {
        using (var pen = new Pen(Color.FromArgb(52, 51, 55), 1.9f))
        using (var white = new Pen(Color.White, 4))
        {
            pen.StartCap = pen.EndCap = white.StartCap = white.EndCap = LineCap.Round;
            pen.LineJoin = white.LineJoin = LineJoin.Round;
            if (m.burst > 0)
            {
                float x = Contact.x, y = Contact.y + 4;
                float radius = (float)(14 - 6 * m.burst) + (m.paw == 3 ? 5 : 0);
                for (int n = -2; n <= 2; n++)
                {
                    double a = n * .65 + m.yaw * .72;
                    float dx = (float)S(a), dy = (float)C(a) * .68f;
                    float r = radius + (float)m.burst * (n % 2 == 0 ? 8 : 5);
                    g.DrawLine(white, x + dx * radius, y + dy * radius, x + dx * r, y + dy * r);
                    g.DrawLine(pen, x + dx * radius, y + dy * radius, x + dx * r, y + dy * r);
                }
            }
            if (m.sleeping && m.nap > .85)
            {
                for (int n = 0; n < 3; n++)
                {
                    double phase = (m.time * .68 + n / 3.0) % 1;
                    float x = head.x + 15 + (float)(phase * 11 + 2 * S(6 * phase)), y = head.y - 24 - (float)phase * 30;
                    float size = (float)(5 + phase * 5);
                    int alpha = (int)(230 * S(Math.PI * phase));
                    white.Color = Color.FromArgb(alpha, 255, 255, 255);
                    pen.Color = Color.FromArgb(alpha, 68, 68, 79);
                    Letter(g, white, x, y, size);
                    Letter(g, pen, x, y, size);
                }
            }
            if (m.loading || m.dazed > .04)
            {
                bool stars = m.dazed > .04;
                int n = stars ? 5 : 9;
                for (int i = 0; i < n; i++)
                {
                    double angle = m.time * 6 + i * 2 * Math.PI / n;
                    float x = head.x + (float)C(angle) * (stars ? 18 : 7);
                    float y = head.y - (stars ? 36 : 14) + (float)S(angle) * 6;
                    if (stars)
                    {
                        var path = new PointF[10];
                        for (int j = 0; j < 10; j++)
                        {
                            double a = j * Math.PI / 5 + angle, r = (j % 2 == 0 ? 4.8 : 2.1);
                            path[j] = new PointF(x + (float)(r * C(a)), y + (float)(r * S(a)));
                        }
                        g.DrawPolygon(white, path);
                        g.FillPolygon(Brushes.Goldenrod, path);
                    }
                    else
                    {
                        using (var b = new SolidBrush(Color.FromArgb(50 + 24 * i, coat == 2 ? Color.DimGray : Color.White)))
                            g.FillEllipse(b, x - 1.75f, y - 1.75f, 3.5f, 3.5f);
                    }
                }
            }
            if (m.joy > .12)
            {
                var save = g.Save();
                g.TranslateTransform(head.x + 21, head.y - 36 + (float)S(m.time * 7) * 4);
                using (var heart = new GraphicsPath())
                {
                    heart.AddBezier(0, 6, -15, -3, -5, -10, 0, -5);
                    heart.AddBezier(0, -5, 5, -10, 15, -3, 0, 6);
                    g.DrawPath(white, heart);
                    g.FillPath(Brushes.Goldenrod, heart);
                }
                g.Restore(save);
            }
            if (m.voice > .16)
            {
                float x = Math.Max(-48, Math.Min(48, head.x + 18)), y = Math.Max(-101, head.y - 48);
                var save = g.Save();
                g.TranslateTransform(x, y);
                g.RotateTransform(-7);
                g.FillEllipse(Brushes.White, -31, -11, 62, 22);
                g.FillEllipse(Brushes.White, -11, 10, 6, 5);
                g.FillEllipse(Brushes.White, -14, 16, 3.5f, 3.5f);
                pen.Color = Color.FromArgb(24, 24, 26);
                g.DrawLines(pen, new[] { new Point(-23, 4), new Point(-23, -4), new Point(-19, 1), new Point(-16, -4), new Point(-15, 4) });
                g.DrawLines(pen, new[] { new Point(-6, 4), new Point(-11, 4), new Point(-11, -4), new Point(-6, -4) });
                g.DrawLine(pen, -11, 0, -7, 0);
                g.DrawEllipse(pen, -3, -4, 7, 8);
                g.DrawLines(pen, new[] { new Point(7, -4), new Point(9, 4), new Point(12, 0), new Point(15, 4), new Point(17, -4) });
                g.DrawLine(pen, 22, -4, 22, 1);
                g.FillEllipse(Brushes.Black, 21, 3, 2, 2);
                g.Restore(save);
            }
        }
    }
}
