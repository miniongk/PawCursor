// A small compatibility surface for the shared scene renderer. No GDI+ or
// System.Drawing.Common is loaded. Points and rectangles use Drawing.Primitives.
using System;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing.Imaging
{
    internal enum PixelFormat { Format32bppPArgb }
    internal enum ImageLockMode { ReadOnly, WriteOnly, ReadWrite }
    internal readonly record struct BitmapData(nint Scan0, int Stride, ImageLockMode Access, int Width, int Height);
    internal sealed class ColorMatrix { public float Matrix33 = 1; }
    internal sealed class ImageAttributes : IDisposable
    {
        public byte Alpha { get; private set; } = 255;
        public void SetColorMatrix(ColorMatrix matrix) =>
            Alpha = (byte)Math.Clamp((int)Math.Round(255 * matrix.Matrix33), 0, 255);
        public void Dispose() { }
    }
}

namespace System.Drawing.Text { internal enum TextRenderingHint { AntiAliasGridFit } }

namespace System.Drawing.Drawing2D
{
    internal enum SmoothingMode { AntiAlias, None }
    internal enum PixelOffsetMode { HighQuality, None }
    internal enum InterpolationMode { HighQualityBicubic, Bilinear, NearestNeighbor, HighQualityBilinear }
    internal enum CombineMode { Intersect,Exclude,Replace }
    internal enum LineCap { Flat, Round }
    internal enum LineJoin { Round }
    internal enum FlushIntention { Sync }
    internal sealed partial class Matrix(float a,float b,float c,float d,float x,float y) : IDisposable
    {
        internal SKMatrix Value = new(a,c,x,b,d,y,0,0,1);
        internal Matrix(SKMatrix m):this(m.ScaleX,m.SkewY,m.SkewX,m.ScaleY,m.TransX,m.TransY){}
        public void Dispose() { }
    }
    internal sealed class ColorBlend
    {
        internal Color[] Colors {get;set;}
        internal float[] Positions {get;set;}
    }
    internal sealed class LinearGradientBrush : Brush
    {
        readonly SKPoint from,to;
        public LinearGradientBrush(RectangleF rect, Color start, Color end, float angle)
        {
            float radians=angle*MathF.PI/180;
            float x=rect.X+rect.Width*.5f,y=rect.Y+rect.Height*.5f;
            float dx=MathF.Cos(radians),dy=MathF.Sin(radians);
            float radius=.5f*(Math.Abs(dx)*rect.Width+Math.Abs(dy)*rect.Height);
            from=new(x-radius*dx,y-radius*dy);to=new(x+radius*dx,y+radius*dy);
            Set([Graphics.Ink(start),Graphics.Ink(end)],null);
        }
        internal LinearGradientBrush(PointF a,PointF b,Color start,Color end){
            from=new(a.X,a.Y);to=new(b.X,b.Y);
            Set([Graphics.Ink(start),Graphics.Ink(end)],null);
        }
        internal ColorBlend InterpolationColors{set=>Set(Array.ConvertAll(value.Colors,Graphics.Ink),value.Positions);}
        void Set(SKColor[] colors,float[] positions) {
            using var gradient=SKShader.CreateLinearGradient(from,to,colors,positions,SKShaderTileMode.Clamp);
            paint.Shader=gradient;
        }
    }
    internal sealed partial class GraphicsPath : IDisposable
    {
        internal readonly SKPath Path = new() { FillType = SKPathFillType.EvenOdd };
        bool disconnected;
        internal void StartFigure()=>disconnected=true;
        bool Start(){bool v=disconnected||Path.IsEmpty;disconnected=false;return v;}
        public void Dispose() => Path.Dispose();
        public void AddArc(float x, float y, float w, float h, float start, float sweep) =>
            Path.ArcTo(SKRect.Create(x, y, w, h), start, sweep, Start());
        public void AddRectangle(RectangleF r) => Path.AddRect(Graphics.Rect(r));
        public void AddEllipse(RectangleF r) => Path.AddOval(Graphics.Rect(r));
        public void AddLine(float x0, float y0, float x1, float y1)
        {
            if (Start()) Path.MoveTo(x0,y0);
            else if (Path.LastPoint != new SKPoint(x0,y0)) Path.LineTo(x0,y0);
            Path.LineTo(x1,y1);
        }
        public void AddBezier(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            if (Start()) Path.MoveTo(x0, y0);
            else if (Path.LastPoint != new SKPoint(x0, y0)) Path.LineTo(x0, y0);
            Path.CubicTo(x1, y1, x2, y2, x3, y3);
        }
        public void AddBeziers(PointF[] p)
        {
            Path.MoveTo(p[0].X, p[0].Y);
            for (int i = 1; i < p.Length; i += 3)
                Path.CubicTo(p[i].X, p[i].Y, p[i+1].X, p[i+1].Y, p[i+2].X, p[i+2].Y);
        }
        public void CloseFigure() => Path.Close();
    }
}

