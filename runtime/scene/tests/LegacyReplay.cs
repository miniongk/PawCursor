// Built against the pinned Framework release. The caller supplies an isolated
// Win32 desktop and synthetic inputs. Never invoke the interactive timer loop.
using System;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Pocket;

static unsafe class LegacyReplay {
    struct Sync{public int stage,cycle;public IntPtr address;public double duration;public int side;}
    [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr h,uint access,uint hi,uint lo,UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long start,out long end,out long kernel,out long user);
    static Sync* sync;
    static IntPtr ready,resume;
    internal static void Sample(int stage,int count,double ms){
        sync->stage=stage;sync->cycle=count;sync->duration=ms;sync->address=IntPtr.Zero;sync->side=0;
        if(!SetEvent(ready)||WaitForSingleObject(resume,20000)!=0)throw new IOException("observer");
    }
    internal static long Cpu(){
        long a,b,k,u;
        if(!GetProcessTimes(new IntPtr(-1),out a,out b,out k,out u))throw new IOException("CPU");
        return k+u;
    }
    internal static ulong Fold(ulong h,int x){return unchecked((h^(uint)x)*1099511628211UL);}
    internal struct Metrics{
        internal ulong hash;
        internal double p50,p95,cpu;
        internal void Print(){
            Console.WriteLine("{0:x16},{1:F3},{2:F3},{3:F3}",hash,p50,p95,cpu);
        }
    }
    [STAThread] static int Main(string[] args){
        if(args.Length!=4)return 2;
        ready=new IntPtr(long.Parse(args[1]));resume=new IntPtr(long.Parse(args[2]));
        sync=(Sync*)MapViewOfFile(new IntPtr(long.Parse(args[3])),2,0,0,(UIntPtr)4096);
        if(sync==null)return 2;
        Sample(0,0,0);
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string profile=Path.Combine(root,"p"+int.Parse(args[0]));
        if(!File.Exists(Path.Combine(profile,".replay")))return 2;
        var library=new CompanionLibrary(Path.Combine(profile,"Companions"));
        PawCatalog.Publish(library.Scan());
        if(args[0]=="0")return 0; // prime verified files outside measured processes
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        byte[] data=File.ReadAllBytes(Path.Combine(root,"frames.bin"));
        using(var form=new DesktopCat(profile)){
            try{form.MeasureFrames(int.Parse(args[0]),data);}
            finally{form.FinishReplay();}
        }
        return 0;
    }
}

partial class DesktopCat {
    internal void FinishReplay(){Release();EndRenderer();}
    // Same GDI submission and Pocket DIB allocation path as Desktop.Tick and
    // RenderCompanions. Only the actual pointer and clock are substituted.
    void DrawReplay(Input i,Partner p){
        Point pos=Point.Empty;
        if(p.Kind==Partner.Cat){
            if(i.reset)CreateSurface();
            pos=Render(i,true).origin;
        }else{
            var sample=new FrameInput{x=i.pointer.X,y=i.pointer.Y,time=i.time,dt=i.dt,reset=i.reset,press=i.raw,scroll=i.scroll};
            guide.Cast(companions,p,area,dpi,sample);
            if(p.Duo){
                if(i.reset)CreateSurface();
                Vec foot=companions.Duet.CatFoot;
                pos=PaintCat(foot.X,foot.Y,(float)companions.Unit,6,companions.Duet.Cat.pose,companions.Actors.Time);
            }
        }
        if(guide.Alpha==0)throw new InvalidDataException("Hidden reference layer");
        if(p.Kind==Partner.Cat||p.Duo){
            var size=new Size(side,side);
            var src=Point.Empty;
            var b=new Blend{opacity=guide.Alpha,alpha=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref src,0,ref b,2))
                throw new System.ComponentModel.Win32Exception();
            if(!Visible)Show();
        }
        if(p.Kind!=Partner.Cat)overlay.PlaceScene(companions.Actors,guide.Alpha,guide);
    }
    internal void MeasureFrames(int spec,byte[] data){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;TopMost=true;
        StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(-20000,-20000,1,1);
        area=new Rectangle(0,0,3840,2160);
        dpi=(spec%1000)/100f;
        var p=DesktopRole;
        if(p.Kind!=spec/1000||p.Size!=1||p.Spot!=-1||Cat.PocketRasterEntry==IntPtr.Zero)
            throw new InvalidDataException("Reference role or raster");
        long[] micros=new long[1200];
        LegacyReplay.Sample(2,0,0);
        LegacyReplay.Cpu();
        Batch(data,micros,p,0,30,0);
        var idle=Batch(data,micros,p,30,240,5);
        var moving=Batch(data,micros,p,270,1200,7);
        idle.Print(); moving.Print();
    }
    LegacyReplay.Metrics Batch(byte[] bytes,long[] samples,Partner p,int start,int n,int stage){
        ulong hash=14695981039346656037UL;
        long cpu=LegacyReplay.Cpu(),a=Stopwatch.GetTimestamp();
        for(int j=0;j<n;j++){
            int k=(start+j)*24;
            // The cat can autonomously start a random trick after 4.2 seconds.
            // Reset on the final warm-up frame to keep the measured rest below 4.2s.
            var input=new Input{time=BitConverter.ToDouble(bytes,k),dt=1.0/60,
                reset=k==0||p.Kind==Partner.Cat&&start+j==29,
                pointer=new Point(BitConverter.ToInt32(bytes,k+8),BitConverter.ToInt32(bytes,k+12)),
                raw=BitConverter.ToInt32(bytes,k+16),scroll=BitConverter.ToInt32(bytes,k+20),
                demo="",toyReaction=true};
            input.press=input.raw;
            long t=Stopwatch.GetTimestamp();
            DrawReplay(input,p);
            samples[j]=Stopwatch.GetTimestamp()-t;
            RectangleF r=guide.Footprint;
            hash=LegacyReplay.Fold(hash,(int)Math.Floor(r.Left));
            hash=LegacyReplay.Fold(hash,(int)Math.Floor(r.Top));
            hash=LegacyReplay.Fold(hash,(int)Math.Ceiling(r.Right));
            hash=LegacyReplay.Fold(hash,(int)Math.Ceiling(r.Bottom));
        }
        long elapsed=Stopwatch.GetTimestamp()-a;
        cpu=LegacyReplay.Cpu()-cpu;
        if(stage!=0)LegacyReplay.Sample(stage,n,1000.0*elapsed/Stopwatch.Frequency);
        Array.Sort(samples,0,n);
        return new LegacyReplay.Metrics{hash=hash,p50=samples[n/2]*1e6/Stopwatch.Frequency,
            p95=samples[n*95/100]*1e6/Stopwatch.Frequency,cpu=cpu*.1/n};
    }
}
