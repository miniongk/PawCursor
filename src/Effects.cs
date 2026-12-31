using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

sealed partial class Effects : IDisposable
{
    readonly Dictionary<string, byte[]> players = new Dictionary<string, byte[]>();
    readonly bool silent;
    readonly object gate = new object();
    bool disposed;
#if !PAW_NATIVE_SCENE
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    readonly Thread worker;
    bool exitWorker;
    int pendingOp; // 0=none, 1=play, 2=stop
    byte[] pendingAudio;
#endif
    string previous = "", playing = "";
    double lastPat = -1, lastVoice = -1, lastSleep = -10, sleepStart;
    public int Volume
    {
        get; private set;
    }
    public readonly HashSet<string> Tested = new HashSet<string>();
    public static readonly string[] Names = { "meow", "chirp", "pat", "tap", "both", "rub", "drop", "roll", "fall", "purr", "sleep" };

    public static readonly string[] Extras = { "pop", "love", "tumble", "land", "cheer" };
    double lastFoley = -2;
    public void Doll(Pocket.Cue cue, double now)
    {
        if (Volume == 0 || cue == Pocket.Cue.Nap) return;
        if (cue == Pocket.Cue.Dizzy) { lastFoley=now; Play("fall"); return; }
        if (now - lastFoley < (cue == Pocket.Cue.None ? .245 : .105)) return;
        int index = cue == Pocket.Cue.Love ? 1 : cue == Pocket.Cue.Tumble ? 2 : cue == Pocket.Cue.None ? 3 :
            (cue == Pocket.Cue.Cheer || cue == Pocket.Cue.Wave) ? 4 : 0;
        lastFoley = now;
        Play(Extras[index]);
    }
    public void ResetScene()
    {
        Stop();
        lastFoley = lastVoice = lastPat = lastSleep = -10;
    }
    public Effects(bool testing)
    {
        silent = testing;
#if !PAW_NATIVE_SCENE
        if (!silent)
        {
            worker = new Thread(AudioLoop) { IsBackground = true, Name = "PawCursor.Audio" };
            worker.Start();
        }
#endif
    }
#if !PAW_NATIVE_SCENE
    void AudioLoop()
    {
        using(var output=new ClipOutput())
        {
            bool open=false;
            while (true)
            {
                bool signaled=wake.WaitOne(open?4800:Timeout.Infinite);
                byte[] clip=null;
                int op;
                lock(gate)
                {
                    if(exitWorker)return;
                    op=pendingOp;
                    pendingOp=0;
                    if(op==1)clip=pendingAudio;
                    pendingAudio=null;
                }
                try
                {
                    if(op==1 && clip!=null){output.Play(clip);open=true;}
                    else if(op==2 || !signaled){output.Idle();open=false;}
                }
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){}
            }
        }
    }