namespace System.Drawing
{
    internal enum GraphicsUnit { Pixel, Display }
    internal sealed partial class Bitmap : IDisposable
    {
        internal SKBitmap Native { get; private set; }
        bool shared;
        internal int Width => Native.Width;
        internal int Height => Native.Height;
        internal PixelFormat PixelFormat => PixelFormat.Format32bppPArgb;
        internal nint Pixels => Native.GetPixels();
        internal static SKImageInfo Info(int w, int h) =>
            new(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        public Bitmap(int width, int height, PixelFormat format = PixelFormat.Format32bppPArgb)
        {
            Native = new SKBitmap(Info(width, height));
            Native.Erase(SKColors.Transparent);
        }
        public Bitmap(Stream png)
        {
            // Decode to the final BGRA buffer. A separate decode, clear and
            // draw would briefly keep multiple copies of the full atlas.
            using var codec = SKCodec.Create(png) ?? throw new InvalidDataException("Invalid sprite");
            var size = codec.Info.Size;
            Native = SKBitmap.Decode(codec, Info(size.Width, size.Height))
                ?? throw new InvalidDataException("Invalid sprite");
            Native.SetImmutable();
            shared = true;
        }
        Bitmap(SKBitmap image) { Native = image; shared = true; }
        internal SKBitmap Writable()
        {
            if (!shared) return Native;
            var copy = Native.Copy() ?? throw new OutOfMemoryException();
            Native.Dispose();
            shared = false;
            return Native = copy;
        }
        // Only borrow pixels during a synchronous CPU draw or encode. A
        // snapshot made with FromBitmap would copy an entire mutable sheet.
        internal SKImage BorrowImage() => SKImage.FromPixels(Native.Info, Pixels, Native.RowBytes);
        public Bitmap Clone(Rectangle r, PixelFormat format)
        {
            if (shared && r == new Rectangle(0, 0, Width, Height))
            {
                // Full-size clones retain Skia's immutable pixel reference.
                // Cropped tiles below need their own tightly packed stride.
                var view = new SKBitmap();
                if (Native.ExtractSubset(view, SKRectI.Create(Width, Height))) return new Bitmap(view);
                view.Dispose();
            }
            var clone = new Bitmap(r.Width, r.Height);
            using var canvas = new SKCanvas(clone.Native);
            using var image = BorrowImage();
            canvas.DrawImage(image, -r.X, -r.Y);
            GC.KeepAlive(this);
            return clone;
        }
        public BitmapData LockBits(Rectangle r, ImageLockMode mode, PixelFormat format)
        {
            if (r.X < 0 || r.Y < 0 || r.Width < 0 || r.Height < 0 || r.Right > Width || r.Bottom > Height)
                throw new ArgumentOutOfRangeException(nameof(r));
            if (mode != ImageLockMode.ReadOnly) Writable();
            return new BitmapData(Pixels + checked(r.Y * Native.RowBytes + 4 * r.X), Native.RowBytes, mode, r.Width, r.Height);
        }
        public void UnlockBits(BitmapData d)
        {
            if (d.Access != ImageLockMode.ReadOnly) Native.NotifyPixelsChanged();
        }
        public Color GetPixel(int x, int y) => Color.FromArgb(unchecked((int)(uint)Native.GetPixel(x,y)));
        public void SetPixel(int x, int y, Color c) => Writable().SetPixel(x, y, Graphics.Ink(c));
        public void Dispose() => Native.Dispose();
    }

