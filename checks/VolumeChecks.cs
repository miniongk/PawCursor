using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static class VolumeChecks
    {
        const int Side=360;

        struct Mark
        {
            public double X,Y;
            public int Left,Right,Area;
            public double LeftArea,RightArea;
        }

        struct Face
        {
            public Mark Eyes,Mouth,Glasses;
        }

        // Change one expression at a time to locate its pixels in the actual
        // projected image. No test depends on the hue of the print or its lighting.
        sealed class Probe : IDisposable
        {
            readonly Bitmap image=new Bitmap(Side,Side,PixelFormat.Format32bppPArgb);
            readonly int[] normal=new int[Side*Side],closed=new int[Side*Side],other=new int[Side*Side];
            readonly int[] start=new int[Side*Side],columns=new int[Side];
            int id;

            public void Dispose() { image.Dispose(); }

            void Draw(Frame f,int[] target)
            {
                using(var g=Graphics.FromImage(image))
                {
                    PenKit.Quality(g);
                    g.Clear(Color.Transparent);
                    // Align with the illustration's 180-unit cell at two pixels per unit.
                    Figure model=Wardrobe.Get(id);
                    Art.Draw(g,id,f,2*model.MidX,2*model.Bottom,2/model.Scale);
                }
                var data=image.LockBits(new Rectangle(0,0,Side,Side),ImageLockMode.ReadOnly,image.PixelFormat);
                try
                {
                    for(int y=0;y<Side;y++) Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),target,y*Side,Side);
                }
                finally { image.UnlockBits(data); }
            }

            Mark Difference(int[] a,int[] b,string name)
            {
                var m=new Mark { Left=Side,Right=0 };
                Array.Clear(columns,0,Side);
                for(int i=0;i<a.Length;i++)
                {
                    int p=a[i],q=b[i];
                    if(p==q) continue;
                    if(Math.Abs((p&255)-(q&255))<6 && Math.Abs((p>>8&255)-(q>>8&255))<6 &&
                        Math.Abs((p>>16&255)-(q>>16&255))<6) continue;
                    int x=i%Side;
                    m.Left=Math.Min(m.Left,x);
                    m.Right=Math.Max(m.Right,x);
                    m.X+=x;
                    m.Y+=i/Side;
                    m.Area++;
                    columns[x]++;
                }
                Verify.Check(m.Area>8,"Missing "+name+" on model "+id);
                m.X/=m.Area;
                m.Y/=m.Area;
                // The midpoint shifts with perspective. Split the two eyes at
                // the least occupied column in the middle half of their span.
                int split=(m.Left+m.Right)/2;
                int margin=(m.Right-m.Left)/4;
                for(int x=m.Left+margin;x<=m.Right-margin;x++)
                    if(columns[x]<columns[split]) split=x;
                for(int x=m.Left;x<split;x++) m.LeftArea+=columns[x];
                m.RightArea=m.Area-m.LeftArea;
                return m;
            }

            static Frame Pose(double yaw,double pitch)
            {
                return new Frame { Yaw=yaw,Pitch=pitch,LookX=0,LookY=0,ScaleX=1,ScaleY=1,
                    Dust=2,Sparks=2,Hearts=2,Crown=2 };
            }

            // The star-eyed sprout has an off-centre, permanently open mouth.
            // Check the actual projected print, including antialiasing, rather
            // than assuming a fixed vertical gap in the flat drawing.
            public void WowClearance()
            {
                id=Shelf.Classic;
                int poses=0,minimum=Int32.MaxValue;
                int[] lips=new int[Side];
                foreach(double amount in new[]{.15,.4,.7,1.0})
                foreach(int yaw in new[] {-55,-30,0,30,55})
                foreach(int pitch in new[] {-16,0,16})
                for(int expression=0;expression<6;expression++)
                {
                    Frame f=Pose(yaw,pitch);
                    f.Awe=amount;
                    f.LookX=yaw/55.0; f.LookY=pitch/16.0;
                    if(expression==1 || expression>=3) f.Wow=1;
                    if(expression>=2) { f.Beat=1; f.Sway=expression==3 ? -1 : 1; }
                    if(expression==5) f.Lid=.35;
                    Draw(f,normal);
                    for(int x=0;x<Side;x++) { columns[x]=-1; lips[x]=Side; }
                    int eyeCount=0,mouthCount=0;
                    for(int i=0;i<normal.Length;i++)
                    {
                        uint p=(uint)normal[i];
                        if((p>>24)<224) continue;
                        int x=i%Side,y=i/Side;
                        // Only the white and blue of the open eyes have this
                        // much blue on the orange figure. The lip is dark ink.
                        if((p&255)>157) { columns[x]=y; eyeCount++; }
                        if((p>>16&255)<95 && (p>>8&255)<85 && (p&255)<86)
                        { lips[x]=Math.Min(lips[x],y); mouthCount++; }
                    }
                    Verify.Check(eyeCount>200 && mouthCount>175,"Incomplete star eyes or lip at "+amount);
                    for(int x=0;x<Side;x++) if(columns[x]>=0)
                        for(int u=Math.Max(0,x-6);u<=Math.Min(Side-1,x+6);u++)
                        {
                            int dy=Math.Max(0,lips[u]-columns[x]);
                            int d2=(u-x)*(u-x)+dy*dy;
                            minimum=Math.Min(minimum,d2);
                            Verify.Check(d2>=25,"Wow lip touching eye at "+yaw+"/"+pitch+", expression "+expression);
                        }
                    poses++;
                }
                Console.WriteLine("PASS  Wow star eyes and upper lip, {0} poses, closest separation {1:F1} px at 2x",poses,Math.Sqrt(minimum));
            }

            Face Measure(double yaw,double pitch)
            {
                Frame f=Pose(yaw,pitch);
                Draw(f,normal);
                f.Lid=1;
                Draw(f,closed);
                var result=new Face { Eyes=Difference(normal,closed,"eyes") };
                // The closed eyelids stay fixed as Wow opens the mouth.
                f.Wow=1;
                Draw(f,other);
                result.Mouth=Difference(closed,other,"mouth");
                if(id==26)
                {
                    f=Pose(yaw,pitch);
                    f.Bend=28; // glasses bounce, eyes and mouth stay put
                    Draw(f,other);
                    result.Glasses=Difference(normal,other,"glasses");
                }
                return result;
            }

            void Direction(Face rest,Face turn,Face nod,int sign)
            {
                string label=" model "+id+" direction "+sign;
                Verify.Check(sign*(turn.Eyes.X-rest.Eyes.X)>12 && sign*(turn.Mouth.X-rest.Mouth.X)>12,
                    "Eyes and mouth must turn even with LookX=0"+label);
                Verify.Check(sign*(nod.Eyes.Y-rest.Eyes.Y)>5 && sign*(nod.Mouth.Y-rest.Mouth.Y)>5,
                    "Eyes and mouth must pitch even with LookY=0"+label);
                if(id==26)
                    Verify.Check(sign*(turn.Glasses.X-rest.Glasses.X)>12 && sign*(nod.Glasses.Y-rest.Glasses.Y)>5,
                        "Glasses detached from face"+label);
                // Compare each eye with itself at rest, allowing asymmetric sources.
                double left=turn.Eyes.LeftArea/rest.Eyes.LeftArea;
                double right=turn.Eyes.RightArea/rest.Eyes.RightArea;
                double near=sign>0?left:right,far=sign>0?right:left;
                Verify.Check(far>0 && near>far*1.04,"Far eye did not foreshorten"+label+
                    " (near "+near+", far "+far+")");
            }

            void Extreme(Mark baseline,Mark side,int sign,string name)
            {
                // A mirrored copy on the hidden side would extend the changed
                // pixels across the centre or duplicate the feature's area.
                double back=sign>0 ? baseline.X-side.Left : side.Right-baseline.X;
                Verify.Check(back<3 && side.Area<1.25*baseline.Area,
                    "Back-facing "+name+" on model "+id+" direction "+sign);
            }

            public void Test(int model,Scene[] scenes,int slot)
            {
                id=model;
                Face rest=Measure(0,0);
                Array.Copy(normal,start,start.Length);
                for(int i=0;i<2;i++)
                {
                    int sign=i==0?-1:1;
                    // Use the live controller's turns without copying its angle limits.
                    double yaw=scenes[i].Actor(slot).Read().Yaw;
                    double pitch=scenes[i+2].Actor(slot).Read().Pitch;
                    Direction(rest,Measure(yaw,0),Measure(0,pitch),sign);
                    foreach(int vertical in new[] { -1,1 })
                    {
                        Face side=Measure(sign*180,vertical*90);
                        Extreme(rest.Eyes,side.Eyes,sign,"eyes");
                        Extreme(rest.Mouth,side.Mouth,sign,"mouth");
                        if(id==26) Extreme(rest.Glasses,side.Glasses,sign,"glasses");
                    }
                    // Reuse the exact same expression and lighting on both frames.
                    // Changing the view alone must invalidate the projected bitmap.
                    Draw(Pose(yaw,pitch),normal);
                    Draw(Pose(0,0),normal);
                    for(int p=0;p<normal.Length;p++)
                        if(normal[p]!=start[p])
                            throw new InvalidOperationException("Residual pixels on recentering model "+id);
                }
            }
        }

        public static void Run()
        {
            using(var wow=new Probe()) wow.WowClearance();
            var targets=new[] { new Vec(-3000,0),new Vec(3000,0),new Vec(0,-3000),new Vec(0,3000) };
            using(var probe=new Probe())
            foreach(int selection in new[] { 0,Wardrobe.Group })
            {
                var scenes=new Scene[targets.Length];
                for(int i=0;i<targets.Length;i++)
                {
                    var scene=scenes[i]=new Scene();
                    scene.Start(selection,1.5,new RectangleF(-500,-250,1000,500),new Vec(),true);
                    for(int j=0;j<45;j++) scene.Step(1.0/60,targets[i],false);
                }
                for(int slot=0;slot<scenes[0].Count;slot++) probe.Test(scenes[0].Model(slot),scenes,slot);
            }
            Console.WriteLine("PASS  projected sprout and five balls, yaw, pitch, eye foreshortening, glasses, back face and clean return");
        }
    }
}
