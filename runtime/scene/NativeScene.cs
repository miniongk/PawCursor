using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

[StructLayout(LayoutKind.Sequential)]
internal struct PawRect
{
    internal int Left,Top,Right,Bottom;
    internal readonly Rectangle Value => Rectangle.FromLTRB(Left,Top,Right,Bottom);
    internal PawRect(RectangleF r) {
        Left=(int)Math.Floor(r.Left); Top=(int)Math.Floor(r.Top);
        Right=(int)Math.Ceiling(r.Right); Bottom=(int)Math.Ceiling(r.Bottom);
    }
}
[StructLayout(LayoutKind.Sequential)]
internal struct PawMonitor { internal PawRect Work; internal float Dpi; }
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PawSpace { internal PawRect Region; internal fixed byte Edges[1120]; }
[StructLayout(LayoutKind.Sequential)]
internal struct PawRole
{
    internal int Kind,Id,Size,Spot,PinX,PinY;
    internal PawRole(Partner p){
        Kind=p.Kind;Id=p.Id;Size=p.Size;Spot=p.Spot;PinX=p.Pin.X;PinY=p.Pin.Y;
    }
}

[Flags]
internal enum SceneFlags : uint
{
    Paint=1,Reset=2,Drag=4,Precision=8,Text=16,Menu=32,NoPointer=64,LeftHeld=128,
    Obscured=256,Busy=512,Grab=1024,Yarn=2048,ToyReaction=4096,Reduced=8192,KeepClear=16384,Outline=32768
}
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PawInput
{
    internal double Time,Dt;
    internal PawRect Work,Caret;
    internal int X,Y,Press,Scroll,VolumeKey,Toy;
    internal SceneFlags Flags;
    internal int Distance,Policy;
    internal float Dpi;
    internal PawSpace* Nearby;
    internal PawMonitor* Monitors;
    internal int MonitorCount,Volume;
    internal byte* Demo;
    internal readonly bool Has(SceneFlags flag) => (Flags & flag)!=0;
}
[StructLayout(LayoutKind.Sequential)]
internal struct PawSurface
{
    internal IntPtr Pixels;
    internal int X,Y,W,H,Stride,Alpha;
    internal IntPtr Hdc;
}
[Flags]
internal enum SceneResult : uint
{
    Audible=1,Ball=2,Sleeping=4,Calm=8,Raster=16,Drawn=32,TrailStop=64
}
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PawOutput
{
    internal PawSurface Trail,Cat,Figures;
    internal PawRect Footprint;
    internal float BallX,BallY;
    internal SceneResult Flags;
    internal int Alpha,Hit,Voice,FigureCue,IntervalMs;
    internal fixed byte State[48];
    internal fixed byte MotionCue[48];
}

internal static unsafe class NativeScene
{
    // Original catalogue and selected wardrobe are process-wide. Refuse a
    // second scene rather than allowing it to mutate the first one's assets.
    static DesktopCat current;
    static nint token;
    static IntPtr error;
    static void ClearError() {
        if(error!=IntPtr.Zero){Marshal.FreeCoTaskMem(error);error=IntPtr.Zero;}
    }
    static int Fail(Exception ex){
        ClearError();
        error=Marshal.StringToCoTaskMemUTF8(ex.GetBaseException().Message);
        return 0;
    }
    static DesktopCat Get(nint handle){
        if(current==null || handle!=token)throw new InvalidOperationException("Invalid scene handle");
        return current;
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_error",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static nint Error() => error;

    [UnmanagedCallersOnly(EntryPoint="paw_scene_create",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static nint Create(ushort* profile,PawRole* resolved){
        DesktopCat next=null;
        try{
            ClearError();
            if(current!=null)throw new InvalidOperationException("Scene is already active");
            string path=Marshal.PtrToStringUni((nint)profile);
            if(string.IsNullOrEmpty(path)||!Path.IsPathFullyQualified(path))
                throw new ArgumentException("An absolute profile directory is required");
            next=new DesktopCat(Path.GetFullPath(path));
            var role=next.ReloadSafe(false);
            if(resolved!=null)*resolved=new PawRole(role);
            current=next;
            return ++token;
        }catch(Exception e){next?.Dispose();return Fail(e);}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_reload",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Reload(nint handle,PawRole* resolved)=>Refresh(handle,resolved,false);
    [UnmanagedCallersOnly(EntryPoint="paw_scene_reload_packs",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int ReloadPacks(nint handle,PawRole* resolved)=>Refresh(handle,resolved,true);

    [UnmanagedCallersOnly(EntryPoint="paw_scene_retry",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Retry(nint handle,PawRole* resolved){
        if(current==null||handle!=token)return 0;
        if(resolved!=null)*resolved=new PawRole(current.ActivePartner);
        return current.NeedsRetry?1:0;
    }

    [UnmanagedCallersOnly(EntryPoint="paw_scene_park",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Park(nint handle){
        try{Get(handle).Park();return 1;}
        catch(Exception ex){return Fail(ex);}
    }

    static int Refresh(nint handle,PawRole* resolved,bool packsChanged){
        try{
            ClearError();
            var role=Get(handle).ReloadSafe(packsChanged);
            if(resolved!=null)*resolved=new PawRole(role);
            return 1;
        }catch(Exception e){return Fail(e);}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_config",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Config(nint handle,int kind,int id,int size,int spot,int x,int y,int options,byte* look){
        try{
            ClearError();
            if(options!=0)throw new ArgumentOutOfRangeException(nameof(options));
            Get(handle).Configure(new Partner{Kind=kind,Id=id,Size=size,Spot=spot,Pin=new Point(x,y)},
                Marshal.PtrToStringUTF8((nint)look));
            return 1;
        }catch(Exception e){return Fail(e);}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_talk_anchor",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Anchor(nint handle,int speaker,int* x,int* y){
        try{
            if(x==null||y==null||!Get(handle).TalkAnchor(speaker,out var p))return 0;
            *x=p.X;*y=p.Y;
            return 1;
        }catch(Exception e){return Fail(e);}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_step",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Step(nint handle,PawInput* input,PawOutput* output){
        if(output!=null)*output=default;
        try{
            ClearError();
            if(input==null || output==null)throw new ArgumentNullException("Frame");
            Get(handle).StepSafe(input,output);
            return 1;
        }catch(Exception e){if(output!=null)*output=default;return Fail(e);}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_destroy",CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static void Destroy(nint handle){
        try{
            ClearError();
            if(handle==0)return;
            var session=Get(handle);
            current=null;
            session.Dispose();
        }catch(Exception e){Fail(e);}
    }
}
