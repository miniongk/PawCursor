using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Pocket
{
    // Coordinates inside an original illustration are preserved. Only the joints are transformed.
    internal struct Joint
    {
        public double A,B,C,D,X,Y;
        public Joint(double px,double py,double degrees,double sx,double sy,double dx,double dy)
        {
            double t=degrees*(Math.PI/180),cs=Math.Cos(t),sn=Math.Sin(t);
            A=cs*sx; B=sn*sx; C=-sn*sy; D=cs*sy;
            X=px+dx-px*A-py*C; Y=py+dy-px*B-py*D;
        }
        public Joint With(Joint m)
        {
            return new Joint { A=A*m.A+C*m.B,B=B*m.A+D*m.B,C=A*m.C+C*m.D,D=B*m.C+D*m.D,
                               X=A*m.X+C*m.Y+X,Y=B*m.X+D*m.Y+Y };
        }
        public PointF Map(double x,double y)
        { return new PointF((float)(A*x+C*y+X),(float)(B*x+D*y+Y)); }
    }

    internal static partial class Art
    {
        static readonly Color Ink=PenKit.C(0x231b25);
        [ThreadStatic] static Joint[] matrices;
        [ThreadStatic] static PointF[] corners;
        static double Ease(double a,double b,double v) { return MathEx.Smooth(a,b,v); }

        // Accessories pivot around their actual attachment points, not around the screen origin.
        static Joint Animate(Piece p, Frame f, int id)
        {
            double k=p.Factor, direction=p.PinX<90 ? -1 : 1;
            double x=0,y=0,angle=0,sx=1,sy=1;
            double joy=f.Beat, sleepy=f.Drowse, air=MathEx.Sat(f.Height/30);
            double follow=f.Bend, beat=f.Sway;
            double blink=MathEx.Sat(f.Lid);
            double faceX=f.LookX*k*.59;
            double faceY=f.LookY*k*.49;
            if (id==13) { faceY*=.25; faceX*=.6; }
            switch(p.Kind)
            {
                case Kind.LeafL:
                case Kind.LeafR:
                case Kind.LeafC:
                    double side = p.Kind==Kind.LeafL ? -1 : p.Kind==Kind.LeafR ? 1 : 0;
                    // Alternating spring delays give each of the three leaves its own inertia.
                    double spread = 3.3*Math.Sin(f.Time*3.45) + 8.4*f.Landing - air*7.1 + sleepy*16 + 5.6*joy;
                    angle = follow*(side==0?1.02:.84) + side*spread + beat*5.8;
                    angle += 1.6*(Math.Sin(f.Time*4.2+side*.93)-Math.Sin(side*.93));
                    if(id==14 || id==15 || id==13) angle*=.55;
                    sy = 1-.075*f.Landing+.042*air+.038*f.Wake;
                    break;
                case Kind.White:
                case Kind.Iris:
                case Kind.Lens:
                case Kind.Brow:
                case Kind.Mouth:
                    x=faceX; y=faceY+1.3*k*sleepy;
                    if(p.Kind==Kind.White || p.Kind==Kind.Iris)
                    {
                        // Keep irises within their source whites. The glasses have their own layer.
                        double eyeRange=(id==29 || id==31 || id==32 || id==37) ? .48 : .89;
                        if(p.Kind==Kind.Iris)
                        {
                            x+=k*f.LookX*eyeRange;
                            y+=k*f.LookY*eyeRange*(1-blink)*.74;
                        }
                        sy=(1-.94*blink)*(1+.061*f.Wow-.08*f.Blush)*(1-.94*Ease(.6,.862,blink));
                        y+=blink*1.22*k;
                        // The star eyes and their lids must clear the high right lip.
                        if(id==2) y-=4.25*k;
                        if(id==3) y-=1.55*k;
                        if(id==0) y-=(4.25*f.Awe+1.55*f.Grin)*k;
                    }
                    else if(p.Kind==Kind.Brow) y-=k*(1.55*f.Wow+.8*joy+(id==3?1.55:0));
                    else if(p.Kind==Kind.Lens) y+=Math.Min(1.7,Math.Abs(follow)*.058)*k;
                    else
                    {
                        x*=.87;
                        if(id==2)
                        {
                            // Wow's asymmetric mouth opens DOWN from the upper lip
                            // (y=103 in the drawing), not around the tongue at y=124.
                            // The lip stays clear of the eyes even at full expression.
                            double open=.91+.054*joy+.069*f.Wow-.105*sleepy;
                            return new Joint(p.PinX,p.PinY-21*k,1.05*beat,.965,open,x,y+5*k);
                        }
                        if(id==3)
                            return new Joint(p.PinX,p.PinY-8*k,1.1*beat,1,
                                1+.09*joy+.06*f.Wow-.1*sleepy,x,y+2.45*k);
                        sy=1+joy*.15+f.Wow*.15-sleepy*.14;
                        y+=k*(f.Wow-.65*joy);
                        angle=1.45*beat;
                        if(id==4) sy+=f.Cheer*.16*Math.Sin(f.Time*16);
                    }
                    break;
                case Kind.FaceTrim:
                    x=faceX; y=faceY+1.3*k*sleepy; break;
                case Kind.RabbitEyes:
                    sy=1-.92*blink; x=4.7*faceX; y=2.7*faceY; break;
                case Kind.EarL:
                case Kind.EarR:
                    angle=follow*.48+direction*(5.7*joy+3.9*air+8.4*sleepy+4.9*f.Landing);
                    if(id==4) {angle*=.33;y=1.4*beat;}
                    if(id==23) angle+=direction*Math.Sin(f.Time*3)*2.25;
                    break;
                case Kind.Bell:
                    angle=MathEx.Clamp(-follow*.96+6*beat+2.5*Math.Sin(f.Time*4.6),-22,22);
                    break;
                case Kind.Hat:
                    angle=MathEx.Clamp(follow*.43+beat*3.5,-10,10)*k;
                    y=(-1.8*air-2.9*f.Wake+1.25*f.Landing)*k;
                    if(id==17 || id==35) { y=0; angle*=.35; }
                    break;
                case Kind.Tie:
                case Kind.Lapel:
                    angle=-.52*follow+4.2*beat;
                    sy=1+.097*air+.061*joy;
                    break;
                case Kind.WingL:
                case Kind.WingR:
                    double flap=Math.Sin(f.Time*(13+5.2*joy));
                    angle=direction*(flap*(6.1+19*air+9*joy)+.32*follow)*(1-sleepy);
                    sx=1+.13*flap*(1-sleepy);
                    break;
                case Kind.Tail:
                    angle=Math.Sin(f.Time*3.16)*(6+3.2*joy)-follow*.56;
                    if(id==32 || id==33) angle*=-1;
                    break;
                case Kind.ToyL:
                case Kind.ToyR:
                    angle=MathEx.Clamp(follow*.55-direction*beat*11+direction*joy*6,-19,19);
                    y=-1.5*joy;
                    break;
                case Kind.HandL:
                case Kind.HandR:
                    double extent = id==30 ? 60 : id==16 ? 28 : id==34 ? 32 : 13;
                    angle=-direction*(joy*.87+air*.33+f.Tuck*.36)*extent+beat*extent*.29;
                    if(id==30) angle=direction*(joy*.95+air*.24+f.Tuck*.27)*extent+beat*extent*.28;
                    y=-joy*(id==23?1.1:3.1);
                    break;
                case Kind.ShoeL:
                case Kind.ShoeR:
                    angle=direction*air*(10+8*f.Tuck)+beat*air*5;
                    x=-direction*air*(1+f.Tuck*1.8);
                    y=-air*(1.7+2.6*f.Tuck+direction*beat*.9);
                    break;
                case Kind.Flame:
                    angle=5.3*Math.Sin(f.Time*11.6)+4*Math.Sin(f.Time*6.24)+.36*follow;
                    sy=1+Math.Sin(f.Time*9.6)*.067;
                    break;
                case Kind.Light:
                    if(id!=15) sx=sy=1+.24*joy+.2*f.Wake;
                    break;
                case Kind.Star:
                    angle=follow*.52+beat*16;
                    sx=sy=1+.14*joy; break;
                case Kind.Fluff:
                    angle=-follow*.65+beat*4;
                    y=1.6*f.Landing-1.8*air;
                    break;
                case Kind.Badge:
                    angle=.24*follow;
                    break;
            }
            return new Joint(p.PinX,p.PinY,angle,sx,sy,x,y);
        }
        // Project attachment points using the same orientation as the printed face.
        // The shoes and the base stay planted until the spring has left the ground.
        static Joint Attachment(Piece p,Frame f,int id,View view)
        {
            Joint local=Animate(p,f,id);
            double side=p.PinX<90 ? -1 : 1, k=p.Factor;
            double z=0,angle=0,depth=0,sx=1,sy=1,dx=0,dy=0;
            double yaw=view.Turn, loss=1-Math.Sqrt(1-yaw*yaw), nod=view.Nod;
            // A hood turns with the face but less than its inner print. Rim and
            // aperture share one pivot so the moving opening never leaves a gap.
            bool dragon=id==5 || id==6;
            double reach=dragon ? 9.7 : id==4 ? 4.4 : id==8 ? 5 : id==7 ? 8.2 :
                id==9 ? 3.6 : (id>=10 && id<=12) ? 9.1 : id==14 ? 4 : id==15 ? 6 :
                id==16 ? 7 : id==23 ? 2 : id==34 ? 5 : id==36 ? 4.8 :
                id==39 ? 4 : 0;
            if(p.Kind==Kind.Opening || p.Kind==Kind.Core)
            {
                if(reach==0) return local;
                double midY=id==8 ? 103 : id==4 ? 80 : id==7 ? 79 : id==14 ? 71 :
                    id==15 ? 98 : id==16 ? 75 : id==23 ? 128 : id==36 ? 86 :
                    id==39 ? 107 : id>=10 && id<=12 ? 113 : 82;
                return new Joint(id==39 ? 78:90,midY,0,1-.135*loss,1,reach*yaw,reach*.6*nod).With(local);
            }
            switch(p.Kind)
            {
                case Kind.Hood:
                    return new Joint(p.PinX,p.PinY,-yaw*(id>=32 ? 2.5:1.1),1,1,
                        yaw*(id>=32 ? 3.1 : 1.45),nod*2.65+(id==32 || id==33 ? 1.7 : 0)).With(local);
                case Kind.Visor:
                    z=reach+1.4; depth=.55;
                    if(id>=32) z=6.1;
                    dy=nod*(z*.72)+(id==32 || id==33 ? 1.7 : 0);
                    if(id==9) dy-=1.35+4*loss+3.1*Math.Max(0,-nod);
                    return new Joint(p.PinX,p.PinY,yaw*(id>=32 ? -2.5 : 1.15),
                        1-loss*(id>=32 ? .11 : .245),1,z*yaw,dy).With(local);
                case Kind.Chest:
                    return new Joint(p.PinX,p.PinY,0,1-.26*loss,1,yaw*(dragon ? 8.2 : 7),nod*3).With(local);
                case Kind.Beard:
                    return new Joint(p.PinX,p.PinY,yaw*1.04,1-.077*loss,1,yaw*6.5,nod*1.35).With(local);
                case Kind.LeafL: case Kind.LeafR: case Kind.LeafC:
                    bool center=p.Kind==Kind.LeafC;
                    z=(center ? 5.3 : 1.8)*k+(id>=4 && id<=16 ? reach*.46 : 0);
                    angle=yaw*(center ? 2.1 : -2.25);
                    sx=1-loss*(center ? .36 : .49);
                    sy=1-nod*(center ? .22 : .13);
                    return new Joint(p.PinX,p.PinY,angle,sx,sy,z*yaw,
                        (dragon ? -3.9 : id==8 ? 0 : (1.42+loss*2.35)*k)+nod*z*.65).With(local);
                case Kind.EarL: case Kind.EarR:
                    z=id==4 ? -6 : id==23 ? -1 : -3.1;
                    depth=id==23 ? .14 : .49;
                    sx=1-.42*loss-.09*side*yaw;
                    angle=yaw*2.6;
                    break;
                case Kind.WingL: case Kind.WingR: case Kind.Tail:
                    z=-7;depth=.48;sx=1-loss*.34;break;
                case Kind.Tie: case Kind.Lapel:
                    z=id>=17 && id<=19 ? 17 : id==4 ? 7 : dragon ? 10.6 : 5;
                    depth=.51;sx=1-.38*loss;angle=yaw*3.1;break;
                case Kind.Bell: case Kind.ToyL: case Kind.ToyR:
                    z=id==34 ? 4 : dragon ? 5.1 : 3;depth=.24;sx=1-loss*.21; break;
                case Kind.Hat:
                    if(id==35) return new Joint(90,88,0,1-loss*.05,1,yaw*4,-1.8-3.5*loss-3*Math.Max(0,-nod)).With(local);
                    if(id==17)
                        return new Joint(119,65,yaw*2,1-loss*.24,1,4*yaw-loss*9,2.8+2.5*yaw+loss*4).With(local);
                    z=id==23 ? 1 : 6;
                    depth=.37;sx=1-loss*.22;angle=yaw*4;break;
                case Kind.Fluff: case Kind.Star:
                    z=2; depth=.32; break;
                case Kind.HandL: case Kind.HandR:
                    if(id==32 || id==33) return new Joint(p.PinX,p.PinY,side*(4+loss*9),1-.26*loss,1,
                        side*(1.5+loss*5.4),.9+Math.Abs(nod)*2).With(local);
                    z=id==30 ? -1 : dragon ? 5.1 : 2;
                    depth=id==30 ? .32 : .15;
                    sx=1-.27*loss-side*yaw*.076;break;
                case Kind.Nose:
                    z=24;depth=1; sx=1-loss*.45;break;
                default: return local;
            }
            dx=z*yaw-loss*(p.PinX-90)*depth;
            dy=nod*(view.CosY*z-yaw*(p.PinX-90)*depth);
            return new Joint(p.PinX,p.PinY,angle,sx,sy,dx,dy).With(local);
        }

        public static void DrawScene(Graphics g,Scene scene)
        {
            for(int i=0;i<scene.Count;i++)
            {
                Frame f=scene.Actor(i).Read();
                Draw(g,scene.Model(i),f,f.Foot.X,f.Foot.Y,scene.Unit);
            }
        }

        static void Lids(Graphics g,Piece p,Frame f,Joint m,double opacity)
        {
            double spread=p.HalfEyes;
            double k=p.Factor;
            double r=Math.Min(spread*.62,5.85*k);
            double arc=(-.62+1.14*Ease(.42,.80,f.Drowse))*r*opacity;
#if PAW_NATIVE_SCENE
            // Lids and the landing strokes both use a round cap and are
            // painted sequentially. ReleaseShadow owns the shared pen.
            Color color=PenKit.Fade(Ink,opacity);
            float thickness=(float)Math.Max(1.15,2.9*k);
            if(stroke==null)stroke=new Pen(color,thickness) { StartCap=LineCap.Round,EndCap=LineCap.Round };
            else { stroke.Color=color;stroke.Width=thickness; }
            var pen=stroke;
#else
            using(var pen=new Pen(PenKit.Fade(Ink,opacity),(float)(Math.Max(1.15,2.9*k))) { StartCap=LineCap.Round,EndCap=LineCap.Round })
#endif
            for(int i=-1;i<=1;i+=2)
            {
                double cx=p.PinX+i*spread,cy=p.PinY;
                var mid=m.Map(cx,cy);
                var l=m.Map(cx-r,cy); var t=m.Map(cx+r,cy);
                // The lid occupies the eye centre line after the open eye has collapsed.
                g.DrawBezier(pen,l,new PointF(l.X+(mid.X-l.X)*.55f,l.Y+(mid.Y-l.Y)*.55f+(float)arc),
                    new PointF(t.X+(mid.X-t.X)*.55f,t.Y+(mid.Y-t.Y)*.55f+(float)arc),t);
            }
        }

        public static void Draw(Graphics g,int id,Frame f,double x,double y,double unit,bool ground=true)
        {
            Figure model=Wardrobe.Get(id);
#if PAW_NATIVE_SCENE
            var outer=g.TransformElements;
            try {
#else
            var outer=g.Save();
#endif
            g.TranslateTransform((float)x,(float)y);
            g.ScaleTransform((float)unit,(float)unit);
            if(corners==null) corners=new PointF[3];
            if(matrices==null || matrices.Length<model.Pieces.Length) matrices=new Joint[model.Pieces.Length+4];
            double sy=1+.80*(f.ScaleY-1);
            double sx=1+.80*(f.ScaleX-1);
            if(id>=25 && id<=29) sx=Math.Min(1.162,sx);
            double turn=f.Tilt;
            bool shoe=(id==5 || id==6 || id==7 || id==14 || id==23 || id==30 || id==32 || id==33 || id==36);
            if(shoe) turn*=.41+.59*Ease(0,12,f.Height);
            double degrees=turn+f.Spin;
            double width=(model.Right-model.Left)*model.Scale;
            double height=(model.Bottom-model.Top)*model.Scale;
            double midX=model.MidX, midY=model.MidY;
            double lean=MathEx.Clamp(turn*.11,-2,2);
            var root=new Joint(midX,midY,degrees,model.Scale*sx,model.Scale*sy,lean-midX,-midY);
            var view=new View(id,f);
            double support=double.MinValue;
            // Project convex outlines onto the floor normal. Tilt, costume feet and squash
            // must all agree on the same lowest painted point. No vertical interpolation at rest.
            for(int i=0;i<model.Pieces.Length;i++)
            {
                Piece p=model.Pieces[i];
                if(OnFace(p.Kind)) continue;
                var m=root.With(Attachment(p,f,id,view));
                matrices[i]=m;
                foreach(var pt in p.Hull) support=Math.Max(support,m.B*pt.X+m.D*pt.Y+m.Y);
            }
            double depth=MathEx.Lerp(support,height*.5*sy,Ease(0,21,f.Height));
            depth=Math.Max(depth,support-.80*f.Height);
            if(ground) Shadow(g,width,f,sx);
            Impact(g,f,width);
            double topY=-depth-f.Height;
            for(int i=0;i<model.Pieces.Length;i++)
            {
                var m=matrices[i];
                m.Y+=topY;
                Piece p=model.Pieces[i];
                if(OnFace(p.Kind)) continue;
                var pixels=p.Kind==Kind.Core ? Shape(model,id).Render(f,view,degrees) : Dress(p);
                corners[0]=m.Map(p.X,p.Y);
                corners[1]=m.Map(p.X+p.Width,p.Y);
                corners[2]=m.Map(p.X,p.Y+p.Height);
                g.DrawImage(pixels,corners,new RectangleF(0,0,pixels.Width,pixels.Height),GraphicsUnit.Pixel);
            }
#if PAW_ANIMALS
            WornArt(g,id,model,f,topY);
#endif
            Accent(g,f,width,height,topY,id);
#if PAW_NATIVE_SCENE
            }finally{
                Wardrobe.FinishLoading();
                g.TransformElements=outer;
            }
#else
            g.Restore(outer);
#endif
        }
        public static void Release() { Wardrobe.Release(); ReleaseShadow(); }
    }
}
