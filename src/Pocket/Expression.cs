using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Pocket
{
    internal static partial class Art
    {
        // The supplied SVG uses one open stroke for the resting smile and closed
        // contours for the other mouths. Give them corresponding cubic segments,
        // so every in-between has one lip silhouette and no dissolving double line.
        static class Lip
        {
            sealed class Contour
            {
                readonly PointF[] points;
                int n;
                public Contour(double x,double y,int segments)
                {
                    points=new PointF[1+segments*3];
                    points[0]=new PointF((float)x,(float)y);
                }
                public Contour C(double a,double b,double c,double d,double x,double y)
                {
                    points[++n]=new PointF((float)a,(float)b);
                    points[++n]=new PointF((float)c,(float)d);
                    points[++n]=new PointF((float)x,(float)y);
                    return this;
                }
                public Contour Q(double x1,double y1,double x,double y)
                {
                    PointF p=points[n];
                    return C((p.X+2*x1)/3,(p.Y+2*y1)/3,(x+2*x1)/3,(y+2*y1)/3,x,y);
                }
                public PointF[] At(Contour original,Joint rest,Joint target,double t)
                {
                    var result=new PointF[points.Length];
                    for(int i=0;i<points.Length;i++)
                    {
                        PointF p=original==null ? new PointF(94,115.8f) : original.points[i];
                        PointF a=rest.Map(p.X,p.Y), b=target.Map(points[i].X,points[i].Y);
                        result[i]=Between(a,b,t);
                    }
                    return result;
                }
            }
            static PointF Between(PointF a,PointF b,double t)
            {
                return new PointF(a.X+(b.X-a.X)*(float)t,a.Y+(b.Y-a.Y)*(float)t);
            }

            // Original control points from #norm, #wow and #grin in Master.svg.
            // Split long curves at 1/2 or 1/3 without changing their geometry.
            static readonly Contour Smile=new Contour(75.7,113.5,7)
                .Q(78.4,119.6,84.6,116.6).Q(90.2,113.8,95.7,116.5).Q(101.9,119.3,104.4,113.3)
                .Q(104.4,113.3,104.4,113.3)
                .Q(101.9,119.3,95.7,116.5).Q(90.2,113.8,84.6,116.6).Q(78.4,119.6,75.7,113.5);
            static readonly Contour Wow=new Contour(72,109,7)
                .Q(79,115,85,111).Q(90.5,108,96,105)
                .C(102.5,102,108,103.25,111.75,107.25).C(115.5,111.25,117.5,118,117,126)
                .C(116,141,105,147,92,141).Q(84,137,82,127).Q(81,118,72,113);
            static readonly Contour Tongue=new Contour(86,126,4)
                .Q(86.1,114,95.3,119).C(98.2,112.8,112,110.9,113,123)
                .Q(113,139,100,139).Q(89,139,86,126);
            static readonly Contour Grin=new Contour(77,113,7)
                .Q(81,113.667,84.778,113.444).Q(88.556,113.222,92.111,112.111)
                .Q(95.667,111,99,109).C(109,104,112,117,106,121)
                .Q(99,123.333,93.444,123.222).Q(87.889,123.111,83.778,120.556)
                .Q(79.667,118,77,113);

            public static void Tween(Graphics g,Joint rest,Joint target,bool wow,double t)
            {
                using(var path=new GraphicsPath())
                using(var fill=new SolidBrush(wow?Ink:PenKit.C(0xfffef8)))
                {
                    path.AddBeziers((wow?Wow:Grin).At(Smile,rest,target,t));
                    path.CloseFigure();
                    g.FillPath(fill,path);
                    double inside=Ease(.055,.99,t);
                    if(inside>.015)
                    {
                        PointF start=rest.Map(94,115.8);
                        if(wow)
                        {
                            using(var pink=new SolidBrush(PenKit.C(0xf7808a)))
                            using(var shape=new GraphicsPath())
                            {
                                shape.AddBeziers(Tongue.At(null,rest,target,inside));
                                shape.CloseFigure();
                                var saved=g.Save();
                                g.SetClip(path,CombineMode.Intersect);
                                g.FillPath(pink,shape);
                                g.Restore(saved);
                            }
                        }
                        PointF from=wow ? target.Map(95.3,119) : target.Map(101,115);
                        PointF to=wow ? target.Map(96,124) : target.Map(108,115);
                        using(var line=new Pen(wow?PenKit.C(0xcd535a):Ink,(float)((wow?1.7:2)*inside))
                            { StartCap=LineCap.Round,EndCap=LineCap.Round })
                            g.DrawLine(line,Between(start,from,inside),Between(start,to,inside));
                    }
                    double weight=MathEx.Lerp(4.6,wow?0:3,t);
                    if(weight>.06)
                    using(var pen=new Pen(Ink,(float)weight){LineJoin=LineJoin.Round})
                        g.DrawPath(pen,path);
                }
            }
        }
    }
}
