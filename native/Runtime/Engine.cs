// Only included in bundled builds. The Rust host owns the process and selects
// a command before any native or managed companion profile is opened.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Pocket;

internal static unsafe class PawEngine
{
    // Keep in sync with runtime/host/src/desktop.rs. Export a single,
    // versioned table instead of looking up individual symbols in each frame.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Api
    {
        internal int Version, TickSize, FrameSize, StudioSize;
        internal delegate* unmanaged<Tick*,DisplayFrame*,int> Step;
        internal delegate* unmanaged<int,byte*,byte*,int,int> Packs;
        internal delegate* unmanaged<int,int,int,int,byte*,int,int> Update;
        internal delegate* unmanaged<int,StudioIO*,int> Studio;
        internal delegate* unmanaged<int> Stop;
    }
    static Simulation scene;
    static NativeCompanions packages;
    static bool seedCatalog;
    static int initialized, disposed;

    [UnmanagedCallersOnly(EntryPoint="paw_engine_start_v1")]
    internal static int Start(Api* api,int size,int mode,byte* baseFolder,byte* version,byte* location)
    {
        try
        {
            if(api==null || size!=sizeof(Api) || baseFolder==null || version==null ||
               sizeof(Tick)!=384 || sizeof(DisplayFrame)!=160 || sizeof(StudioIO)!=8376) return -2;
            *api=default;
            string root=Marshal.PtrToStringUTF8((nint)baseFolder);
            if(string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) ||
                Marshal.PtrToStringUTF8((nint)version)!=typeof(PawEngine).Assembly.GetName().Version.ToString(3))
                return -2;
            if(Interlocked.Exchange(ref initialized,1)!=0)return -3;
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY",Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar);
            // NativeAOT shared libraries have no managed entry assembly. Look
            // up the two optional desktop bridges and Skia beside the host,
            // never relative to the open document or working directory.
            NativeLibrary.SetDllImportResolver(typeof(PawEngine).Assembly,Resolve);
            NativeLibrary.SetDllImportResolver(typeof(SkiaSharp.SKBitmap).Assembly,Resolve);
            string path=location==null?null:Marshal.PtrToStringUTF8((nint)location);
            if(mode>=2)return Command(mode,path);
            if(mode<0)return -2;
            bool testing=mode==1;
            seedCatalog=!testing;
            scene=new Simulation();
            packages=new NativeCompanions(testing,()=>NativeStudio.Instance?.CatalogChanged());
            NativeStudio.Instance=new NativeStudio(packages,scene,testing);
            UpdateBridge.Initialize(packages);
            *api=new Api {
                Version=1, TickSize=sizeof(Tick), FrameSize=sizeof(DisplayFrame), StudioSize=sizeof(StudioIO),
                Step=&Step, Packs=&Packs, Update=&UpdateBridge.Invoke, Studio=&NativeStudio.Invoke, Stop=&Stop
            };
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine("PawCursor engine: {0}",ex);
            Finish();
            return -1;
        }
    }

    static IntPtr Resolve(string name,System.Reflection.Assembly assembly,DllImportSearchPath? policy)
    {
        string module=name switch {
            "libSkiaSharp" or "SkiaSharp" => "SkiaSharp",
            "PawApp" when OperatingSystem.IsMacOS() => "PawApp",
            "PawLinux" when OperatingSystem.IsLinux() => "PawLinux",
            _ => null
        };
        if(module==null)return IntPtr.Zero;
        string file="lib"+module+(OperatingSystem.IsWindows()?".dll":OperatingSystem.IsMacOS()?".dylib":".so");
        string p=Path.Combine(AppContext.BaseDirectory,file);
        if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(file);
        return NativeLibrary.Load(p);
    }

    static int Command(int mode,string path)
    {
        try
        {
            switch(mode)
            {
                case 2:
                case 3:
                    Locale.VerifyAll(Cat.CoatCount,12);
                    MotionChecks.Verify();
                    FusionChecks.Verify();
                    MacChecks.Verify(mode==3);
                    Console.WriteLine("All coats, gallery entries, 30/60/120 Hz action, sound and Duo checks passed.");
                    return 0;
                case 4 when path!=null: Catalog.Write(path);return 0;
                case 5 when path!=null: NativeCompanions.Verify(path);return 0;
                case 6 when path!=null: StudioChecks.Verify(path);return 0;
                default:return -2;
            }
        }
        finally { Finish(); }
    }

    [UnmanagedCallersOnly]
    static int Step(Tick* request,DisplayFrame* result)
    {
        try
        {
            if(request==null || result==null || scene==null)return -2;
            scene.Advance(*request);
            *result=scene.Render(*request);
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return -1;}
    }

    [UnmanagedCallersOnly]
    static int Packs(int op,byte* path,byte* result,int capacity)
    {
        try
        {
            if(packages==null)return -1;
            if(op==0){
                if(NativeStudio.Instance?.Browsing==true)return 0;
                if(seedCatalog){packages.Library.InstallStarters();seedCatalog=false;}
            }
            return packages.Call(op,path,result,capacity);
        }
        catch(Exception e){
            Console.Error.WriteLine("Companion operation {0} failed: {1}",op,e.GetType().Name);
            if(result!=null && capacity>0)*result=0;
            return -1;
        }
    }

    [UnmanagedCallersOnly]
    static int Stop()=>Finish();

    static int Finish()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0)return 0;
        int result=0;
        void Close(Action close)
        {
            try{close();}
            catch(Exception e){
                Console.Error.WriteLine("PawCursor shutdown: {0}",e.GetType().Name);
                result=-1;
            }
        }
        Close(()=>NativeStudio.Instance?.Dispose());
        NativeStudio.Instance=null;
        // If a download is still unwinding, release its library on completion.
        Close(()=>UpdateBridge.Shutdown(packages));
        packages=null;
        Close(()=>scene?.Dispose());
        scene=null;
        Close(Art.Release);
        Close(Shelf.Release);
        return result;
    }
}
