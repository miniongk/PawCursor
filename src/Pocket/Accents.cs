using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Pocket
{
    internal static partial class Art
    {
        static Bitmap shadow;
#if PAW_NATIVE_SCENE
        // The scene thread draws landing dust and sleep marks sequentially.
        // Keep only one stroke and dot for all actors, including the five balls.
        static Pen stroke;
        static SolidBrush dot;
        static GraphicsPath sparkPath,heartPath;
#endif
        static readonly Color Rose=PenKit.C(0xef5f79), Amber=PenKit.C(0xf5af30);
        static readonly Color Sky=PenKit.C(0x5996df), Plum=PenKit.C(0x63518a);
        static void ReleaseShadow()
        {
            if(shadow!=null) { shadow.Dispose(); shadow=null; }
#if PAW_NATIVE_SCENE
            stroke?.Dispose();stroke=null;
            dot?.Dispose();dot=null;
            sparkPath?.Dispose();sparkPath=null;
            heartPath?.Dispose();heartPath=null;
#endif
        }
        static void Shadow(Graphics g,double w,Frame f,double sx)
        {
            if(shadow==null)
            {
                shadow=new Bitmap(144,32,PixelFormat.Format32bppPArgb);
                for(int i=0;i<144;i++)
                for(int j=0;j<32;j++)
                {
                    double u=(i-71.5)/72,v=(j-15.5)/16;
                    double density=Math.Pow(Math.Max(0,1-u*u-v*v),2.52);
                    shadow.SetPixel(i,j,PenKit.Fade(PenKit.C(0x3c2736),.217*density));
                }
            }
            double weight=1-MathEx.Sat(f.Height/68);
            double rx=(.39+.19*weight)*Math.Min(79,w)*sx,ry=2.4+4.8*weight;
            g.DrawImage(shadow,new RectangleF((float)-rx,(float)(.85-ry),(float)(2*rx),(float)(2*ry)));
        }
        static void Stroke(Graphics g,Color c,double w,double x1,double y1,double x2,double y2)
        {
#if PAW_NATIVE_SCENE
            if(stroke==null)stroke=new Pen(c,(float)w) { StartCap=LineCap.Round, EndCap=LineCap.Round };
            else { stroke.Color=c;stroke.Width=(float)w; }
            g.DrawLine(stroke,(float)x1,(float)y1,(float)x2,(float)y2);
#else
            using(var p=new Pen(c,(float)w) { StartCap=LineCap.Round, EndCap=LineCap.Round })
                g.DrawLine(p,(float)x1,(float)y1,(float)x2,(float)y2);
#endif
        }
        static void Dot(Graphics g,Color c,double x,double y,double r)
        {
            if(r<=.05 || c.A==0) return;
#if PAW_NATIVE_SCENE
            if(dot==null)dot=new SolidBrush(c);else dot.Color=c;
            g.FillEllipse(dot,(float)(x-r),(float)(y-r),(float)(2*r),(float)(2*r));
#else
            using(var b=new SolidBrush(c)) g.FillEllipse(b,(float)(x-r),(float)(y-r),(float)(2*r),(float)(2*r));
#endif
        }
#if PAW_NATIVE_SCENE
        // Both silhouettes are immutable. Only their placement, scale and
        // pigment change while the particles live. Restore just the transform
        // since neither call alters clipping or any other Graphics state.
        static void StampAccent(Graphics g,GraphicsPath path,Color c,double x,double y,double scale,double angle)
        {
            var saved=g.TransformElements;
            try
            {
                g.TranslateTransform((float)x,(float)y);
                g.RotateTransform((float)angle);
                g.ScaleTransform((float)scale,(float)scale);
                if(dot==null)dot=new SolidBrush(c);else dot.Color=c;
                g.FillPath(dot,path);
                if(ReferenceEquals(path,heartPath))Dot(g,PenKit.Fade(Color.White,c.A/500.0),-6,-5.5,1.78);
            }
            finally{g.TransformElements=saved;}
        }
        static void Spark(Graphics g,Color c,double x,double y,double r,double angle)
        {
            if(r<.15 || c.A==0)return;
            if(sparkPath==null)
            {
                var p=new GraphicsPath();
                p.AddBezier(0,-12,2,-3,2,-2,9,0);
                p.AddBezier(9,0,2,2,2,3,0,12);
                p.AddBezier(0,12,-2,3,-2,2,-9,0);
                p.AddBezier(-9,0,-2,-2,-2,-3,0,-12);
                sparkPath=p;
            }
            StampAccent(g,sparkPath,c,x,y,r*.08333,angle);
        }
        static void Heart(Graphics g,Color c,double x,double y,double r,double angle)
        {
            if(r<.1 || c.A==0)return;
            if(heartPath==null)
            {
                var p=new GraphicsPath();
                p.AddBezier(0,12,-23,-3,-7,-17,0,-7);
                p.AddBezier(0,-7,7,-17,23,-3,0,12);
                heartPath=p;
            }
            StampAccent(g,heartPath,c,x,y,r/12,angle);
        }
#else
        static void Spark(Graphics g,Color c,double x,double y,double r,double angle)
        {
            if(r<.15 || c.A==0) return;
            var saved=g.Save();
            g.TranslateTransform((float)x,(float)y);g.RotateTransform((float)angle);
            g.ScaleTransform((float)(r*.08333),(float)(r*.08333));
            using(var p=new GraphicsPath())
            using(var brush=new SolidBrush(c))
            {
                p.AddBezier(0,-12,2,-3,2,-2,9,0);
                p.AddBezier(9,0,2,2,2,3,0,12);
                p.AddBezier(0,12,-2,3,-2,2,-9,0);
                p.AddBezier(-9,0,-2,-2,-2,-3,0,-12);
                g.FillPath(brush,p);
            }
            g.Restore(saved);
        }
        static void Heart(Graphics g,Color c,double x,double y,double r,double angle)
        {
            if(r<.1 || c.A==0) return;
            var saved=g.Save();
            g.TranslateTransform((float)x,(float)y);g.RotateTransform((float)angle);
            g.ScaleTransform((float)(r/12),(float)(r/12));
            using(var p=new GraphicsPath())
            using(var b=new SolidBrush(c))
            {
                // Same heart contour as the arrow in the supplied illustration.
                p.AddBezier(0,12,-23,-3,-7,-17,0,-7);
                p.AddBezier(0,-7,7,-17,23,-3,0,12);
                g.FillPath(b,p);
            }
            Dot(g,PenKit.Fade(Color.White,c.A/500.0),-6,-5.5,1.78);
            g.Restore(saved);
        }
#endif
        static void Impact(Graphics g,Frame f,double width)
        {
            if(f.Dust<0 || f.Dust>1 || f.DustStrength<.05) return;
            double t=f.Dust, strength=MathEx.Bell(0,.14,1,t)*f.DustStrength;
            for(int dir=-1;dir<=1;dir+=2)
            {
                double x=dir*(width*.35+18*(1-Math.Pow(1-t,3)));
                var c=PenKit.Fade(PenKit.C(0xb49b87),.72*strength);
                Stroke(g,c,1.65,x,-1-5*t,x+6*dir*(1-t),-2-7*t);
                Dot(g,c,x+8*dir,-3-8*Math.Sin(t*2.8),1.45*strength);
            }
        }
        static void Accent(Graphics g,Frame f,double width,double h,double midY,int id)
        {
            double rim=Math.Min(46,.48*width);
            if(f.Sparks>=0 && f.Sparks<1)
            {
                bool show=f.Cheer>.05;
                int count=show ? 9 : 5;
                for(int i=0;i<count;i++)
                {
                    double t=MathEx.Sat((f.Sparks-.043*(i%3))/.903);
                    double a=(190+i*160.0/(count-1))*Math.PI/180;
                    double r=8+22*(1-Math.Pow(1-t,2)),peak=MathEx.Bell(0,.167,1,t);
                    double x=(rim+r)*Math.Cos(a),y=midY+(h*.52+r)*Math.Sin(a)+15*t*t;
                    var c=PenKit.Fade(i%3==0 ? Amber : i%3==1 ? Rose : Sky,peak);
                    if((i&1)==0) Spark(g,c,x,y,peak*5.7,24*t-10);
                    else Stroke(g,c,2.0,x-1.8,y-2*t,x+1.8,y+4-4*t);
                }
            }
            if(f.Hearts>=0 && f.Hearts<1)
            {
                for(int i=0;i<3;i++)
                {
                    double t=MathEx.Sat((f.Hearts-i*.158)/.675), side=i==1?-1:1;
                    double alpha=MathEx.Bell(0,.2,1,t);
                    double x=side*(rim+5+i*5+5*Math.Sin(5*t+i));
                    double y=midY-9-51*t;
                    Heart(g,PenKit.Fade(i==1 ? PenKit.C(0xff8d97):Rose,alpha),x,y,alpha*(i==0?7.3:4.8),side*(13+13*Math.Sin(t*6)));
                }
            }
            if(f.Crown>=0 && f.Crown<1)
            {
                double t=f.Crown,alpha=MathEx.Bell(0,.255,1,t);
                for(int i=0;i<3;i++)
                    Spark(g,PenKit.Fade(Amber,alpha),((i&1)==0?1:-1)*(rim+6+11*t+i*3),midY-20+i*13-12*t,alpha*(5.1-i),55*t);
            }
            if(f.Drowse>.48)
            {
                double t=f.SleepPuff, alpha=MathEx.Bell(0,.26,1,t)*Ease(.51,1,f.Drowse);
                for(int i=0;i<2 && alpha>.033;i++)
                {
                    double x=rim*.77+7*t+i*9,y=midY-4-21*t-11*i,k=(i==0?5.3:7.7)*(.44+.56*alpha);
                    var c=PenKit.Fade(Plum,.95*alpha);
                    Stroke(g,c,1.74,x-k*.6,y-k*.62,x+k*.43,y-k*.74);
                    Stroke(g,c,1.74,x+k*.43,y-k*.74,x-k*.28,y+k*.5);
                    Stroke(g,c,1.74,x-k*.28,y+k*.5,x+k*.66,y+k*.31);
                }
            }
        }
    }
}
