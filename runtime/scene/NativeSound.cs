// Keep the original per-species cue selection and mixing. The host owns
// the sound endpoint and the lifetime of every queued buffer.
#if PAW_NATIVE_SCENE
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

internal static unsafe class SceneSound
{
    static delegate* unmanaged[Cdecl]<void*, byte*, int, void> sink;
    internal static void* context;
    [StructLayout(LayoutKind.Sequential)]
    internal struct Track {
        internal byte* Wav;
        internal int Size;
        internal double Rate, Gain, Delay;
    }
    internal static delegate* unmanaged[Cdecl]<void*, Track*, int, int> Mix;
    [UnmanagedCallersOnly(EntryPoint="paw_scene_mixer",
        CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static void Mixer(delegate* unmanaged[Cdecl]<void*, Track*, int, int> callback)
    {
        Mix=callback;
    }
    internal static bool Enabled => sink != null;

    [UnmanagedCallersOnly(EntryPoint = "paw_scene_audio",
        CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static void Connect(delegate* unmanaged[Cdecl]<void*, byte*, int, void> callback, void* owner)
    {
        context = owner;
        sink = callback;
    }
    internal static void Submit(byte[] wav)
    {
        if (sink == null) return;
        fixed (byte* bytes = wav)
            sink(context, bytes, wav == null ? 0 : wav.Length);
    }
}

// A sound bank stores the recipes, not every fully rendered action.
// Only a cue that fires can materialize its source audio. The Rust sink
// finishes the mix before pinned arrays are released.
sealed partial class Effects
{
    partial struct Layer { internal string Source; }
    readonly Dictionary<string,Layer[]> mixes = new();
    int pendingFamily=-1, pendingId;
    Layer FromSource(string source,double speed,double gain) =>
        new Layer{Source=source, Rate=speed, Gain=gain};

    void DeferBank(int family,int id)
    {
        mixes.Clear();
        pendingFamily=family;
        pendingId=id;
    }
    void PrepareBank()
    {
        if(pendingFamily<0)return;
        BuildBank(pendingFamily,pendingId);
        pendingFamily=-1;
    }
    void Mix(string key,params Layer[] rows)
    {
        string name="@"+key;
        mixes[name]=rows;
        players[name]=null;
    }
    void MaterializeReply()
    {
        // Card voices normalize the reply before using it in other gestures.
        players["@reply"]=RenderLayers(mixes["@reply"]);
        mixes.Remove("@reply");
    }
    unsafe bool PlayMix(string key)
    {
        if(!mixes.TryGetValue(key,out Layer[] layers))return false;
        int count=layers.Length;
        if(count<1 || count>16)return false;
        SceneSound.Track* tracks=stackalloc SceneSound.Track[count];
        GCHandle* pins=stackalloc GCHandle[count];
        int pinned=0;
        try {
            for(int i=0;i<count;i++){
                ref var layer=ref layers[i];
                if(layer.Source!=null)layer=L(SourceClip(layer.Source),layer.Rate,layer.Gain,layer.Delay);
                var data=layer.Data;
                pins[i]=GCHandle.Alloc(data,GCHandleType.Pinned);
                pinned++;
                tracks[i]=new SceneSound.Track{
                    Wav=(byte*)pins[i].AddrOfPinnedObject(), Size=data.Length,
                    Rate=layer.Rate, Gain=layer.Gain, Delay=layer.Delay
                };
            }
            if(SceneSound.Mix!=null && SceneSound.Mix(SceneSound.context,tracks,count)==1)
                return true;
            // Reference tools may connect only a PCM observer.
            SceneSound.Submit(RenderLayers(layers));
            return true;
        } finally {
            for(int i=0;i<pinned;i++)pins[i].Free();
        }
    }
}

partial class DesktopCat
{
    Effects sceneEffects;

    bool SoundReady(int volume, bool audible)
    {
        if (volume <= 0 || !audible || !SceneSound.Enabled)
        {
            sceneEffects?.Stop();
            return false;
        }
        sceneEffects ??= new Effects(false);
        sceneEffects.SetVolume(Math.Min(volume, 100));
        return true;
    }

    partial void SceneAudioFrame(int volume, Partner role, PetLook look, string state,
        double time, int hit, bool voice, string motionCue, bool shoreQuiet, bool audible)
    {
        if (SoundReady(volume, audible))
            sceneEffects.CardStep(role.Id, look, state, time, hit, voice, motionCue, shoreQuiet);
    }
    partial void SceneFigureAudio(int volume, Partner role, Pocket.Cue cue, double time, bool audible)
    {
        if (SoundReady(volume, audible))
            sceneEffects.FigureCue(role, cue, time);
    }
    partial void SceneStopAudio()
    {
        sceneEffects?.Dispose();
        sceneEffects = null;
    }
}
#endif
