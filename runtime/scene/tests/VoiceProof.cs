// Compiled twice: full Framework reference and a test-only NativeAOT export.
// No playback or audio device. PCM is compared in memory, never written out.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

sealed partial class Effects
{
    internal Dictionary<string,byte[]> ProofBank(int level,int kind,int id,int persona)
    {
        SetVolume(level);
        cardPersona=persona;
        try{
            ChooseVoice(kind,id);
#if PAW_NATIVE_SCENE
            PrepareBank();
#endif
            return players;
        }finally{cardPersona=0;}
    }
#if !PAW_NATIVE_SCENE
    internal static byte[] ContactProof(int seed,int form,int volume,double pitch,double decay,double air){
        return new SurfaceSound(seed,pitch,decay,air,0).Make(form,volume);
    }
#else
    static Effects probe;
    [UnmanagedCallersOnly(EntryPoint="test_sound_bank",
        CallConvs=new[]{typeof(System.Runtime.CompilerServices.CallConvCdecl)})]
    static unsafe int CheckBank(int level,int kind,int id,int persona,
        delegate* unmanaged[Cdecl]<byte*,void> announce)
    {
        try{
            if(level==0){
                probe?.Dispose();probe=null;
                return 1;
            }
            probe??=new Effects(true);
            var bank=probe.ProofBank(level,kind,id,persona);
            int count=0;
            byte* label=stackalloc byte[128];
            // PlayMix may add source data to the cache. Snapshot the keys
            // first, as the production bank does not enumerate while playing.
            foreach(string key in new List<string>(bank.Keys)){
                if(key[0]!='@')continue;
                int n=System.Text.Encoding.UTF8.GetBytes(key,new Span<byte>(label,127));
                label[n]=0;
                announce(label);
                if(!probe.PlayMix(key))SceneSound.Submit(bank[key]);
                count++;
            }
            return count;
        }catch(Exception ex){Console.Error.WriteLine(ex);return -1;}
    }
#endif
}

