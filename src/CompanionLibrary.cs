#if PAW_PACKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// A .paw file is the unit of installation and removal. Its stable key is also
// the local filename. A verified copy survives torn writes, never an uninstall.
internal sealed class CompanionLibrary
{
    internal readonly string Folder;
#if PAW_NATIVE_SCENE
    internal bool ReadBlocked {get;private set;}
#endif
#if PAW_NATIVE_STUDIO
    internal bool ReadOnlyScan;
#endif
    readonly string verified;
    readonly object gate=new object();
    internal CompanionLibrary(string folder)
    {
        Folder=Path.GetFullPath(folder);
        verified=Path.Combine(Folder,".verified");
    }
    static void Ensure(string directory)
    {
        Directory.CreateDirectory(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Invalid companion directory.");
    }
    internal void Prepare(){Ensure(Folder);Ensure(verified);}
#if PAW_RELEASE_CHANNEL && (!PAW_PORTABLE || PAW_CARD_LAB)
    // Use the existing signed-package format. A local file wins, and a
    // verified copy without its live file indicates an intentional removal.
    internal void InstallStarters()
    {
        lock(gate)
        {
            try
            {
                string receipt=Path.Combine(verified,"grove-v1.installed");
                if(File.Exists(receipt))return;
                var assembly=typeof(CompanionLibrary).Assembly;
                var names=Array.FindAll(assembly.GetManifestResourceNames(),delegate(string name){
                    return name.StartsWith("Starter.grove.",StringComparison.Ordinal)&&name.EndsWith(".paw",StringComparison.Ordinal);
                });
                if(names.Length==0)return;
                Array.Sort(names,StringComparer.Ordinal);
                var rows=new List<CompanionPack>(Scan().Extras);
#if PAW_NATIVE_SCENE
                using var stage=new NativePackReader();
#endif
                foreach(string name in names)
                {
                    string key=Path.GetFileNameWithoutExtension(name.Substring("Starter.".Length));
                    string dest=Path.Combine(Folder,key+".paw");
                    if(File.Exists(dest)||File.Exists(Path.Combine(verified,key+".verified")))continue;
                    if(rows.Count>=PawCatalog.MaxExternal)break;
#if PAW_NATIVE_SCENE
                    using(var stream=assembly.GetManifestResourceStream(name))stage.ReadStarter(stream);
                    var item=stage.Parse();
#else
                    byte[] bytes;
                    using(var stream=assembly.GetManifestResourceStream(name))
                    using(var reader=new BinaryReader(stream))
                    {
                        Require(stream.Length<=CompanionPack.MaxFile,"Oversized starter pack.");
                        bytes=reader.ReadBytes((int)stream.Length);
                    }
                    var item=CompanionPack.Parse(bytes);
#endif
                    Require(item.Target<0&&item.Key==key&&item.Model.Guest!=GroveKind.None,"Invalid starter pack.");
                    CheckGroup(item,rows);
#if PAW_NATIVE_SCENE
                    Write(dest,stage.Data,stage.Size,true);
                    // The next pass must re-read the file. It may reuse this
                    // authenticated object only for the exact same wire image.
                    accepted[stage.Fingerprint]=item;
#else
                    string tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".pending");
                    try{Write(tmp,bytes);File.Move(tmp,dest);}
                    finally{RemoveScratch(tmp);}
#endif
                    rows.Add(item);
                }
                Write(receipt,new byte[]{1});
            }
            catch(Exception e)
            {
                if(!Expected(e))throw;
                // Do not block an existing library. Retry incomplete installs
                // on the next launch, keeping all successfully placed files.
                System.Diagnostics.Trace.WriteLine("PawCursor starter packs: "+e.Message);
            }
        }
    }
#endif
    static void Write(string path,byte[] data){ Write(path,data,data.Length); }
    static void Write(string path,byte[] data,int size,bool createOnly=false)
    {
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".partial");
        try
        {
#if PAW_NATIVE_SCENE
            // Keep the original atomic rename and write each payload through
            // the system cache in one call. A new starter cannot replace a
            // concurrent manual install.
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.WriteThrough))
                output.Write(data,0,size);
