using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// An orthographic camera. Screen X and Y come first, then depth towards the viewer.
struct V
{
    public float x, y, z;
    public V(double x, double y, double z)
    {
        this.x = (float)x;
        this.y = (float)y;
        this.z = (float)z;
    }
    public static V operator +(V a, V b)
    {
        return new V(a.x + b.x, a.y + b.y, a.z + b.z);
    }
    public static V operator -(V a, V b)
    {
        return new V(a.x - b.x, a.y - b.y, a.z - b.z);
    }
    public static V operator *(V a, double k)
    {
        return new V(a.x * k, a.y * k, a.z * k);
    }
    public static float Dot(V a, V b)
    {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }
    public static V Mix(V a, V b, double f)
    {
        return a + (b - a) * f;
    }
    public static V Curve(V a, V b, V c, double f)
    {
        return Mix(Mix(a, b, f), Mix(b, c, f), f);
    }
}

// Orthogonal local axes in camera space. The same axes are used for geometry and fur.
struct Basis
{
    public V right, up, forward;
    public Basis(double yaw, double pitch, double roll)
    {
        double elevation = .36;
        var side = new V(1, 0, 0);
        var lift = new V(0, -Math.Cos(elevation), Math.Sin(elevation));
        var near = new V(0, Math.Sin(elevation), Math.Cos(elevation));
        V r = side * Math.Cos(yaw) - near * Math.Sin(yaw);
        V f = side * Math.Sin(yaw) + near * Math.Cos(yaw);
        forward = f * Math.Cos(pitch) + lift * Math.Sin(pitch);
        V u = lift * Math.Cos(pitch) - f * Math.Sin(pitch);
        right = r * Math.Cos(roll) + u * Math.Sin(roll);
        up = u * Math.Cos(roll) - r * Math.Sin(roll);
    }
    public V At(double x, double y, double z)
    {
        return right * x + up * y + forward * z;
    }
    public V Local(V p)
    {
        return new V(V.Dot(p, right), V.Dot(p, up), V.Dot(p, forward));
    }
}

sealed partial class Cat : IDisposable
{
    const int Body = 1, Head = 2, Ear = 3, Leg = 4, Foot = 5, FirstTailSegment = 16;
    const int Width = 180, Height = 158, X0 = 90, Y0 = 114;
    readonly int w, h, samples;
    readonly float[] depth;
    readonly byte[] parts;
    readonly int[] pixels;
    readonly Bitmap surface;
    readonly int radius;
    readonly int[] rim;
    int xMin, xMax, yMin, yMax;
    public Cat(int density)
    {
        samples = density;
        w = Width * samples;
        h = Height * samples;
        depth = new float[w * h];
        parts = new byte[w * h];
        pixels = new int[w * h];
        surface = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        radius = (int)Math.Round(3.15 * density);
        rim = new int[radius + 1];
        for (int y = 0; y <= radius; y++)
            rim[y] = (int)Math.Round(Math.Sqrt(radius * radius - y * y));
    }
    public void Dispose()
    {
        surface.Dispose();
    }
    void Clear()
    {
        Array.Clear(parts, 0, parts.Length);
        Array.Clear(pixels, 0, pixels.Length);
        xMin = w;
        yMin = h;
        xMax = yMax = 0;
    }

