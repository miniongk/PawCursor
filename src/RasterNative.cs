#if PAW_RUST
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed partial class Cat
{
    // Versioned exports keep an older DLL from being called with a new layout.
    // All passes are optional together. A successful load stays alive
    // for the lifetime of the process, including concurrent model instances.
    internal static IntPtr PocketRasterEntry { get { return RasterNative.Active==null ? IntPtr.Zero : RasterNative.Active.Pocket; } }

    sealed unsafe class RasterNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Shape
        {
            internal int x0,x1,y0,y1,part;
            internal float cx,cy,cz,xx,yy,xy,zx,zy,zz;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void Spans(byte* ids, float* z, int w, int h, int samples, Shape* shapes, int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void Prepare(byte* ids, float* z, int* colors, int* sums,
            int w, int h, int x0, int x1, int y0, int y1, int d, int radius, int* rim, int border, byte* keep);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void Resolve(int* src, int w, int h, int* dst, int stride,
            Footprint* columns, int nx, Footprint* rows, int ny);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void Light(byte* ids, float* z, float* light, int stride, int width, int height, float nz);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void Shadow(int* dst, int side, float cx, float cy, float rx, float ry, int alpha);

        internal IntPtr Pocket;
        internal readonly Shadow Stamp;
        internal readonly Light Illuminate;
        internal readonly Spans Draw;
        internal readonly Prepare Filter;
        internal readonly Resolve Composite;
        internal static readonly RasterNative Active = Load();

#if PAW_PORTABLE
        static IntPtr GetProcAddress(IntPtr library,string name)
        {
            IntPtr addr;
            return NativeLibrary.TryGetExport(library,name,out addr)?addr:IntPtr.Zero;
        }
        static void FreeLibrary(IntPtr dll){NativeLibrary.Free(dll);}
#else
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
        [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr dll, string name);
        [DllImport("kernel32.dll", ExactSpelling=true)]
        static extern bool FreeLibrary(IntPtr dll);
#endif

        RasterNative(IntPtr spans, IntPtr prepare, IntPtr resolve, IntPtr light, IntPtr shadow)
        {
            Stamp=Marshal.GetDelegateForFunctionPointer<Shadow>(shadow);
            Illuminate=Marshal.GetDelegateForFunctionPointer<Light>(light);
            Draw=Marshal.GetDelegateForFunctionPointer<Spans>(spans);
            Filter=Marshal.GetDelegateForFunctionPointer<Prepare>(prepare);
            Composite=Marshal.GetDelegateForFunctionPointer<Resolve>(resolve);
        }

        static RasterNative Load()
        {
            if(IntPtr.Size!=8)return null;
#if !PAW_PORTABLE
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return null;
#endif
            IntPtr dll=IntPtr.Zero;
            try
            {
#if PAW_PORTABLE
                dll=NativeCompanions.Module("paw_raster");
#else
                string path=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paw_raster.dll"));
                if(!File.Exists(path))return null;
#if PAW_PACKS
                // Keep the file read-locked until the loader maps the exact binary
                // which passed validation. Fall back to managed rendering otherwise.
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var sha=System.Security.Cryptography.SHA256.Create())
                {
                    if(file.Length>1048576 || BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=PackRuntime.RasterHash)return null;
                    dll=LoadLibraryExW(path,IntPtr.Zero,0x800);
                }
#else
                dll=LoadLibraryExW(path,IntPtr.Zero,0x800);
#endif
#endif
                if(dll==IntPtr.Zero)return null;
                IntPtr spans=GetProcAddress(dll,"paw_spans_v1");
                IntPtr prepare=GetProcAddress(dll,"paw_prepare_v1");
                IntPtr resolve=GetProcAddress(dll,"paw_resolve_v1");
                IntPtr light=GetProcAddress(dll,"paw_light_v1");
                IntPtr shadow=GetProcAddress(dll,"paw_shadow_v1");
                if(spans==IntPtr.Zero || prepare==IntPtr.Zero || resolve==IntPtr.Zero ||
                    light==IntPtr.Zero || shadow==IntPtr.Zero)return null;
                RasterNative api=new RasterNative(spans,prepare,resolve,light,shadow);
                api.Pocket=GetProcAddress(dll,"paw_pocket_v2");
                dll=IntPtr.Zero;
                return api;
            }
            catch(IOException) { return null; }
            catch(UnauthorizedAccessException) { return null; }
            catch(System.Security.Cryptography.CryptographicException) { return null; }
            catch(DllNotFoundException) { return null; }
            catch(EntryPointNotFoundException) { return null; }
            catch(BadImageFormatException) { return null; }
            catch(System.Security.SecurityException) { return null; }
            finally { if(dll!=IntPtr.Zero)FreeLibrary(dll); }
        }
    }


    // Only a live desktop model doing sizeable renders creates these threads.
    // A sleeping event avoids spinning the general thread pool between frames.
    // The caller paints the fourth slice, then joins all results before resolve.
    RasterWorkers workers;

    sealed class RasterWorkers : IDisposable
    {
        const int Helpers=3, Band=6;
        readonly Cat owner;
        readonly Thread[] threads=new Thread[Helpers];
        readonly AutoResetEvent[] wake=new AutoResetEvent[Helpers];
        readonly AutoResetEvent finished=new AutoResetEvent(false);
        readonly int gap,gapW;
        readonly float k,nz;
        int started,pending;
        IntPtr plane;
        volatile bool closing;
        Exception error;

        internal RasterWorkers(Cat owner, int gap, int gapW, float k, float nz)
        {
            this.owner=owner;
            this.gap=gap; this.gapW=gapW;
            this.k=k; this.nz=nz;
            try
            {
                for(int i=0;i<Helpers;i++)
                {
                    int index=i;
                    wake[i]=new AutoResetEvent(false);
                    threads[i]=new Thread(delegate() { Run(index); });
                    threads[i].IsBackground=true;
                    threads[i].Start();
                    started++;
                }
            }
            catch { Dispose(); throw; }
        }

        void Draw(int index)
        {
            // Distribute the expensive facial details across all workers.
            for(int y=owner.yMin+index*Band; y<=owner.yMax; y+=(Helpers+1)*Band)
                owner.PaintRows(y,Math.Min(owner.yMax,y+Band-1),gap,gapW,k,nz,plane);
        }

        void Run(int index)
        {
            while(true)
            {
                wake[index].WaitOne();
                if(closing)return;
                try { Draw(index+1); }
                catch(Exception ex) { Interlocked.CompareExchange(ref error,ex,null); }
                finally { if(Interlocked.Decrement(ref pending)==0)finished.Set(); }
            }
        }

        internal void Paint(IntPtr sums)
        {
            plane=sums;
            error=null;
            pending=Helpers;
            foreach(AutoResetEvent signal in wake)signal.Set();
            try { Draw(0); }
            finally { finished.WaitOne(); plane=IntPtr.Zero; }
            if(error!=null)throw new AggregateException(error);
        }

        public void Dispose()
        {
            if(closing)return;
            closing=true;
            for(int i=0;i<started;i++)wake[i].Set();
            for(int i=0;i<started;i++)threads[i].Join();
            foreach(AutoResetEvent signal in wake)if(signal!=null)signal.Dispose();
            finished.Dispose();
        }
    }

    // Record only during DrawDirect. The studio and geometry tests can keep
    // inspecting the ordinary visibility buffer immediately after Build().
    RasterNative.Shape[] commands;
    int queued=-1;

    void BuildNative()
    {
        if(commands==null)commands=new RasterNative.Shape[256];
        queued=0;
        try { Build(); FlushShapes(); }
        finally { queued=-1; }
    }

    unsafe void FlushShapes()
    {
        if(queued==0)return;
        fixed(byte* ids=parts)
        fixed(float* z=depth)
        fixed(RasterNative.Shape* batch=commands)
            RasterNative.Active.Draw(ids,z,w,h,samples,batch,queued);
        queued=0;
    }

#if PAW_ANIMALS
    static readonly byte[] fineParts=FineParts();
    static byte[] FineParts()
    {
        byte[] keep=new byte[256];
        keep[WTip]=keep[WFoot]=keep[WBlack]=keep[WSmile]=1;
        for(int i=WWing;i<WWing+4;i++)keep[i]=1;
        return keep;
    }
#endif

#if !PAW_PORTABLE
    // This is a scratch plane, never a cache. A postcard uses 5.7 MiB at
    // density six. Return its pages on closing the preview even if the UI
    // retains the renderer for reuse. VirtualAlloc only touches used rows.
    sealed class LightPlane : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid
    {
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern IntPtr VirtualAlloc(IntPtr address,UIntPtr size,uint kind,uint protection);
        [DllImport("kernel32.dll")]
        static extern bool VirtualFree(IntPtr address,UIntPtr size,uint kind);
        internal LightPlane(int count):base(true){
            SetHandle(VirtualAlloc(IntPtr.Zero,(UIntPtr)checked((uint)count*4),0x3000,4));
            if(IsInvalid)throw new OutOfMemoryException();
        }
        protected override bool ReleaseHandle(){return VirtualFree(handle,UIntPtr.Zero,0x8000);}
        // Parallel shading can outlast a re-entrant window close.
        internal struct Lease : IDisposable {
            readonly LightPlane plane;
            internal Lease(LightPlane current){
                plane=current;
                if(current!=null){
                    bool held=false;
                    current.DangerousAddRef(ref held);
                }
            }
            internal unsafe int* Pointer {get{return plane==null?null:(int*)plane.DangerousGetHandle();}}
            public void Dispose(){if(plane!=null)plane.DangerousRelease();}
        }
    }
    LightPlane lighting;
#endif
    unsafe void PrepareNative(int* sums)
    {
        byte[] keep=null;
#if PAW_ANIMALS
        if(IsWild)keep=fineParts;
#endif
        fixed(byte* ids=parts, preserve=keep)
        fixed(float* z=depth)
        fixed(int* colors=pixels, offsets=rim)
        {
            RasterNative.Active.Filter(ids,z,colors,sums,w,h,xMin,xMax,yMin,yMax,
                softD,radius,RenderOutline?offsets:null,border,preserve);
        }
    }
}
#endif