#else
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                output.Write(data,0,size);
                output.Flush(true);
            }
#endif
            if(!createOnly&&File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Require(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    static CompanionPack At(string path,string key)
    {
        if(!File.Exists(path))return null;
        var record=CompanionPack.Parse(CompanionPack.ReadFile(path));
        Require(record.Key==key,"Companion identity mismatch.");
        return record;
    }
    static bool Expected(Exception e){
        return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ||
            e is CryptographicException || e is ArgumentException || e is TypeInitializationException ||
            e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException;
    }
    static void CheckRevision(CompanionPack prior,CompanionPack next)
    {
        if(prior==null)return;
        Require(prior.Key==next.Key && prior.Target==next.Target && prior.Family==next.Family &&
                (prior.Target>=0 || prior.Model.Kind==next.Model.Kind),
            "An existing identity cannot switch species.");
        Require(next.Revision>prior.Revision || next.Digest==prior.Digest,"Stale or conflicting companion revision.");
    }
    internal static string VoiceHash(byte[] call)
    {
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(call));
    }
    static void CheckGroup(CompanionPack model,ICollection<CompanionPack> rows)
    {
        if(model.Family=="")return;
        string hash=model.VoiceDigest;
        Require(hash!=null,"A new species needs its own voice.");
#if PAW_SPLIT
        Require(!MediaStore.KnownVoice(hash.Replace("-","")),"A new species needs a distinct call.");
#endif
        foreach(var row in rows)
        {
            if(row.Key==model.Key)continue;
            if(row.Family==model.Family)
                Require(row.Chinese==model.Chinese && row.English==model.English && row.Model.Kind==model.Model.Kind,
                    "Conflicting companion family.");
            else if(row.VoiceDigest!=null){
                Require(row.VoiceDigest!=hash,"A new species needs its own voice.");
            }
        }
    }
    internal static bool ValidFileName(string key)
    {
        if(key.Length<3||key.Length>49)return false;
        int n=0;
        foreach(char c in key)
        {
            if(c=='.')n++;
            else if(!((c>='a'&&c<='z')||(c>='0'&&c<='9')||c=='-'))return false;
        }
        return n==1 && !key.StartsWith(".") && !key.EndsWith(".");
    }
    internal CompanionPack Import(string source)
    {
        lock(gate)
        {
            Prepare();
            Require(String.Equals(Path.GetExtension(source),".paw",StringComparison.OrdinalIgnoreCase),"Expected .paw file.");
            byte[] data=CompanionPack.ReadFile(source);
            var item=CompanionPack.Parse(data);
            string path=Path.Combine(Folder,item.Key+".paw");
            var snapshot=Scan();
            var existing=snapshot.Find(item.Key);
            CheckRevision(existing,item);
            if(existing==null && item.Target<0)Require(snapshot.Extras.Length<PawCatalog.MaxExternal,"Companion limit.");
            string backup=Path.Combine(verified,item.Key+".verified");
            CompanionPack saved=null;
            try{saved=At(backup,item.Key);}catch(Exception e){if(!Expected(e))throw;}
            CheckRevision(saved,item);
            CheckGroup(item,snapshot.Extras);
            Write(path,data);
            return item;
        }
    }
    // Only this short commit runs under the same gate as manual import and
    // rescans. Network I/O never blocks the watcher. Check the visible offers
    // against fresh local state to avoid undoing a removal or a newer import.
    internal void InstallApproved(UpdatePack[] offers,byte[][] data,System.Threading.CancellationToken cancel)
    {
        Require(offers.Length>0 && data.Length==offers.Length && data.Length<=PawCatalog.MaxExternal+CompanionPack.StockLimit,"Empty batch.");
        var incoming=new Dictionary<string,CompanionPack>(StringComparer.Ordinal);
        for(int i=0;i<data.Length;i++)
        {
            cancel.ThrowIfCancellationRequested();
            var record=CompanionPack.Parse(data[i]);
            var offered=offers[i];
            Require(record.Key==offered.Key && record.Revision==offered.Revision &&
                record.DisplayZh==offered.Chinese && record.DisplayEn==offered.English,
                "Companion identity mismatch.");
            incoming.Add(record.Key,record);
        }
        lock(gate)
        {
            cancel.ThrowIfCancellationRequested();
            var snapshot=Scan();
            var final=new List<CompanionPack>();
            foreach(var row in snapshot.Extras)if(!incoming.ContainsKey(row.Key))final.Add(row);
            int adding=0;
            foreach(var row in incoming.Values)if(row.Target<0)adding++;
            Require(final.Count+adding<=PawCatalog.MaxExternal,"Companion limit.");
            var paths=new string[data.Length];
            var partial=new string[data.Length];
            var restore=new string[data.Length];
            int committed=0;
            try
            {
                for(int i=0;i<data.Length;i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var offered=offers[i];
                    var item=incoming[offered.Key];
                    var old=snapshot.Find(item.Key);
                    Require((old==null?null:old.Digest)==offered.Previous,"Companion changed since this offer.");
                    CheckRevision(old,item);
                    CheckRevision(At(Path.Combine(verified,item.Key+".verified"),item.Key),item);
                    CheckGroup(item,final);
                    final.Add(item);
                    paths[i]=Path.Combine(Folder,item.Key+".paw");
                    string temp=Path.Combine(Folder,Guid.NewGuid().ToString("N"));
                    partial[i]=temp+".pending";
                    if(old!=null)
                    {
                        Require((File.GetAttributes(paths[i])&FileAttributes.ReparsePoint)==0,"Unexpected companion link.");
                        restore[i]=temp+".restore";
                    }
                    else Require(!File.Exists(paths[i]),"An unrecognised companion file already exists.");
                    Write(partial[i],data[i]);
                }
                // All signatures, metadata, compatibility and disk writes have
                // passed. Cancellation is honoured up to the first atomic swap.
                cancel.ThrowIfCancellationRequested();
                for(;committed<data.Length;committed++)
                {
                    if(restore[committed]==null)File.Move(partial[committed],paths[committed]);
                    else File.Replace(partial[committed],paths[committed],restore[committed]);
                }
            }
            catch
            {
                for(int i=committed-1;i>=0;i--)
                {
                    try
                    {
                        if(restore[i]==null)File.Delete(paths[i]);
                        else File.Replace(restore[i],paths[i],null);
                    }
                    catch(IOException){} // Leave the recovery copy if the OS refused the rollback.
                    catch(UnauthorizedAccessException){}
                }
                throw;
            }
            finally
            {
                foreach(string file in partial)RemoveScratch(file);
                if(committed==data.Length)foreach(string file in restore)RemoveScratch(file);
            }
        }
    }
    static void RemoveScratch(string file)
    {
        if(file==null)return;
        try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    // Only the latest accepted items can be reused. Key by the digest of
    // the complete wire image, including the signature, never filename or mtime.
    // An edited .verified or .paw must pass all the original checks again.
    Dictionary<string,CompanionPack> accepted=new Dictionary<string,CompanionPack>();
#if PAW_NATIVE_SCENE
    sealed class ScanBuffer : NativePackReader
    {
#else
    sealed class ScanBuffer : IDisposable
    {
        readonly SHA256 sha=SHA256.Create();
        internal readonly byte[] Data=new byte[CompanionPack.MaxFile];
        internal int Size;
        internal string Fingerprint;
        public void Dispose(){sha.Dispose();}
#endif
        internal CompanionPack Load(string path,string key,Dictionary<string,CompanionPack> known,
            CompanionPack verifiedCopy,string verifiedHash){
            Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Linked file");
#if PAW_NATIVE_SCENE
            ReadFile(path,known.Count!=0);
#else
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1)){
                long length=input.Length;
                Require(length>400&&length<=Data.Length,"Pack length");
                Size=(int)length;
                for(int at=0;at<Size;){
                    int n=input.Read(Data,at,Size-at);
                    Require(n>0,"Incomplete pack");at+=n;
                }
            }
            Fingerprint=BitConverter.ToString(sha.ComputeHash(Data,0,Size));
#endif
            CompanionPack item;
            if(verifiedCopy!=null&&Fingerprint==verifiedHash)item=verifiedCopy;
#if PAW_NATIVE_SCENE
            else if(!known.TryGetValue(Fingerprint,out item))item=Parse();
#else
            else if(!known.TryGetValue(Fingerprint,out item))item=CompanionPack.Parse(Data,Size);
#endif
            Require(item.Key==key,"Companion filename and identity do not match.");
            return item;
        }
    }
    // Called off the UI thread after a burst of filesystem changes. Revisions
    // with the same key do not affect any other role or user settings.
    internal PawCatalog.Snapshot Scan(){return Scan(false);}
    // A resident scene displaying a built-in model only needs signed
    // overrides. Studio and all key resolution still use the complete scan.
    internal PawCatalog.Snapshot Scan(bool stockOnly)
    {
        lock(gate)
        using(var buffer=new ScanBuffer())
        {
            var reuse=new Dictionary<string,CompanionPack>();
#if PAW_NATIVE_SCENE
            ReadBlocked=false;
#endif
#if PAW_NATIVE_STUDIO
            if(ReadOnlyScan)
            {
                // A status worker cannot repair or create a profile. Enforce
                // the same directory and signature rules as the UI scanner.
                Require((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)==0,"Invalid companion directory.");
                if(Directory.Exists(verified))
                    Require((File.GetAttributes(verified)&FileAttributes.ReparsePoint)==0,"Invalid verified directory.");
            }
            else
#endif
            Prepare();
            var paths=new List<string>();
            foreach(string f in Directory.EnumerateFiles(Folder,stockOnly?CompanionPack.StockPrefix+"*.paw":"*.paw",SearchOption.TopDirectoryOnly))
            {
                if(paths.Count==512)throw new InvalidDataException("Too many files in the companion directory.");
                if(String.Equals(Path.GetExtension(f),".paw",StringComparison.OrdinalIgnoreCase))paths.Add(f);
            }
            paths.Sort(StringComparer.Ordinal);
            int faults=0,externalCount=0;
            string error=null;
            var rows=new List<CompanionPack>();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(string file in paths)
            {
                string key=Path.GetFileNameWithoutExtension(file);
                if(!ValidFileName(key)||!ids.Add(key)||(!key.StartsWith(CompanionPack.StockPrefix,StringComparison.Ordinal)&&externalCount>=PawCatalog.MaxExternal))
                {
                    faults++;error="Check companion filenames and the collection limit.";continue;
                }
                string cache=Path.Combine(verified,key+".verified");
                CompanionPack old=null;
                string oldHash=null;
                try{
                    if(File.Exists(cache)){
                        old=buffer.Load(cache,key,accepted,null,null);
                        oldHash=buffer.Fingerprint;
                    }
                }catch(Exception e){
#if PAW_NATIVE_SCENE
                    // Never replace a verified revision we could not read.
                    if(e is IOException or UnauthorizedAccessException)throw;
#endif
                    if(!Expected(e))throw;
                }
                try
                {
                    var item=buffer.Load(file,key,accepted,old,oldHash);
                    CheckRevision(old,item);
                    CheckGroup(item,rows);
                    if(old==null||item.Digest!=old.Digest){
#if PAW_NATIVE_STUDIO
                        if(!ReadOnlyScan)
#endif
                        Write(cache,buffer.Data,buffer.Size);
                    }
                    reuse[buffer.Fingerprint]=item;
                    rows.Add(item);
                    if(item.Target<0)externalCount++;
                }
                catch(Exception e)
                {
                    if(!Expected(e))throw;
#if PAW_NATIVE_SCENE
                    if(e is IOException or UnauthorizedAccessException){
                        if(old==null)throw;
                        ReadBlocked=true;
                    }
#endif
                    faults++;
                    error=key+" · "+e.Message;
                    if(old!=null)
                    {
                        try{CheckGroup(old,rows);reuse[oldHash]=old;rows.Add(old);if(old.Target<0)externalCount++;}
                        catch(InvalidDataException){/* Isolate a broken family, keep the rest. */}
                    }
                }
            }
            var next=new PawCatalog.Snapshot(rows,faults,error);
            accepted=reuse;
            return next;
        }
    }
}
#endif
