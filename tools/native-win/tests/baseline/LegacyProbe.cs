using System;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A one-page IPC region shared with the external reader. No working-set
// sampler, console output or managed profiling in the measured run.
static unsafe class LegacyProbe {
    [StructLayout(LayoutKind.Sequential)]
    struct State { public int stage,cycle; public IntPtr address; public double ms; public int side; }
    static State* state;
    static IntPtr ready,resume;
    [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr h,uint access,uint hi,uint lo,UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint wait);
    internal static bool CheckBuffer;
    internal static IntPtr Buffer;
    internal static int Side;
    [DllImport("psapi.dll")] internal static extern bool QueryWorkingSet(IntPtr process,IntPtr info,int size);
    internal const int Capacity=4*1024*1024;

    [STAThread] static void Main(string[] args){
        CheckBuffer=args[0]=="probe";
        if(!CheckBuffer && args[0]!="normal" && args[0]!="warmup")throw new Exception("bad mode");
        ready=new IntPtr(long.Parse(args[1])); resume=new IntPtr(long.Parse(args[2]));
        state=(State*)MapViewOfFile(new IntPtr(long.Parse(args[3])),2,0,0,(UIntPtr)4096);
        if(state==null)throw new Exception("IPC failed");
        Mark(0,0,0);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        string path=Path.Combine(Directory.GetCurrentDirectory(),"profile");
        if(Directory.Exists(path))throw new Exception("Expected a new profile");
        Directory.CreateDirectory(path);
        PawCatalog.Publish(new CompanionLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Companions")).Scan());
        File.WriteAllText(Path.Combine(path,"partners.txt"),new Roster().Serialize());
        File.WriteAllText(Path.Combine(path,"settings.txt"),"0,1,0,1,0,1,0,1,1,1,0,0,0,1,2,0,0,1,4,1");
        Mark(1,0,0);
        if(args[0]=="warmup")return;
        if(CheckBuffer)Buffer=Marshal.AllocHGlobal(Capacity);
        try {
            using(var host=new DesktopCat(path))
            using(var steps=host.ExternalTimeline())
            using(var loop=new ApplicationContext())
            using(var timer=new Timer{Interval=1}){
                timer.Tick+=delegate{
                    timer.Stop();
                    if(!steps.MoveNext()){loop.ExitThread();return;}
                    timer.Interval=steps.Current;
                    timer.Start();
                };
                timer.Start();
                Application.Run(loop);
            }
        }finally{if(CheckBuffer)Marshal.FreeHGlobal(Buffer);}
    }
    internal static void Mark(int stage,int cycle,double ms){
        state->stage=stage;state->cycle=cycle;state->ms=ms;state->side=Side;state->address=Buffer;
        if(!SetEvent(ready)||WaitForSingleObject(resume,20000)!=0)throw new Exception("no observer");
    }
}

partial class DesktopCat {
    // Mirrors StudioMemory.MeasureStudio in the 1448eba tree. Normal mode
    // adds real guide/kitten/raster updates with synthetic input. No sampling
    // of a monitor, mouse, keyboard or real session. Audio is never stepped.
    internal System.Collections.Generic.IEnumerator<int> ExternalTimeline(){
        LegacyProbe.Mark(2,0,0);
        var art=typeof(StudioWindow).GetField("warmArtwork",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        dpi=1.5f;area=new Rectangle(0,0,3840,2160);CreateSurface();LegacyProbe.Side=side;
        for(int i=0;i<30;i++){
            PaintCat(500,470,dpi*scale,0,Moves.Sit(i*.028,false),i*.028);
            if(i==0)LegacyProbe.Mark(3,0,0);
        }
        // Only the optional second process allocates the historical self-test
        // buffer. The observer counts its private pages before and after use.
        if(LegacyProbe.CheckBuffer){
            using(var process=Process.GetCurrentProcess()){
                LegacyProbe.Mark(11,0,0);
                if(!LegacyProbe.QueryWorkingSet(process.Handle,LegacyProbe.Buffer,LegacyProbe.Capacity))
                    throw new System.ComponentModel.Win32Exception();
                LegacyProbe.Mark(4,0,0);
            }
            EndRenderer();
            yield break;
        }
        LegacyProbe.Mark(4,0,0);
        if(DesktopRole.Kind!=0||DesktopRole.Id!=0||DesktopRole.Size!=1||DesktopRole.Spot!=-1||side!=376)throw new Exception("Expected black cat, smart mode");
        if(Cat.PocketRasterEntry==IntPtr.Zero)throw new Exception("Missing Rust raster");
        var tick=Stopwatch.StartNew();
        var input=new Input { time=12,dt=1.0/60,pointer=new Point(1700,1100),reset=true,toyReaction=true };
        for(int i=0;i<240;i++){
            input.time+=input.dt;Render(input,true);input.reset=false;
        }
        LegacyProbe.Mark(5,0,tick.Elapsed.TotalMilliseconds);
        tick.Restart();
        for(int i=0;i<1200;i++){
            input.time+=input.dt;
            input.pointer=new Point((int)(1700+720*Math.Sin(input.time*2.6)),(int)(1100+360*Math.Cos(input.time*3.1)));
            input.press=input.raw=(i%73==0?1:i%97==0?2:0);
            input.scroll=i%180==0?120:0;
            Render(input,true);
            if(i==299){tick.Stop();LegacyProbe.Mark(6,0,tick.Elapsed.TotalMilliseconds);tick.Start();}
        }
        LegacyProbe.Mark(7,0,tick.Elapsed.TotalMilliseconds);
        for(int cycle=1;cycle<=10;cycle++){
            tick.Restart();
            PrepareHomePage();var room=studio.Lounge;
            if(room==null)throw new Exception("Studio start failed");
            studio.OpenHiddenForTest(BuildStudioState(1.5f),1.5f);
            room.PaintForMemory();
            tick.Stop();
            double ms=tick.Elapsed.TotalMilliseconds;
            LegacyProbe.Mark(8,cycle,ms);
            studio.HidePanel();Application.DoEvents();
            if(studio.Lounge!=null||!room.IsDisposed)throw new Exception("page not released");
            PaintCat(500,470,dpi*scale,0,Moves.Sit(cycle*.028,false),cycle*.028);
            room=null;
            LegacyProbe.Mark(9,cycle,ms);
            if(cycle==10){
                yield return 3500;
                if(art!=null&&art.GetValue(studio)!=null)throw new Exception("Artwork still cached after idle");
            }
        }
        LegacyProbe.Mark(10,10,0);
        EndRenderer();
    }
}
