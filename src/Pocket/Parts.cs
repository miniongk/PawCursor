using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Pocket
{
    // The order of these values is also the binary format used by tools/bake.cjs.
    internal enum Kind
    {
        Fixed, LeafL, LeafR, LeafC, White, Iris, Brow, Mouth, Lens, EarL, EarR, WingL, WingR, Bell,
        Hat, Tie, Tail, ToyL, ToyR, HandL, HandR, ShoeL, ShoeR, Flame, Light, Star, Fluff, Rim,
        RabbitEyes, Lapel, Badge, Core, FaceTrim, Nose, Opening, Visor, Chest, Hood, Beard
    }

    internal sealed class Piece : IDisposable
    {
        public readonly Kind Kind;
        public readonly double X,Y,Width,Height,PinX,PinY,Factor,HalfEyes;
        public readonly PointF[] Hull;
        public readonly Bitmap Pixels;
        public Bitmap Coating;
        public Piece(BinaryReader r, int density)
        {
            Kind = (Kind)r.ReadInt32();
            int px=r.ReadInt32(), py=r.ReadInt32(), w=r.ReadInt32(), h=r.ReadInt32(), points=r.ReadInt32();
            if(w<1 || h<1 || w>180*density || h>180*density || points<2 || points>1400)
                throw new InvalidDataException("Invalid art bounds.");
            X=px/(double)density; Y=py/(double)density;
            Width=w/(double)density; Height=h/(double)density;
            PinX=r.ReadSingle(); PinY=r.ReadSingle();
            Factor=r.ReadSingle(); HalfEyes=r.ReadSingle();
            Hull=new PointF[points];
            for(int i=0;i<points;i++) Hull[i]=new PointF(r.ReadSingle(),r.ReadSingle());
            var pixels=r.ReadBytes(w*h*4);
            if(pixels.Length!=w*h*4) throw new EndOfStreamException();
            Pixels=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            var data=Pixels.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try
            {
                if(data.Stride!=w*4) throw new InvalidDataException("Image stride");
                Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
            }
            finally { Pixels.UnlockBits(data); }
        }
        public void Dispose() { if(Coating!=null) Coating.Dispose(); Pixels.Dispose(); }
    }

    internal sealed class Figure : IDisposable
    {
        public readonly Piece[] Pieces;
        public Art.Body Surface;
        public long LastUse;
        public readonly double Scale,Left,Top,Right,Bottom,MidX,MidY;
        public Figure(Stream input,int density)
        {
            using(var data=new DeflateStream(input,CompressionMode.Decompress,true))
            using(var r=new BinaryReader(data))
            {
                int n=r.ReadInt32();
                if(n<1 || n>128) throw new InvalidDataException("Invalid layer count.");
                Scale=r.ReadSingle();Left=r.ReadSingle();Top=r.ReadSingle();Right=r.ReadSingle();Bottom=r.ReadSingle();
                MidX=(Left+Right)*.5;MidY=(Top+Bottom)*.5;
                Pieces=new Piece[n];
                try { for(int i=0;i<n;i++) Pieces[i]=new Piece(r,density); }
                catch { Dispose(); throw; }
            }
        }
        public void Dispose()
        {
            if(Surface!=null) Surface.Dispose();
            foreach(var p in Pieces) if(p!=null) p.Dispose();
        }
    }

    internal static class Wardrobe
    {
        public const int FirstBall=25, Group=40, Count=41;
        static readonly Figure[] figures=new Figure[Group];
        static readonly long[] positions=new long[Group];
        static Stream resource;
        static int density;
        const int CacheLimit=8; // Five in formation plus the two demo characters and one spare.
        static int loaded;
        static long serial;
        static void Open()
        {
            resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Parts.bin");
            if(resource==null) throw new InvalidDataException("Missing Parts.bin");
            using(var r=new BinaryReader(resource,System.Text.Encoding.UTF8,true))
            {
                if(r.ReadInt32()!=0x344C5050 || r.ReadInt32()!=Group)
                    throw new InvalidDataException("Unexpected art format");
                density=r.ReadInt32();
                if(density<1 || density>4) throw new InvalidDataException("Art resolution");
                for(int i=0;i<Group;i++)
                {
                    int len=r.ReadInt32();
                    positions[i]=resource.Position;
                    if(len<1 || resource.Length-resource.Position<len) throw new InvalidDataException("Layer section length");
                    resource.Seek(len,SeekOrigin.Current);
                }
                if(resource.Position!=resource.Length) throw new InvalidDataException("Layer table");
            }
        }
        // All drawing occurs on the same UI thread. Inflate only the currently requested figures.
        public static Figure Get(int id)
        {
            if(id<0 || id>=Group) throw new ArgumentOutOfRangeException("id");
            if(figures[id]==null)
            {
                if(resource==null) Open();
                if(loaded==CacheLimit)
                {
                    int oldest=-1;
                    for(int i=0;i<Group;i++)
                        if(figures[i]!=null && (oldest<0 || figures[i].LastUse<figures[oldest].LastUse))
                            oldest=i;
                    figures[oldest].Dispose();
                    figures[oldest]=null;
                    loaded--;
                }
                resource.Position=positions[id];
                figures[id]=new Figure(resource,density);
                loaded++;
            }
            figures[id].LastUse=++serial;
            return figures[id];
        }
        public static double Width(int id)
        {
            if(id==Group) return 4*77 + Width(FirstBall);
            var shape=Get(id);
            return (shape.Right-shape.Left)*shape.Scale;
        }
        public static double Height(int id)
        {
            if(id==Group) return Height(FirstBall)+20;
            var shape=Get(id);
            return (shape.Bottom-shape.Top)*shape.Scale;
        }
        public static void Release()
        {
            for(int id=0;id<Group;id++)
            {
                if(figures[id]!=null) figures[id].Dispose();
                figures[id]=null;
            }
            if(resource!=null) resource.Dispose();
            resource=null;
            loaded=0;serial=0;
        }
    }
}
