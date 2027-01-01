using System;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;

internal static unsafe class Program
{
    static Simulation scene;
#if PAW_PORTABLE
    static NativeCompanions packages;
    static bool seedCatalog;
    [UnmanagedCallersOnly]
    static int CompanionCall(int op,byte* path,byte* result,int capacity)
    {
        try{
            if(packages==null)return -1;
            if(op==0){
                if(NativeStudio.Instance?.Browsing==true)return 0;
                if(seedCatalog){packages.Library.InstallStarters();seedCatalog=false;}
            }
            return packages.Call(op,path,result,capacity);
        }
        catch(Exception e){
            Console.Error.WriteLine("Companion operation "+op+" failed: "+e.GetType().Name);
            if(result!=null && capacity>0)*result=0;
            return -1;
        }
    }
#endif
    [DllImport("PawLinux", EntryPoint="paw_run", CallingConvention=CallingConvention.Cdecl)]
    static extern int Launch(delegate* unmanaged<Tick*, DisplayFrame*, int> next, int tickSize,
                             int displaySize, int argc, nint* argv
#if PAW_PORTABLE
                             ,delegate* unmanaged<int,byte*,byte*,int,int> packs
                             ,delegate* unmanaged<int,int,int,int,byte*,int,int> update
                             ,delegate* unmanaged<int,StudioIO*,int> studio
#endif
                             );

    [UnmanagedCallersOnly]
    static int Next(Tick* request, DisplayFrame* result)
    {
        // Never let a managed exception cross the GTK event dispatch boundary.
        try
        {
            if (request == null || result == null) return -2;
            scene.Advance(*request);
            *result = scene.Render(*request);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return -1;
        }
    }
    static int Main(string[] args)
    {
        try
        {
#if PAW_PORTABLE
            if(args.Length==2 && args[0]=="--check-studio")
            {
                StudioChecks.Verify(args[1]);
                return 0;
            }
            if(args.Length==2 && args[0]=="--check-packs")
            {
                NativeCompanions.Verify(args[1]);
                return 0;
            }
#endif
            if (args.Length == 2 && args[0] == "--export-resources")
            {
                Catalog.Write(args[1]);
                return 0;
            }
            if (args.Length == 1 && args[0] is "--self-test" or "--stress-test")
            {
                Locale.VerifyAll(Cat.CoatCount, 12);
                MotionChecks.Verify();
                FusionChecks.Verify();
                MacChecks.Verify(args[0] == "--stress-test");
                Console.WriteLine("Linux engine: all coats, gallery entries, 30/60/120 Hz action, sound and Duo checks passed.");
                return 0;
            }
            if (args.Length==1 && args[0]=="--version")
            {
                Console.WriteLine("PawCursor 2.7.0");
                return 0;
            }
            if (!OperatingSystem.IsLinux()) return 2;
            scene = new Simulation();
#if PAW_PORTABLE
            bool smoke=Array.IndexOf(args,"--smoke-test")>=0;
            seedCatalog=!smoke;
            packages=new NativeCompanions(smoke,()=>NativeStudio.Instance?.CatalogChanged());
            NativeStudio.Instance=new NativeStudio(packages,scene,smoke);
            UpdateBridge.Initialize(packages);
#endif
            var argv = new nint[args.Length + 2];
            try
            {
                argv[0] = Marshal.StringToCoTaskMemUTF8(Environment.ProcessPath ?? "pawcursor");
                for (int i=0; i<args.Length; ++i)
                    argv[i+1] = Marshal.StringToCoTaskMemUTF8(args[i]);
                fixed (nint* ptr=argv)
                    return Launch(&Next,sizeof(Tick),sizeof(DisplayFrame),args.Length+1,ptr
#if PAW_PORTABLE
                    ,&CompanionCall,&UpdateBridge.Invoke,&NativeStudio.Invoke
#endif
                    );
            }
            finally { foreach (var arg in argv) if (arg!=0) Marshal.FreeCoTaskMem(arg); }
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally {
#if PAW_PORTABLE
            NativeStudio.Instance?.Dispose();
            NativeStudio.Instance=null;
            UpdateBridge.Shutdown();
            packages?.Dispose();
#endif
            scene?.Dispose(); Art.Release(); Shelf.Release();
        }
    }
}
