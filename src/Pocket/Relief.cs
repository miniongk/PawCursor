using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static partial class Art
    {
#if PAW_NATIVE_SCENE
        // Three temporary coating planes share one zeroed block. Avoid
        // retaining a full set of scratch arrays for every costume size.
        readonly unsafe ref struct CoatingScratch
        {
            readonly int* address;
            internal readonly Span<int> Pixels;
            internal readonly Span<float> Field,Smooth;
            internal CoatingScratch(int length){
                address=(int*)NativeMemory.AllocZeroed((nuint)length,12);
                Pixels=new Span<int>(address,length);
                Field=new Span<float>(address+length,length);
                Smooth=new Span<float>(address+2*length,length);
            }
            internal void Read(BitmapData bits){
                new ReadOnlySpan<int>((void*)bits.Scan0,Pixels.Length).CopyTo(Pixels);
            }
            internal void Write(BitmapData bits){
                Pixels.CopyTo(new Span<int>((void*)bits.Scan0,Pixels.Length));
            }
            public void Dispose(){NativeMemory.Free(address);}
        }
#endif
        // A shallow convex relief is sufficient for the small costume parts. Derive
        // one rounded bevel from each authored silhouette on first use, preserving
        // the drawing's transparency, print, stitch marks and exact boundaries.
        static Bitmap Dress(Piece p)
        {
#if PAW_NATIVE_SCENE
            if(p.Coated) return p.Pixels;
#else
            if(p.Coating!=null) return p.Coating;
#endif
            int w=p.Pixels.Width,h=p.Pixels.Height;
            double gain=.8, depth=Math.Min(w,h)*.32;
            switch(p.Kind)
            {
                case Kind.Opening:
                case Kind.Badge:
                case Kind.RabbitEyes:
                case Kind.Light:
                case Kind.Flame: return p.Pixels;
                case Kind.LeafC: case Kind.LeafL: case Kind.LeafR:
                    gain=.95; depth=15*p.Factor; break;
                case Kind.Hood: gain=1.05;depth=Math.Min(w,h)*.46;break;
                case Kind.HandL: case Kind.HandR: case Kind.ShoeL: case Kind.ShoeR:
                    gain=1.05;depth=Math.Min(w,h)*.45;break;
                case Kind.Chest: case Kind.Tie: case Kind.Lapel: case Kind.ToyL: case Kind.ToyR:
                    gain=.6; depth=8; break;
                case Kind.Visor: case Kind.EarL: case Kind.EarR: depth=13;break;
                case Kind.Fixed: depth=Math.Min(depth,54);gain=.87; break;
            }
            if(w<7 || h<7) return p.Pixels;
            var rect=new Rectangle(0,0,w,h);
            const PixelFormat mode=PixelFormat.Format32bppPArgb;
#if PAW_NATIVE_SCENE
            using var scratch=new CoatingScratch(checked(w*h));
            var pixels=scratch.Pixels;
            var field=scratch.Field;
            var smooth=scratch.Smooth;
            var data=p.Pixels.LockBits(rect,ImageLockMode.ReadOnly,mode);
            try { scratch.Read(data); }
            finally { p.Pixels.UnlockBits(data); }
#else
            int[] pixels=new int[w*h];
            var data=p.Pixels.LockBits(rect,ImageLockMode.ReadOnly,mode);
            try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
            finally { p.Pixels.UnlockBits(data); }
            var field=new float[w*h];
#endif
            const float diag=1.41421356f;
            for(int y=1;y<h-1;y++)
                for(int x=1;x<w-1;x++)
                {
                    int at=y*w+x;
                    if((uint)pixels[at]<0x64000000) continue;
                    field[at]=Math.Min(Math.Min(field[at-1],field[at-w])+1,
                                    Math.Min(field[at-w-1],field[at-w+1])+diag);
                }
            float peak=0;
            for(int y=h-2;y>0;y--)
                for(int x=w-2;x>0;x--)
                {
                    int at=y*w+x;
                    if(field[at]==0) continue;
                    field[at]=Math.Min(field[at],Math.Min(Math.Min(field[at+1],field[at+w])+1,
                                    Math.Min(field[at+w-1],field[at+w+1])+diag));
                    peak=Math.Max(peak,field[at]);
                }
            float size=(float)Math.Max(2,Math.Min(depth,peak));
            for(int i=0;i<field.Length;i++)
            {
                float r=Math.Max(0,1-field[i]/size);
                field[i]=(float)Math.Sqrt(1-r*r);
            }
            // Blur height before taking its gradient to avoid ridges inside a leaf.
#if !PAW_NATIVE_SCENE
            var smooth=new float[w*h];
#endif
            int radius=Math.Min(9,Math.Max(2,(int)(size*.175f)));
            int width=radius*2+1;
            for(int y=0;y<h;y++)
            {
                float total=0;
                for(int x=-radius;x<w;x++)
                {
                    if(x+radius<w) total+=field[y*w+x+radius];
                    if(x-radius-1>=0) total-=field[y*w+x-radius-1];
                    if(x>=0) smooth[y*w+x]=total/width;
                }
            }
            for(int x=0;x<w;x++)
            {
                float total=0;
                for(int y=-radius;y<h;y++)
                {
                    if(y+radius<h) total+=smooth[(y+radius)*w+x];
                    if(y-radius-1>=0) total-=smooth[(y-radius-1)*w+x];
                    if(y>=0) field[y*w+x]=total/width;
                }
            }
            for(int y=1;y<h-1;y++)
                for(int x=1;x<w-1;x++)
                {
                    int at=y*w+x;
                    uint value=unchecked((uint)pixels[at]),alpha=value>>24;
                    if(alpha==0) continue;
                    double dx=(field[at-1]-field[at+1])*size*.39;
                    double dy=(field[at-w]-field[at+w])*size*.39;
                    double inv=1/Math.Sqrt(1+dx*dx+dy*dy);
                    double key=inv*(.68-.51*dx-.53*dy);
                    double light=1+(key-.64)*(.142*gain);
                    double gloss=Math.Max(0,inv*(.86-.36*dx-.38*dy));
                    gloss*=gloss;gloss*=gloss;gloss*=gloss;
                    double spec=(gloss*10+Math.Max(0,key-.52)*14)*gain*alpha/255;
                    uint rr=(uint)Math.Min(alpha,((value>>16)&255)*light+spec);
                    uint gg=(uint)Math.Min(alpha,((value>>8)&255)*light+spec);
                    uint bb=(uint)Math.Min(alpha,(value&255)*(.04+.96*light)+spec);
                    pixels[at]=unchecked((int)(alpha<<24 | rr<<16 | gg<<8 | bb));
                }
#if PAW_NATIVE_SCENE
            // Only rigid costume pieces pass through Dress. Their bevel
            // never changes, and the uncoated source is no longer needed.
            data=p.Pixels.LockBits(rect,ImageLockMode.WriteOnly,mode);
            try { scratch.Write(data); }
            finally { p.Pixels.UnlockBits(data); }
            p.Coated=true;
            return p.Pixels;
#else
            var coating=new Bitmap(w,h,mode);
            data=coating.LockBits(rect,ImageLockMode.WriteOnly,mode);
            try { Marshal.Copy(pixels,0,data.Scan0,pixels.Length); }
            finally { coating.UnlockBits(data); }
            p.Coating=coating;
            return coating;
#endif
        }
    }
}
