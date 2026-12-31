using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// Representative Windows desktop workloads without waiting on the compositor,
// the application's frame timer, the network or an audio device.
static class RuntimeBench
{
    static readonly CultureInfo En=CultureInfo.InvariantCulture;
    internal static int GetId(string kind)
    {
        if(kind=="cat")return 0;
        if(kind=="panda")return Cat.RedPanda;
        for(int i=AnimalBook.First;i<Cat.CoatCount;i++)if(AnimalBook.Get(i).Kind==kind)return i;
        throw new ArgumentException(kind);
    }
    static Kitten Actor()
    {
        var k=new Kitten();
        typeof(Kitten).GetField("rng",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(k,new Random(711));
        return k;
    }
    static FrameInput Input(int id,int n,float unit)
    {
        double t=n/60.0;
        return new FrameInput{animal=id,time=t,dt=1.0/60,width=1920,height=1080,unit=unit,
            x=960+475*Math.Sin(t*2.6),y=548+239*Math.Cos(t*3.1),reset=n==0,demo="",
            press=n%180==60?1:0,scroll=n%180==120?1:0};
    }
    internal static void Measure(string name,int count,Action<int> frame)
    {
        int warm=Math.Min(55,count);
        for(int i=0;i<warm;i++)frame(i);
        double[] times=new double[count];
        var proc=Process.GetCurrentProcess();
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        var cpu=proc.TotalProcessorTime;
        int collections=GC.CollectionCount(0);
        long alloc=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        long started=Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++)
        {
            long s=Stopwatch.GetTimestamp();
            frame(i);
            times[i]=1e6*(Stopwatch.GetTimestamp()-s)/Stopwatch.Frequency;
        }
        double dt=(Stopwatch.GetTimestamp()-started)*1e6/Stopwatch.Frequency/count;
        double cost=(proc.TotalProcessorTime-cpu).TotalMilliseconds*1000/count;
        long allocated=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-alloc;
        Array.Sort(times);
        proc.Refresh();
        Console.WriteLine(String.Format(En,"{0},{1},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7:F1},{8:F2},{9:F2},{10:F2}",name,count,
            dt,times[count/2],times[(int)(count*.95)],cost,GC.CollectionCount(0)-collections,allocated/(double)count,
            proc.PrivateMemorySize64/1048576.0,proc.WorkingSet64/1048576.0,proc.PeakWorkingSet64/1048576.0));
        proc.Dispose();
    }
    internal sealed class Stage : IDisposable
    {
        readonly Bitmap bitmap;
        readonly Graphics screen;
        readonly GCHandle pin;
        internal readonly Cat model;
        internal readonly int side;
        internal readonly byte[] data;
        internal readonly float unit;
        internal Stage(float scale,int density=0)
        {
            unit=scale;
            side=Math.Min(960,(int)Math.Ceiling(216*unit));
            data=new byte[side*side*4];
            pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            bitmap=new Bitmap(side,side,side*4,PixelFormat.Format32bppPArgb,pin.AddrOfPinnedObject());
            screen=Graphics.FromImage(bitmap);
            model=new Cat(density==0?(unit>1.85?3:2):density);
        }
        internal void Paint(int id,Posture p,double t)
        {
            screen.ResetTransform();
            screen.Clear(Color.Transparent);
            screen.TranslateTransform(side*.5f,side*.7f);
            screen.ScaleTransform(unit,unit);
            model.Draw(screen,id,p,t);
            screen.Flush();
        }
        public void Dispose(){model.Dispose();screen.Dispose();bitmap.Dispose();pin.Free();}
        internal void Draw(int id,Posture p,double t,double x,double y)
        {
            Array.Clear(data,0,data.Length);
            model.DrawDirect(pin.AddrOfPinnedObject(),side,screen,
                (float)(x-Math.Round(x-side*.5)),(float)(y-Math.Round(y-side*.7)),unit,id,p,t);
        }
    }
    static void Proof(string dir)
    {
        Directory.CreateDirectory(dir);
        using(var writer=new StreamWriter(Path.Combine(dir,"frames.csv"),false,new UTF8Encoding(false)))
        using(var sha=SHA256.Create())
        foreach(float scale in new float[]{.70f,1.16f,2.32f})
        using(var stage=new Stage(scale))
        for(int i=0;i<Cat.CoatCount;i++)
        {
            var k=Actor();
            for(int n=0;n<153;n++)
            {
                var input=Input(i,n,stage.unit);
                k.Step(input);
                if(n!=0&&n!=12&&n!=46&&n!=65&&n!=100&&n!=125&&n!=152)continue;
                Cat.BodyOutline=n!=46&&n!=125;
                stage.Draw(i,k.pose,input.time,k.x,k.y);
                var hash=BitConverter.ToString(sha.ComputeHash(stage.data)).Replace("-","");
                writer.WriteLine(i+","+scale.ToString(En)+","+n+","+k.state+","+hash);
            }
            Cat.BodyOutline=true;
        }
    }
    static void Extended(string dir)
    {
        Directory.CreateDirectory(dir);
        using(var writer=new StreamWriter(Path.Combine(dir,"extended.csv"),false,new UTF8Encoding(false)))
        using(var sha=SHA256.Create())
        for(int density=1;density<=4;density++)
        using(var stage=new Stage(new float[]{0,.44f,1.725f,2.075f,3.177f}[density],density))
        for(int id=0;id<Cat.CoatCount;id++)
        {
            for(int j=0;j<4;j++)
            {
                var look=PetLook.Original(id);
                if(j!=0){
                    for(int channel=0;channel<9;channel++)look[channel]=unchecked((int)0xff000000)|((0xc67adc+id*61210+channel*58444+j*55679)&0x00ffffff);
                    look.Collar=(CollarType)(1+(id+j)%4);
                    look.Hat=(HatType)(1+(id+j)%4);
                    look.Print=(PrintType)(1+(id+j*3)%16);
                    if((int)look.Print==5)look.Print=PrintType.Ring;
                }
                stage.model.Preview=look;
                double time=3.113+j*.744+id*.009;
                Posture p=Moves.Sit(time,j==0);
                var animal=AnimalBook.Get(id);
                if(animal!=null)AnimalMotion.Expression(animal,ref p,"sit",time);
                p.yaw=-1.96+j*.926;p.roll=.17*j;p.head.x+=j*1.3;
                p.dizzy=j==1?.81:0;p.stretch=j==3?.69:0;p.mouth=j==1?.72:.01;
                p.wristL=.46*j/3;p.open=.88;p.spark=.61;
                Cat.BodyOutline=(j&1)==0;
                if(j==2)stage.Paint(id,p,time);
                else stage.Draw(id,p,time,73.125+j*.353,691.17+j*.341);
                var hash=BitConverter.ToString(sha.ComputeHash(stage.data)).Replace("-","");
                writer.WriteLine(id+","+density+","+j+","+hash+","+stage.model.Buffers(sha));
            }
            Cat.BodyOutline=true;
        }
    }
    internal static void Header()
    {
        Console.WriteLine("case,frames,mean_us,p50_us,p95_us,cpu_us,gen0,allocated_B_per_frame,private_MiB,working_MiB,peak_MiB");
    }
    static void Run(int frames)
    {
        Header();
        foreach(string type in new[]{"cat","panda","fox","ferret","duck","crow","snake","milkfrog"})
        {
            int id=GetId(type);
            float unit=Partner.New(Partner.Cat,id).CatScale;
            var k=Actor();
            Measure(type+".motion",frames*12,delegate(int n){k.Step(Input(id,n,unit));});
            using(var stage=new Stage(unit))
            {
                Measure(type+".chase",frames,delegate(int n){
                    var input=Input(id,n,unit);
                    k.Step(input);
                    stage.Draw(id,k.pose,input.time,k.x,k.y);
                });
                Measure(type+".rest",frames,delegate(int n){
                    double t=n/45.0;
                    Posture p=Moves.Sit(t,false);
                    var a=AnimalBook.Get(id);
                    if(a!=null)AnimalMotion.Expression(a,ref p,"sit",t);
                    stage.Draw(id,p,t,713.125,423.875);
                });
            }
        }
    }
#if PAW_RUST
    // Isolate the hot caller from the WinForms message pump and one-off
    // model construction, without changing the normal benchmark CSV.
    static void SteadyAllocations()
    {
        if(Cat.PocketRasterEntry==IntPtr.Zero)throw new InvalidOperationException("Native raster required");
        var counter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if(counter==null)throw new NotSupportedException("Thread allocation counter unavailable");
        var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),counter);
        const int frames=240;
        foreach(int id in new[]{0,GetId("hamster-winter")})
        {
            var role=Partner.New(0,id);
            role.Spot=Partner.Classic;
            var guide=Pocket.DesktopGuide.ForDesktop();
            var actor=Actor();
            float unit=role.ClassicScale*1.5f;
            using(var stage=new Stage(unit))
            {
                long start=allocated();
                for(int n=0;n<frames+60;n++)
                {
                    if(n==60)start=allocated();
                    var sample=Input(id,n,unit);
                    sample.press=sample.scroll=0;
                    guide.Cat(actor,role,new RectangleF(0,0,1920,1080),1.5f,sample);
                    stage.Draw(id,actor.pose,sample.time,actor.x,actor.y);
                }
                long bytes=allocated()-start;
                Console.WriteLine("id={0} frames={1} caller_bytes={2}",id,frames,bytes);
                if(bytes!=0)throw new InvalidOperationException("Steady movement allocated on the drawing thread");
            }
        }
    }
