using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static partial class Art
    {
        // The front artwork is a material chart. At rest its coordinates are the exact
        // original drawing; under rotation each visible ray reads a different UV.
        internal static bool OnFace(Kind kind)
        {
            return (kind>=Kind.White && kind<=Kind.Lens) || kind==Kind.FaceTrim;
        }

        internal struct View
        {
            public readonly double CosY,SinY,CosP,SinP,Turn,Nod;
            public View(int id, Frame f)
            {
                // Keep the face within the aperture of its costume. A scarf, beard,
                // visor and brim all have different clearance on the supplied sheet.
                double side=.905, up=.94;
                Turn=Math.Sin(MathEx.Clamp(f.Yaw,-55,55)*Math.PI/180);
                Nod=Math.Sin(MathEx.Clamp(f.Pitch,-16,16)*Math.PI/180);
                switch(id)
                {
                    case 0: case 2: case 3:
                        // Leave room for the low, right-heavy mouth when looking down.
                        double corner=MathEx.Smooth(0,48,f.Yaw)*MathEx.Smooth(-1,13,f.Pitch);
                        double awe=id==0?f.Awe:id==2?1:0;
                        double grin=id==0?f.Grin:id==3?1:0;
                        side-=(.075+.19*corner)*awe+.075*grin;
                        up-=(.13+.35*corner)*awe+.13*grin;
                        break;
                    case 5: case 6: side=.51; up=.45; break;
                    case 7: case 11: side=.57; up=.51; break;
                    case 9: side=.45; up=f.Pitch<0 ? .09 : .55; break;
                    case 13: side=.49; up=.18; break;
                    case 23: side=.35; up=.63; break;
                    case 20: case 21: case 22: side=.74; break;
                    case 31: side=.75; break;
                    case 32: case 33: side=.39; up=.44; break;
                    case 34: case 26: side=.838; break;
                    case 35: side=.68; up=f.Pitch<0 ? .06 : .46; break;
                    case 37: case 38: side=.7; up=.53; break;
                    default: if(id>3 && id<17) { side=.69; up=.68; } break;
                }
                double yaw=MathEx.Clamp(f.Yaw,-55,55)*side*(Math.PI/180);
                double pitch=MathEx.Clamp(f.Pitch,-16,16)*up*(Math.PI/180);
                CosY=Math.Cos(yaw);SinY=Math.Sin(yaw);
                CosP=Math.Cos(pitch);SinP=Math.Sin(pitch);
            }
        }

        // A lathed body under an orthographic camera. For each scanline the silhouette
        // gives the radius of a circular section. Depth is the front root of x²+z²=r².
        // Store camera-space positions, positive depth and a normal per covered sample.
        // Material lookup and lighting stay independent of the output size and monitor DPI.
        internal sealed partial class Body : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            struct Sample
            {
                // Two four-word groups for vector loads in paw_pocket_v2.
                public float X,Y,Z,Nz;
                public float Nx,Ny,Shade;
                public int Offset;
            }
            [StructLayout(LayoutKind.Sequential)]
            struct Pigment
            {
                public uint Color;
            }
            readonly Piece core;
            readonly int id,w,h,density,fw,fh;
            readonly float centerX,centerY,ry;
            readonly int fx,fy;
            readonly float[] radius;
#if PAW_NATIVE_SCENE
            // The five balls can share an identical sample grid. Each owner
            // releases one reference when evicted. All rendering and eviction
            // run on the scene thread, and projections are synchronous.
            sealed unsafe class Plane<T> : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid where T:unmanaged
            {
                readonly int length;
                internal int Count => length;
                int owners=1;
                internal Plane(int count):base(true){
                    length=count;
                    SetHandle((IntPtr)NativeMemory.AllocZeroed((nuint)Math.Max(1,count),(nuint)sizeof(T)));
                }
                internal Plane<T> Share(){
                    if(IsClosed)throw new ObjectDisposedException(nameof(Plane<T>));
                    owners++;
                    return this;
                }
                internal void Retire(){if(--owners==0)Dispose();}
                protected override bool ReleaseHandle(){NativeMemory.Free((void*)handle);return true;}
                public ref T GetPinnableReference(){
                    if(IsClosed)throw new ObjectDisposedException(nameof(Plane<T>));
                    return ref *(T*)handle;
                }
                public ref T this[int index] {
                    get {
                        if((uint)index>=(uint)length)throw new IndexOutOfRangeException();
                        if(IsClosed)throw new ObjectDisposedException(nameof(Plane<T>));
                        return ref ((T*)handle)[index];
                    }
                }
            }
            readonly Plane<Sample> geometry;
            readonly Plane<Pigment> front;
            readonly Plane<uint> lit;
            bool disposed;
#else
            readonly Sample[] geometry;
            readonly Pigment[] front;
            readonly uint[] lit;
#endif
            readonly int count;
            readonly Bitmap face,frame;
#if PAW_NATIVE_SCENE
            // LockBits fills both descriptors on each use. The pointer is
            // borrowed strictly between LockBits and UnlockBits.
            readonly BitmapData artLock=new BitmapData(), frameLock=new BitmapData();
            // Balls have matching projection charts. Keep each rendered frame,
            // pose thresholds and UV bounds, but share one stamping canvas.
            sealed class Sheet { internal int Owners=1,Last=-1; }
            readonly Sheet sheet;
            Body MatchingSheet()
            {
                const int first=Wardrobe.FirstBall;
                if(id<first || id>=first+5)return null;
                for(int slot=first;slot<first+5;slot++){
                    var b=Wardrobe.CachedBody(slot);
                    if(b!=null && !b.disposed && b.fw==fw && b.fh==fh &&
                        b.fx==fx && b.fy==fy && b.density==density)return b;
                }
                return null;
            }
#endif
            readonly Graphics ink;
            readonly PointF[] tri=new PointF[3];
            readonly Piece[] decals;
            readonly Rectangle fr,uv;
            const PixelFormat Format=PixelFormat.Format32bppPArgb;
            Frame previous,previousPrint;
            bool initialized;
            double litAngle,contact;
            static bool SameUV(Frame a,Frame b,int id)
            {
                // Idle breathing, moving joints and dust don't change the surface print.
                return Math.Abs(a.LookX-b.LookX)<.003 && Math.Abs(a.LookY-b.LookY)<.003 &&
                    (id!=0 || (a.Awe==b.Awe && a.Grin==b.Grin)) &&
                    Math.Abs(a.Lid-b.Lid)<.0009 && Math.Abs(a.Drowse-b.Drowse)<.002 &&
                    Math.Abs(a.Wow-b.Wow)<.002 && Math.Abs(a.Blush-b.Blush)<.002 &&
                    Math.Abs(a.Beat-b.Beat)<.002 && Math.Abs(a.Sway-b.Sway)<.002 &&
                    ((id!=26 && id!=34 && id!=35) || Math.Abs(a.Bend-b.Bend)<.3) &&
                    (id!=4 || (a.Cheer==0 && b.Cheer==0) || a.Time==b.Time);
            }
            // Match the actual sampling grid and alpha coverage before reusing
            // immutable geometry. Dyes preserve alpha and live in a separate array.
            unsafe Body MatchingBall(uint* src,int covered)
            {
                const int first=Wardrobe.FirstBall;
                if(id<first || id>=first+5) return null;
                for(int slot=first;slot<first+5;slot++)
                {
                    Body b=Wardrobe.CachedBody(slot);
                    if(b==null || b.count!=covered || b.w!=w || b.h!=h || b.density!=density ||
                        b.core.Factor!=core.Factor || b.core.X!=core.X || b.core.Y!=core.Y ||
                        b.centerX!=centerX || b.centerY!=centerY) continue;
                    int i=0;
                    while(i<covered && (src[b.geometry[i].Offset]>>24)==(b.front[i].Color>>24)) i++;
                    if(i==covered) return b;
                }
                return null;
            }
            public unsafe Body(Figure model,int costume)
            {
#if PAW_NATIVE_SCENE
                try {
#endif
                id=costume;
                int n=0;
                foreach(var p in model.Pieces)
                {
                    if(p.Kind==Kind.Core) core=p;
                    if(OnFace(p.Kind)) n++;
                }
                if(core==null || n==0) throw new InvalidDataException("Missing body or UV layers.");
                decals=new Piece[n];
                w=core.Pixels.Width; h=core.Pixels.Height;
                density=(int)Math.Round(w/core.Width);
                double left=180,top=180,right=0,bottom=0;
                n=0;
                foreach(var p in model.Pieces) if(OnFace(p.Kind))
                {
                    decals[n++]=p;
                    left=Math.Min(left,p.X); top=Math.Min(top,p.Y);
                    right=Math.Max(right,p.X+p.Width); bottom=Math.Max(bottom,p.Y+p.Height);
                }
                if(id==0)
                {
                    // Both expression plates live on this one orange surface.
                    // Allow for a raised brow and for the lower tip of the tongue.
                    left=Math.Min(left,70); top=Math.Min(top,76);
                    right=Math.Max(right,119); bottom=Math.Max(bottom,146);
                }
                // Padding covers brow raises, angled mouths, blinks and glasses bounce.
#if PAW_ANIMALS
                left=Math.Min(left,core.PinX-core.Width*.40);
                right=Math.Max(right,core.PinX+core.Width*.40);
                top=Math.Min(top,core.PinY-core.Height*.35);
                bottom=Math.Max(bottom,core.PinY+core.Height*.28);
#endif
                fx=(int)Math.Floor((left-7)*density); fy=(int)Math.Floor((top-8)*density);
                fw=(int)Math.Ceiling((right+7)*density)-fx; fh=(int)Math.Ceiling((bottom+8)*density)-fy;
                uv=new Rectangle(0,0,fw,fh);fr=new Rectangle(0,0,w,h);
#if PAW_NATIVE_SCENE
                // The complete unlit pigment lives in front after construction.
                // Let Piece own the projection bitmap, including its empty rim.
                frame=core.Pixels;
                var owner=MatchingSheet();
                if(owner!=null){
                    sheet=owner.sheet;sheet.Owners++;
                    face=owner.face;ink=owner.ink;
                }else{
                    sheet=new Sheet();
#else
                frame=new Bitmap(w,h,Format);
#endif
                face=new Bitmap(fw,fh,Format);
                ink=Graphics.FromImage(face);
                ink.SmoothingMode=SmoothingMode.AntiAlias;
                ink.PixelOffsetMode=PixelOffsetMode.HighQuality;
                ink.InterpolationMode=InterpolationMode.Bilinear;
                ink.TranslateTransform(-fx,-fy);
                ink.ScaleTransform(density,density);
#if PAW_NATIVE_SCENE
                }
#endif

                uvLeft=new int[fh];uvRight=new int[fh];
                BitmapData bits=core.Pixels.LockBits(fr,ImageLockMode.ReadOnly,Format);
                try
                {
                    if(bits.Stride!=w*4) throw new InvalidDataException("Unexpected body pitch.");
                    uint* src=(uint*)bits.Scan0;
                    centerX=(float)(core.PinX*density);centerY=(float)(core.PinY*density);
                    float cx=centerX-(float)(core.X*density),cy=centerY-(float)(core.Y*density);
                    float[] half=new float[h];
                    int covered=0;
                    float largest=0,highest=0;
                    for(int y=0;y<h;y++)
                    {
                        int mass=0;
                        for(int x=0;x<w;x++)
                        {
                            int alpha=(int)(src[y*w+x]>>24);
                            if(alpha>0){
                                covered++;
#if PAW_NATIVE_SCENE && PAW_RUST
                                if(x==0 || src[y*w+x-1]<0x01000000)rowCount++;
#endif
                            }
                            mass+=alpha;
                        }
                        if(mass==0) continue;
                        half[y]=mass/510f;
                        highest=Math.Max(highest,Math.Abs(y+.5f-cy)+.5f);
                        largest=Math.Max(largest,half[y]);
                    }
                    count=covered;
#if PAW_NATIVE_SCENE
#if PAW_RUST
                    if(NativeRows!=null)rows=new Plane<ScanRow>(rowCount);
                    else lit=new Plane<uint>(count);
                    if(rows==null || !IndexColors(src,out front,out indices))front=new Plane<Pigment>(count);
#else
                    front=new Plane<Pigment>(count);
                    lit=new Plane<uint>(count);
#endif
#else
                    front=new Pigment[count];
                    lit=new uint[count];
#endif
#if PAW_NATIVE_SCENE && PAW_RUST
                    var shared=rows==null?MatchingBall(src,count):null;
#else
                    var shared=MatchingBall(src,count);
#endif
                    if(shared!=null)
                    {
#if PAW_NATIVE_SCENE
                        geometry=shared.geometry.Share();
#else
                        geometry=shared.geometry;
#endif
                        radius=shared.radius;
                        ry=shared.ry;
                        for(int i=0;i<count;i++) front[i].Color=src[geometry[i].Offset];
                        return;
                    }
                    // All costume balls and hood openings have analytical radii. The original
                    // round-bottom sprout has a flatter base, so retain its authored profile.
                    bool sprout=id<4 || (id>=17 && id<=24);
                    if(Math.Abs(largest-54*density*core.Factor)>2.1) sprout=false;
                    bool round=id>=25;
                    ry=(float)(density*core.Factor*(round ? 59.5 : sprout ? 50.95 : 46));
                    if(Math.Abs(highest-ry)>2.8) ry=highest;
                    float rx=(float)(density*core.Factor*(round ? 59.5 : sprout ? 54 : 49));
                    if(Math.Abs(largest-rx)>2.8) rx=largest;
                    radius=new float[h+1];
#if PAW_NATIVE_SCENE && PAW_RUST
                    // Bits 2 and 3 select the sprout shadow or hood shading
                    // in paw_pocket_bind_rows_v2. Bits 0 and 1 belong to the v2 ABI.
                    rowFlags=sprout?4:(id<17 || id>=32)?8:0;
                    int line=0;
                    if(rows==null)geometry=new Plane<Sample>(count);
#elif PAW_NATIVE_SCENE
                    geometry=new Plane<Sample>(count);
#else
                    geometry=new Sample[count];
#endif
                    int pnt=0;
                    for(int y=0;y<h;y++)
                    {
                        float dy=(y+.5f-cy)/ry;
                        float band=(float)Math.Sqrt(Math.Max(.0001,1-dy*dy));
                        float r=sprout ? Math.Max(half[y],.001f) : rx*band;
                        // Radius of the material chart before latitude foreshortening.
                        radius[y]=sprout && band>.14f ? r/band : rx;
                        float slope=0;
                        if(sprout && y>=3 && y<h-3) slope=(half[y+3]-half[y-3])/6;
#if PAW_NATIVE_SCENE && PAW_RUST
                        if(rows!=null)
                        {
                            float cos=sprout?(float)(1/Math.Sqrt(1+slope*slope)):band;
                            float shade=sprout?Math.Max(0,1-(dy+1)*5.5f):0;
                            if(id==5 || id==6 || id==9 || id==13 || id==35)
                            {
                                float lip=id==35 ? -.36f : id==13 ? -.42f : id==9 ? -.53f : -.69f;
                                float f=Math.Min(1,Math.Max(0,1-(dy-lip)*6.2f));
                                shade=.13f*f*f;
                            }
                            for(int col=0;col<w;)
                            {
                                if(src[y*w+col]<0x01000000){col++;continue;}
                                int start=col;
                                while(col<w && src[y*w+col]>=0x01000000){
                                    if(indices==null)front[pnt].Color=src[y*w+col];
                                    pnt++;col++;
                                }
                                rows[line++]=new ScanRow{
                                    Offset=y*w+start,Length=col-start,X=start+.5f,Center=cx,Y=dy,
                                    Radius=r,Band=band,Cos=cos,Ny=sprout?-slope*cos:dy,Occlusion=shade
                                };
                            }
                            continue;
                        }
#endif
                        for(int x=0;x<w;x++)
                        {
                            int at=y*w+x;
                            uint rgba=src[at];
                            if(rgba<0x01000000) continue;
                            float t=Math.Max(-1,Math.Min(1,(x+.5f-cx)/r));
                            float z=(float)Math.Sqrt(Math.Max(0,1-t*t));
                            float nx=t*band, nz=z*band, ny=dy;
                            if(sprout)
                            {
                                float cos=(float)(1/Math.Sqrt(1+slope*slope));
                                nx=t*cos; ny=-slope*cos; nz=z*cos;
                            }
                            float occlusion=0;
                            if(sprout)
                            {
                                float cone=t*band/.46f;
                                float shade=Math.Max(0,1-cone*cone)*Math.Max(0,1-(dy+1)*5.5f);
                                occlusion=.104f*shade;
                            }
                            else if(id<17 || id>=32)
                            {
                                occlusion=(1-nz)*.068f;
                                if(id==5 || id==6 || id==9 || id==13 || id==35)
                                {
                                    float lip=id==35 ? -.36f : id==13 ? -.42f : id==9 ? -.53f : -.69f;
                                    float f=Math.Min(1,Math.Max(0,1-(dy-lip)*6.2f));
                                    occlusion+=.13f*f*f;
                                }
                            }
                            front[pnt].Color=rgba;
                            geometry[pnt++]=new Sample{X=t*band,Y=dy,Z=z*band,Shade=occlusion,
                                Nx=nx,Ny=ny,Nz=nz,Offset=at};
                        }
                    }
#if PAW_NATIVE_SCENE && PAW_RUST
                    if(rows!=null && (line!=rowCount || pnt!=count))throw new InvalidDataException("Unexpected surface coverage.");
#endif
                    radius[h]=radius[h-1];
                }
                finally { core.Pixels.UnlockBits(bits); }
#if PAW_NATIVE_SCENE
                }catch{Dispose();throw;}
#endif
            }
            public void Dispose()
            {
#if PAW_NATIVE_SCENE
                if(disposed)return;
                disposed=true;
                try{
                    if(sheet==null || --sheet.Owners==0){ink?.Dispose();face?.Dispose();}
                    else if(sheet.Last==id)sheet.Last=-1;
                }
                finally{
#if PAW_RUST
                    rows?.Retire();indices?.Retire();
#endif
                    geometry?.Retire();front?.Retire();lit?.Retire();
                }
#else
                ink.Dispose();face.Dispose();frame.Dispose();
#endif
            }
            void Stamp(Piece p,Joint m,double opacity)
            {
                if(opacity<=.001) return;
                tri[0]=m.Map(p.X,p.Y);
                tri[1]=m.Map(p.X+p.Width,p.Y);
                tri[2]=m.Map(p.X,p.Y+p.Height);
                var crop=new RectangleF(0,0,p.Pixels.Width,p.Pixels.Height);
                if(opacity>=.999) ink.DrawImage(p.Pixels,tri,crop,GraphicsUnit.Pixel);
                else
                {
                    using(var alpha=new ImageAttributes())
                    {
                        alpha.SetColorMatrix(new ColorMatrix { Matrix33=(float)opacity });
                        ink.DrawImage(p.Pixels,tri,crop,GraphicsUnit.Pixel,alpha);
                    }
                }
            }
            static Piece Layer(Figure plate,Kind kind)
            {
                foreach(var part in plate.Pieces) if(part.Kind==kind) return part;
                throw new InvalidDataException("Missing expression layer "+kind);
            }
            void ExpressMouth(Piece neutral,Frame f,Figure plate,int pose,double strength)
            {
                bool wow=pose==Shelf.StarEyes;
                Piece lip=Layer(plate,Kind.Mouth);
                Joint m=Animate(lip,f,pose);
                if(strength>=.997) Stamp(lip,m,1);
                else if(strength<=.003) Stamp(neutral,Animate(neutral,f,0),1);
                else Lip.Tween(ink,Animate(neutral,f,0),m,wow,strength);
            }
            void PaintUV(Frame f)
            {
                ink.Clear(Color.Transparent);
#if PAW_ANIMALS
                StampSticker();
#endif
                Piece eyes=null;
                double closed=Ease(.58,.865,f.Lid);
                double strength=id==Shelf.Classic ? Math.Max(f.Awe,f.Grin) : 0;
                int pose=f.Awe>f.Grin ? Shelf.StarEyes : Shelf.ToothSmile;
                // Read only the needed face layers. The root, skin, lighting,
                // contacts, leaf springs and gaze continue on the same actor.
                Figure plate=strength>0 ? Wardrobe.Get(pose) : null;
                foreach(Piece p in decals)
                {
                    bool eye=p.Kind==Kind.White || p.Kind==Kind.Iris;
                    if(!eye && eyes!=null)
                    {
                        if(closed>0) Lids(ink,eyes,f,Animate(eyes,f,id),closed);
                        eyes=null;
                    }
                    if(p.Kind==Kind.White) eyes=p;
                    if(eye && closed>=1) continue;
                    Joint m=Animate(p,f,id);
                    if(plate!=null && p.Kind==Kind.Iris && pose==Shelf.StarEyes)
                    {
                        double gold=Ease(.08,.82,strength);
                        if(gold<1) Stamp(p,m,1);
                        Stamp(Layer(plate,Kind.Iris),m,gold);
                    }
                    else if(plate!=null && p.Kind==Kind.Mouth)
                    {
                        if(pose==Shelf.ToothSmile)
                        {
                            Piece brow=Layer(plate,Kind.Brow);
                            var lift=new Joint(90,86,0,1,1,0,-3*(1-strength));
                            Stamp(brow,lift.With(Animate(brow,f,pose)),Ease(.05,.86,strength));
                        }
                        ExpressMouth(p,f,plate,pose,strength);
                    }
                    else Stamp(p,m,1);
                }
                ink.Flush(FlushIntention.Sync);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static uint Mix(uint a,uint b,int t)
            {
                // Pairs of packed 8-bit channels, bilinear filtering in premultiplied space.
                const uint mask=0x00ff00ff;
                uint i=(uint)(256-t),j=(uint)t;
                uint lo=(((a&mask)*i+(b&mask)*j+0x00800080)>>8)&mask;
                uint hi=((((a>>8)&mask)*i+((b>>8)&mask)*j+0x00800080))&0xff00ff00;
                return lo|hi;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static unsafe uint Bilinear(uint* tex,int width,float u,float v)
            {
                int x=(int)u,y=(int)v,tx=(int)((u-x)*256),ty=(int)((v-y)*256);
                uint* p=tex+x+y*width;
                return Mix(Mix(p[0],p[1],tx),Mix(p[width],p[width+1],tx),ty);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static uint Lit(uint c,float diffuse,float shine,float warm,float bounce)
            {
                uint a=c>>24;
                float k=a*(1f/255);
                float gloss=k*shine;
                float red=((c>>16)&255)*diffuse + gloss + k*warm;
                float green=((c>>8)&255)*diffuse + gloss*.962f + k*bounce*.86f;
                float blue=(c&255)*diffuse + gloss*.92f + k*bounce;
                return (a<<24) | ((red>=a ? a:(uint)red)<<16) | ((green>=a ? a:(uint)green)<<8) |
                        (blue>=a ? a:(uint)blue);
            }

            // Camera-space soft key, broad fill, grazing rim and a small warm bounce
            // from the ground. The toy carries its print as it rolls, the light stays put.
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static unsafe uint Shade(Sample* s,uint color,float cs,float sn,float floor)
            {
                float x=s->Nx*cs-s->Ny*sn,y=s->Nx*sn+s->Ny*cs,z=s->Nz;
                float ndl=.63f*z-.47f*x-.62f*y;
                float d=.858f+.176f*ndl+.029f*z;
                float highlight=.801f*z-.378f*x-.46f*y;
                if(highlight<0) highlight=0;
                highlight*=highlight;highlight*=highlight;highlight*=highlight;
                highlight*=highlight;
                float spec=highlight*(11+17*highlight*highlight);
                float edge=1-z;edge*=edge;
                float rim=edge*(29-12*y);
                float below=y>0 ? y*y:0;
                float contact=floor*below*below;
                d-=contact*.076f+s->Shade;
                return Lit(color,d,spec+rim,below*20f,edge*7+below*3.8f);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static uint Over(uint color,uint print,float edge)
            {
                uint a=print>>24;
                float inv=(255-a)*(1f/255);
                float light=.89f+.11f*edge;
                uint r=(uint)((color>>16&255)*inv+((print>>16)&255)*light+.5f);
                uint g=(uint)((color>>8&255)*inv+((print>>8)&255)*light+.5f);
                uint b=(uint)((color&255)*inv+(print&255)*light+.5f);
                return 0xff000000 | r<<16 | g<<8 | b;
            }
            readonly int[] uvLeft,uvRight;
            // A bilinear footprint can touch either row and the next column.
            unsafe void IndexPrint(uint* p)
            {
                for(int y=0;y<fh-1;y++,p+=fw)
                {
                    int a=0,b=fw-1;
                    while(a<=b && (p[a]|p[a+fw])==0) a++;
                    while(b>=a && (p[b]|p[b+fw])==0) b--;
                    uvLeft[y]=Math.Max(0,a-1);
                    uvRight[y]=b<a ? -1 : Math.Min(b+1,fw-1);
                }
            }
            unsafe void Project(uint* dst,uint* tex,View v,bool relight,bool reindex)
            {
                float cp=(float)v.CosP, sp=(float)v.SinP, cy=(float)v.CosY, sy=(float)v.SinY;
                float mr=centerY-fy-.5f, mc=centerX-fx-.5f;
                float row0=centerY-(float)(core.Y*density)-.5f;
                float cs=(float)Math.Cos(litAngle*Math.PI/180),sn=(float)Math.Sin(litAngle*Math.PI/180);
                float floor=(float)contact;
#if PAW_NATIVE_SCENE && PAW_RUST
                if(rows!=null)
                {
                    var args=new VolumeParams {
                        count=count,w=w,h=h,fw=fw,fh=fh,flags=rowFlags|(reindex?VolumeParams.Reindex:0),
                        cp=cp,sp=sp,cy=cy,sy=sy,mr=mr,mc=mc,row0=row0,ry=ry,cs=cs,sn=sn,floor=floor
                    };
                    fixed(ScanRow* lines=rows)
                    fixed(byte* map=indices)
                    fixed(Pigment* inkColors=front)
                    fixed(float* radii=radius)
                    fixed(int* min=uvLeft,max=uvRight)
                        NativeRows(lines,rowCount,inkColors,radii,min,max,dst,tex,&args,map);
                    return;
                }
#endif
                fixed(Sample* src=geometry)
                fixed(Pigment* colors=front)
                fixed(uint* cache=lit)
                fixed(float* ring=radius)
                {
#if PAW_RUST
                    if(NativeProject!=null)
                    {
                        var args=new VolumeParams {
                            count=count,w=w,h=h,fw=fw,fh=fh,
                            flags=(relight?VolumeParams.Relight:0)|(reindex?VolumeParams.Reindex:0),
                            cp=cp,sp=sp,cy=cy,sy=sy,mr=mr,mc=mc,row0=row0,ry=ry,
                            cs=cs,sn=sn,floor=floor
                        };
                        fixed(int* left=uvLeft,right=uvRight)
                            NativeProject(src,colors,cache,ring,left,right,dst,tex,&args);
                        return;
                    }
#endif
                    if(reindex) IndexPrint(tex);
                    if(relight)
                        for(int i=0;i<count;i++) cache[i]=Shade(src+i,colors[i].Color,cs,sn,floor);
                    for(int i=0;i<count;i++)
                    {
                        Sample* s=src+i;
                        uint pixel=cache[i];
                        // Inverse pitch then yaw. The negative root is the hidden back
                        // of the surface, so its features can never shine through.
                        float y=cp*s->Y-sp*s->Z;
                        float b=mr+y*ry;
                        if(b>=0 && b<fh-1 && colors[i].Color>=0xff000000)
                        {
                            int line=(int)b;
                            if(uvRight[line]<0) { dst[s->Offset]=pixel; continue; }
                            float z=sp*s->Y+cp*s->Z;
                            float az=sy*s->X+cy*z;
                            float row=row0+y*ry;
                            if(az>0 && row>=0 && row<h-1)
                            {
                                int j=(int)row;
                                float r=ring[j]+(ring[j+1]-ring[j])*(row-j);
                                float a=mc+(cy*s->X-sy*z)*r;
                                if(a>=uvLeft[line] && a<uvRight[line])
                                {
                                    uint print=Bilinear(tex,fw,a,b);
                                    if(print>=0x01000000) pixel=Over(pixel,print,s->Nz);
                                }
                            }
                        }
                        dst[s->Offset]=pixel;
                    }
                }
            }
            public unsafe Bitmap Render(Frame f,View v,double degrees)
            {
#if PAW_ANIMALS
                ChooseLook();
#endif
                bool same=initialized && SameUV(f,previousPrint,id);
                double angle=Math.Round(degrees),ground=Math.Round((1-MathEx.Sat(f.Height/21))*18)/18.0;
                bool relight=!initialized || angle!=litAngle || ground!=contact;
                if(!relight && same && Math.Abs(f.Yaw-previous.Yaw)<.025 &&
                    Math.Abs(f.Pitch-previous.Pitch)<.025) return frame;
#if PAW_NATIVE_SCENE
                // A neighbour may have borrowed the chart since our last
                // projection. Restore the cached print, not the newer pose:
                // the thresholds in SameUV deliberately tolerate small changes.
                if(!same || sheet.Last!=id){
                    sheet.Last=-1;
                    PaintUV(same?previousPrint:f);
                    if(!same)previousPrint=f;
                    sheet.Last=id;
                }
#else
                if(!same) { PaintUV(f); previousPrint=f; }
#endif
                litAngle=angle;contact=ground;
#if PAW_NATIVE_SCENE
                BitmapData art=face.LockBits(uv,ImageLockMode.ReadOnly,Format,artLock);
#else
                BitmapData art=face.LockBits(uv,ImageLockMode.ReadOnly,Format);
#endif
                try
                {
                    // The transparent margin is immutable. ReadWrite retains those samples.
#if PAW_NATIVE_SCENE
                    BitmapData screen=frame.LockBits(fr,ImageLockMode.ReadWrite,Format,frameLock);
#else
                    BitmapData screen=frame.LockBits(fr,ImageLockMode.ReadWrite,Format);
#endif
                    try
                    {
                        if(art.Stride!=fw*4 || screen.Stride!=w*4) throw new InvalidDataException("Unexpected texture pitch.");
                        Project((uint*)screen.Scan0,(uint*)art.Scan0,v,relight,!same);
                    }
                    finally { frame.UnlockBits(screen); }
                }
                finally { face.UnlockBits(art); }
                previous=f;
                initialized=true;
                return frame;
            }
        }

        static Body Shape(Figure model,int id)
        {
            if(model.Surface==null) model.Surface=new Body(model,id);
            return model.Surface;
        }
    }
}
