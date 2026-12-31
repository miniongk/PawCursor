#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// The Rust ABI accepts only authenticated bytes. It validates the entire JSON
// schema and PCM envelope before returning a bounded, versioned record.
internal sealed partial class CompanionPack
{
    internal string Key,Family,Chinese,English,Digest;
    internal Creature Model;
    internal int Revision,Template,Seed;
    internal float Scale;
    // The catalogue outlives each selected animal. Keep just a resource
    // reference for stock audio when it matches the authenticated bytes.
    // Updated and third-party voices retain their independent snapshot.
    byte[] call;
    internal string VoiceDigest { get; private set; }
#if PAW_RELEASE_CHANNEL && !PAW_PORTABLE
    string embedded;
    int voiceOffset,voiceSize;
    [ThreadStatic] static byte[] compareVoice;
    bool UseEmbeddedCall(byte[] wire,int start,int count){
        if(!Key.StartsWith("grove.",StringComparison.Ordinal))return false;
        string resource="Starter."+Key+".paw";
        using(var s=typeof(CompanionPack).Assembly.GetManifestResourceStream(resource)){
            if(s==null||s.Length!=start+count+384||!s.CanSeek)return false;
            s.Position=start;
            var block=compareVoice??(compareVoice=new byte[4096]);
            for(int at=0;at<count;){
                int n=s.Read(block,0,Math.Min(count-at,block.Length));
                if(n==0)return false;
#if PAW_NATIVE_SCENE
                if(!block.AsSpan(0,n).SequenceEqual(wire.AsSpan(start+at,n)))return false;
#else
                for(int i=0;i<n;i++)if(block[i]!=wire[start+at+i])return false;
#endif
                at+=n;
            }
        }
        embedded=resource;voiceOffset=start;voiceSize=count;
        return true;
    }
#endif
    void StoreCall(byte[] wire,int start,int count){
        using(var h=SHA256.Create())VoiceDigest=BitConverter.ToString(h.ComputeHash(wire,start,count));
#if PAW_RELEASE_CHANNEL && !PAW_PORTABLE
        if(UseEmbeddedCall(wire,start,count))return;
#endif
        call=new byte[count];
        Buffer.BlockCopy(wire,start,call,0,count);
    }
    internal byte[] Call {
        get {
#if PAW_RELEASE_CHANNEL && !PAW_PORTABLE
            if(embedded!=null){
                using(var s=typeof(CompanionPack).Assembly.GetManifestResourceStream(embedded)){
                    s.Position=voiceOffset;
                    byte[] data=new byte[voiceSize];
                    for(int at=0;at<data.Length;){
                        int n=s.Read(data,at,data.Length-at);
                        if(n==0)throw new EndOfStreamException();
                        at+=n;
                    }
                    return data;
                }
            }
#endif
            return call;
        }
    }
    internal byte[] MixerCopy(){
        var pcm=Call;
        return call==null?pcm:(byte[])pcm.Clone();
    }
    internal const int MaxFile=16+16384+44+144000+384;

    static class Decoder
    {
#if !PAW_PORTABLE
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern IntPtr LoadLibraryExW(string path,IntPtr reserved,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr handle,string name);
#endif
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Read(IntPtr buffer,UIntPtr size,IntPtr record,UIntPtr capacity);
        internal static readonly Read Decode=Load();
        static Read Load()
        {
#if PAW_PORTABLE
            IntPtr module=NativeCompanions.Module("paw_packs");
            return Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(module,"paw_decode_v1"));
#else
            // A DLL is part of the installed program. No companion-supplied paths.
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"paw_packs.dll");
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var sha=SHA256.Create())
            {
                if(file.Length!=PackRuntime.Size || Hex(sha.ComputeHash(file))!=PackRuntime.Hash)
                    throw new InvalidDataException("Please restore the original paw_packs.dll.");
                IntPtr module=LoadLibraryExW(path,IntPtr.Zero,0x800); // System32 only for dependencies
                if(module==IntPtr.Zero)throw new DllNotFoundException("paw_packs.dll");
                IntPtr symbol=GetProcAddress(module,"paw_decode_v1");
                if(symbol==IntPtr.Zero)throw new EntryPointNotFoundException("paw_decode_v1");
                return Marshal.GetDelegateForFunctionPointer<Read>(symbol);
            }
#endif
        }
    }
    static string Hex(byte[] x){return BitConverter.ToString(x).Replace("-","");}
    static void Require(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    internal static byte[] ReadFile(string path)
    {
        Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Linked file");
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var r=new BinaryReader(stream))
        {
            long length=stream.Length;
            Require(length>400 && length<=MaxFile,"Pack length");
            var data=r.ReadBytes((int)length);
            Require(data.Length==length,"Incomplete pack");
            return data;
        }
    }
    internal static CompanionPack Parse(byte[] wire)
    {
        return Parse(wire,wire==null?0:wire.Length);
    }