#endif
    [STAThread] public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture=En;
        AppDomain.MonitoringIsEnabled=true;
#if PAW_RUST
        if(args.Length==1&&args[0]=="--steady"){SteadyAllocations();return 0;}
#endif
        if(args.Length==2&&args[0]=="--host")DesktopCat.CompareHost(int.Parse(args[1],En));
        else if(args.Length==2&&args[0]=="--extended")Extended(args[1]);
        else if(args.Length==2&&args[0]=="--proof")Proof(args[1]);
        else Run(args.Length==1?int.Parse(args[0],En):240);
        return 0;
    }
}

internal sealed partial class Cat
{
    byte[] dataForTest;
    internal string Buffers(SHA256 sha)
    {
        int n=parts.Length;
        if(dataForTest==null)dataForTest=new byte[9*n];
        Buffer.BlockCopy(parts,0,dataForTest,0,n);
        Buffer.BlockCopy(depth,0,dataForTest,n,n*4);
        Buffer.BlockCopy(pixels,0,dataForTest,n*5,n*4);
        return BitConverter.ToString(sha.ComputeHash(dataForTest)).Replace("-","");
    }
}

// Windows host comparison, using the same companion controller, scene, Windows
// surface, rendering and sound bank as the shipped executable. Submit the real
// native windows at zero opacity: no input hook, v-sync wait or device playback.
partial class DesktopCat
{
    internal static void CompareHost(int frames)
    {
        System.Windows.Forms.Application.EnableVisualStyles();
        RuntimeBench.Header();
        using(var quit=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset))
        using(var open=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset))
        using(var app=new DesktopCat(quit,open,true))
        {
            app.Shown-=app.Start;
            typeof(Kitten).GetField("rng",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app.kitten,new Random(711));
            app.effects.SetVolume(35);
            foreach(string name in new[]{"cat","fox","crow","bubu","balls","pair"})
            {
                var role=name=="bubu"?Partner.New(1,0):name=="balls"?Partner.New(2,40):
                    name=="pair"?Partner.New(3,0):Partner.New(0,RuntimeBench.GetId(name));
                app.SelectRole(role);
                app.ready=false;
                app.raise=double.MaxValue;
                int index=0;
                RuntimeBench.Measure(name+".host",frames,delegate(int n){app.Deliver(index++,role);});
                app.Withdraw();
            }
        }
    }
    void Deliver(int n,Partner role)
    {
        double t=1+n/60.0;
        int press=n%180==60?1:0;
        count=n;
        var input=new Input{time=t,dt=1.0/60,raw=press,demo="",
            pointer=new Point((int)(760+380*Math.Sin(t*2.6)),(int)(433+228*Math.Cos(t*3.1)))};
        if(role.Kind!=0){RenderCompanions(input,true);return;}
#if PAW_LEGACY_POINTER_INPUT
        bool reset=RefreshWorkArea(role,input.pointer);
#else
        bool reset=RefreshWorkArea(role,input);
#endif
        area=pocketArea;
        if(reset)CreateSurface();
        var frame=new FrameInput{x=input.pointer.X,y=input.pointer.Y,time=t,dt=input.dt,reset=reset,
            press=press,width=area.Width,height=area.Height,unit=dpi*scale,demo=""};
        guide.Cat(kitten,role,area,dpi,frame);
        Point origin=PaintCat(kitten.x,kitten.y,dpi*scale,role.Id,kitten.pose,t);
        origin.Offset(area.Location);
        effects.PartnerStep(role.Id,kitten.state,t,kitten.hit,kitten.voice,kitten.motionCue);
        var size=new Size(side,side);
        var src=Point.Empty;
        var blend=new Blend{opacity=0,alpha=1};
        if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref size,dc,ref src,0,ref blend,2))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(!Visible)Show();
    }
}
