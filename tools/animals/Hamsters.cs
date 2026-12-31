using System;
using System.Collections.Generic;

internal enum HamSize { Large,Medium,Small }
internal enum HamCoat { Standard,Solid,Belt,Splash,Pearl,Brows,Whiteface,Dapple,Whiteback }

internal sealed class HamsterShape
{
    internal readonly string Line,Zh,En;
    internal readonly HamSize Size;
    internal readonly double Body,Width,Head,Spine,Sniff;
    internal HamsterShape(string line,string zh,string en,HamSize size,double body,double width,double head,double spine,double sniff){
        Line=line;Zh=zh;En=en;Size=size;Body=body;Width=width;Head=head;Spine=spine;Sniff=sniff;
    }
    internal float Ratio{get{return Size==HamSize.Small?.67f:Size==HamSize.Medium?.84f:1f;}}
}
internal static partial class AnimalBook
{
    internal static float Scale(int id){
#if PAW_PACKS
        var package=PawCatalog.Get(id);
        if(package!=null)return package.Scale*Scale(package.Template);
#endif
        var a=Get(id);
        if(a==null)return 1;
        if(a.Ham!=null)return a.Ham.Ratio;
        switch(a.Kind){
            case "sparrow":return .8f;
            case "parrot":return .94f;
            case "crow":return 1.05f;
            case "chick":return .86f;
            case "weasel":return .93f;
            default:return 1;
        }
    }
    internal static int StartId{
        get{
#if PAW_ANIMAL_LAB && PAW_PACKS
            for(int i=0;i<Count;i++)if(Items[i].Guest==GroveKind.Squirrel)return First+i;
#endif
            for(int i=0;i<Count;i++)if(Items[i].Ham!=null)return First+i;
            return First;
        }
    }
    internal static List<List<int>> Lines(AnimalFamily group){
        var result=new List<List<int>>();
        if(!group.Tabs){result.Add(group.Presets);return result;}
        foreach(int id in group.Presets){
            var key=LineKey(id);
            List<int> line=result.Find(delegate(List<int> x){return LineKey(x[0])==key;});
            if(line==null){line=new List<int>();result.Add(line);}
            line.Add(id);
        }
        return result;
    }
}
internal static class HamsterMotion
{
    internal static void Move(Creature a,ref Posture p,double t,double run){
        // The weight shifts before the next diagonal pair takes over.
        double sway=Math.Sin(Ease.Tau*t),pulse=-Math.Cos(2*Ease.Tau*t);
        p.hips.x+=1.47*sway;p.chest.x-=1.14*sway;
        p.hips.y+=a.Bounce*pulse*.92;p.chest.y+=a.Bounce*pulse*.53;
        p.head.y+=a.Bounce*Math.Sin(Ease.Tau*(t*2-.12));
        p.head.z-=1.2+run*1.1;
        p.spreadL+=.075*sway;p.spreadR-=.065*sway;
        p.look.z+=.052*sway;
    }
    internal static void Rest(Creature a,ref Posture p,string state,double age){
        if(state=="knead"){
            p=Moves.Sit(age+.07,false);
            double eat=Ease.Window(age,.055,.352,2.128,2.53);
            double crunch=.71*Math.Sin(age*31);
            p.head.y-=(3.87+.64*crunch)*eat;p.head.z+=.8*eat;
            p.look.x*=1-.95*eat;p.look.y+=.139*eat;
            p.fl=V.Mix(p.fl,new V(5.83,28.28+crunch,26.82),eat);
            p.fr=V.Mix(p.fr,new V(-5.83,28.28-crunch,26.82),eat);
            p.cradle.y=eat;p.mouth+=eat*(.13+.11*crunch);
            p.happy+=eat*.236;p.earL+=.13*eat*Math.Sin(age*9.11);
            return;
        }
        if(state!="idle"&&state!="sit"&&state!="loading"&&state!="pet")return;
        double t=age*a.Ham.Sniff;
        double u=Ease.Fraction(t/4.2);
        double sniff=Ease.Window(u,.09,.15,.29,.34);
        double listen=Ease.Window(u,.58,.69,.74,.83);
        double bob=sniff*Math.Sin(t*33);
        p.head.y+=bob*.58+listen*1.81;
        p.head.z+=sniff*1.4+.55*bob;
        p.look.y-=.13*sniff+.09*listen;
        p.look.z+=.135*listen;p.earL+=.24*listen;p.earR+=.17*Ease.Pulse(u,.78,.08);
        if(state=="sit"){
            // Keep the forefeet close while nibbling, releasing them before
            // a pose change. The foot solver still owns both hind contacts.
            double nibble=Ease.Window(u,.25,.37,.57,.67);
            double q=.7*Math.Sin(32*t);
            p.fl=V.Mix(p.fl,new V(5.81,28.2+q,27.1),nibble);
            p.fr=V.Mix(p.fr,new V(-5.81,28.2-q,27.1),nibble);
            p.cradle.y=nibble;
            p.head.y-=5.2*nibble;p.head.z+=2.5*nibble;p.look.y+=.16*nibble;
            p.smile+=.45*nibble;p.happy+=.42*nibble;
        }
    }
}
internal sealed partial class Cat
{
    const int NosePink=60,Whisker=61,ButtonFoot=62,Seed=63,SeedLine=64;
    HamsterShape Ham{get{return animal==null?null:animal.Ham;}}
    void HamsterPose(){
        var shape=Ham;
        V original=p.HeadCenter;
        double normal=Ease.Ramp(p.head.y,23,42)*(1-p.tuck);
        double seated=Ease.Ramp(p.hips.y,23,14);
        // Shorten the torso without moving a planted paw or the contact
        // point of a swat. Match the two hind haunches to the breed.
        p.hips.z*=Ease.Mix(1,shape.Body,normal);
        p.chest.z*=Ease.Mix(1,shape.Body,normal);
        p.hips.y-=normal*4.33*(1-seated);
        p.chest.y-=normal*(4.6+1.2*seated);
        p.head.y-=normal*(9.53-.52*seated);
        p.head.z-=normal*((1-shape.Body)*15-1.42*(1-seated));
        if(p.groom!=0){
            int i=p.groom>0?0:1;
            p.Put(i,p.Foot(i)+(p.HeadCenter-original)*Math.Abs(p.groom));
        }
    }
    void HamsterTail(){
        if(animal.Tail==TailType.Nub){
            var root=hips-body.nose*(Ham.Width-.45+stand*.42)-body.up*1.4;
            Round(AboveFloor(root,animal.Fluff),animal.Fluff,Tail+Segments);
            return;
        }
        V origin=hips-body.nose*11;
        V sideways=body.side*(.33*Math.Sin(beat*3.2)+.22);
        for(int j=0;j<=Segments;j++){
            double t=j/(double)Segments;
            double r=animal.Fluff*(1-.64*t);
            V q=origin+(sideways*t-body.nose)*(t*animal.Length)-body.up*(Math.Sin(t*1.9)*9);
            tail[j]=AboveFloor(q,r);
            Round(tail[j],r,Tail+j);
        }
    }
    void HamsterTorso(){
        double thick=Ham.Width*(1-.12*p.tuck);
        // Follow the spine and gravity separately. Sitting raises the
        // shoulders, but it must not rotate a skirt into a flat tail.
        double loft=look.Long?1.95*(1-.45*p.tuck):0;
        for(int i=0;i<=6;i++){
            double t=i/6.0;
            double r=thick*(.962+.068*Math.Sin(t*4.35))+loft*(1-.53*t);
            V q=V.Mix(hips,chest,t);
            double depth=r*(.96+.024*stand);
            double lift=q.Dot(Axes.Camera.up)-p.offset.y;
            double low=Math.Min(r*.943,Math.Max(lift-.38,r*.51));
            double high=r*.957+.45*loft;
            double half=(low+high)*.5;
            Oval(q+Axes.Camera.up*(high-half),body,r,half,depth,Trunk);
        }
        Round(V.Mix(chest,head,.48),14.86,Trunk);
        if(!look.Long)return;
        // A halo of locks starts *inside* the fur, flows along the rib
        // cage, then hangs towards the paws. Keep the wrist arcs clear.
        V up=Axes.Camera.up;
        V back=body.nose*(-1);
        double volume=1-.49*p.tuck;
        for(int n=-1;n<=1;n+=2){
            for(int j=0;j<6;j++){
                double u=j/5.0,t=.84*Math.Max(0,1-u*2.18);
                double a=Math.Max(0,u-.42)*2.42;
                V outwards=body.side*(n*Math.Cos(a))+back*Math.Sin(a);
                V root=V.Mix(hips,chest,t);
                double r=thick*(.965+.05*Math.Sin(t*4.35))+loft;
                double swish=.51*Math.Sin(3.7*beat-u*4+n);
                double fall=6.62+3.64*u+2.05*Math.Cos(j*3.45)+swish;
                V start=root+outwards*(r*.71)+up*6.26;
                V end=root+outwards*(r+volume*(.93+1.07*Math.Cos(j*3.73)))+
                    back*((5.8-4.5*u)*(1-.57*stand))-up*(fall*volume);
                end+=up*Math.Max(0,5.92+p.offset.y-end.Dot(up));
                V axis=(start-end).Unit(up);
                V lateral=axis.Cross(outwards).Unit(body.nose);
                Axes frame=new Axes(lateral,axis,lateral.Cross(axis));
                V mid=V.Mix(start,end,.456)+outwards*1.15;
                double half=(end-start).Length*.52;
                Oval(mid,frame,6.94*volume,half+1.89,5.32*volume,Trunk);
                Oval(V.Mix(mid,end,.68),frame,4.94*volume,half*.55+1.78,3.45*volume,Trunk);
            }
        }
    }
    void HamsterFeet(){
        for(int i=0;i<4;i++){
            double side=i%2==0?1:-1;
            V q=paws[i],a=(i<2?chest:hips)+body.side*(side*(i<2?10:12));
            V hinge=V.Mix(a,q,.49)+body.side*(side*6.75)-body.up*4;
            if(i<2&&side*p.groom>0)hinge=knees[i]+body.side*(side*3);
            if(i<2&&(q-a).Length>19)hinge=V.Mix(hinge,knees[i]+body.nose*2,.72);
            for(int j=0;j<=12;j++){
                double t=j/12.0;
                Round(V.Quad(a,hinge,q,t),(i<2?9.25:11.75)*(1-t)+3.92*t,Leg+i);
            }
            var basis=pawAxes[i];
            V paw=pawCenters[i]+basis.nose*(i<2?1.3:1.9);
            if(i>=2)paw+=body.side*(side*4.19*(1-p.tuck));
            Oval(paw,basis,i<2?4.95:5.45,4.1,i<2?6.6:7.31,Tip+i);
            for(int k=-1;k<=1;k++){
                Round(paw+basis.nose*(5.35-Math.Abs(k)*.6)+basis.side*(k*2.69),1.77,ButtonFoot);
            }
        }
    }
    void Snack(){
        double n=Ease.Ramp(p.cradle.y,.54,.928);
        if(n<.06)return;
        V middle=V.Mix(paws[0],paws[1],.5)+body.nose*5.65+body.up*2.23;
        // Rotation follows the actual grip, including the mirrored pose.
        double turn=.24*p.cradle.z*(p.fl.y-p.fr.y);
        Axes f=body.Turn(.119,-.323,.16*Math.Sin(beat*11.43)+turn);
        Oval(middle,f,3.92*n,5.47*n,2.13*n,Seed);
        Oval(middle+f.nose*(2.04*n),f,1.03*n,4.51*n,.59*n,SeedLine);
    }
    void HamsterFace(){
        V r=Posture.SkullRadii*headSize;
        Oval(head,face,r.x,r.y*1.034,r.z,Skull);
        double compact=1-p.tuck*.26;
        for(int n=-1;n<=1;n+=2){
            EarPair(n);
            double cheek=(animal.Cheek+2.9*Ease.Limit(n*p.cradle.x))*(1-.51*Ease.Limit(n*p.groom));
            V c=head+face.Project(n*12.2,-5.6,5.4)*headSize;
            Oval(c,face,(8.82+cheek)*headSize*compact,(8.74+.44*cheek)*headSize,11*headSize,Skull);
            if(look.Long){
                // Downward swept cheek fur. Shorter next to a grooming paw.
                double span=(1-.72*Ease.Limit(n*p.groom))*compact;
                for(int i=0;i<3;i++){
                    double y=1.42-i*2.9;
                    V root=c+face.Project(n*(9.37-.65*i-.59*i*i),y,-.25)*headSize;
                    var brush=face.Turn(n*(.83-.06*i),-.24,n*(-.22-.105*i));
                    Oval(root,brush,6.82*span,4.36*span,5.05*span,Skull);
                    Oval(root+brush.side*(n*(3.29-.53*i)*span)-face.up*.91,brush,
                        4.51*span,2.96*span,3.97*span,Skull);
                }
            }
            V pad=head+face.Project(n*2.83,-5.76,15.26)*headSize;
            Oval(pad,face,5.12*headSize,4.69*headSize,(3.49+animal.Nose*.46)*headSize,Skull);
        }
        double pulse=.28*Math.Sin(beat*22)*Ease.Ramp(p.open,.15,.9);
        V tip=head+face.Project(0,-3.14+pulse,18.79+animal.Nose*.46)*headSize;
        Oval(tip,face,2.24*headSize,1.56*headSize,1.66*headSize,NosePink);
    }
    // Distances are in local coat coordinates. Feather the dye, never
    // the final frame, so a limb or the eye crossing it stays in focus.
    static double Felt(double d,double width){
        return Ease.Ramp(d,1+width,1-width);
    }
    int HamsterBodyInk(V q){
        V d=q-hips;
        double t=d.Dot(bodyFwd)*invLen,x=d.Dot(bodyAcr),h=d.Dot(brow);
        double side=Math.Abs(x);
        double edge=look.Long?1.32:1;
        double spine=Ham.Spine;
        // Both gradients are saturated past these extrema, for short and
        // long coats. Avoid a cosine and several interpolations per sample.
        // Highest pulse: -3.58+3.25+2.83+4.05*1.32. Lowest edge: -3.58-3.25-3.21*1.32.
        int c;
        if(h>=8)c=RGB(fur);
        else if(h<=-11.1)c=RGB(muzzle);
        else{
            double border=-3.58+(spine>=3?3.25:2.09)*Math.Cos(t*8.21+.6);
            double feather=3.21*edge;
            c=Blend(muzzle,fur,Ease.Ramp(h,border-feather,border+feather));
            if(spine>0)c=Blend(c,stripe,.235*Ease.Pulse(h,border+2.83,4.05*edge));
        }
        switch(animal.Stock){
            case HamCoat.Belt:
                double belt=Math.Abs(t-.455+.046*Math.Sin(.24*x)+.002*h);
                c=Blend(c,muzzle,Ease.Ramp(belt,.341,.154));break;
            case HamCoat.Dapple:
            case HamCoat.Splash:
                // Soft, asymmetric saddle and shoulder spots defined in 3D.
                // The opposite flank must never inherit a projected patch.
                double back=Ellipse(t-.06+.005*h,h-11.2,.543,15.7)+(x-9)*(x-9)/487;
                double left=Ellipse(t-.74+.005*x,h-5.8,.412,12.2)+(x+13)*(x+13)/346;
                double cap=Ellipse(t-.76,h-15,.223,8.5)+(x-12.3)*(x-12.3)/157;
                double ink=Felt(Math.Min(back,Math.Min(left,cap)),.369*edge);
                c=Blend(c,stripe,ink*.95);break;
            case HamCoat.Pearl:
                c=Blend(c,stripe,.115*Ease.Pulse(t,.38,.6)*Ease.Ramp(h,-1,5));break;
        }
        if(spine>0&&h>1&&animal.Stock!=HamCoat.Solid&&side<spine*1.06+2.05*edge){
            double w=spine*(.93+.12*Ease.Pulse(t,.43,.65));
            double mask=Ease.Ramp(side,w+2.05*edge,w*.38)*Ease.Ramp(h,1,8);
            c=Blend(c,stripe,mask*(animal.Stock==HamCoat.Pearl?.41:.92));
        }
        if(look.Print==PrintType.Belt)c=Blend(c,overlayPaint,Ease.Ramp(Math.Abs(t-.51+.003*h),.407,.213));
        if(look.Print==PrintType.Dapple){
            double a=Ellipse(t-.24,h-6,.334,9.86)+(x+15)*(x+15)/221;
            double b=Ellipse(t-.76,h-9,.34,11.33)+(x-13)*(x-13)/237;
            c=Blend(c,overlayPaint,Felt(Math.Min(a,b),.46*edge));
        }
        return c;
    }
    int HamsterMask(double x,double y,double z){
        double u=Math.Abs(x);
        bool brow=animal.Stock==HamCoat.Brows,spot=animal.Stock==HamCoat.Splash;
        double edge=look.Long?1.27:1;
        int c=fur;
        if(Ham.Spine>0&&y>1&&animal.Stock!=HamCoat.Solid&&u<Ham.Spine*1.07+1.93*edge){
            double w=Ham.Spine*(.5+.56*Ease.Ramp(y,3,12));
            c=Blend(c,stripe,Ease.Ramp(u,w+1.93*edge,w*.36)*Ease.Ramp(y,1,10)*(animal.Stock==HamCoat.Pearl?.39:.9));
        }
        double front=Ease.Ramp(z,-5.45,6.37);
        if(front<=0)return c;
        // A single curved mask runs under both eyes and around the nose.
        double cheeks=-5.46+.176*u+3.8*Ease.Ramp(u,10,2);
        double chin=Ease.Ramp(y,cheeks+2.18*edge,cheeks-1.86*edge);
        c=Blend(c,muzzle,chin*front);
        if(animal.Stock==HamCoat.Solid||animal.Stock==HamCoat.Pearl){
            c=Blend(c,stripe,.216*Ease.Ramp(u,15.4,20.4)*Ease.Ramp(y,-2,2)*front);
        }else if(spot || animal.Stock==HamCoat.Dapple){
            double a=Ellipse(x+10.18+.235*y,y-5.4,9.86,11.75);
            double b=Ellipse(x-11.37+.17*y,y-11,7,6.9);
            double flank=Ease.Ramp(z,-2.36,8.2);
            double paint=Felt(Math.Min(a,b),.369*edge)*flank;
            c=Blend(c,stripe,.935*paint);
        }else if(animal.Stock==HamCoat.Whiteface)c=Blend(c,muzzle,Ease.Ramp(z,-.5,8.82));
        else if(Ham.Size==HamSize.Large){
            double line=Math.Abs(u-17.2-y*.43);
            c=Blend(c,stripe,.54*Ease.Ramp(line,3.74,.32)*Ease.Window(y,-6.3,-4.1,1.1,5.4)*front);
        }
        if(brow||spot&&Ham.Size==HamSize.Small)
            c=Blend(c,muzzle,Felt(Ellipse(u-9.4,y-8.05+.18*(u-9.4),5.36,2.21),.8)*front);
        if(look.Print==PrintType.Brows){
            double dx=u-9.03;
            double shape=Ellipse(dx,y-8.44+.17*dx+.048*dx*dx,5.78,1.89);
            c=Blend(c,overlayPaint,Felt(shape,.78)*front*Ease.Ramp(u,16,10.7));
        }
        if(look.Print==PrintType.Dapple)c=Blend(c,overlayPaint,Felt(Ellipse(x+10,y-6.7,8.5,8.5),.44*edge)*front);
        if(look.Print==PrintType.Belt)c=Blend(c,overlayPaint,Felt(Ellipse(x,y-10.2,2.85,5.04),.671)*front);
        if(y<-1.3&&z>1.5)c=Blend(c,peach,(.43+p.blush*.35)*front*Ease.Ramp(Ellipse(u-14,y+5.41,4.13,2.32),1.57,.06));
        return c;
    }
}
