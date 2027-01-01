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
#if PAW_NATIVE_SCENE
        public bool Coated;
#else
        public Bitmap Coating;
#endif
        public Piece(BinaryReader r, int density, byte[] buffer)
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
            Pixels=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
#if PAW_NATIVE_SCENE || PAW_PORTABLE
            try
            {
                var data=Pixels.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try
                {
                    if(data.Stride!=w*4 || data.Scan0==IntPtr.Zero) throw new InvalidDataException("Image stride");
                    // Numeric reads do not prefetch. Inflate directly into this locked BGRA plane.
                    unsafe { r.BaseStream.ReadExactly(new Span<byte>((void*)data.Scan0,checked(w*h*4))); }
                }
                finally { Pixels.UnlockBits(data); }
            }
            catch { Pixels.Dispose(); throw; }
#else
            var data=Pixels.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try
            {
                if(data.Stride!=w*4) throw new InvalidDataException("Image stride");
                for(int pos=0;pos<w*h*4;)
                {
                    int read=r.Read(buffer,0,Math.Min(buffer.Length,w*h*4-pos));
                    if(read==0) throw new EndOfStreamException();
                    Marshal.Copy(buffer,0,IntPtr.Add(data.Scan0,pos),read);
                    pos+=read;
                }
            }
            finally { Pixels.UnlockBits(data); }
#endif
        }
        public void Dispose()
        {
#if !PAW_NATIVE_SCENE
            if(Coating!=null) Coating.Dispose();
#endif
            Pixels.Dispose();
        }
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
#if PAW_NATIVE_SCENE || PAW_PORTABLE
                const byte[] buffer=null;
#else
                // Reuse a bounded transfer buffer across the deflated layers.
                byte[] buffer=new byte[16384];
#endif
                try { for(int i=0;i<n;i++) Pieces[i]=new Piece(r,density,buffer); }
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
#if PAW_SPLIT
            resource=MediaStore.Open("Parts.bin");
#else
            resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Parts.bin");
#endif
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
#if PAW_NATIVE_SCENE || PAW_PORTABLE
        // Layout has already inflated every active body by the first paint.
        // Do not retain a verified copy of the other 39 costumes. Cache misses
        // reopen and revalidate the archive, never an unchecked file slice.
        internal static void FinishLoading()
        {
            if(resource==null)return;
            resource.Dispose();
            resource=null;
        }
#endif
        internal static Art.Body CachedBody(int id)
        {
            var figure=figures[id];
            return figure==null ? null : figure.Surface;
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
        // Call between draws, passing all still-active presentations.
        // A duet uses Classic and the group refers to its five individual balls.
        public static void Retain(params int[] selections)
        {
            if(selections.Length==0) { Release(); return; }
            for(int id=0;id<Group;id++)
            {
                if(figures[id]==null) continue;
                bool keep=false;
                foreach(int selected in selections)
                    if(id==selected || (selected==Group && id>=FirstBall && id<FirstBall+5) ||
                        (selected==Shelf.Classic && Shelf.IsExpression(id))) { keep=true; break; }
                if(keep) continue;
                figures[id].Dispose();
                figures[id]=null;
                loaded--;
            }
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
