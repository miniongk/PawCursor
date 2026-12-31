#if PAW_NATIVE_SCENE
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// The DLL creates unowned bitmaps. The host alone changes the actual desktop.
internal static unsafe class SceneCursor
{
    static LaserOverlay laser;
    [UnmanagedCallersOnly(EntryPoint="paw_scene_cursor", CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static IntPtr Make(int id, char* path)
    {
        if(id<=0||id>=CursorToys.Count)return IntPtr.Zero;
        try { return CursorToys.MakeHandle(id, path==null?null:new string(path)); }
        catch(Exception){return IntPtr.Zero;}
    }
    [UnmanagedCallersOnly(EntryPoint="paw_scene_laser", CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Laser(int x, int y, double time, float dpi, PawSurface* output)
    {
        try {
            if(output==null){laser?.Dispose();laser=null;return 1;}
            *output=default;
            if(dpi<.25f || dpi>16 || !float.IsFinite(dpi) || !double.IsFinite(time))return 0;
            laser??=new LaserOverlay();
            laser.Paint(new Point(x,y),time,dpi);
            *output=laser.Image;
            return 1;
        }catch(Exception){laser?.Dispose();laser=null;return 0;}
    }

    [UnmanagedCallersOnly(EntryPoint="paw_scene_name", CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static int Name(PawRole* role, int language, int paused, char* result, int count)
    {
        if(role==null||result==null||count<2||count>4096)return 0;
        try {
            var partner=new Partner{Kind=role->Kind,Id=role->Id,Size=role->Size,
                Spot=role->Spot,Pin=new Point(role->PinX,role->PinY)};
            var words=new Words(language);
            string s=paused!=0?words.Paused:words.Name(partner);
            int n=Math.Min(count-1,s.Length);
            s.AsSpan(0,n).CopyTo(new Span<char>(result,n));result[n]='\0';
            return n;
        }catch(Exception){*result='\0';return 0;}
    }
}
#endif
