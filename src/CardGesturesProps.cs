#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static partial class CardGestures
{
    // Project prop contacts with the same orthographic camera as Cat.Place.
    // The paw tips, mouth and head remain three-dimensional moving anchors.
    internal struct View
    {
        internal V left,right,head,mouth,drum,center,cap,tip;
        internal Cat model;
        internal double roof;
        internal double facing,visible;
        internal double side {get{return facing<-.34?-1:1;}}
        internal V Both {get{return (left+right)*.5;}}
        // A close smart perch is below and slightly to one side of the
        // pointer. Bend only the high part of a prop's flight in that case.
        internal double Overhead {get{
            return tip.z==0?0:Ease.Window(-tip.y,90,106,130,142)*Ease.Window(Math.Abs(tip.x),10,27,50,83);
        }}
        internal V PassInside(V q,double radius){
            double sign=Math.Sign(tip.x);
            double into=sign*(q.x-tip.x)+radius;
            if(into>0&&tip.z>0){
                double bend=Ease.Ramp(Math.Abs(tip.y-q.y),radius+21,radius);
                q.x-=sign*into*bend*Overhead;
            }
            return q;
        }
        internal void Mirror(){
            V temp=left;left=right;right=temp;
            left.x=-left.x;right.x=-right.x;head.x=-head.x;
            mouth.x=-mouth.x;drum.x=-drum.x;center.x=-center.x;cap.x=-cap.x;tip.x=-tip.x;facing=-facing;
        }
        internal View(int id,Posture p)
        {
            var a=AnimalBook.Get(id);
            double drop=a==null?0:a.Drop*Ease.Ramp(p.head.y,29,48)*(1-p.tuck);
            p.head.y-=drop;p.chest.y-=.94*drop;
            if(a!=null&&a.Ham!=null){
                double s=Ease.Ramp(p.hips.y,23,14);
                p.head.y-=9.53-.52*s;p.chest.y-=4.6+1.2*s;
                p.head.z-=(1-a.Ham.Body)*15-1.42*(1-s);p.chest.z*=a.Ham.Body;
            }
            Axes axes=Axes.Camera.Turn(p.yaw,p.pitch,p.roll);
            Axes face=axes.Turn(p.look.x,p.look.y,p.look.z);
            double tall=Ease.Bound(p.scale,.68,1.32),wide=1/Math.Sqrt(tall);
            V origin=Axes.Camera.Transform(p.offset+V.Y*p.pivot)-axes.up*(p.pivot*tall);
            head=origin+axes.Project(p.HeadCenter.x*wide,p.HeadCenter.y*tall,p.HeadCenter.z*wide);
            center=origin+axes.Transform(V.Mix(p.chest,p.hips,.41));
            cap=tip=new V();
            roof=head.y-27;
            model=null;
            mouth=head+face.Project(0,-5.77,20.6);
            left=origin+axes.Project(p.fl.x*wide,(p.fl.y+5.32)*tall,(p.fl.z+1.94)*wide);
            right=origin+axes.Project(p.fr.x*wide,(p.fr.y+5.32)*tall,(p.fr.z+1.94)*wide);
            drum=origin+axes.Project(0,14.84*tall,35.3*wide);
            facing=Math.Sin(p.yaw);
            visible=Ease.Ramp(axes.nose.z,-.32,.24);
        }
    }

    static Color Tint(int rgb,double amount)
    {
        return Color.FromArgb((int)Math.Round(Ease.Limit(amount)*255),Color.FromArgb(rgb));
    }

    static void Dot(Graphics g,int color,double alpha,V point,double x,double y)
    {
        if(alpha<=.01||x<=0||y<=0)return;
        using(var brush=new SolidBrush(Tint(color,alpha)))
            g.FillEllipse(brush,(float)(point.x-x),(float)(point.y-y),(float)(2*x),(float)(2*y));
    }

    static PointF F(V v){return new PointF((float)v.x,(float)v.y);}
    static Pen Ink(int rgb,double alpha,double width)
    {
        return new Pen(Tint(rgb,alpha),(float)width){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
    }

    static void Tick(Graphics g,V q,double radius,int color,double alpha)
    {
        if(radius<=.04||alpha<=.01)return;
        V x=V.X*radius,y=V.Y*(radius*1.39);
        using(var b=new SolidBrush(Tint(color,alpha)))
            g.FillPolygon(b,new[]{F(q-y),F(q+(x-y)*.23),F(q+x),F(q+(x+y)*.23),F(q+y),F(q+(y-x)*.23),F(q-x),F(q-(x+y)*.23)});
    }

    internal static void DrawProps(Graphics g,int v,double u,View view)
    {
        if(v==6)return;
        var state=g.Save();
        try{
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(MirrorTrick(v,view.facing)){
                view.Mirror();g.ScaleTransform(-1,1);
            }
            switch(v){
                case 1:Gust(g,view,u);break;
                case 2:
                    double flash=Beat(u,.285,.08)+Beat(u,.683,.074);
                    Tick(g,view.left+new V(8,-8,0),4.45*flash,0xffbd2e,flash);break;
                case 3:
                    double peek=Beat(u,.511,.115);
                    Tick(g,view.head+new V(23,-1,0),3.67*peek,0xff8c66,peek);break;
                case 4:
                    for(int i=0;i<2;i++){
                        V q=i==0?view.left:view.right;
                        double strength=Ease.Ramp(view.Both.y-q.y,3,10)*Reach(u,.125,.25,.707,.862);
                        Tick(g,q+new V(i==0?10:-10,-3,0),4.31*strength,i==0?0xf57877:0x50c6b8,strength);
                    }
                    break;
                case 5:Bubbles(g,view,u);break;
                case 7:DrawDrum(g,view,u);break;
                case 8:DrawBall(g,view,u);break;
                case 9:PaperPlane(g,view,u);break;
                case 10:StarGift(g,view,u);break;
                case 11:BowMarks(g,view,u);break;
                case 12:ChalkTiles(g,view,u);break;
                case 13:Silk(g,view,u);break;
                case 14:Windmill(g,view,u);break;
                case 15:Cookie(g,view,u);break;
                case 16:PictureBook(g,view,u);break;
                case 17:WateringCan(g,view,u);break;
                case 18:PaperSwallow(g,view,u);break;
                case Firefly:LightBug(g,view,u);break;
                case Ripple:WaterRings(g,view,u);break;
                case Conch:ShellFish(g,view,u);break;
                case Cups:Tower(g,view,u);break;
                case Accordion:Bellows(g,view,u);break;
                case Parasol:Raindrops(g,view,u);break;
            }
        }finally{g.Restore(state);}
    }

    static void Gust(Graphics g,View view,double u)
    {
        double age=Ease.Limit((u-.554)/.181);
        double alpha=view.visible*Reach(age,.01,.15,.47,1);
        if(alpha<.01)return;
        for(int i=-1;i<=1;i++){
            V dir=new V(view.side*(.68+i*.37),.68-i*.37,0);
            V q=view.mouth+dir*(6+17*age);
            V end=q+dir*(7*(1-age));
            using(var pale=Ink(0xe7ffff,alpha,3.63))g.DrawLine(pale,F(q),F(end));
            using(var dark=Ink(0x4899dc,alpha,1.49))g.DrawLine(dark,F(q),F(end));
        }
    }

    // A long snout or a wrist seen in profile can start much nearer the
    // side of the stage. Ease the last few units without stopping abruptly.
    static double DriftX(double x,double edge)
    {
        double d=Math.Abs(x)-edge+9;
        return d<=0?x:Math.Sign(x)*(edge-9+9*Math.Tanh(d/9));
    }
    static void Bubbles(Graphics g,View view,double u)
    {
        for(int i=0;i<3;i++){
            double age=(u-.296-i*.108)/(.39-.021*i);
            if(age<=0||age>=1)continue;
            double alpha=view.visible*Reach(age,0,.12,.81,1);
            double radius=(i==0?11.2:i==1?6.92:9.23)*Ease.Ramp(age,0,.32);
            if(radius<.75||alpha<=.02)continue;
            double drift=(45-4*i)*Math.Sqrt(age)+3.2+3*Wave(age*.84+i*.29);
            V q=view.mouth+new V(view.side*drift,3.52-age*age*(61-i*3.3),0);
            q.x=DriftX(q.x,86-radius);
            Dot(g,0x92e7fd,.32*alpha,q,radius,radius);
            float r=(float)radius,x=(float)q.x-r,y=(float)q.y-r;
            using(var rim=Ink(i==1?0xd08acb:0x45a6d3,alpha,1.46))g.DrawEllipse(rim,x,y,2*r,2*r);
            using(var light=Ink(0xfdfef2,alpha,1.86))g.DrawArc(light,x+1,y+1,2*r-1,2*r-1,205,62);
            using(var peach=Ink(0xfface2,alpha,1.67))g.DrawArc(peach,x,y,2*r,2*r,18,79);
            Dot(g,0xffffff,alpha,q+new V(-.37,-.4,0)*radius,.16*radius,.16*radius);
        }
    }

    static void DrawDrum(Graphics g,View view,double u)
    {
        double fade=Reach(u,.034,.173,.845,.958)*view.visible;
        if(fade<.02)return;
        double l=DrumBeat(u,0),r=DrumBeat(u,1),impact=Math.Max(l,r);
        V top=view.drum+V.Y*(1.58*impact+9.1*(1-fade));
        float x=(float)top.x,y=(float)top.y;
        const float w=19,h=6.4f;
        float rise=14.65f-(float)(1.63*impact);
        Dot(g,0x381f3b,fade*.18,top+V.Y*(rise+2.6),22,5.8);
        using(var side=new GraphicsPath())
        using(var edge=Ink(0x673143,fade,1.74))
        using(var lacquer=new SolidBrush(Tint(0xe95849,fade))){
            side.AddArc(x-w,y+rise-h,2*w,2*h,0,180);
            side.AddLine(x-w,y+rise,x-w,y);
            side.AddLine(x-w,y,x+w,y);
            side.CloseFigure();
            g.FillPath(lacquer,side);g.DrawPath(edge,side);
            for(int i=-2;i<=2;i++){
                double dx=i*7.34,dy=h*Math.Sqrt(1-dx*dx/(w*w));
                V stud=top+new V(dx,dy+3.93,0);
                Dot(g,0x8b3941,fade,stud+V.Y*.51,1.8,1.85);
                Dot(g,0xffcd46,fade,stud,1.54,1.57);
            }
            using(var gold=Ink(0xffcf6b,fade,2.47)){
                g.DrawArc(gold,x-w,y+rise-h-3.3f,2*w,2*h,0,180);
                g.DrawArc(gold,x-w,y-h+1.19f,2*w,2*h,0,180);
            }
            Dot(g,0xffe8bb,fade,top,w,h);g.DrawEllipse(edge,x-w,y-h,w*2,h*2);
            using(var inset=Ink(0xd89958,fade,1.02))g.DrawEllipse(inset,x-15,y-4.36f,30,8.72f);
        }
        for(int i=0;i<2;i++){
            int side=1-2*i;
            double hit=i==0?l:r;
            if(hit<=.15)continue;
            V q=top+new V(side*11,-1,0);
            Tick(g,q+new V(8*side,-4,0),3.87*hit,0xfda71e,hit);
            using(var dash=Ink(0xf28a39,hit,1.71)){
                g.DrawLine(dash,F(q+V.X*side*12),F(q+V.X*side*(13+6*hit)-V.Y*3));
                g.DrawLine(dash,F(q+new V(side*11,-8,0)),F(q+new V(side*15,-13,0)));
            }
        }
    }

    static V TossArc(V a,V b,double t,double rise,double side)
    {
        double arch=4*t*(1-t);
        return V.Mix(a,b,t)+new V(side,-rise,0)*arch;
    }

    static void DrawBall(Graphics g,View view,double u)
    {
        double fade=Reach(u,.069,.163,.864,.952)*view.visible;
        if(fade<.02)return;
        V palms=view.Both-V.Y*5.6;
        V brow=view.head-V.Y*27;
        bool hat=view.cap.z>0;
        if(hat)brow=new V(view.cap.x,Math.Min(brow.y,view.cap.y-11.64),0);
        double near=palms.x-brow.x;
        double outward=hat&&Math.Abs(near)>7?38*Math.Sign(near):0;
        double away=-32*Math.Sign(view.tip.x);
        double launch=Ease.Mix(outward==0?-31:outward,away,view.Overhead);
        double catchSide=Ease.Mix(outward==0?33:outward,away,view.Overhead);
        V q=palms;
        if(u>=.213 && u<.401)q=TossArc(palms,brow,(u-.213)/.188,43,launch);
        else if(u>=.401 && u<.604)q=TossArc(brow,brow,(u-.401)/.203,25,5.6);
        else if(u>=.604 && u<.822)q=TossArc(brow,palms,(u-.604)/.218,44,catchSide);
        if(hat)q.x=DriftX(q.x,74);
        q.y=Math.Max(q.y,-118);
        var mark=g.Save();
        g.TranslateTransform((float)q.x,(float)q.y);
        float zoom=(float)(.59+.41*fade);
        g.ScaleTransform(zoom,zoom);
        g.RotateTransform((float)(-26+433*Ease.Ramp(u,.19,.846)));
        Dot(g,0xffedbd,fade,new V(),10.83,10.83);
        // Curved beach-ball gores meet at the same two poles on each spin.
        using(var a=new GraphicsPath())
        using(var b=new GraphicsPath())
        using(var coral=new SolidBrush(Tint(0xf56369,fade)))
        using(var aqua=new SolidBrush(Tint(0x2ac0c6,fade))){
            a.AddBezier(-4,-9.8f,3,-8.5f,6.5f,4.3f,1,10.56f);
            a.AddBezier(1,10.56f,-7,4,-7.67f,-5.8f,-4,-9.8f);
            b.AddBezier(-4,-9.8f,8,-8,10.19f,6,1,10.56f);
            b.AddBezier(1,10.56f,16.35f,8,12.26f,-15,-4,-9.8f);
            g.FillPath(coral,a);g.FillPath(aqua,b);
        }
        using(var edge=Ink(0x623349,fade,1.76))g.DrawEllipse(edge,-10.66f,-10.66f,21.32f,21.32f);
        g.Restore(mark);
        Dot(g,0xffffff,fade*.9,q+new V(-3.27,-4.71,0),2.07,1.87);
        double hit=Beat(u,.401,.044)+Beat(u,.604,.037);
        if(hit>.065){
            Tick(g,q+new V(-14,2,0),3.66*hit,0xffb440,hit);
            Tick(g,q+new V(14,0,0),3.27*hit,0xffb440,hit);
        }
    }
    static V Flight(View view,double t)
    {
        V anchor=V.Mix(view.left,view.right,t);
        double lift=Wave(t*.5);
        V q=anchor+new V((49-6*Math.Abs(view.left.x)/44)*Wave(t),-6-85*lift,0);
        if(view.cap.z>0){
            double over=Ease.Ramp(Math.Abs(q.x-view.cap.x)-view.cap.z,24,4);
            q.y=Ease.Mix(q.y,Math.Min(q.y,Math.Max(-111,view.cap.y-12)),over*Ease.Ramp(lift,.42,.82));
        }
        q.x=DriftX(q.x,69);
        return q;
    }

    static void PaperPlane(Graphics g,View view,double u)
    {
        double fade=view.visible*Reach(u,.063,.17,.842,.946);
        if(fade<.025)return;
        double t=Ease.Limit((u-.399)/.404);
        V q=Flight(view,t);
        double trace=Reach(u,.38,.474,.761,.842)*fade;
        if(trace>.045){
            using(var dashes=Ink(0x4486bd,.83*trace,1.36)){
                for(int i=1;i<10;i++){
                    double back=t-i*.022;
                    if(back<=.011)break;
                    g.DrawLine(dashes,F(Flight(view,back)),F(Flight(view,back-.011)));
                }
            }
        }
        V direction=Flight(view,t+.004)-Flight(view,t-.004);
        double angle=Math.Atan2(direction.y,direction.x);
        double follow=Reach(u,.31,.417,.793,.877);
        double rest=u<.55?-.27:.24;
        var mark=g.Save();
        g.TranslateTransform((float)q.x,(float)q.y);
        g.RotateTransform((float)(Ease.Mix(rest,angle,follow)*180/Math.PI));
        float scale=(float)((1-.18*Wave(t*.5))*(.54+.46*fade));
        g.ScaleTransform(scale,scale);
        var nose=new PointF(16,0);var low=new PointF(-11,9);
        var far=new PointF(-15,-6);var fold=new PointF(-7,0);var shadow=new PointF(-10,5);
        using(var paper=new SolidBrush(Tint(0xfffbef,fade)))
        using(var sky=new SolidBrush(Tint(0x9de6ff,fade)))
        using(var navy=new SolidBrush(Tint(0x4664a2,fade)))
        using(var edge=Ink(0x335282,fade,1.65)){
            g.FillPolygon(navy,new[]{far,nose,low,shadow});
            g.FillPolygon(sky,new[]{far,nose,fold});
            g.FillPolygon(paper,new[]{low,nose,fold});
            g.DrawPolygon(edge,new[]{far,nose,low,shadow,fold});
            g.DrawLine(edge,fold,nose);
            using(var coral=Ink(0xff6b58,fade,1.55))g.DrawLine(coral,-6,2.4f,-6.84f,5.22f);
        }
        g.Restore(mark);
    }

    static V Comet(View view,double t)
    {
        V from=new V(-67,-101,0);
        V target=view.left+new V(2,-7,0);
        return V.Quad(from,new V(13,-136,0),target,t);
    }

    static void StarGift(Graphics g,View view,double u)
    {
        double fade=view.visible*Reach(u,.022,.102,.817,.932);
        if(fade<.025)return;
        double t=Ease.Limit((u-.05)/.274),offer=Reach(u,.58,.716,.799,.906);
        V q=V.Mix(Comet(view,t),view.Both-V.Y*5.4,Ease.Ramp(u,.363,.497));
        double trail=Reach(u,.02,.14,.294,.382)*fade;
        if(trail>.045){
            for(int k=1;k<=8;k++){
                double lag=t-k*.043;
                if(lag<=0)continue;
                V at=Comet(view,lag);
                Dot(g,k%2==0?0xffc43a:0xf1985c,(1-.1*k)*trail,at,4-k*.38,3.2-.28*k);
            }
        }
        double r=8.94+3*offer+1.78*Beat(u,.337,.049);
        Dot(g,0xffb134,.25*fade,q,r*1.6,r*1.6);
        var points=new PointF[10];
        double tilt=-1.65+.21*Math.Sin(9*u)+3.2*(1-t);
        for(int i=0;i<points.Length;i++){
            double a=tilt+Math.PI*i/5,size=i%2==0?r:r*.56;
            points[i]=F(q+new V(Math.Cos(a)*size,Math.Sin(a)*size,0));
        }
        using(var gold=new SolidBrush(Tint(0xffe770,fade)))
        using(var rim=Ink(0xd77b27,fade,1.93)){
            g.FillPolygon(gold,points);g.DrawPolygon(rim,points);
        }
        Dot(g,0xfffbea,fade,q+new V(-2,-3.62,0),1.43,1.13);
        if(offer>.06){
            for(int i=-1;i<=1;i+=2){
                Dot(g,0x9b5029,fade*offer,q+new V(i*2.8,0,0),.92,1.43);
                Tick(g,q+new V(i*17,-2+i*4,0),3.88*offer,0xffbb37,fade*offer);
            }
            using(var grin=Ink(0xb66432,fade*offer,1.18))g.DrawArc(grin,(float)q.x-1.6f,(float)q.y+.4f,3.3f,2.8f,21,145);
        }
    }
}

internal sealed partial class Cat
{
    // Only the local mask above the forehead is relevant. Keep each row of
    // the hat clear of the canopy, including dangling lamps and spouts.
    V GestureHat(GraphicsPath outline)
    {
        int x=(int)((head.x+X0)*samples)-cropLeft,pad=39*samples;
        int l=Math.Max(xMin,x-pad),r=Math.Min(xMax,x+pad);
        int left=w,right=-1,top=h,stop=Math.Min(yMax,(int)((head.y+Y0+9)*samples)-cropTop);
        for(int y=yMin;y<=stop;y++){
            int a=l,b=r,row=y*w;
            while(a<=b&&(parts[row+a]<HBase||parts[row+a]>HGlow))a++;
            if(a>b)continue;
            while(b>a&&(parts[row+b]<HBase||parts[row+b]>HGlow))b--;
            left=Math.Min(a,left);right=Math.Max(b,right);top=Math.Min(top,y);
            if(outline!=null)outline.AddRectangle(new RectangleF((a+cropLeft)/(float)samples-X0-.9f,(y+cropTop)/(float)samples-Y0-.5f,
                (b-a+1)/(float)samples+1.8f,1+1f/samples));
        }
        return left>right?new V():new V(.5*(left+right+cropLeft*2)/samples-X0,(top+cropTop)/(double)samples-Y0,.5*(right-left+1)/samples);
    }
    // Live and studio rendering already have the fitted pose. Bind to the
    // solved paws so that short legs and lifted wrists carry the props too.
    void GestureProps(Graphics g,int v,int id,double seconds)
    {
        double length=CardGestures.Duration(v);
        if(!(seconds>0 && seconds<length)||!CardGestures.Fits(v,id,look))return;
        var view=new CardGestures.View{
            left=pawCenters[0],right=pawCenters[1],head=head,tip=CardSmartTip,
            mouth=head+face.Project(0,-5.44,19.68)*headSize,
            drum=Place(new V(0,14.84,35.3)),
            center=V.Mix(chest,hips,.41),roof=head.y-26.14,model=this,
            facing=Math.Sin(p.yaw),
            visible=Ease.Ramp(body.nose.z,-.32,.24)
        };
        if(myth==CardMyths.CloudWhale)view.mouth=head+face.Project(0,-4.61,24.57);
        if(myth==CardMyths.Griffin)view.mouth=head+face.Project(0,-5.12,25.4)*headSize;
        if(myth==CardMyths.Teapot)view.mouth=V.Mix(hips,head,.6)+body.Project(-40.48,15.28,1.47);
        if(v==CardGestures.Firefly||v==CardGestures.Conch){
            if(tide!=0)view.mouth=head+face.Project(0,-1.34,tideCrown.z);
            if(myth==CardMyths.Mimic)view.mouth=V.Mix(hips,head,.37)+body.Project(0,4.61,18.88);
            if(myth==CardMyths.Merling||myth==CardMyths.Yeti||myth==CardMyths.Kappa)
                view.mouth=head+face.Project(0,-4.77,22.86);
        }
        if(look.CardHead!=0&&(v==8||v==9||v==CardGestures.Firefly||v==CardGestures.Conch||v==CardGestures.Parasol)){
            using(var outline=v==CardGestures.Parasol?new GraphicsPath(FillMode.Winding):null){
                view.cap=GestureHat(outline);
                if(outline!=null&&outline.PointCount>0){
                    var state=g.Save();
                    try{
                        g.SetClip(outline,CombineMode.Exclude);
                        view.roof=Math.Min(view.roof,view.cap.y-4.11);
                        CardGestures.DrawProps(g,v,seconds/length,view);
                    }finally{g.Restore(state);}
                    return;
                }
            }
        }
        if(v==CardGestures.Parasol||v==8&&view.cap.z<=0&&(look.CardHead!=0||look.Hat!=HatType.None)){
            // Sample a few columns above the forehead only during a toss.
            // A hat becomes the new contact surface when it is worn.
            int cx=(int)Math.Round((head.x+X0)*samples)-cropLeft;
            int stop=Math.Min(yMax,(int)Math.Round((head.y+Y0)*samples)-cropTop);
            for(int y=Math.Max(yMin,0);y<stop;y++){
                int row=y*w;
                if(cx<4*samples||cx>=w-4*samples)break;
                if(parts[row+cx]==0&&parts[row+cx-4*samples]==0&&parts[row+cx+4*samples]==0)continue;
                double high=(y+cropTop)/(double)samples-Y0;
                if(v==CardGestures.Parasol)view.roof=Math.Min(view.roof,high-4.11);
                else view.head.y=Math.Min(head.y,high+16.64);
                break;
            }
        }
        CardGestures.DrawProps(g,v,seconds/length,view);
    }
}
#endif
