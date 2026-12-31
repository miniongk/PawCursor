using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

namespace Pocket
{
    internal static partial class Art
    {
        [ThreadStatic] internal static PetLook[] StylePreview;
        [ThreadStatic] static PetLook? still;
        static PetLook Appearance(int id){
            return still??(StylePreview??Outfits.Fitting??Outfits.Saved)[Outfits.Figure+Shelf.Character(id)];
        }
        internal static Bitmap StyledPortrait(int id,PetLook value){
            var image=new Bitmap(216,216,PixelFormat.Format32bppPArgb);
            var before=still;
            try{
                still=value;
                using(var g=Graphics.FromImage(image)){
                    PenKit.Quality(g);
                    double w=Wardrobe.Width(id),h=Wardrobe.Height(id);
                    double u=171/Math.Max(w,h);
                    var f=new Frame{Time=1.3,ScaleX=1,ScaleY=1,Direction=1,Dust=2,Sparks=2,Hearts=2,Crown=2,SleepPuff=2};
                    Draw(g,id,f,108,111+h*u*.5,u,false);
                }
            }catch{image.Dispose();throw;}
            finally{still=before;}
            return image;
        }

        internal sealed partial class Body
        {
            PetLook outfit;
            uint[] baseline;
            void ChooseLook(){
                var next=Appearance(id);
                if(next.Equals(outfit))return;
                if(next[0]!=outfit[0]){
#if PAW_NATIVE_SCENE
                    // The compact chart stores colours, not per-pixel indices.
                    int count=front.Count;
#endif
                    if(baseline==null){
                        baseline=new uint[count];
                        for(int i=0;i<count;i++)baseline[i]=front[i].Color;
                    }
                    int target=next[0];
                    // Restore the unlit source before remapping so any number of
                    // changes is lossless. The UV face is projected afterwards.
                    for(int i=0;i<count;i++)front[i].Color=target==0?baseline[i]:TintBase(baseline[i],target);
                }
                outfit=next;initialized=false;
            }
            static uint TintBase(uint rgba,int color){
                int alpha=(int)(rgba>>24);
                if(alpha<4)return rgba;
                int r=(int)(rgba>>16&255),g=(int)(rgba>>8&255),b=(int)(rgba&255);
                int v=(r*3+g*6+b)*255/(10*alpha);
                if(v<22)return rgba;
                int k=(int)(alpha*(.78+.25*Ease(22,202,v)));
                int shade=(int)(alpha*.095*Ease(202,255,v));
                return (uint)(alpha<<24|Math.Min(alpha,((color>>16)&255)*k/255+shade)<<16 |
                    Math.Min(alpha,((color>>8)&255)*k/255+shade)<<8 | Math.Min(alpha,(color&255)*k/255+shade));
            }
            void StampSticker(){
                if(outfit.Print==PrintType.Natural)return;
                float unit=(float)(core.Width*.5),x=(float)core.PinX,y=(float)core.PinY;
                int col=outfit.Colour(Outfits.Figure+id,8);
                using(var paint=new SolidBrush(Color.FromArgb(col))){
                    for(int n=-1;n<=1;n+=2){
                        float xx=x+unit*.54f*n,yy=y+unit*.153f;
                        float s=.111f*unit;
                        if(outfit.Print==PrintType.Cheeks)
                            ink.FillEllipse(paint,xx-s*1.21f,yy-s*.72f,s*2.42f,s*1.44f);
                        else if(outfit.Print==PrintType.Freckles){
                            var points=new PointF[10];
                            for(int j=0;j<10;j++){
                                double a=(j-2.5)*Math.PI/5,r=s*(j%2==0?1.19:.58);
                                points[j]=new PointF(xx+(float)(r*Math.Cos(a)),yy+(float)(r*Math.Sin(a)));
                            }
                            ink.FillPolygon(paint,points);
                        }else{
                            for(int j=0;j<5;j++){
                                double a=j*.4*Math.PI;
                                ink.FillEllipse(paint,xx+s*(float)(.77*Math.Cos(a)-.55),yy+s*(float)(.77*Math.Sin(a)-.55),s*1.1f,s*1.1f);
                            }
                            ink.FillEllipse(Brushes.FloralWhite,xx-s*.45f,yy-s*.45f,s*.9f,s*.9f);
                        }
                    }
                }
            }
        }
        static void OvalGear(Graphics g,Color c,float x,float y,float w,float h,float angle){
            var state=g.Save();g.TranslateTransform(x,y);g.RotateTransform(angle);
            var r=new RectangleF(-w*.5f,-h*.5f,w,h);
            using(var brush=new LinearGradientBrush(r,PenKit.Mix(c,Color.White,.17),PenKit.Mix(c,Ink,.18),90))
            using(var pen=new Pen(PenKit.Mix(c,Ink,.36),1.1f)){
                g.FillEllipse(brush,r);g.DrawEllipse(pen,r);
            }
            g.Restore(state);
        }
        static void WornArt(Graphics g,int id,Figure model,Frame f,double topY){
            PetLook v=Appearance(id);
            if(v.Hat==HatType.None&&v.Collar==CollarType.None)return;
            int k=Array.FindIndex(model.Pieces,delegate(Piece p){return p.Kind==Kind.Core;});
            if(k<0)return;
            Piece p0=model.Pieces[k];Joint m=matrices[k];m.Y+=topY;
            var previous=g.Save();
            using(var mx=new Matrix((float)m.A,(float)m.B,(float)m.C,(float)m.D,(float)m.X,(float)m.Y))g.MultiplyTransform(mx);
            double scale=p0.Width/106;
            g.TranslateTransform((float)(p0.PinX+p0.Width*f.Yaw*.0018),(float)p0.PinY);
            g.ScaleTransform((float)scale,(float)scale);
            if(v.Hat!=HatType.None){
                Color c=Color.FromArgb(v.Colour(id+Outfits.Figure,6)),light=PenKit.Mix(c,Color.White,.64);
                var state=g.Save();
                g.TranslateTransform(-23,-42+(float)(f.Pitch*.13));g.RotateTransform(-21+(float)(f.Bend*.64));
                if(v.Hat==HatType.Leaf){
                    OvalGear(g,c,6,-6,21,10,-39);OvalGear(g,light,-6,-5,17,9,34);
                }else if(v.Hat==HatType.Beret){
                    OvalGear(g,PenKit.Mix(c,Ink,.22),0,0,35,11,0);
                    OvalGear(g,c,-2,-5,41,19,-3);OvalGear(g,light,-3,-15,5,4,0);
                    OvalGear(g,Color.LightGoldenrodYellow,8,-5,5,5,0);
                }else if(v.Hat==HatType.Knit){
                    OvalGear(g,c,0,-10,30,28,0);OvalGear(g,light,0,-24,12,12,0);
                    OvalGear(g,light,0,-1,36,11,0);OvalGear(g,c,-4,-1,7,5,0);
                }else BowGear(g,c,light,0,0);
                g.Restore(state);
            }
            if(v.Collar!=CollarType.None){
                Color c=Color.FromArgb(v.Colour(id+Outfits.Figure,7)),light=PenKit.Mix(c,Color.White,.64);
                float y=(float)(p0.Height*.338/scale);
                float width=(float)(p0.Height*.439/scale);
                using(var pen=new Pen(c,7.25f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                using(var edge=new Pen(PenKit.Mix(c,Ink,.38),9.17f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    using(var p=new GraphicsPath()){
                        p.AddBezier(-width,y-5,-width*.57f,y+5,width*.57f,y+5,width,y-5);
                        g.DrawPath(edge,p);g.DrawPath(pen,p);
                    }
                }
                if(v.Collar==CollarType.Scarf){
                    OvalGear(g,c,28,y,29,12,27);OvalGear(g,light,32,y+2,4,11,27);
                    OvalGear(g,c,16,y,15,14,0);
                }else if(v.Collar==CollarType.Bell){
                    OvalGear(g,PenKit.C(0xffbf38),0,y+3,15,14,0);OvalGear(g,Ink,.6f,y+6,3.6f,3.2f,0);
                }else if(v.Collar==CollarType.Bow)BowGear(g,c,light,0,y);
                else{
                    using(var b=new SolidBrush(c))
                        g.FillPolygon(b,new PointF[]{new PointF(-25,y-4),new PointF(26,y-4),new PointF(5,y+12)});
                    OvalGear(g,light,4,y+1,6,6,0);
                }
            }
            g.Restore(previous);
        }
        static void BowGear(Graphics g,Color c,Color light,float x,float y){
            OvalGear(g,c,x-10,y,19,17,16);OvalGear(g,c,x+10,y,19,17,-16);
            OvalGear(g,light,x,y,12,12,0);
        }
    }
}
