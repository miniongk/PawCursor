using System;
using System.IO;
using System.Security.Cryptography;
using Pocket;

// AnimalBook is initialized once by the CLR. An inaccessible base file must
// never poison that type for the life of the process. Verify the embedded
// build-time copy against the same generated length and digest as the disk.
internal static class SceneSeed
{
    static string missing;
    internal static bool OnBackup=>missing!=null;
    internal static bool ReadFault(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException
            or CryptographicException or System.Security.SecurityException;

    static Stream Verified(Stream stream)
    {
        try {
            if(stream==null || stream.Length!=AnimalBook.BaseBytes ||
                Convert.ToHexString(SHA256.HashData(stream))!=AnimalBook.BaseHash)
                throw new InvalidDataException("Invalid base catalogue");
            stream.Position=0;
            return stream;
        } catch {stream?.Dispose();throw;}
    }

    internal static Stream Open(string path)
    {
        try {return Verified(File.OpenRead(path));}
        catch(Exception ex) when(ReadFault(ex)){
            missing=path;
            return Verified(typeof(SceneSeed).Assembly.GetManifestResourceStream("Recovery.animals.pawbase"));
        }
    }

    internal static void Probe()
    {
        if(missing==null)return;
        try {
            using var original=Verified(File.OpenRead(missing));
            missing=null;
        } catch(Exception ex) when(ReadFault(ex)){ }
    }
}

partial class DesktopCat
{
    bool configured,readRetry,noAudio;
    internal Partner ActivePartner=>DesktopRole;
    internal bool NeedsRetry=>readRetry||noAudio||SceneSeed.OnBackup;

    // Preserve sharing semantics of the original readers across the small
    // interval between checking a file and consuming it. No preference file
    // is repaired, truncated or created by the scene.
    static FileStream Guard(string file)
    {
        if(!File.Exists(file)){
            if(Directory.Exists(file))throw new InvalidDataException("Expected a file");
            return null;
        }
        return new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,1);
    }

    internal Partner ReloadSafe(bool packsChanged)
    {
        var previous=PawCatalog.Current;
        var oldReady=catalogReady;
        var oldFull=allPacks;
        if(configured)SceneSeed.Probe();
        try {
            var result=Reload(packsChanged||readRetry);
            readRetry=library.ReadBlocked;
            noAudio=false;
            return result;
        } catch(Exception ex) when(SceneSeed.ReadFault(ex)){
            // Never let an old, numeric drawing slot address a different
            // external key if a profile read failed after a catalogue swap.
            if(!ReferenceEquals(previous,PawCatalog.Current))PawCatalog.Publish(previous);
            catalogReady=oldReady;
            allPacks=oldFull;
            readRetry=true;
            if(!configured){
                Configure(Partner.New(Partner.Cat,0),null);
                CardCloset.Live=null;
                Outfits.Fitting=new PetLook[Outfits.Saved.Length];
            }
            return DesktopRole;
        }
    }

    void MuteUnavailableSource()
    {
        noAudio=true;
        SceneStopAudio();
    }

    internal unsafe void StepSafe(PawInput* input,PawOutput* output)
    {
        try{Step(input,output);}
        catch(Exception ex) when(DesktopRole.Kind!=Partner.Cat && SceneSeed.ReadFault(ex)){
            // A frame may be the first access to one of the lazily decoded
            // Pocket bodies. Do not return stale handles from a partial draw.
            *output=default;
            Art.Release();Shelf.Release();
            Configure(Partner.New(Partner.Cat,0),null);
            readRetry=true;
            var safe=*input;
            safe.Volume=safe.Press=safe.Scroll=safe.VolumeKey=0;
            Step(&safe,output);
        }
    }
}
