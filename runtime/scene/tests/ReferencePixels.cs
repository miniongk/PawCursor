// Compile with the legacy Windows release and CardStudioChecks.cs. One
// trajectory drives both real desktops, with presentation and devices removed.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Globalization;
using System.IO;
using Pocket;

partial class DesktopCat
{
    struct FrameIn {
        public double t,dt;
        public int l,y0,r,b,cl,ct,cr,cb,x,y,press,scroll,vol,toy;
        public int flags,distance,policy;
        public float scale;
        public IntPtr map,monitors;
        public int displays,volume;
        public IntPtr demo;
    }
    struct SurfaceOut {
        public IntPtr pixels;
        public int x,y,w,h,stride,a;
        public IntPtr hdc;
    }
    unsafe struct FrameOut {
        public SurfaceOut trail,cat,figures;
        public int l,t,r,b;
        public float bx,by;
        public int flags,alpha,hit,voice,cue,ms;
        public fixed byte state[48],motion[48];
    }
    const string Dll="paw_scene.dll";
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern IntPtr paw_scene_create(string root,IntPtr role);
    [DllImport(Dll)]static extern void paw_scene_destroy(IntPtr scene);
    [DllImport(Dll)]static extern int paw_scene_config(IntPtr scene,int kind,int id,int size,int spot,int px,int py,int options,string look);
    [DllImport(Dll)]static extern int paw_scene_step(IntPtr scene,ref FrameIn i,out FrameOut o);
    [DllImport(Dll)]static extern IntPtr paw_scene_error();
    delegate IntPtr NewDib(int w,int h,out IntPtr pixels,out IntPtr dc);
    delegate void FreeDib(IntPtr token);
    [DllImport(Dll)]static extern void paw_scene_set_dib(NewDib create,FreeDib release);
    static readonly NewDib create=MakeDib;
    static readonly FreeDib free=FreeSurface;
    static readonly Dictionary<IntPtr,IntPtr[]> owned=new Dictionary<IntPtr,IntPtr[]>();
    static int dibCount;
    static IntPtr MakeDib(int w,int h,out IntPtr pixels,out IntPtr dc){
        dc=CreateCompatibleDC(IntPtr.Zero);
        var header=new Header{size=40,width=w,height=-h,planes=1,depth=32};
        IntPtr dib=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
        owned.Add(dc,new[]{dib,SelectObject(dc,dib)});
        dibCount++;
        return dc;
    }
    static void FreeSurface(IntPtr dc){
        var pair=owned[dc];SelectObject(dc,pair[1]);DeleteObject(pair[0]);DeleteDC(dc);
        owned.Remove(dc);
    }
    static void Need(bool ok,string detail){
        if(ok)return;
        throw new InvalidOperationException(detail+" "+Marshal.PtrToStringAnsi(paw_scene_error()));
    }
    static int total,exact,pathDiff,states,peak,visibleFrames;
    static long totalPx,diffPx,opaquePx,energy;
    static int written;
    static IntPtr scene;
    static unsafe void Pixels(IntPtr reference, Rectangle box, SurfaceOut output,string test){
        Need(output.hdc!=IntPtr.Zero&&owned.ContainsKey(output.hdc),"DIB not shared");
        Need(box.Width==output.w&&box.Height==output.h&&output.stride>=box.Width*4,"size "+test);
        total++;
        if(box.X!=output.x||box.Y!=output.y)pathDiff++;
        long before=diffPx;
        bool visible=false;
        int delta=0;
        for(int y=0;y<box.Height;y++){
            uint* a=(uint*)reference+y*box.Width;
            uint* b=(uint*)((byte*)output.pixels+y*output.stride);
            for(int x=0;x<box.Width;x++){
                uint u=a[x],v=b[x];
                if((u|v)!=0){opaquePx++;visible=true;}
                if(u==v)continue;
                diffPx++;
                for(int k=0;k<32;k+=8){
                    int d=Math.Abs((int)((u>>k)&255)-(int)((v>>k)&255));
                    energy+=d;
                    if(d>delta)delta=d;
                }
            }
        }
        totalPx+=box.Width*box.Height;
        if(visible)visibleFrames++;
        if(diffPx==before)exact++;
        else if(written++<8||delta>peak)Console.WriteLine("diff "+test+" pixels="+(diffPx-before)+" max="+delta);
        if(delta>peak)peak=delta;
    }
    static void Progress(string part){
        Console.WriteLine("{0} surfaces={1} exact={2} pixels={3} nonempty={4} mismatched={5} max={6} absolute={7} placementDiff={8} cueDiff={9}",part,total,exact,totalPx,opaquePx,diffPx,peak,energy,pathDiff,states);
    }
    void Replay(Partner role,PetLook? look,string text,int n){
        int id=role.Id;
        roster.Select(role);
        Need(paw_scene_config(scene,role.Kind,id,role.Size,role.Spot,role.Pin.X,role.Pin.Y,0,
            look.HasValue?look.Value.Pack():null)!=0,"config "+text);
        Outfits.Fitting=null;
        if(look.HasValue){
            Outfits.Fitting=(PetLook[])Outfits.Saved.Clone();Outfits.Fitting[id]=look.Value;
        }
        ForgetCardMonitors();previousModel=0;hasTip=false;
        guide.Distance=1;guide.KeepClear=true;guide.Policy=4;
        Cat.BodyOutline=(id%3)!=1;
        dpi=id%3==2?1.5f:id%3==1?1.25f:1;
        area=new Rectangle(-1920,0,1920,1080);
        for(int j=0;j<n;j++){
            double time=9.02+j*.02;
            int x=-960+(int)(342*Math.Sin(j*.052)),y=520+(int)(81*Math.Cos(j*.09));
            int hit=j==2?1:j==27?2:0;
            var f=new FrameIn{t=time,dt=.02,l=area.Left,y0=area.Top,r=area.Right,b=area.Bottom,
                x=x,y=y,press=hit,scroll=j==15?120:0,vol=j==32?1:0,flags=1|16384|(Cat.BodyOutline?32768:0),
                distance=guide.Distance,policy=guide.Policy,scale=dpi};
            FrameOut o;
            Need(paw_scene_step(scene,ref f,out o)!=0,"step "+text);
            Need((o.flags&16)!=0,"native raster inactive");
            string name=text+"/"+j;
            if(role.Kind==0){
                if(j==0)CreateSurface();
                var input=new Input{pointer=new Point(x,y),reset=j==0,time=time,dt=.02,raw=hit,press=hit,scroll=f.scroll,volume=f.vol,demo=""};
                Pose p=Render(input,true);
                if(p.hit!=o.hit||p.voice!=(o.voice==1)||guide.Alpha!=o.alpha)states++;
                unsafe {byte* s=o.state;if(p.state!=Marshal.PtrToStringAnsi((IntPtr)s))states++;}
                if(guide.Alpha==0){Need(o.cat.pixels==IntPtr.Zero,"unexpected visible");continue;}
                bmpGraphics.Flush(FlushIntention.Sync);
                Pixels(dibPixels,new Rectangle(p.origin,new Size(side,side)),o.cat,name);
            }else{
                var sample=new FrameInput{x=x,y=y,time=time,dt=.02,reset=j==0,press=hit,scroll=f.scroll};
                guide.Cast(companions,role,area,dpi,sample);
                if(role.Duo){
                    if(j==0)CreateSurface();
                    Vec foot=companions.Duet.CatFoot;
                    Point origin=PaintCat(foot.X,foot.Y,(float)companions.Unit,6,companions.Duet.Cat.pose,companions.Actors.Time);
                    bmpGraphics.Flush(FlushIntention.Sync);
                    Pixels(dibPixels,new Rectangle(origin,new Size(side,side)),o.cat,name+"/cat");
                }
                var actors=companions.Actors;
                Rectangle b=Overlay.SceneBounds(actors);
                using(var bitmap=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppPArgb)){
                    using(var g=Graphics.FromImage(bitmap)){
                        PenKit.Quality(g);g.Clear(Color.Transparent);
                        for(int k=0;k<actors.Count;k++){
                            Frame a=actors.Actor(k).Read();
                            Art.Draw(g,actors.Model(k),a,a.Foot.X-b.X,a.Foot.Y-b.Y,actors.Unit);
                        }
                        guide.Mark(g,b.X,b.Y);
                    }
                    var data=bitmap.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                    try{Pixels(data.Scan0,b,o.figures,name);}finally{bitmap.UnlockBits(data);}
                }
            }
        }
    }
    static Partner Role(int kind,int id,int mode,int size){
        var p=Partner.New(kind,id);p.Spot=mode;p.Size=size;return p;
    }
    [STAThread]
    internal static int RunPixels(string[] args){
        if(args.Length!=1 || Directory.Exists(args[0]))return 2;
        string folder=Path.GetFullPath(args[0]);
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Directory.CreateDirectory(folder);
        paw_scene_set_dib(create,free);
        scene=paw_scene_create(folder,IntPtr.Zero); Need(scene!=IntPtr.Zero,"create");
        try{
            var originalLibrary=new CompanionLibrary(Path.Combine(folder,"Companions"));
            originalLibrary.InstallStarters();
            PawCatalog.Publish(originalLibrary.Scan());
            using(var app=new DesktopCat(folder)){
                try{
                    for(int id=0;id<Cat.CoatCount;id++)
                        app.Replay(Role(0,id,id%3-3,id%3),null,"base "+id,5);
                    Progress("stock");
                    for(int k=1;k<=CardMyths.Count;k++)
                        app.Replay(Role(0,CardMyths.BaseId(k),-1,k%3),CardMyths.Look(k),"myth "+k,5);
                    Progress("myth");
                    for(int k=1;k<=CardHome.Count;k++)
                        app.Replay(Role(0,CardHome.BaseId(k),-1,k%3),CardHome.Look(k),"home "+k,5);
                    for(int k=1;k<=CardTide.Count;k++)
                        app.Replay(Role(0,CardTide.BaseId(k),-1,k%3),CardTide.Look(k),"tide "+k,5);
                    Progress("card");
                    foreach(var kind in Rewards.Slots){
                        if(kind==RewardKind.Trail)continue; // its independent canvas is exercised by scene_smoke
                        for(int k=1;k<=Rewards.Count(kind);k++){
                            if(!Rewards.Valid(kind,k))continue;
                            int id=Rewards.Host(kind,k);
                            var look=Rewards.Model(kind,k,id);
                            Rewards.Wear(ref look,kind,k);
                            app.Replay(Role(0,id,-1,k%3),look,kind+" "+k,4);
                        }
                    }
                    Progress("wear");
                    for(int id=0;id<=40;id++){
                        if(Shelf.IsExpression(id))continue;
                        app.Replay(Role(id<25?1:2,id,-1,id%3),null,"art "+id,5);
                    }
                    app.Replay(Role(3,0,-1,1),null,"pair",35);
                    Progress("figures");
                    for(int mode=-3;mode<4;mode++)app.Replay(Role(0,0,mode,1),null,"tracking "+mode,45);
                    Progress("all");
                }finally{app.Release();app.EndRenderer();}
            }
        }finally{
            paw_scene_destroy(scene);paw_scene_set_dib(null,null);
        }
        Console.WriteLine("allocatedDIBs={0} liveDIBs={1}, visibleFrames={2}",dibCount,owned.Count,visibleFrames);
        return owned.Count==0 && total>2000 && visibleFrames==total && pathDiff==0 && states==0 && diffPx==0?0:1;
    }
}
static class ReferencePixels{ [STAThread] public static int Main(string[] args){return DesktopCat.RunPixels(args);} }