    internal static class Brushes
    {
        internal static readonly SolidBrush White = new(Color.White);
        internal static readonly SolidBrush FloralWhite = new(Color.FloralWhite);
    }
    internal abstract class Brush : IDisposable
    {
        protected readonly SKPaint paint=new(){IsAntialias=true};
        internal virtual SKPaint Paint=>paint;
        public void Dispose()=>paint.Dispose();
    }
    internal sealed class SolidBrush : Brush
    {
        public SolidBrush(Color c)=>Color=c;
        internal Color Color{set=>paint.Color=Graphics.Ink(value);}
    }
    internal sealed partial class Pen : IDisposable
    {
        internal readonly SKPaint Paint;
        public float Width { set => Paint.StrokeWidth = value; }
        public LineCap StartCap { set => Paint.StrokeCap = value == LineCap.Round ? SKStrokeCap.Round : SKStrokeCap.Butt; }
        public LineCap EndCap { set => StartCap = value; }
        public LineJoin LineJoin { set => Paint.StrokeJoin = SKStrokeJoin.Round; }
        public Pen(Color c, float width) => Paint = new SKPaint
        {
            IsAntialias = true, Color = Graphics.Ink(c), Style = SKPaintStyle.Stroke,
            StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round
        };
        public void Dispose() => Paint.Dispose();
    }

    internal sealed partial class Graphics : IDisposable
    {
        internal SKCanvas Canvas { get; }
        readonly SKPaint imagePaint = new() { IsAntialias = true };
        SKPath stroke;
        SKPath BeginStroke()
        {
            if (stroke==null) return stroke=new SKPath();
            stroke.Rewind();
            return stroke;
        }
        // Colour and alpha always refer to premultiplied, top-down BGRA.
        internal static SKColor Ink(Color c) => new(c.R, c.G, c.B, c.A);
        internal static SKRect Rect(RectangleF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);
        public static Graphics FromImage(Bitmap b) => new(b.Writable());
        internal Graphics(SKBitmap b) { Canvas = new SKCanvas(b); }
        public SmoothingMode SmoothingMode { set { } }
        public PixelOffsetMode PixelOffsetMode { set { } }
        public Text.TextRenderingHint TextRenderingHint { set { } }
        public InterpolationMode InterpolationMode { get; set; }
        readonly System.Collections.Generic.Stack<(int count, SKBlendMode blend, InterpolationMode sample)> saved=new();
        public int Save(){
            int count=Canvas.Save();
            saved.Push((count,imagePaint.BlendMode,InterpolationMode));
            return count;
        }
        public void Restore(int count){
            Canvas.RestoreToCount(count);
            while(saved.TryPeek(out var row)&&row.count>=count){
                imagePaint.BlendMode=row.blend;InterpolationMode=row.sample;saved.Pop();
            }
        }
        public void TranslateTransform(float x, float y) => Canvas.Translate(x, y);
        public void ScaleTransform(float x, float y) => Canvas.Scale(x, y);
        public void RotateTransform(float a) => Canvas.RotateDegrees(a);
        public void MultiplyTransform(Matrix m) => Canvas.Concat(m.Value);
        public void ResetTransform() => Canvas.ResetMatrix();
        public void SetClip(GraphicsPath p, CombineMode mode=CombineMode.Intersect) => Canvas.ClipPath(p.Path, mode==CombineMode.Exclude?SKClipOperation.Difference:SKClipOperation.Intersect, true);
        public void Clear(Color c) => Canvas.Clear(Ink(c));
        public void Flush(FlushIntention mode) => Canvas.Flush();
        public void Dispose() { stroke?.Dispose(); imagePaint.Dispose(); Canvas.Dispose(); }
        public void FillPath(Brush b, GraphicsPath p) => Canvas.DrawPath(p.Path, b.Paint);
        public void DrawPath(Pen pen, GraphicsPath p) => Canvas.DrawPath(p.Path, pen.Paint);
        public void FillEllipse(Brush b, float x, float y, float w, float h) =>
            Canvas.DrawOval(SKRect.Create(x, y, w, h), b.Paint);
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) =>
            Canvas.DrawOval(SKRect.Create(x, y, w, h), pen.Paint);
        public void FillEllipse(Brush brush, RectangleF r) => Canvas.DrawOval(Rect(r), brush.Paint);
        public void DrawEllipse(Pen pen, RectangleF r) => Canvas.DrawOval(Rect(r), pen.Paint);
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep) =>
            Canvas.DrawArc(SKRect.Create(x, y, w, h), start, sweep, false, pen.Paint);
        public void DrawLine(Pen pen, float x0, float y0, float x1, float y1) =>
            Canvas.DrawLine(x0, y0, x1, y1, pen.Paint);
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawBezier(Pen pen, PointF a, PointF b, PointF c, PointF d) =>
            DrawBezier(pen, a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y);
        public void DrawBezier(Pen pen, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            var p = BeginStroke();
            p.MoveTo(x0, y0);
            p.CubicTo(x1, y1, x2, y2, x3, y3);
            Canvas.DrawPath(p, pen.Paint);
        }
        void Lines(SKPaint paint, PointF[] pts, bool close)
        {
            var path = BeginStroke();
            path.MoveTo(pts[0].X, pts[0].Y);
            for (int i = 1; i < pts.Length; ++i) path.LineTo(pts[i].X, pts[i].Y);
            if (close) path.Close();
            Canvas.DrawPath(path, paint);
        }
        public void DrawLines(Pen p, PointF[] pts) => Lines(p.Paint, pts, false);
        public void DrawLines(Pen p, Point[] pts)
        {
            var path=BeginStroke();
            path.MoveTo(pts[0].X,pts[0].Y);
            for(int i=1;i<pts.Length;i++)path.LineTo(pts[i].X,pts[i].Y);
            Canvas.DrawPath(path,p.Paint);
        }
        public void DrawPolygon(Pen p, PointF[] pts) => Lines(p.Paint, pts, true);
        public void FillPolygon(Brush b, PointF[] pts) => Lines(b.Paint, pts, true);

