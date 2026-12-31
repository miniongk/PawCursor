using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Pocket;

// Borrowed surface exported to the Windows compositor. A capacity larger than
// the image is allowed, so moving groups never need a new allocation per pixel.
internal sealed unsafe class SceneCanvas : IDisposable
{
    static delegate* unmanaged[Cdecl]<int,int,byte**,nint*,nint> createDib;
    static delegate* unmanaged[Cdecl]<nint,void> releaseDib;
    [UnmanagedCallersOnly(EntryPoint="paw_scene_set_dib",
        CallConvs=new[]{typeof(System.Runtime.CompilerServices.CallConvCdecl)})]
    internal static void Register(delegate* unmanaged[Cdecl]<int,int,byte**,nint*,nint> create,
        delegate* unmanaged[Cdecl]<nint,void> release)
    {
        createDib=release==null?null:create;
        releaseDib=release;
    }

    IntPtr pixels,token,hdc;
    delegate* unmanaged[Cdecl]<nint,void> release;
    Bitmap image;
    internal Graphics Canvas { get; private set; }
    internal IntPtr Pixels => pixels;
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    double layoutScale;
    internal void Ensure(int w, int h, double groupScale=0)
    {
        if(w<1 || h<1 || (long)w*h>16777216) throw new ArgumentOutOfRangeException("Canvas dimensions");
        // Solo and duet actors have a fixed extent at the current DPI.
        // Only a moving group needs spare rows/columns. Never carry a
        // large high-DPI group's high-water mark onto a smaller monitor.
        bool movingGroup=groupScale>0;
        bool sameLayout=layoutScale==groupScale;
        if(Canvas!=null && sameLayout && (movingGroup?w<=Width && h<=Height:w==Width && h==Height))return;
        if(movingGroup){
            int nw=Math.Max(sameLayout?Width:0,(w+31)&~31);
            int nh=Math.Max(sameLayout?Height:0,(h+31)&~31);
            if((long)nw*nh<=16777216){ w=nw;h=nh; }
        }
        Dispose();
        layoutScale=groupScale;
        Width=w;Height=h;
        try{
            if(createDib!=null){
                nint dc=0;byte* buffer=null;
                release=releaseDib;
                token=createDib(w,h,&buffer,&dc);
                if(token!=0){
                    if(buffer==null || dc==0)throw new InvalidOperationException("Invalid DIB from host");
                    pixels=(nint)buffer;hdc=dc;
                }
            }
            if(token==0)pixels=(IntPtr)NativeMemory.AllocZeroed((nuint)(w*h),4);
            image=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,pixels);
            Canvas=Graphics.FromImage(image);
            Canvas.SmoothingMode=SmoothingMode.AntiAlias;
            Canvas.InterpolationMode=InterpolationMode.HighQualityBilinear;
            Canvas.PixelOffsetMode=PixelOffsetMode.HighQuality;
        }catch{Dispose();throw;}
    }
    internal void Clear(int w,int h)
    {
        if(w==Width) NativeMemory.Clear((void*)pixels,(nuint)(w*h*4));
        else for(int y=0;y<h;y++)NativeMemory.Clear((int*)pixels+y*Width,(nuint)(w*4));
    }
    internal PawSurface Result(Rectangle box,int alpha)
    {
        Canvas.Flush(FlushIntention.Sync);
        return new PawSurface{Pixels=pixels,X=box.Left,Y=box.Top,W=box.Width,H=box.Height,
            Stride=Width*4,Alpha=alpha,Hdc=hdc};
    }
    public void Dispose()
    {
        Canvas?.Dispose(); Canvas=null;
        image?.Dispose(); image=null;
        if(token!=0)release(token);
        else NativeMemory.Free((void*)pixels);
        token=hdc=pixels=IntPtr.Zero;release=null;Width=Height=0;
    }
}

partial class DesktopCat
{
    readonly SceneCanvas catCanvas=new SceneCanvas(), figureCanvas=new SceneCanvas();
    void CreateSurface()
    {
        scale=DesktopRole.Duo ? (float)companions.Unit/dpi :
            DesktopRole.Spot==Partner.Classic ? DesktopRole.ClassicScale : DesktopRole.CatScale;
        side=Math.Min(960,(int)Math.Ceiling(216*scale*dpi));
        catCanvas.Ensure(side,side);
        bmpGraphics=catCanvas.Canvas;
        dibPixels=catCanvas.Pixels;
    }
    void ClearDib() => catCanvas.Clear(side,side);

    // Same drawing bounds as Pocket.Overlay.SceneBounds, without a window.
    static Rectangle Bounds(Scene scene)
    {
        Vec foot=scene.Actor(0).Foot;
        double left=foot.X,right=foot.X,top=foot.Y,bottom=foot.Y;
        for(int i=1;i<scene.Count;i++){
            foot=scene.Actor(i).Foot;
            left=Math.Min(left,foot.X); right=Math.Max(right,foot.X);
            top=Math.Min(top,foot.Y); bottom=Math.Max(bottom,foot.Y);
        }
        double u=scene.Unit,reach=scene.Actor(0).MaxRise>80?285:205;
        return new Rectangle((int)Math.Floor(left-98*u)-3,(int)Math.Floor(top-reach*u)-3,
            (int)Math.Ceiling(right-left+196*u+1e-6)+7,(int)Math.Ceiling(bottom-top+(reach+32)*u+1e-6)+7);
    }
    PawSurface PaintFigures(Scene scene)
    {
        Rectangle box=Bounds(scene);
        figureCanvas.Ensure(box.Width,box.Height,scene.Count>1?scene.Unit:0);
        var g=figureCanvas.Canvas;
        PenKit.Quality(g);
        figureCanvas.Clear(box.Width,box.Height);
        for(int i=0;i<scene.Count;i++){
            Frame f=scene.Actor(i).Read();
            Art.Draw(g,scene.Model(i),f,f.Foot.X-box.X,f.Foot.Y-box.Y,scene.Unit);
        }
        guide.Mark(g,box.X,box.Y);
        return figureCanvas.Result(box,guide.Alpha);
    }
}