#endif
    public void SetVolume(int level)
    {
        if(level==Volume)return;
        ResetScene();
        lock(gate)
        {
            players.Clear();
#if PAW_ANIMALS
            soundProfile=-1;
#endif
            Volume = level;
            if (level == 0)
                return;
#if !PAW_ANIMALS || !PAW_SPLIT
            foreach(var key in Names)LoadSource(key);
            foreach(var key in Extras)LoadSource(key);
#endif
        }
    }
    // Called while preparing the selected sound bank. A different species
    // must not keep unrelated cat recordings or doll samples alive.
    byte[] LoadSource(string name)
    {
        byte[] existing;
        if(players.TryGetValue(name,out existing))return existing;
        int level=Volume;
        int synth = Array.IndexOf(Extras, name);
        byte[] pcm;
#if PAW_SPLIT
        pcm = synth >= 0 ? Pocket.Foley.Synthesize(synth) : MediaStore.Sound(name + ".wav");
#else
        using (Stream source = synth >= 0 ? (Stream)new MemoryStream(Pocket.Foley.Synthesize(synth), false)
                                           : typeof(Effects).Assembly.GetManifestResourceStream(name + ".wav"))
        {
            if (source == null)
                throw new InvalidDataException(name);
            using (var input = new BinaryReader(source))
                pcm = input.ReadBytes((int)source.Length);
        }
#endif
        int rate=pcm.Length>=48?BitConverter.ToInt32(pcm,24):0;
        if (pcm.Length < 48 || (rate!=22050 && rate!=24000) || BitConverter.ToInt16(pcm,22)!=1 ||
            BitConverter.ToInt16(pcm,20)!=1 || BitConverter.ToInt32(pcm,40)!=pcm.Length-44 ||
            BitConverter.ToUInt32(pcm, 36) != 0x61746164 || BitConverter.ToInt16(pcm, 34) != 16)
            throw new InvalidDataException("Expected PCM16 WAV: " + name);
        for (int i = 44; i < pcm.Length - 1; i += 2)
        {
            int sample = BitConverter.ToInt16(pcm, i) * level / 100;
            pcm[i] = (byte)sample;
            pcm[i + 1] = (byte)(sample >> 8);
        }
        players.Add(name,pcm);
        return pcm;
    }
    void Play(string name)
    {
        if (Volume == 0)
            return;
#if PAW_ANIMALS
        string clip=ResolveClip(name);
        if(silent)AuditedClip=clip;
#endif
        if (silent)
        {
            Tested.Add(name);
            return;
        }
        playing = name;
#if PAW_NATIVE_SCENE
        // The Rust output queue copies while the source array is pinned.
        // No managed thread, device or wait handle is needed on this path.
        PrepareBank();
        if(PlayMix(clip))return;
        byte[] pcm;
        if(!players.TryGetValue(clip,out pcm) && soundProfile<0 &&
            (Array.IndexOf(Names,clip)>=0 || Array.IndexOf(Extras,clip)>=0))
            pcm=LoadSource(clip);
        if(pcm!=null)SceneSound.Submit(pcm);
#else
        lock (gate)
        {
            pendingOp = 1;
#if PAW_ANIMALS
            if(!players.TryGetValue(clip,out pendingAudio) && soundProfile<0 &&
               (Array.IndexOf(Names,clip)>=0 || Array.IndexOf(Extras,clip)>=0))
                pendingAudio=LoadSource(clip);
#else
            players.TryGetValue(name,out pendingAudio);
#endif
        }
        wake.Set();
#endif
    }
    public void Step(string state, double now, bool chirp, int hit, bool voice, string motionCue)
    {
        if (state != previous)
        {
            if (playing == "sleep" || playing == "purr" || playing == "roll")
                Stop();
            if (previous == "stretch" && state != "spinFall")
                Play("drop");
            switch (state)
            {
                case "stretch":
                    Play("rub");
                    break;
                case "spinFall":
                    Play("fall");
                    break;
                case "roll":
                    Play("roll");
                    break;
                case "knead":
                case "purr360":
                case "pet":
                    Play("purr");
                    break;
                case "sleep":
                    sleepStart = now;
                    lastSleep = now - 4;
                    break;
                case "meow":
                    voice = true;
                    break;
            }
            previous = state;
        }
        if (motionCue != null && !voice && hit == 0)
            Play(motionCue);
        if (state == "sleep" && now - lastSleep > 3.5 && now - sleepStart < 14)
        {
            lastSleep = now;
            Play("sleep");
        }
        if (hit > 0 && now - lastPat > .105)
        {
            lastPat = now;
            Play(hit == 3 ? "both" : hit == 2 ? "tap" : "pat");
        }
        if (voice && now - lastVoice > .52)
        {
            lastVoice = now;
            Play(chirp ? "chirp" : "meow");
        }
    }
    public void Stop()
    {
        string toStop = playing;
        playing = "";
        previous = "";
        if (silent || toStop == "")
            return;
#if PAW_NATIVE_SCENE
        SceneSound.Submit(null);
#else
        lock (gate)
        {
            pendingOp = 2;
            pendingAudio=null;
        }
        wake.Set();
#endif
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
#if PAW_NATIVE_SCENE
        Stop();
#else
        lock (gate)
        {
            exitWorker = true;
            pendingOp = 0;
        }
        wake.Set();
        if (worker != null)worker.Join();
        wake.Dispose();
#endif
        players.Clear();
    }
}
