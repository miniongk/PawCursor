#if PAW_CARD_LAB && !PAW_PORTABLE
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Build both revisions with the runtime -Tests compiler arguments, adding
// /main:StudioMemory, this file and tools/runtime/checks-cards/CardStudioChecks.cs.
// Run StudioMemory.exe > studio.csv in a separate build with Content and
// Companions. Compare closed,10 with idle,110. --short omits the last wait.
// Use the same 1.5x scale and clean profile for both. No GC or WS trim.
static class StudioMemory
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int kind);
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool QueryWorkingSet(IntPtr process,IntPtr info,int size);
    // Process.Refresh can allocate the full process/thread snapshot in
    // .NET Framework. Sample only this process, without inflating its heap.
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo{
        public uint Size,Faults;
        public UIntPtr Peak,Current,PeakPaged,Paged,PeakNonpaged,Nonpaged,Pagefile,PeakPagefile,Private;
    }
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool GetProcessMemoryInfo(IntPtr process,ref MemoryInfo counters,uint size);
    static readonly Process proc=Process.GetCurrentProcess();
    static IntPtr info;
    const int Capacity=4*1024*1024;
    static unsafe long PrivatePages(){
        if(!QueryWorkingSet(proc.Handle,info,Capacity))throw new System.ComponentModel.Win32Exception();
        long* pages=(long*)info;
        long n=0;
        for(int i=1;i<=pages[0];i++)if((pages[i]&0x100)==0)n++;
        return n*Environment.SystemPageSize;
    }
    internal static long Bytes {get{return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;}}
    internal static void Measure(string phase,int cycle,double ms,long bytes){
        var counters=new MemoryInfo{Size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
        if(!GetProcessMemoryInfo(proc.Handle,ref counters,counters.Size))throw new System.ComponentModel.Win32Exception();
        var ws=PrivatePages()/1048576d;
        Console.WriteLine("{0},{1},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7},{8},{9:F2},{10}",
            phase,cycle,ws,counters.Private.ToUInt64()/1048576d,GC.GetTotalMemory(false)/1048576d,
            Bytes/1048576d,GetGuiResources(proc.Handle,0),GetGuiResources(proc.Handle,1),
            GC.CollectionCount(2),ms,bytes);
    }
    // Let real timer callbacks drain, without continuously creating managed
    // message loops or enumerating every system thread in the sampler.
    internal static void Rest(int ms){
        using(var loop=new ApplicationContext())
        using(var timer=new Timer{Interval=ms}){
            timer.Tick+=delegate{timer.Stop();loop.ExitThread();};
            timer.Start();Application.Run(loop);
        }
    }
    [STAThread]static void Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        AppDomain.MonitoringIsEnabled=true;
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string path=Path.Combine(root,"studio-memory-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        var packs=Path.Combine(root,"Companions");
        if(Directory.GetFiles(packs,"*.paw").Length!=36)throw new InvalidOperationException("Expected 36 reference packs");
        PawCatalog.Publish(new CompanionLibrary(packs).Scan());
        File.WriteAllText(Path.Combine(path,"partners.txt"),new Roster().Serialize());
        File.WriteAllText(Path.Combine(path,"settings.txt"),"0,1,0,1,0,1,0,1,1,1,0,0,0,1,2,0,0,1,4,1");
        info=Marshal.AllocHGlobal(Capacity);
        try{
            Console.WriteLine("phase,cycle,private_working_MiB,commit_MiB,managed_MiB,allocated_MiB,gdi,user,GC2,open_ms,open_bytes");
            using(var host=new DesktopCat(path))host.MeasureStudio(args.Length==1&&args[0]=="--short");
        }finally{Marshal.FreeHGlobal(info);proc.Dispose();}
    }
}
internal sealed partial class CardRoom
{
    internal void PaintForMemory(){
        // A window outside the desktop may never receive WM_PAINT.
        using(var b=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(b)){
            PaintHome(g,ScaleUi);
            if(wall==null||hits.Count==0)throw new InvalidOperationException("Home was not rendered");
        }
    }
}
partial class DesktopCat
{
    internal void MeasureStudio(bool quick){
        // Older baselines have no artwork cache. Verify expiry where present.
        var art=typeof(StudioWindow).GetField("warmArtwork",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        dpi=1.5f;area=new Rectangle(0,0,3840,2160);CreateSurface();
        for(int i=0;i<30;i++)PaintCat(500,470,dpi*scale,0,Moves.Sit(i*.028,false),i*.028);
        StudioMemory.Measure("desktop",0,0,0);
        var tick=new Stopwatch();
        for(int cycle=1;cycle<=110;cycle++){
            long start=StudioMemory.Bytes;
            tick.Restart();
            PrepareHomePage();var room=studio.Lounge;
            if(room==null)throw new Exception("Studio start failed");
            studio.OpenHiddenForTest(BuildStudioState(1.5f),1.5f);
            room.PaintForMemory();
            tick.Stop();
            double ms=tick.Elapsed.TotalMilliseconds;
            long diff=StudioMemory.Bytes-start;
            if(cycle==1||cycle%10==0)StudioMemory.Measure("opened",cycle,ms,diff);
            studio.HidePanel();Application.DoEvents();
            if(studio.Lounge!=null||!room.IsDisposed)throw new Exception("page not released");
            PaintCat(500,470,dpi*scale,0,Moves.Sit(cycle*.028,false),cycle*.028);
            if(cycle==10||cycle==110){
                StudioMemory.Rest(3500);
                if(art!=null&&art.GetValue(studio)!=null)throw new Exception("Artwork still cached after idle");
            }
            if(cycle==1||cycle%10==0)StudioMemory.Measure("closed",cycle,ms,diff);
        }
        if(!quick){StudioMemory.Rest(56500);StudioMemory.Measure("idle",110,0,0);}
        EndRenderer();
    }
}
#endif
