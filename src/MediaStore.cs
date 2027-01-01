#if PAW_SPLIT
using System;
using System.IO;
using System.Security.Cryptography;

// The index is compiled into the executable. A pack is just concatenated
// original files. No paths, offsets or lengths are read from external data.
internal static partial class MediaStore
{
    sealed class Entry
    {
        internal readonly string Pack, Digest;
        internal readonly int PackSize, Offset, Size;

        internal Entry(string pack, int packSize, int offset, int size, string digest)
        {
            Pack=pack; PackSize=packSize; Offset=offset; Size=size; Digest=digest;
        }
    }

#if PAW_PORTABLE
    internal static readonly string Root=NativeCompanions.ContentRoot;
#else
    internal static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Content");
#endif
    internal static bool KnownVoice(string digest)
    {
        foreach(var item in Files)
            if(item.Key.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)&&item.Value.Digest==digest)return true;
        return false;
    }
    static string lastError="";
    internal static string LastError { get { return lastError; } }

    static InvalidDataException Failure(string resource, string reason, Exception cause=null)
    {
        string message="PawCursor media "+resource+" - "+reason;
        if(message!=lastError)
        {
            lastError=message;
            try { Console.Error.WriteLine(message); } catch(IOException) { }
        }
        return new InvalidDataException(message,cause);
    }

    // A validation pass uses one small buffer. Decoders get a private snapshot
    // of the exact bytes that passed the hash check, never an open pack handle.
#if PAW_NATIVE_SCENE || PAW_PORTABLE
    static byte[] Read(string name, bool verifyOnly, string pinnedDigest=null, SceneSnapshot snapshot=null)
#else
    static byte[] Read(string name, bool verifyOnly, string pinnedDigest=null)
#endif
    {
        Entry e;
        if(name==null || !Files.TryGetValue(name,out e))
            throw Failure("index","Unknown built-in media key.");
        string resource="Content/"+e.Pack+" ("+name+")";
        if(e.Size<1 || e.Size>2*1024*1024 || e.PackSize>4*1024*1024 ||
           e.Offset<0 || e.Offset>e.PackSize-e.Size)
            throw Failure(resource,"Invalid compiled media bounds.");
        if(pinnedDigest!=null && e.Digest!=pinnedDigest)
            throw Failure(resource,"Unexpected artwork digest in the compiled index.");
        try
        {
            string path=Path.Combine(Root,e.Pack);
            if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0 ||
               (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw Failure(resource,"The media directory and packs must not be links.");
            using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var hash=SHA256.Create())
            {
                if(source.Length!=e.PackSize)
                    throw Failure(resource,"Wrong pack length, expected "+e.PackSize+" bytes.");
                source.Position=e.Offset;
#if PAW_NATIVE_SCENE || PAW_PORTABLE
                if(snapshot!=null){
                    snapshot.Fill(source,e,hash,resource);
                    return null;
                }
#endif
                var buffer=new byte[verifyOnly ? Math.Min(e.Size,65536) : e.Size];
                int done=0;
                while(done<e.Size)
                {
                    int start=verifyOnly ? 0 : done;
                    int n=source.Read(buffer,start,Math.Min(buffer.Length,e.Size-done));
                    if(n<=0) throw Failure(resource,"Truncated media.");
                    hash.TransformBlock(buffer,start,n,null,0);
                    done+=n;
                }
                hash.TransformFinalBlock(buffer,0,0);
                if(BitConverter.ToString(hash.Hash).Replace("-","")!=e.Digest)
                    throw Failure(resource,"SHA-256 mismatch. Restore the matching Content folder.");
                return verifyOnly ? null : buffer;
            }
        }
        catch(Exception ex)
        {
            if(!(ex is IOException || ex is UnauthorizedAccessException ||
                 ex is System.Security.SecurityException || ex is CryptographicException)) throw;
            throw Failure(resource,ex.Message,ex);
        }
    }

    internal static void VerifyAll()
    {
        foreach(string name in Files.Keys) Verify(name);
    }

    // A small in-memory derivative is reusable only after the entire original
    // entry passes the same bounds, link, length and SHA-256 checks again.
    internal static void Verify(string name) { Read(name,true); }

    internal static bool CheckArtwork(string name, string digest)
    {
        try { Read(name,true,digest); return true; }
        catch(InvalidDataException) { return false; }
    }

#if PAW_NATIVE_SCENE || PAW_PORTABLE
    // The figure decoder retains a seekable stream until its last figure
    // leaves the desktop. Keep the exact verified bytes in one owned block,
    // so releasing the decoder returns its storage immediately.
    sealed class SceneSnapshot : UnmanagedMemoryStream
    {
        sealed unsafe class Block : System.Runtime.InteropServices.SafeBuffer
        {
            internal Block(int size):base(true){
                SetHandle((IntPtr)System.Runtime.InteropServices.NativeMemory.Alloc((nuint)size));
                Initialize((ulong)size);
            }
            protected override bool ReleaseHandle(){
                System.Runtime.InteropServices.NativeMemory.Free((void*)handle);
                return true;
            }
        }
        Block data;
        internal unsafe void Fill(FileStream source,Entry entry,SHA256 hash,string resource)
        {
            data=new Block(entry.Size);
            byte* ptr=null;
            data.AcquirePointer(ref ptr);
            try{
                var bytes=new Span<byte>(ptr,entry.Size);
                source.ReadExactly(bytes);
                Span<byte> digest=stackalloc byte[32];
                if(!hash.TryComputeHash(bytes,digest,out int n)||n!=32||Convert.ToHexString(digest)!=entry.Digest)
                    throw Failure(resource,"SHA-256 mismatch. Restore the matching Content folder.");
            }finally{data.ReleasePointer();}
            Initialize(data,0,entry.Size,FileAccess.Read);
        }
        protected override void Dispose(bool disposing)
        {
            try{base.Dispose(disposing);}
            finally{if(disposing)data?.Dispose();}
        }
    }
#endif

    internal static Stream Open(string name)
    {
#if PAW_NATIVE_SCENE || PAW_PORTABLE
        var snapshot=new SceneSnapshot();
        try{Read(name,false,snapshot:snapshot);return snapshot;}
        catch{snapshot.Dispose();throw;}
#else
        return new MemoryStream(Read(name,false),false);
#endif
    }

    // Keep the mixer running when an individual recording is unavailable.
    // A fresh 10 ms silent mono clip is safe for the existing volume scaler.
    internal static byte[] Sound(string name)
    {
#if PAW_NATIVE_SCENE
        // The native host retries failed sources. Propagate a read error
        // instead of caching a silent substitute for the lifetime of the bank.
        return Read(name,false);
#else
        try { return Read(name,false); }
        catch(InvalidDataException)
        {
            const int samples=240;
            byte[] pcm=new byte[44+samples*2];
            using(var writer=new BinaryWriter(new MemoryStream(pcm)))
            {
                writer.Write(0x46464952); writer.Write(pcm.Length-8); writer.Write(0x45564157);
                writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(24000); writer.Write(48000); writer.Write((short)2); writer.Write((short)16);
                writer.Write(0x61746164); writer.Write(pcm.Length-44);
            }
            return pcm;
        }
#endif
    }
}
#endif
