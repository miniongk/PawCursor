using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Pocket
{
    internal static class PenKit
    {
        public static void Quality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        }
        public static double Sat(double x) { return Math.Max(0, Math.Min(1,x)); }
        public static double Lerp(double a, double b, double t) { return a+(b-a)*t; }
        public static Color C(int v) { return Color.FromArgb((v>>16)&255,(v>>8)&255,v&255); }
        public static Color Fade(Color color,double a) { return Color.FromArgb((int)Math.Round(Sat(a)*255),color); }
        public static Color Mix(Color a,Color b,double t)
        {
            t=Sat(t);
            return Color.FromArgb((int)Math.Round(Lerp(a.R,b.R,t)),(int)Math.Round(Lerp(a.G,b.G,t)),(int)Math.Round(Lerp(a.B,b.B,t)));
        }
        public static GraphicsPath Rounded(float x,float y,float w,float h,float radius)
        {
            var path=new GraphicsPath();
            float d=Math.Min(Math.Min(w,h),radius*2);
            if(d<=0) path.AddRectangle(new RectangleF(x,y,w,h));
            else
            {
                path.AddArc(x,y,d,d,180,90);
                path.AddArc(x+w-d,y,d,d,270,90);
                path.AddArc(x+w-d,y+h-d,d,d,0,90);
                path.AddArc(x,y+h-d,d,d,90,90);
                path.CloseFigure();
            }
            return path;
        }
        public static void Box(Graphics g,Color color,double x,double y,double w,double h,double radius)
        {
            if(w<=0 || h<=0 || color.A==0) return;
            using(var b=new SolidBrush(color))
            using(var p=Rounded((float)x,(float)y,(float)w,(float)h,(float)radius)) g.FillPath(b,p);
        }
        public static void Border(Graphics g,Color color,double x,double y,double w,double h,double radius,float weight)
        {
            using(var b=new Pen(color,weight))
            using(var p=Rounded((float)x,(float)y,(float)w,(float)h,(float)radius)) g.DrawPath(b,p);
        }
    }
}