    // Intersect camera rays with an oriented ellipsoid. Precompute the
    // quadratic coefficients once per joint and keep only the nearest sample.
    void Oval(V center, Basis axes, double a, double b, double c, int part)
    {
        V u = axes.right * (1 / a), v = axes.up * (1 / b), q = axes.forward * (1 / c);
        float xx = u.x * u.x + v.x * v.x + q.x * q.x;
        float yy = u.y * u.y + v.y * v.y + q.y * q.y;
        float zz = u.z * u.z + v.z * v.z + q.z * q.z;
        float xy = u.x * u.y + v.x * v.y + q.x * q.y;
        float xz = u.x * u.z + v.x * v.z + q.x * q.z;
        float yz = u.y * u.z + v.y * v.z + q.y * q.z;
        Span(center, (float)Math.Max(a, Math.Max(b, c)), part,
            xx - xz * xz / zz, yy - yz * yz / zz, 2 * (xy - xz * yz / zz), -xz / zz, -yz / zz, 1 / zz);
    }
    void Ball(V center, float size, int part)
    {
        float k = size * size;
        Span(center, size, part, 1 / k, 1 / k, 0, 0, 0, k);
    }
    void Span(V center, float r, int part, float xx, float yy, float xy, float zx, float zy, float zz)
    {
        float cx = (center.x + X0) * samples - .5f, cy = (center.y + Y0) * samples - .5f;
        int x0 = Math.Max(radius + 1, (int)(cx - r * samples)), x1 = Math.Min(w - radius - 2, (int)(cx + r * samples));
        int y0 = Math.Max(radius + 1, (int)(cy - r * samples)), y1 = Math.Min(h - radius - 2, (int)(cy + r * samples));
        xMin = Math.Min(xMin, x0);
        xMax = Math.Max(xMax, x1);
        yMin = Math.Min(yMin, y0);
        yMax = Math.Max(yMax, y1);
        float k = 1f / samples;
        for (int y = y0; y <= y1; y++)
        {
            float dy = (y - cy) * k;
            float line = 1 - yy * dy * dy;
            float skew = dy * xy;
            float z0 = center.z + dy * zy;
            int i = y * w + x0;
            for (int x = x0; x <= x1; x++, i++)
            {
                float dx = (x - cx) * k, inside = line - dx * (xx * dx + skew);
                if (inside <= 0)
                    continue;
                float z = z0 + dx * zx + (float)Math.Sqrt(inside * zz);
                if (parts[i] != 0 && z <= depth[i])
                    continue;
                parts[i] = (byte)part;
                depth[i] = z;
            }
        }
    }
    // Grow the union of all parts once, so the white keyline never cuts
    // across a shoulder, the base of the tail, or a moving front paw.
    void Outline(int color)
    {
        for (int y = yMin; y <= yMax; y++)
        {
            int row = y * w;
            for (int x = xMin; x <= xMax;)
            {
                if (parts[row + x] == 0)
                {
                    x++;
                    continue;
                }
                int lo = x;
                while (x <= xMax && parts[row + x] != 0)
                    x++;
                for (int j = -radius; j <= radius; j++)
                {
                    int d = rim[Math.Abs(j)], offset = row + j * w;
                    for (int i = offset + lo - d; i < offset + x + d; i++)
                        pixels[i] = color;
                }
            }
        }
    }
    void Paint(Graphics g)
    {
        Outline(border);
        for (int y = yMin; y <= yMax; y++)
        {
            float v = (y + .5f) / samples - Y0;
            for (int x = xMin, i = y * w + xMin; x <= xMax; x++, i++)
            {
                int id = parts[i];
                if (id == 0)
                    continue;
                V p = new V((x + .5f) / samples - X0, v, depth[i]);
                int color = Pigment(p, id);
                if (id == Head || id == Foot || id == Leg)
                {
                    int gap = samples - 1;
                    if (Crease(i, i + gap) || Crease(i, i - gap) || Crease(i, i + w * gap) || Crease(i, i - w * gap))
                        color = seam;
                }
                pixels[i] = color;
            }
        }
        var rect = new Rectangle(0, 0, w, h);
        var bits = surface.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
        }
        finally { surface.UnlockBits(bits); }
        g.DrawImage(surface, new RectangleF(-X0, -Y0, Width, Height), rect, GraphicsUnit.Pixel);
    }
    bool Crease(int a, int b)
    {
        return parts[b] != 0 && parts[b] != parts[a] && parts[b] != Ear && depth[a] > depth[b] + 4;
    }
}
