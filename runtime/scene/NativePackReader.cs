using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

// Borrow a single input buffer across all entries in one directory pass. A
// rescan of known files needs only a transient native buffer for hashing. The
// first changed file switches the rest of that pass to a managed parser buffer.
internal unsafe class NativePackReader : IDisposable
{
    byte* scratch;
    byte[] data;
    RSA verifier;
    internal byte[] Normalized { get; private set; }
    internal int Size { get; private set; }
    internal string Fingerprint { get; private set; }
    internal byte[] Data {
        get {
            if(data==null||data.Length<Size){
                // Ordinary signed starters fit under the large-object heap
                // threshold. An oversized update causes at most one growth.
                int capacity=Size<=81920?81920:CompanionPack.MaxFile;
                data=GC.AllocateUninitializedArray<byte>(capacity);
            }
            if(scratch!=null){
                new ReadOnlySpan<byte>(scratch,Size).CopyTo(data);
                NativeMemory.Free(scratch);scratch=null;
            }
            return data;
        }
    }

    Span<byte> Destination(long length,bool known)
    {
        if(length<=400||length>CompanionPack.MaxFile)throw new InvalidDataException("Pack length");
        Size=(int)length;
        if(known && data==null && scratch==null)
            scratch=(byte*)NativeMemory.Alloc((nuint)CompanionPack.MaxFile);
        return scratch==null?Data.AsSpan(0,Size):new Span<byte>(scratch,Size);
    }
    internal void ReadStarter(Stream input)
    {
        var wire=Destination(input.Length,false);
        input.ReadExactly(wire);
        Identify(wire);
    }
    internal void ReadFile(string path,bool known)
    {
        using var file=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        var wire=Destination(RandomAccess.GetLength(file),known);
        for(int at=0;at<wire.Length;){
            int n=RandomAccess.Read(file,wire.Slice(at),at);
            if(n==0)throw new EndOfStreamException("Incomplete pack");
            at+=n;
        }
        Identify(wire);
    }
    void Identify(ReadOnlySpan<byte> wire)
    {
        // The signature is included. No lookup by path, timestamp or size.
        Span<byte> digest=stackalloc byte[32];
        SHA256.HashData(wire,digest);
        Fingerprint=Convert.ToHexString(digest);
    }

    internal CompanionPack Parse() => CompanionPack.Parse(Data,Size,this);

    // This key and 2 KiB model destination are scoped to the scan. Native
    // decoding still receives the body only after its own signature passes.
    internal string Verify(ReadOnlySpan<byte> body,ReadOnlySpan<byte> signature)
    {
        verifier??=RSA.Create(new RSAParameters{
            Modulus=Convert.FromBase64String(CompanionTrust.Modulus),
            Exponent=Convert.FromBase64String(CompanionTrust.Exponent)
        });
        Span<byte> hash=stackalloc byte[32];
        SHA256.HashData(body,hash);
        if(verifier.KeySize!=3072 || !verifier.VerifyHash(hash,signature,
            HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("Companion signature");
        Normalized??=new byte[2048];
        return Convert.ToHexString(hash);
    }
    public void Dispose()
    {
        NativeMemory.Free(scratch);scratch=null;
        verifier?.Dispose();verifier=null;
    }
}
