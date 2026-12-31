#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.IO;

internal enum CardCue
{
    Grip, Pull, Tear, Fan, Switch, Turn1, Turn2, Turn3, Turn4, Turn5,
    Foil, Gold, Star, File, Take, Legend, Myth, Aurora
}

internal sealed class PackSounds : IDisposable
{
    internal const int Rate=24000;
    int level;
    readonly Dictionary<CardCue,byte[]> clips=new Dictionary<CardCue,byte[]>();
    readonly Effects[] channels=new Effects[2];
    Effects preview;
    internal PackSounds(int volume){level=Math.Max(0,Math.Min(100,volume));}

    internal void Volume(int volume){
        int next=Math.Max(0,Math.Min(100,volume));
        if(next==level)return;
        Stop();clips.Clear();level=next;
        if(preview!=null)preview.SetVolume(level);
    }
    internal static CardCue Reveal(int edition){
        switch(edition){
            case 1:return CardCue.Foil;
            case 2:return CardCue.Gold;
            case 3:return CardCue.Legend;
            case 4:return CardCue.Myth;
            case 5:return CardCue.Aurora;
            default:throw new ArgumentOutOfRangeException("edition");
        }
    }

    // The reveal may ring out over a paper movement. A new paper gesture
    // replaces the previous one without cutting off that separate decay.
    internal static int Channel(CardCue cue){
        switch(cue){
            case CardCue.Foil:case CardCue.Gold:case CardCue.Legend:
            case CardCue.Myth:case CardCue.Aurora:return 1;
            default:return 0;
        }
    }
    internal static byte[] Clip(CardCue cue,int volume){
        string name="Cards."+cue.ToString().ToLowerInvariant()+".wav";
        return Read(name,volume);
    }
    internal static byte[] Read(string name,int volume){
        byte[] pcm;
        using(var stream=typeof(PackSounds).Assembly.GetManifestResourceStream(name)){
            if(stream==null)throw new InvalidDataException(name);
            using(var reader=new BinaryReader(stream))pcm=reader.ReadBytes((int)stream.Length);
        }
        if(pcm.Length<46 || pcm.Length%2!=0 || BitConverter.ToUInt32(pcm,0)!=0x46464952 ||
            BitConverter.ToUInt32(pcm,8)!=0x45564157 || BitConverter.ToUInt32(pcm,16)!=16 ||
            BitConverter.ToUInt16(pcm,20)!=1 || BitConverter.ToUInt16(pcm,22)!=1 ||
            BitConverter.ToInt32(pcm,24)!=Rate || BitConverter.ToUInt16(pcm,34)!=16 ||
            BitConverter.ToUInt32(pcm,36)!=0x61746164 || BitConverter.ToInt32(pcm,40)!=pcm.Length-44)
            throw new InvalidDataException(name);
        for(int i=44;i<pcm.Length;i+=2){
            int sample=BitConverter.ToInt16(pcm,i)*volume/100;
            pcm[i]=(byte)sample;pcm[i+1]=(byte)(sample>>8);
        }
        return pcm;
    }
    internal void Play(CardCue cue){
        if(level==0)return;
        byte[] pcm;
        if(!clips.TryGetValue(cue,out pcm)){
            try{pcm=Clip(cue,level);}
            catch(InvalidDataException){pcm=null;}
            clips[cue]=pcm;
        }
        if(pcm==null)return;
        int i=Channel(cue);
        if(channels[i]==null)channels[i]=new Effects(false);
        channels[i].PlayCard(pcm);
    }
    internal void Stop(){
        StopPreview();
        foreach(var channel in channels)if(channel!=null)channel.Stop();
    }
    internal void StopPreview(){if(preview!=null)preview.Stop();}
    internal void Listen(int id,PetLook value){
        if(level==0||id<0)return;
        if(preview==null){preview=new Effects(false);preview.SetVolume(level);}
        preview.CardReply(id,value);
    }
#if PAW_PORTABLE
    // Called by the GTK/AppKit main loop. Mixes are already volume scaled.
    internal void Take(int channel,ref DisplayFrame output){
        var player=channel==2?preview:(uint)channel<channels.Length?channels[channel]:null;
        player?.Take(ref output);
    }
#endif
    public void Dispose(){
        if(preview!=null)preview.Dispose();
        foreach(var channel in channels)if(channel!=null)channel.Dispose();
        clips.Clear();
    }
}

#if !PAW_PORTABLE
// Use the same audio worker, shared WASAPI endpoint and device recovery as
// desktop companions. The card bytes are already volume-scaled and immutable.
sealed partial class Effects
{
    internal void PlayCard(byte[] pcm){
        if(disposed||silent)return;
        playing="card";
#if PAW_NATIVE_SCENE
        SceneSound.Submit(pcm);
#else
        lock(gate){pendingOp=1;pendingAudio=pcm;}
        wake.Set();
#endif
    }
}
#endif
#endif