#if !PAW_NATIVE_SCENE
static class VoiceProof
{
    const string Dll="paw_scene.dll";
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern IntPtr paw_scene_create(string root,IntPtr role);
    [DllImport(Dll)]static extern void paw_scene_destroy(IntPtr scene);
    [DllImport(Dll)]static extern int paw_scene_config(IntPtr scene,int kind,int id,int size,int spot,int px,int py,int options,IntPtr look);
    delegate void Signal(IntPtr ptr);
    delegate void Sink(IntPtr context,IntPtr data,int size);
    delegate int Mixer(IntPtr context,IntPtr tracks,int count);
    delegate int Foley(int seed,int form,int volume,double pitch,double decay,double air,IntPtr output,int size);
    [DllImport(Dll)]static extern void paw_scene_foley(Foley render);
    [DllImport("proof_mixer.dll")]static extern int verify_foley(int seed,int form,int volume,double pitch,double decay,double air,IntPtr output,int size);
    [DllImport(Dll)]static extern int test_sound_bank(int level,int kind,int id,int persona,Signal announce);
    [DllImport(Dll)]static extern void paw_scene_audio(Sink sink,IntPtr context);
    [DllImport(Dll)]static extern void paw_scene_mixer(Mixer mixer);
    [DllImport("proof_mixer.dll")]static extern int verify_mix(IntPtr context,IntPtr tracks,int count);
    [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int memcmp(IntPtr a,IntPtr b,UIntPtr bytes);
    static readonly Signal announce=Notice;
    static readonly Sink sink=Check;
    static readonly Mixer mix=Mix;
    static readonly Foley render=Render;
    static int contacts;
    static long sourceBytes;
    static unsafe int Render(int seed,int form,int volume,double pitch,double decay,double air,IntPtr output,int size){
        contacts++;
        int ok=verify_foley(seed,form,volume,pitch,decay,air,output,size);
        if(ok!=1){
            Mismatch("foley rejected seed="+seed+" form="+form);
            return ok;
        }
        // Verify raw contact PCM before resampling, normalization and mixing.
        byte[] expected=Effects.ContactProof(seed,form,volume,pitch,decay,air);
        fixed(byte* first=expected){
            if(size!=expected.Length||memcmp((IntPtr)first,output,(UIntPtr)size)!=0)
                Mismatch("foley PCM seed="+seed+" form="+form);
        }
        sourceBytes+=size;
        return ok;
    }
    static Dictionary<string,byte[]> original;
    static readonly HashSet<string> matched=new HashSet<string>();
    static int bad,banks,clips,mixed,empty;
    static bool paired,capturing;
    static long bytes;
    static string action,label;
    static void Notice(IntPtr ptr){action=Marshal.PtrToStringAnsi(ptr);}
    static int Mix(IntPtr context,IntPtr tracks,int count){
        mixed++;
        int ok=verify_mix(context,tracks,count);
        if(ok!=1)Mismatch("mixer rejected input");
        return 1; // Do not let the C# fallback mask a failed Rust mix.
    }
    static void Mismatch(string reason){
        if(++bad<=24)Console.WriteLine("DIFF "+label+" "+action+" "+reason);
    }
    static unsafe void Check(IntPtr context,IntPtr data,int n){
        if(data==IntPtr.Zero&&n==0)return;
        if(capturing){
            var pcm=new byte[n];
            Marshal.Copy(data,pcm,0,n);
            original.Add(action,pcm);
            return;
        }
        byte[] expected;
        if(data==IntPtr.Zero||action==null||!original.TryGetValue(action,out expected)||!matched.Add(action)){
            Mismatch("unexpected clip");return;
        }
        clips++;bytes+=n;
        if(expected.Length!=n){Mismatch("size "+expected.Length+" vs "+n);return;}
        fixed(byte* first=expected){
            if(memcmp((IntPtr)first,data,(UIntPtr)n)==0)return;
            byte* actual=(byte*)data;
            int total=0,at=-1;
            for(int k=0;k<n;k++)if(first[k]!=actual[k]){if(at<0)at=k;total++;}
            Mismatch(total+" bytes, first offset "+at+" "+first[at]+" vs "+actual[at]);
        }
    }
    static void Bank(Effects reference,int level,int kind,int id,int persona){
        label=level+"% kind "+kind+" id "+id+" persona "+persona;
        action=null;matched.Clear();
        if(paired){
            // Compare the actual Rust callback with the C# mixer over the
            // very same pinned source layers, isolating the mixer from any
            // platform-dependent differences in contact-sound generation.
            original=new Dictionary<string,byte[]>();
            capturing=true;
            paw_scene_mixer(null);
            int captured=test_sound_bank(level,kind,id,persona,announce);
            if(captured<=0||original.Count!=captured)Mismatch("capture failed");
            capturing=false;
            paw_scene_mixer(mix);
        }else original=reference.ProofBank(level,kind,id,persona);
        int expected=0;
        foreach(string key in original.Keys)if(key.StartsWith("@",StringComparison.Ordinal))expected++;
        int count=test_sound_bank(level,kind,id,persona,announce);
        if(count!=expected||matched.Count!=expected)Mismatch("received "+matched.Count+"/"+expected+" bank="+count);
        if(expected==0)empty++;
        banks++;
    }
    public static int Main(string[] args){
        if(args.Length!=2||Directory.Exists(args[0]))return 2;
        paired=args[1]=="paired";
        bool rust=paired||args[1]=="rust";
        bool foley=rust||args[1]=="foley";
        string folder=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(folder);
        var handle=paw_scene_create(folder,IntPtr.Zero);
        if(handle==IntPtr.Zero)throw new Exception("Scene unavailable");
        try{
            if(paw_scene_config(handle,0,PawCatalog.BuiltInCount,1,-1,0,0,0,IntPtr.Zero)!=1)
                throw new Exception("Missing starter packs");
            PawCatalog.Publish(new CompanionLibrary(Path.Combine(folder,"Companions")).Scan());
            paw_scene_audio(sink,Marshal.GetFunctionPointerForDelegate(sink));
            if(rust)paw_scene_mixer(mix);
            if(foley)paw_scene_foley(render);
            using(var a=new Effects(true)){
                foreach(int level in new[]{15,35,65,100}){
                    for(int id=0;id<Cat.CoatCount;id++)Bank(a,level,0,id,0);
                    for(int i=1;i<=CardMyths.Count;i++)Bank(a,level,0,CardMyths.BaseId(i),Effects.Persona(CardMyths.Look(i)));
                    for(int i=1;i<=CardHome.Count;i++)Bank(a,level,0,CardHome.BaseId(i),Effects.Persona(CardHome.Look(i)));
                    for(int i=1;i<=CardTide.Count;i++)Bank(a,level,0,CardTide.BaseId(i),Effects.Persona(CardTide.Look(i)));
                    for(int id=0;id<=40;id++)if(!Pocket.Shelf.IsExpression(id))Bank(a,level,id<25?1:2,id,0);
                    Bank(a,level,3,0,0);
                    Console.WriteLine("level={0} banks={1} clips={2} bytes={3} rust={4} differences={5} empty={6} contacts={7} sourceBytes={8}",
                        level,banks,clips,bytes,mixed,bad,empty,contacts,sourceBytes);
                }
            }
        }finally{
            if(rust)paw_scene_mixer(null);
            if(foley)paw_scene_foley(null);
            paw_scene_audio(null,IntPtr.Zero);
            test_sound_bank(0,0,0,0,null);
            paw_scene_destroy(handle);
        }
        return bad==0&&banks>=1140&&clips>=15540&&empty==0&&(!rust||mixed>=15060)&&(!foley||contacts>=4352)?0:1;
    }
}
#endif
