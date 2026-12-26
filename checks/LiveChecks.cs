using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static class LiveChecks
    {
        static readonly Cue[] cues={ Cue.Pop,Cue.Love,Cue.Tumble,Cue.Cheer,Cue.Wave,Cue.Nap };
        static readonly int[] times={ 16,27,21,22,23,120 };

        static void Check(bool ok,string message) { Verify.Check(ok,message); }

        static void Pixels(Bitmap image,int[] pixels)
        {
            int w=image.Width,h=image.Height;
            var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try
            {
                for(int y=0;y<h;y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*w,w);
            }
            finally { image.UnlockBits(data); }
        }

        // Render the same scene as Studio. For the expression tests change only the
        // face and leave the transform, contact, clock and particles identical.
        static int Render(Scene scene,Bitmap image,int[] pixels,Frame? expression=null)
        {
            using(var g=Graphics.FromImage(image))
            {
                PenKit.Quality(g);
                g.Clear(Color.Transparent);
                if(expression.HasValue)
                {
                    var f=expression.Value;
                    Art.Draw(g,scene.Model(0),f,f.Foot.X,f.Foot.Y,scene.Unit);
                }
                else Art.DrawScene(g,scene);
            }
            Pixels(image,pixels);
            int w=image.Width;
            int hash=17,solid=0,soft=0;
            for(int i=0;i<pixels.Length;i++)
            {
                int p=pixels[i],a=(int)((uint)p>>24);
                hash=unchecked(hash*31+p);
                if(a==0) continue;
                if(a==255) solid++; else soft++;
                if(a>=8 && (i<w || i>=pixels.Length-w || i%w==0 || i%w==w-1))
                    throw new InvalidOperationException("Clipped live frame "+scene.Selection+" at "+scene.Time);
            }
            Check(solid>scene.Count*1300 && soft>120,"Missing live silhouette "+scene.Selection);
            if(scene.Count==5)
            {
                for(int i=0;i<5;i++)
                {
                    Frame f=scene.Actor(i).Read();
                    int id=scene.Model(i);
                    int x=(int)f.Foot.X,y=(int)(f.Foot.Y-(f.Height+.5*Wardrobe.Height(id))*scene.Unit);
                    Check(id==Wardrobe.FirstBall+i && (uint)pixels[y*w+x]>>24==255,"Missing ball "+i);
                }
            }
            return hash;
        }

        static void CheckFace(Scene scene,Bitmap image,int[] rest,int[] pixels)
        {
            for(int pass=0;pass<2;pass++)
            {
                Frame f=scene.Actor(0).Read();
                if(pass==0) f.Lid=1;
                else { f.LookX=1; f.LookY=-.5; }
                Render(scene,image,pixels,f);
                int changed=0,opaque=0;
                for(int i=0;i<pixels.Length;i++)
                {
                    if(((uint)rest[i]>>24)==255) opaque++;
                    if(pixels[i]!=rest[i]) changed++;
                }
                Check(changed>=16 && changed<opaque/2,"Expression failed or moved entire body "+scene.Selection);
            }
        }

        static Scene Start(int id,Size size)
        {
            var scene=new Scene();
            var viewport=new RectangleF(0,0,size.Width,size.Height);
            scene.Start(id,id==Shelf.AllFive ? 2 : 1.5,viewport,new Vec(size.Width*.5,size.Height*.5),true);
            return scene;
        }

        static int Distance(int[] left,int[] right)
        {
            int error=0;
            for(int i=0;i<left.Length;i++)
            {
                int a=left[i],b=right[i];
                if(a==b) continue;
                for(int c=0;c<32;c+=8) error+=Math.Abs(((a>>c)&255)-((b>>c)&255));
            }
            return error;
        }

        // IDs 2 and 3 remain usable by the renderer as reference art. Hold the
        // pose, light and camera still within each comparison.
        static void Expressions(Bitmap image,int[] neutral,int[] actual)
        {
            Scene classic=Start(0,image.Size);
            var sources=new[] { Start(2,image.Size),Start(3,image.Size) };
            var references=new[] { new int[actual.Length],new int[actual.Length] };
            foreach(int direction in new[] { 0,-1,1 })
            {
                Frame rest=classic.Actor(0).Read();
                rest.Yaw=direction*45;
                rest.Pitch=direction*12;
                int original=Render(classic,image,neutral,rest);
                for(int i=0;i<2;i++)
                {
                    Check(sources[i].Model(0)==2+i,"Expression reference was remapped to Classic");
                    Render(sources[i],image,references[i],rest);
                }
                for(int i=0;i<2;i++)
                {
                    Frame peak=rest;
                    if(i==0) peak.Awe=1;
                    else peak.Grin=1;
                    Render(classic,image,actual,peak);
                    int expected=Distance(actual,references[i]);
                    Check(expected<Distance(actual,neutral) && expected<Distance(actual,references[1-i]),
                        "Classic does not match expression artwork "+(2+i)+" direction "+direction);
                    Check(Render(classic,image,actual,rest)==original,"Expression remained on Classic after reset");
                }
            }
        }

        public static void Artwork()
        {
            Check(Wardrobe.Group==Shelf.AllFive && Wardrobe.Count==Shelf.Count && Wardrobe.FirstBall==25,
                "Animated catalog and gallery disagree");
            var single=new Size(260,330);
            int layers=0,first=0;
            var seen=new HashSet<int>();
            foreach(bool group in new[] { false,true })
            using(var image=new Bitmap(group?680:single.Width,single.Height,PixelFormat.Format32bppPArgb))
            {
                var rest=new int[image.Width*image.Height];
                var pixels=new int[rest.Length];
                if(!group) Expressions(image,rest,pixels);
                var pointer=new Vec(image.Width*.5,image.Height*.5);
                for(int id=group?Wardrobe.Group:0;id<(group?Wardrobe.Count:Wardrobe.Group);id++)
                {
                    Scene scene=Start(id,image.Size);
                    int signature=Render(scene,image,rest);
                    if(id==0) first=signature;
                    Check(seen.Add(signature),"Duplicate animated model "+id);
                    if(!group)
                    {
                        Figure model=Wardrobe.Get(id);
                        var kinds=new HashSet<Kind>();
                        int cores=0;
                        foreach(var part in model.Pieces)
                        {
                            Check(part.Pixels.Width>0 && part.Pixels.Height>0 && part.Hull.Length>1 &&
                                Enum.IsDefined(typeof(Kind),part.Kind),"Incomplete layer "+id);
                            kinds.Add(part.Kind);
                            if(part.Kind==Kind.Core) cores++;
                            layers++;
                        }
                        Check(cores==1,"Expected one Core layer in "+id+", found "+cores);
                        Check(kinds.Contains(Kind.White) && kinds.Contains(Kind.Mouth),"Missing face layers "+id);
                        CheckFace(scene,image,rest,pixels);
                    }
                    var poses=new HashSet<int> { signature };
                    for(int k=0;k<cues.Length;k++)
                    {
                        Cue cue=cues[k];
                        scene=Start(id,image.Size);
                        scene.Act(cue,1);
                        for(int frame=0;frame<times[k];frame++) scene.Step(1.0/60,pointer,false);
                        Check(cue==Cue.Nap ? scene.Sleeping : scene.Actor(0).Playing==cue,
                            "Failed to trigger "+cue+" on "+id);
                        Check(poses.Add(Render(scene,image,pixels)),"Duplicate action frame "+cue+" on "+id);
                    }
                }
            }
            Check(layers>=376,"Unexpected reduction in the original layer count: "+layers);
            Art.Release();
            Art.Release();
            using(var image=new Bitmap(single.Width,single.Height,PixelFormat.Format32bppPArgb))
                Check(Render(Start(0,single),image,new int[single.Width*single.Height])==first,"Parts reload");
            Console.WriteLine("PASS  40 source figures with one Core each, {0} parts, both face references, blinks and gaze, five-ball scene, 246 action frames, reload",layers);
        }

        // Verify the native bitmap is reused at fixed scale and released on disposal.
        // The caller also compares process-level GDI handles over repeated lifetimes.
        public static void Present(Overlay overlay,Rectangle area)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            FieldInfo surface=typeof(Overlay).GetField("bitmap",flags);
            var scene=new Scene();
            var pointer=new Vec(area.Left+800,area.Top+430);
            foreach(int id in new[] { 0,Wardrobe.Group,23 })
            foreach(double scale in new[] { .78,1.52,2.2 })
            {
                scene.Start(id,scale,area,pointer,false);
                scene.Act(id==Wardrobe.Group ? Cue.Wave : Cue.Tumble,1);
                Bitmap first=null;
                for(int frame=0;frame<8;frame++)
                {
                    scene.Step(1.0/20,pointer,false);
                    overlay.PlaceScene(scene,0);
                    var bitmap=(Bitmap)surface.GetValue(overlay);
                    Rectangle box=Overlay.SceneBounds(scene);
                    Check(bitmap.Size==box.Size && bitmap.GetPixel(0,0).A==0,"Overlay bounds or alpha");
                    if(frame==0)
                    {
                        first=bitmap;
                        var f=scene.Actor(0).Read();
                        int x=(int)(f.Foot.X-box.Left);
                        int y=(int)(f.Foot.Y-box.Top-Wardrobe.Height(scene.Model(0))*.5*scene.Unit);
                        Check(bitmap.GetPixel(x,y).A>200,"Empty PlaceScene surface");
                    }
                    else Check(Object.ReferenceEquals(first,bitmap),"DIB reallocated at fixed scale");
                }
            }
        }

        // Validate the actual synthesized bytes without opening an audio device.
        public static void Audio()
        {
            var distinct=new HashSet<int>();
            for(int id=0;id<5;id++)
            {
                byte[] wave=Foley.Synthesize(id);
                using(var reader=new BinaryReader(new MemoryStream(wave,false)))
                {
                    Check(reader.ReadInt32()==0x46464952 && reader.ReadInt32()==wave.Length-8 &&
                        reader.ReadInt32()==0x45564157 && reader.ReadInt32()==0x20746D66 && reader.ReadInt32()==16,
                        "RIFF header "+id);
                    Check(reader.ReadInt16()==1 && reader.ReadInt16()==1 && reader.ReadInt32()==22050 &&
                        reader.ReadInt32()==44100 && reader.ReadInt16()==2 && reader.ReadInt16()==16 &&
                        reader.ReadInt32()==0x61746164 && reader.ReadInt32()==wave.Length-44,"PCM header "+id);
                    int count=(wave.Length-44)/2,hash=17,peak=0;
                    long energy=0;
                    Check(count>2205 && count<6615 && wave.Length==44+2*count,"Foley duration "+id);
                    for(int i=0;i<count;i++)
                    {
                        int sample=reader.ReadInt16();
                        if(i==0 || i==count-1) Check(Math.Abs(sample)<=1,"Unfaded endpoint "+id);
                        peak=Math.Max(peak,Math.Abs(sample));
                        energy+=sample*sample;
                        hash=unchecked(hash*31+sample);
                    }
                    Check(peak<32767 && energy/count>100 && distinct.Add(hash),"Silent, clipped or duplicate Foley "+id);
                }
            }
            Console.WriteLine("PASS  five distinct Foley WAVs, mono PCM, sample rate, length, signal, fades, no playback");
        }
    }
}
