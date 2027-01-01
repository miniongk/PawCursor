using System;
using System.IO;
using SkiaSharp;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace System.Drawing.Drawing2D
{
    internal sealed class PathGradientBrush : Brush
    {
        readonly float rx,ry;
        Color center,edge;
        PointF point;
        bool changed=true,bell;
        internal PointF CenterPoint{set{point=value;changed=true;}}
        internal Color CenterColor{set{if(center!=value){center=value;changed=true;}}}
        internal Color[] SurroundColors{set{edge=value[0];changed=true;}}
        internal PathGradientBrush(GraphicsPath path){
            var box=path.Path.Bounds;
            point=new(box.MidX,box.MidY);
            rx=Math.Max(.001f,box.Width*.5f);ry=Math.Max(.001f,box.Height*.5f);
        }
        internal void SetSigmaBellShape(float focus){bell=focus>0;changed=true;}
        internal override SKPaint Paint{
            get{
                if(!changed)return paint;
                var a=Graphics.Ink(center);var b=Graphics.Ink(edge);
                if(b.Alpha==0)b=a.WithAlpha(0);
                SKColor[] colors=bell?[a,a.WithAlpha((byte)(.85*a.Alpha)),a.WithAlpha((byte)(.45*a.Alpha)),a.WithAlpha((byte)(.12*a.Alpha)),b]:[a,b];
                using var shader=SKShader.CreateRadialGradient(SKPoint.Empty,1,colors,null,SKShaderTileMode.Clamp);
                using var scaled=shader.WithLocalMatrix(new SKMatrix(rx,0,point.X,0,ry,point.Y,0,0,1));
                paint.Shader=scaled;changed=false;return paint;
            }
        }
    }
    internal enum MatrixOrder { Prepend,Append }
    internal enum CompositingMode { SourceOver,SourceCopy }
    internal enum FillMode { Alternate,Winding }
    internal sealed partial class Matrix
    {
        internal bool IsInvertible=>Value.TryInvert(out _);
        internal bool IsIdentity=>Value.IsIdentity;
        internal Matrix Clone()=>new(Value);
        internal void Invert(){
            if(!Value.TryInvert(out var inverse))throw new ArgumentException("Degenerate transform");
            Value=inverse;
        }
        internal float[] Elements=>[Value.ScaleX,Value.SkewY,Value.SkewX,Value.ScaleY,Value.TransX,Value.TransY];
        internal void Translate(float x,float y,MatrixOrder order=MatrixOrder.Prepend){
            var delta=SKMatrix.CreateTranslation(x,y);
            Value=order==MatrixOrder.Append?SKMatrix.Concat(delta,Value):SKMatrix.Concat(Value,delta);
        }
    }
    internal sealed partial class GraphicsPath
    {
        internal GraphicsPath(){}
        internal GraphicsPath(FillMode mode){FillMode=mode;}
        internal FillMode FillMode{set=>Path.FillType=value==FillMode.Winding?SKPathFillType.Winding:SKPathFillType.EvenOdd;}
        internal int PointCount=>Path.PointCount;
        internal void AddLines(PointF[] points){
            if(points.Length==0)return;
            int i=0;
            if(Start()){Path.MoveTo(points[0].X,points[0].Y);i++;}
            for(;i<points.Length;i++)Path.LineTo(points[i].X,points[i].Y);
        }
        internal void AddEllipse(float x,float y,float w,float h)=>Path.AddOval(SKRect.Create(x,y,w,h));
        internal void Reset(){Path.Reset();disconnected=false;Path.FillType=SKPathFillType.EvenOdd;}
        internal void AddPolygon(PointF[] points)=>Path.AddPoly(Array.ConvertAll(points,p=>new SKPoint(p.X,p.Y)),true);
        internal void AddLine(PointF a,PointF b)=>AddLine(a.X,a.Y,b.X,b.Y);
        internal void AddBezier(PointF a,PointF b,PointF c,PointF d)=>AddBezier(a.X,a.Y,b.X,b.Y,c.X,c.Y,d.X,d.Y);
    }
}
namespace System.Drawing.Imaging
{
    internal enum ImageFormat {Png}
}
namespace System.Drawing
{
    internal static class Image{internal static Bitmap FromStream(Stream data)=>new(data);}
    internal sealed partial class Bitmap
    {
        internal Size Size=>new(Width,Height);
        internal void Save(Stream stream,ImageFormat type){
            using var image=BorrowImage();
            using var data=image.Encode(SKEncodedImageFormat.Png,100)??throw new IOException("PNG encoding failed");
            GC.KeepAlive(this);
            data.SaveTo(stream);
        }
    }
    internal sealed partial class Pen
    {
        internal Color Color {set=>Paint.Color=Graphics.Ink(value);}
        internal float[] DashPattern {
            set {
                using var dash=SKPathEffect.CreateDash(Array.ConvertAll(value,v=>v*Paint.StrokeWidth),0);
                Paint.PathEffect=dash;
            }
        }
    }
    internal sealed partial class Graphics
    {
        internal float PageScale=>1;
        internal GraphicsUnit PageUnit=>GraphicsUnit.Pixel;
        internal Matrix Transform{get=>new(Canvas.TotalMatrix);set=>Canvas.SetMatrix(value.Value);}
        internal CompositingMode CompositingMode{
            get=>imagePaint.BlendMode==SKBlendMode.Src?CompositingMode.SourceCopy:CompositingMode.SourceOver;
            set=>imagePaint.BlendMode=value==CompositingMode.SourceCopy?SKBlendMode.Src:SKBlendMode.SrcOver;
        }
        internal RectangleF VisibleClipBounds{get{
            var a=Canvas.LocalClipBounds;return RectangleF.FromLTRB(a.Left,a.Top,a.Right,a.Bottom);
        }}
        internal void DrawImage(Bitmap b,Rectangle rect,int x,int y,int w,int h,GraphicsUnit unit)=>Image(b,rect,new RectangleF(x,y,w,h),255);
        internal void FillRectangle(Brush b,float x,float y,float w,float h)=>Canvas.DrawRect(x,y,w,h,b.Paint);
        internal void FillRectangle(Brush b,RectangleF r)=>Canvas.DrawRect(Rect(r),b.Paint);
        internal void DrawRectangle(Pen p,float x,float y,float w,float h)=>Canvas.DrawRect(x,y,w,h,p.Paint);
        internal void DrawImage(Bitmap bitmap,float x,float y,float w,float h)=>DrawImage(bitmap,new RectangleF(x,y,w,h));
        internal void SetClip(RectangleF r,CombineMode mode=CombineMode.Intersect)=>Canvas.ClipRect(Rect(r),mode==CombineMode.Exclude?SKClipOperation.Difference:SKClipOperation.Intersect,true);
    }
}
