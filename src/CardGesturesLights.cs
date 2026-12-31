#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static partial class CardGestures
{
    // The unit here is the same one used by Cat.DrawDirect. Keep trailing
    // sparkles and droplets inside its little transparent desktop surface.
    static V NearStage(V q,double r)
    {
        q.x=Ease.Bound(q.x,-88+r,88-r);
        q.y=Ease.Bound(q.y,-127+r,35-r);
        return q;
    }
    static V BugPath(View v,double u)
    {
        V cheek=v.mouth+new V(.54,-1.87,0);
        V high=v.head+new V(34.36,-21.19,0);
        V other=v.head+new V(-31.37,-1.57,0);
        if(u<.165)return V.Quad(v.head+new V(49,11,0),high+new V(14.3,3.11,0),high,
            Ease.Ramp(u,0,.165));
        if(u<.32){
            double arc=v.cap.z>0?Math.Min(-53.44,2*(v.cap.y-v.head.y-11.57)+10.83):-53.44;
            return V.Quad(high,v.head+new V(-4.73,arc,0),other,Ease.Ramp(u,.165,.32));
        }
        if(u<.495)return V.Quad(other,other+new V(6.41,17.23,0),cheek,Ease.Ramp(u,.32,.495));
        if(u<.647)return cheek;
        V exit=v.head+new V(55.11,-29.14,0);
        return V.Quad(cheek,v.head+new V(44.31,16.24,0),exit,Ease.Ramp(u,.647,.961));
    }
    static void LightBug(Graphics g,View v,double u)
    {
        double fade=Reach(u,.031,.121,.802,.936);
        if(fade<.021)return;
        double perch=Reach(u,.417,.5,.646,.694),beam=.68+.32*Wave(u*5.14);
        double wing=.5+.5*Wave(u*31.87);
        V glow=NearStage(v.PassInside(BugPath(v,u),12.18),10.68);
        for(int k=1;k<=4;k++){
            V trail=NearStage(v.PassInside(BugPath(v,u-.012*k),12.18),10.68);
            double r=(1.62-.22*k)*(1-perch);
            Dot(g,0xffbb2d,fade*(1-.14*k),trail,r,r);
        }
        var state=g.Save();
        g.TranslateTransform((float)glow.x,(float)glow.y);
        g.RotateTransform((float)((1-perch)*22*Wave(u*4.13)+12));
        float size=(float)(1-.24*perch);
        g.ScaleTransform(size,size);
        var abdomen=new V(0,1.17,0);
        Dot(g,0xffdb55,beam*.23*fade,abdomen,10.11,10.11);
        Dot(g,0xffe554,beam*.51*fade,abdomen,7.43,7.43);
        using(var wire=Ink(0x29314e,fade,1.02)){
            for(int s=-1;s<=1;s+=2){
                var a=g.Save();
                g.RotateTransform((float)(s*(51+34*wing)));
                Dot(g,0x337d94,.81*fade,new V(0,-4.61,0),2.83,5.87);
                Dot(g,0xc7fff4,.94*fade,new V(0,-4.61,0),2.01,5.06);
                g.Restore(a);
                V feeler=new V(4.81*s,-8.41,0);
                g.DrawLine(wire,0,-3.4f,(float)feeler.x,(float)feeler.y);
                Dot(g,0x302740,fade,feeler,1.08,1.08);
            }
        }
        Dot(g,0x824a35,fade,abdomen,4.32,5.73);
        Dot(g,0xffb21b,fade,abdomen,3.57,4.83);
        Dot(g,0xfffd91,fade,abdomen+V.Y*.94,2.81,3.12);
        Dot(g,0x283453,fade,new V(0,-3.51,0),3.78,3.43);
        for(int s=-1;s<=1;s+=2)Dot(g,0xfffeec,fade,new V(s*1.53,-3.69,0),.86,1.1);
        Tick(g,new V(8.31,-4.23,0),beam*2.91,0xffae19,fade);
        g.Restore(state);
        double blink=Beat(u,.653,.053);
        if(blink>.02)for(int j=-1;j<=1;j++)
            Tick(g,glow+new V(j*10.21,-12.39+3.31*Math.Abs(j),0),3.62*blink,0xffb42a,blink);
    }

    static void WaterRings(Graphics g,View v,double u)
    {
        for(int i=0;i<2;i++){
            double phase=(u-.052-i*.355)/.536;
            if(phase<=0||phase>=1)continue;
            double through=Ease.Ramp(phase,.139,.851);
            double opacity=Reach(phase,.007,.18,.68,.965);
            if(opacity<.013)continue;
            int s=i==0?1:-1;
            V center=NearStage(v.center+new V(s*(55.83-115.21*through),-1.02+3.21*s,0),0);
            center.x=Ease.Bound(center.x,-60,60);center.y=Ease.Bound(center.y,-68,-19.37);
            double rx=12.74+6.18*opacity,ry=23.16+18.54*opacity;
            double tilt=s*(.25-.51*through);
            int aqua=i==0?0x23b1d6:0x7360ce;
            int light=i==0?0xa1fff8:0xf6e1ff;
            using(var water=new GraphicsPath())
            using(var halo=Ink(aqua,.21*opacity,6.44))
            using(var edge=Ink(aqua,.93*opacity,3.47))
            using(var shine=Ink(light,.94*opacity,1.73)){
                V previous=new V();
                bool connected=false;
                // Hide the rear half of each hoop at occupied samples.
                // The front half tracks across the face before falling away.
                for(int j=0;j<=80;j++){
                    double a=j*Ease.Tau/80,x=Math.Cos(a),y=Math.Sin(a);
                    V q=center+new V(rx*x+tilt*ry*y,ry*y,0);
                    bool rear=s*x<0;
                    if(rear&&v.model!=null&&v.model.GestureOccluded(q)){
                        connected=false;continue;
                    }
                    if(connected)water.AddLine(F(previous),F(q));
                    else water.StartFigure();
                    previous=q;connected=true;
                    if(j%8==0&&j<80){
                        double bead=1.37+1.13*(.5+.5*Wave(u*5+j*.031));
                        Dot(g,light,opacity,q+new V(x,y,0)*2.74,bead,bead);
                    }
                }
                if(water.PointCount>1){
                    g.DrawPath(halo,water);g.DrawPath(edge,water);g.DrawPath(shine,water);
                }
            }
            for(int k=0;k<8;k++){
                double age=(phase-.363-.029*k)/.418;
                if(age<=0||age>=1)continue;
                double angle=k*2.41;
                double r=(1.84+.82*(k%3))*Math.Sin(Math.PI*age);
                if(r<.16)continue;
                V q=NearStage(center+new V(Math.Cos(angle)*(rx+15.16*age),
                    Math.Sin(angle)*(ry+8.34*age)-12.86*age,0),r+1.16);
                Dot(g,light,.57*opacity,q,r,r);
                using(var rim=Ink(aqua,.93*opacity,1.23))
                    g.DrawEllipse(rim,(float)(q.x-r),(float)(q.y-r),(float)(2*r),(float)(2*r));
                Dot(g,0xffffff,opacity,q+new V(-.34,-.43,0)*r,.39*r,.39*r);
            }
        }
    }

    static void ShellFish(Graphics g,View v,double u)
    {
        double show=Reach(u,.021,.194,.534,.693);
        double listen=Beat(u,.327,.172),open=Beat(u,.501,.135);
        V basePt=NearStage(v.head+new V(53.62-17.37*show,23.14-21.56*show,0),17.37);
        if(show>.026){
            var state=g.Save();
            g.TranslateTransform((float)basePt.x,(float)basePt.y);
            g.RotateTransform((float)(16+13*listen-19*open));
            g.ScaleTransform((float)(.54+.46*show),(float)(.54+.46*show));
            using(var shell=new GraphicsPath())
            using(var edge=Ink(0x86416b,show,1.79))
            using(var fill=new SolidBrush(Tint(0xffac8e,show))){
                shell.AddBezier(-11,5,-11,-7,-4,-12,6,-9);
                shell.AddBezier(6,-9,10,-8,10,1,16,4);
                shell.AddBezier(16,4,5,14,-12,12,-11,5);
                shell.CloseFigure();
                g.FillPath(fill,shell);g.DrawPath(edge,shell);
                for(int k=0;k<4;k++){
                    var knot=new V(6.36+2.42*k,-4.44+2.52*k,0);
                    Dot(g,0xffd5ad,show,knot,1.76,2.31);
                }
                Dot(g,0xffd3ab,show,new V(0,.12,0),8.53,8.41);
                using(var spiral=Ink(0xdd5774,show,1.93)){
                    V last=new V(0,0,0);
                    for(int k=1;k<=33;k++){
                        double a=k*.31;
                        V q=new V(Math.Cos(a)*.229*k,Math.Sin(a)*.247*k,0);
                        g.DrawLine(spiral,F(last),F(q));last=q;
                    }
                }
                Dot(g,0x964865,show,new V(-8,2,0),5.29+open,8.23);
                Dot(g,0xffdbc1,show,new V(-8.28,2,0),4.51+open,7.18);
                Dot(g,0xe7648b,show,new V(-8.84,2.24,0),2.68+open,5.19);
            }
            g.Restore(state);
            for(int j=0;j<3;j++){
                double a=(u-.172-.041*j)/.213;
                if(a<=0||a>=1)continue;
                float r=(float)(4+14*a);
                using(var line=Ink(0x52bde4,Math.Sin(Math.PI*a),1.69))
                    g.DrawArc(line,(float)basePt.x-r-9,(float)basePt.y-r,2*r,2*r,138,91);
            }
        }
        double life=Reach(u,.456,.535,.796,.909);
        if(life<.02)return;
        double swim=Ease.Ramp(u,.469,.879),tail=Wave(u*10.72);
        V start=v.head+new V(28.71,.22,0),end=v.head+new V(-48.13,3.91,0);
        double arc=v.cap.z>0?Math.Min(-65.16,2*(v.cap.y-v.head.y-16.11)-2.27):-65.16;
        V fish=V.Quad(start,v.head+new V(-.68,arc,0),end,swim);
        if(v.cap.z>0){
            // At the top of the arc the fish turns flat and swims into
            // the distance, clearing even a small bird's tall headpiece.
            double above=Ease.Ramp(Math.Abs(fish.x-v.cap.x)-v.cap.z,19,1);
            fish.y=Ease.Mix(fish.y,Math.Min(fish.y,v.cap.y-13.71),above*life);
            life*=1-.36*above*Ease.Ramp(-v.cap.y,94,113);
        }
        fish.y=Math.Max(fish.y,-117);
        fish=v.PassInside(fish,18.63);
        fish.x=Ease.Bound(fish.x,-71.09,71.09);
        var mark=g.Save();
        g.TranslateTransform((float)fish.x,(float)fish.y);
        g.ScaleTransform((float)life,(float)life);
        g.RotateTransform((float)(41-87*swim+tail*5.13));
        Dot(g,0x6cf2ea,.27*life,new V(),13.36,9.21);
        V fin=new V(12.31,2.31*tail,0);
        for(int s=-1;s<=1;s+=2){
            var p=fin+new V(0,s*3.3,0);
            Dot(g,0x3f90c6,life,p,3.71,3.77);
            Dot(g,0x83fff0,life,p,2.52,2.68);
        }
        Dot(g,0x28679d,life,new V(),9.73,6.71);
        Dot(g,0x45dcdc,life,new V(),8.21,5.32);
        Dot(g,0xd9fff2,life,new V(-.47,2.69,0),6.77,2.48);
        Dot(g,0x183f76,life,new V(-4.14,-.92,0),1.79,1.86);
        Dot(g,0xffffff,life,new V(-4.63,-1.31,0),.71,.79);
        Tick(g,new V(11.74,-9.34,0),3.12,0x36bfda,life);
        g.Restore(mark);
    }
}

internal sealed partial class Cat
{
    internal bool GestureOccluded(V point)
    {
        double x=Math.Sin(p.yaw)<-.34?-point.x:point.x;
        int col=(int)((x+X0)*samples),row=(int)((point.y+Y0)*samples);
        col-=cropLeft;row-=cropTop;
        return (uint)col<(uint)w&&(uint)row<(uint)h&&parts[col+row*w]!=0;
    }
}
#endif