        public void DrawImageUnscaled(Bitmap b, int x, int y)
        {
            imagePaint.Color=SKColors.White;
            using var image = b.BorrowImage();
            Canvas.DrawImage(image,x,y,imagePaint);
            GC.KeepAlive(b);
        }
        public void DrawImage(Bitmap b, RectangleF dest) =>
            DrawImage(b, dest, new RectangleF(0, 0, b.Width, b.Height), GraphicsUnit.Pixel);
        public void DrawImage(Bitmap b, RectangleF dest, RectangleF src, GraphicsUnit unit) =>
            Image(b, dest, src, 255);
        void Image(Bitmap b, RectangleF dest, RectangleF src, byte alpha)
        {
            imagePaint.Color = SKColors.White.WithAlpha(alpha);
            var options = InterpolationMode==InterpolationMode.NearestNeighbor?new SKSamplingOptions(SKFilterMode.Nearest):InterpolationMode is InterpolationMode.Bilinear or InterpolationMode.HighQualityBilinear
                ? new SKSamplingOptions(SKFilterMode.Linear)
                : new SKSamplingOptions(SKCubicResampler.Mitchell);
            // Draw synchronously from the existing buffer. Avoid a sprite copy per bone.
            using var image = b.BorrowImage();
            Canvas.DrawImage(image, Rect(src), Rect(dest), options, imagePaint);
            GC.KeepAlive(b);
        }
        public void DrawImage(Bitmap b, PointF[] pts, RectangleF src, GraphicsUnit units, ImageAttributes attr = null)
        {
            var a = pts[0]; var right = pts[1]; var down = pts[2];
            var m = new SKMatrix((right.X-a.X)/src.Width, (down.X-a.X)/src.Height, a.X,
                                 (right.Y-a.Y)/src.Width, (down.Y-a.Y)/src.Height, a.Y, 0, 0, 1);
            int count = Save();
            Canvas.Concat(m);
            Image(b, new RectangleF(0, 0, src.Width, src.Height), src, attr?.Alpha ?? 255);
            Restore(count);
        }
    }
}
