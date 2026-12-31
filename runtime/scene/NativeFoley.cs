using System;
using System.Runtime.InteropServices;

// Synchronous, like SceneSound. The Rust callback has no ownership of the WAV.
// Without a callback the headless reference keeps using SurfaceSound.Make.
internal static unsafe class NativeFoley
{
    static delegate* unmanaged[Cdecl]<int,int,int,double,double,double,byte*,int,int> render;

    [UnmanagedCallersOnly(EntryPoint="paw_scene_foley",
        CallConvs=new[]{typeof(System.Runtime.CompilerServices.CallConvCdecl)})]
    internal static void Register(delegate* unmanaged[Cdecl]<int,int,int,double,double,double,byte*,int,int> callback)
    {
        render=callback;
    }

    internal static byte[] TryRender(int seed,int form,int volume,double pitch,double decay,double air,int count)
    {
        var callback=render;
        if(callback==null)return null;
        var data=new byte[checked(44+count*2)];
        fixed(byte* bytes=data)
            return callback(seed,form,volume,pitch,decay,air,bytes,data.Length)==1?data:null;
    }
}