#if PAW_NATIVE_SCENE
    internal static unsafe CompanionPack Parse(byte[] wire,int size,NativePackReader reader=null)
#else
    internal static unsafe CompanionPack Parse(byte[] wire,int size)
#endif
    {
        Require(wire!=null&&size>400&&size<=MaxFile&&size<=wire.Length,"Invalid pack");
        var pack=new CompanionPack();
        int body=size-384;
#if PAW_NATIVE_SCENE
        using var local=reader==null?new NativePackReader():null;
        reader??=local;
        pack.Digest=reader.Verify(wire.AsSpan(0,body),wire.AsSpan(body,384));
#else
        var signature=new byte[384];
        Buffer.BlockCopy(wire,body,signature,0,384);
#if PAW_PORTABLE
        using(var rsa=RSA.Create())
#else
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24)))
#endif
        using(var sha=SHA256.Create())
        {
#if !PAW_PORTABLE
            rsa.PersistKeyInCsp=false;
#endif
            rsa.ImportParameters(new RSAParameters{
                Modulus=Convert.FromBase64String(CompanionTrust.Modulus),
                Exponent=Convert.FromBase64String(CompanionTrust.Exponent)
            });
            var hash=sha.ComputeHash(wire,0,body);
#if PAW_PORTABLE
            Require(rsa.KeySize==3072&&rsa.VerifyHash(hash,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1),"Companion signature");
#else
            Require(rsa.KeySize==3072&&rsa.VerifyHash(hash,CryptoConfig.MapNameToOID("SHA256"),signature),"Companion signature");
#endif
            pack.Digest=Hex(hash);
        }
#endif
        string format=Encoding.ASCII.GetString(wire,0,8);
        if(format=="PAWFUR01")
        {
            pack.ReadPatterns(wire,body);
            return pack;
        }
        if(format=="PAWLOOK1")
        {
            pack.ReadLook(wire,body);
            return pack;
        }
#if PAW_NATIVE_SCENE
        byte[] normalized=reader.Normalized;
#else
        byte[] normalized=new byte[2048];
#endif
        int length;
        fixed(byte* src=wire)
        fixed(byte* dst=normalized)
            length=Decoder.Decode((IntPtr)src,(UIntPtr)body,(IntPtr)dst,(UIntPtr)normalized.Length);
        Require(length>0&&length<=normalized.Length,"Model data ("+length+")");
        using(var stream=new MemoryStream(normalized,0,length,false))
        using(var r=new BinaryReader(stream))
        {
            Require(Encoding.ASCII.GetString(r.ReadBytes(4))=="PCR1","Model record");
            pack.Revision=r.ReadInt32();
            pack.Template=r.ReadByte();
            Require(pack.Template>=AnimalBook.First&&pack.Template<PawCatalog.BuiltInCount,"Model template");
            var c=AnimalBook.OriginalItems[pack.Template-AnimalBook.First].Copy();
            pack.Key=CompanionSeed.Text(r);
            foreach(char ch in pack.Key)pack.Seed=(pack.Seed*31+ch)%65521;
            c.Label=CompanionSeed.Text(r);c.English=CompanionSeed.Text(r);
            pack.Family=CompanionSeed.Text(r);
            if(pack.Family.Length>0)
            {
                pack.Chinese=CompanionSeed.Text(r);
                pack.English=CompanionSeed.Text(r);
                // Voice-specific special actions (e.g. Milk Frog's laugh)
                // stay with their source species until explicitly supported.
                Require(c.Group!="milkfrog"&&c.Ham==null,"Specialized voice");
                c.Guest=Grove.Bind(pack.Family,c.Kind);
                if(c.Guest!=GroveKind.None){c.Zh=pack.Chinese;c.En=pack.English;}
            }
            c.Hat=CompanionSeed.Tag<HatType>(r);
            c.Collar=CompanionSeed.Tag<CollarType>(r);
            c.DefaultPrint=CompanionSeed.Tag<PrintType>(r);
            Require(Array.IndexOf(c.Designs,c.DefaultPrint)>=0,"Unsupported print");
            pack.Scale=(float)r.ReadDouble();
            CompanionSeed.Shape(r,c);CompanionSeed.Palette(r,c);c.Marks=CompanionSeed.Marks(r);
            Require((c.Length==0)==(c.Tail==TailType.None) &&
                (c.Muzzle!=MuzzleType.Smooth || c.Marks.Length==0),"Incompatible anatomy");
            int voice=r.ReadInt32();
            Require(stream.Position==length && voice>=0 && voice<=144044 && voice<body-16,"Voice length");
            if(voice!=0)
            {
                pack.StoreCall(wire,body-voice,voice);
            }
            pack.Model=c;
            pack.BindModel();
        }
        return pack;
    }
}

