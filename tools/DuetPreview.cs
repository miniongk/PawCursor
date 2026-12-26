// Renders the live desktop solver against a synthetic pointer on a wide stage.
// Usage: compile with /main:DuetPreview and the application resources, then pass
// an empty frame directory. No desktop capture or real mouse movement.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using Pocket;

internal static class DuetPreview
{
    const int W=1360,H=632,Fps=30,Frames=315;
    static double S(double t,double a,double b) {return Ease.Ramp(t,a,b);}
    static Vec Aim(double t)
    {
        double x=475+602*S(t,.47,1.06)-792*S(t,2.21,2.77)+625*S(t,5.32,5.98);
        double y=353-49*S(t,.44,1.05)+65*S(t,2.21,2.77)-21*S(t,5.32,5.98);
        return new Vec(x,y);
    }
    static void Pointer(Graphics g,Vec p,double t)
    {
        var a=g.Save();
        g.TranslateTransform((float)p.X,(float)p.Y);
        foreach(double start in new[]{1.32,4.32,7.20,8.57})
        {
            float u=(float)((t-start)/.39);
            if(u<0||u>=1)continue;
            float r=6+26*u;
            using(var ring=new Pen(Color.FromArgb((int)(220*(1-u)),PenKit.C(0xe86421)),2.1f))
                g.DrawEllipse(ring,-r,-r,r*2,r*2);
        }
        PointF[] arrow={new PointF(0,0),new PointF(2,28),new PointF(8.4f,21),new PointF(14,33),new PointF(19.7f,30),new PointF(14,18),new PointF(24,17)};
        using(var border=new Pen(PenKit.C(0x252634),2.35f){LineJoin=LineJoin.Round})
        {
            g.FillPolygon(Brushes.White,arrow);
            g.DrawPolygon(border,arrow);
        }
        g.Restore(a);
    }
    static void Print(Graphics g,string str,float x,float y,float size,int color,bool bold)
    {
        using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(PenKit.C(color)))g.DrawString(str,font,ink,x,y);
    }
    public static void Main(string[] args)
    {
        string folder=args[0];Directory.CreateDirectory(folder);
        var duo=new Companions();
        var role=Partner.New(3,0);
        duo.Start(role,new RectangleF(0,50,W,520),1.35f,Aim(0),false);
        using(var board=new Bitmap(W,H,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(board))
        using(var cat=new Cat(3))
        {
            PenKit.Quality(g);
            for(int n=0;n<Frames;n++)
            {
                double t=n/(double)Fps;
                Vec pointer=Aim(t);
                if(n==40 || n==130 || n==216 || n==257)
                    duo.React(n==257?2:n==216?4:1,0,pointer);
                duo.Step(.5/Fps,Aim(t-.5/Fps),true);
                duo.Step(.5/Fps,pointer,true);
                using(var wash=new LinearGradientBrush(new Rectangle(0,0,W,H),PenKit.C(0xfff9f0),PenKit.C(0xffebd2),60f))
                    g.FillRectangle(wash,0,0,W,H);
                for(int y=0;y<11;y++)
                using(var dot=new SolidBrush(Color.FromArgb((int)(49*Math.Sin(Math.PI*y/11)),PenKit.C(0xba8e5b))))
                    for(int x=0;x<48;x++)g.FillEllipse(dot,11+x*29,255+24*y,2.9f,2.9f);
                Print(g,"PawCursor",43,29,24,0x222b3a,true);
                Print(g,"双宠    /    暹罗猫  ×  经典橙卜",211,33,18,0x916145,true);
                duo.Draw(g,cat);
                Pointer(g,pointer,t);
                int step=t<2.2?0:t<5.31?1:t<7.1?2:3;
                string[] labels={"一起出发","换个方向","追上啦","歪头比心"};
                for(int i=0;i<4;i++)
                {
                    float x=159+i*289;
                    Print(g,"0"+(i+1),x,549,16,step==i?0xe76525:0x977a66,true);
                    Print(g,labels[i],x+41,543,21,step==i?0x272f40:0x967665,step==i);
                }
                using(var bar=new SolidBrush(PenKit.C(0xe2621c)))g.FillRectangle(bar,0,H-5,(float)(W*(n+1.0)/Frames),5);
                board.Save(Path.Combine(folder,n.ToString("D3")+".png"),ImageFormat.Png);
            }
        }
        Art.Release();
    }
}
