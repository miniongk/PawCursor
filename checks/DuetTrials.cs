using System;
using System.Drawing;
using Pocket;

static class DuetTrials
{
    static void CheckArrival(int hz)
    {
        var c=new Companions();
        var r=Partner.New(3,0);
        Vec p=new Vec(-1520,410);
        c.Start(r,new RectangleF(-1920,-50,1920,1080),1,p,false);
        foreach(int tx in new[]{-260,-1610,-380,-1610})
        {
            Vec from=p;
            bool crossed=false;
            for(int i=0;i<5*hz;i++)
            {
                double t=i/(double)hz;
                p=new Vec(Ease.Mix(from.X,tx,Ease.Ramp(t,.03,.32)),410);
                c.Step(1.0/hz,p,true);
                if(c.Duet.Crossing)crossed=true;
            }
            double dx=Math.Abs(c.Actors.Actor(0).Foot.X-p.X)/c.Unit;
            Verify.Check(dx<75,"lost intended landing at "+tx+", offset "+dx+", "+hz+" Hz");
            Verify.Check(c.Duet.Cat.state=="sit" && (tx==-260 || crossed),"missed crossing or braking");
        }
    }
    public static void Run()
    {
        foreach(int hz in new[]{24,30,60,120,144})CheckArrival(hz);
        Console.WriteLine("PASS  20 long chases and reversals, including a stopped pointer during a vault");
        int samples=0,slip=0,overlap=0,clip=0,park=0,passes=0,warp=0;
        double worst=1000;
        foreach(int hz in new[]{24,30,60,120,144})
        foreach(float dpi in new[]{1f,1.5f,2f})
        foreach(int size in new[]{0,1,2})
        foreach(bool preview in new[]{false,true})
        {
            var bounds=preview?new RectangleF(0,0,360,262):new RectangleF(-1920,-215,1920,1080);
            var duo=new Companions();
            var role=Partner.New(3,0);
            role.Size=size;
            Vec pointer=new Vec(bounds.X+bounds.Width*.53,bounds.Y+bounds.Height*.62);
            duo.Start(role,bounds,preview?1:dpi,pointer,preview);
            double u=duo.Unit;
            var cat=duo.Duet.Cat;
            var actor=duo.Actors.Actor(0);
            string label=hz+"hz/"+dpi+"x/s"+size+"/"+(preview?"stage":"desktop");
            double dt=1.0/hz;
            for(int i=0;i<hz*33;i++)
            {
                double t=i*dt;
                if(t<7)
                {
                    double x=(t<1.1?.36:t<2.4?.995:t<3.65?.001:t<4.4?.96:t<5.6?.06:.93);
                    double y=(t<1.5?.36:t<3.7?.017:t<4.9?.97:.4);
                    pointer=new Vec(bounds.X+bounds.Width*x,bounds.Y+bounds.Height*y);
                }
                else if(t<13)
                {
                    pointer=new Vec(bounds.X+bounds.Width*(.5+.48*Math.Sin(t*8.9)),bounds.Y+bounds.Height*(.5+.46*Math.Cos(t*3)));
                    if(i%Math.Max(1,hz/2)==0)duo.Demo(i%4,1);
                }
                else if(t<15)pointer=new Vec(bounds.Left+4,bounds.Top+4);
                else if(t<18)pointer=new Vec(bounds.Right-4,bounds.Bottom-4);
                else if(t<21)pointer=new Vec(bounds.Left+4,bounds.Bottom-4);
                else pointer=new Vec(bounds.X+bounds.Width*.62,bounds.Y+bounds.Height*.66);
                V old=cat.path.center;
                int lane=duo.Duet.Lane;
                double yaw=cat.path.yaw;
                duo.Step(dt,pointer,true); samples++;
                if(lane!=duo.Duet.Lane)passes++;
                if(cat.state=="sit"||cat.state=="sleep")
                {
                    if((cat.path.center-old).Length>.0001||Math.Abs(cat.path.yaw-yaw)>.00001)slip++;
                }
                if((cat.path.center-old).Length>1000*dt || Double.IsNaN(cat.x))warp++;
                Vec foot=actor.Foot*(1/u);
                double xgap=Math.Abs(cat.x-foot.X);
                double ygap=Math.Abs(cat.y-foot.Y+actor.Rise);
                double safe=Math.Max(xgap,ygap);
                worst=Math.Min(safe,worst);
                if(xgap<89 && ygap<91)
                {
                    if(++overlap<=4)Console.WriteLine("unsafe "+label+" t="+t+" dx="+xgap+" dy="+ygap);
                }
                double margin=Math.Min(Math.Min(cat.x-bounds.Left/u,bounds.Right/u-cat.x),Math.Min(foot.X-bounds.Left/u,bounds.Right/u-foot.X));
                if(margin<54 || foot.Y-actor.Rise-bounds.Top/u<98 || cat.y-bounds.Top/u<91 || bounds.Bottom/u-cat.y<16)
                {
                    if(++clip<4)Console.WriteLine("clip "+label+" t="+t+" edge="+margin+" y="+(foot.Y-actor.Rise-bounds.Top/u));
                }
                if(t>29 && cat.state!="sit")
                {
                    if(++park<4)Console.WriteLine("still moving "+label+" t="+t+" state="+cat.state+" at "+cat.x+" "+cat.y+" bobble "+foot.X+" "+foot.Y);
                }
            }
        }
        Console.WriteLine("Duo frames {0}, side changes {1}, seated drift {2}, unsafe {3}, clip {4}, failed settle {5}, warps {6}, min axis clearance {7:N1}",samples,passes,slip,overlap,clip,park,warp,worst);
        Verify.Check(overlap==0 && slip==0 && clip==0 && park==0 && warp==0 && passes>60,"duet stress");
    }
}