// Runtime indices are dense, short-lived drawing handles. They are never used
// as persistent identities. An update publishes a read-only snapshot between
// frames, after all Parallel.For paint tasks for the old frame have returned.
internal static class PawCatalog
{
    internal const int BuiltInCount=AnimalBook.First+AnimalBook.Builtins;
    internal const int MaxExternal=Outfits.Figure-BuiltInCount;
    internal sealed class Snapshot
    {
        internal readonly CompanionPack[] Extras;
        internal readonly Creature[] Items;
        internal readonly Dictionary<int,CompanionPack> Stock=new Dictionary<int,CompanionPack>();
        internal CompanionPack Find(string key)
        {
            int slot=CompanionPack.Address(key);
            CompanionPack patch;
            if(slot>=0)return Stock.TryGetValue(slot,out patch)?patch:null;
            return Ids.TryGetValue(key,out slot)?Extras[slot-BuiltInCount]:null;
        }
        internal readonly Dictionary<string,int> Ids=new Dictionary<string,int>(StringComparer.Ordinal);
        internal readonly int Faults;
        internal readonly string Diagnostic;
        internal Snapshot(IList<CompanionPack> rows,int faults,string diagnostic)
        {
            Faults=faults; Diagnostic=diagnostic;
            int added=0;
            foreach(var item in rows)
                if(item.Target>=0)Stock.Add(item.Target,item);
                else added++;
            if(added>MaxExternal)throw new InvalidDataException("Too many companions.");
            Extras=new CompanionPack[added];
            Items=new Creature[AnimalBook.Builtins+added];
            Array.Copy(AnimalBook.OriginalItems,Items,AnimalBook.Builtins);
            int i=0;
            foreach(var item in rows)
            {
                if(item.Target>=0)
                {
                    if(item.Model!=null)Items[item.Target-AnimalBook.First]=item.Model;
                    continue;
                }
                Ids.Add(item.Key,BuiltInCount+i);
                Extras[i]=item;
                Items[AnimalBook.Builtins+i]=item.Model;
                i++;
            }
        }
        internal bool Matches(Snapshot other)
        {
            if(Extras.Length!=other.Extras.Length || Stock.Count!=other.Stock.Count)return false;
            foreach(var pair in Stock)
            {
                CompanionPack patch;
                if(!other.Stock.TryGetValue(pair.Key,out patch) || patch.Digest!=pair.Value.Digest)return false;
            }
            for(int j=0;j<Extras.Length;j++)if(Extras[j].Digest!=other.Extras[j].Digest)return false;
            return true;
        }
    }
    static Snapshot current=new Snapshot(new CompanionPack[0],0,null);
    internal static Snapshot Current{get{return current;}}
    internal static int Generation {get;private set;}
    internal static PetLook? DefaultOverride(int id)
    {
        CompanionPack pack;
        return current.Stock.Count!=0 && current.Stock.TryGetValue(id,out pack)?pack.Look:null;
    }
    internal static CompanionPack Get(int id)
    {
        int i=id-BuiltInCount;
        var entries=current.Extras;
        return i>=0&&i<entries.Length?entries[i]:null;
    }
    internal static int IdFor(string key)
    {
        int result;
        return key!=null&&current.Ids.TryGetValue(key,out result)?result:-1;
    }
    internal static string KeyFor(int id)
    {
        var pack=Get(id);
        return pack==null?null:pack.Key;
    }
    internal static bool TryFamily(int id,out string code,out string zh,out string en)
    {
        var pack=Get(id);
        code=zh=en=null;
        if(pack==null||pack.Family.Length==0)return false;
        code="pack."+pack.Family;zh=pack.Chinese;en=pack.English;
        return true;
    }
    internal static int[] Publish(Snapshot next)
    {
        var last=current;
        var map=new int[BuiltInCount+last.Extras.Length];
        for(int j=0;j<BuiltInCount;j++)map[j]=j;
        for(int i=0;i<last.Extras.Length;i++)
        {
            int n;
            map[BuiltInCount+i]=next.Ids.TryGetValue(last.Extras[i].Key,out n)?n:-1;
        }
        AnimalBook.Items=next.Items;
        current=next; Generation++;
        AnimalBook.ResetGroups();
        Locale.RefreshCompanions();
        return map;
    }
}
#endif
