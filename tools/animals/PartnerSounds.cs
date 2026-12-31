using System;
using System.IO;
using System.Collections.Generic;
using Pocket;

// Only the active partner owns a sound bank. The audio thread sees a
// finished immutable PCM clip. Animation frames do no synthesis or disk IO.
sealed partial class Effects
{
    int soundProfile=-1;
#if PAW_PACKS
    string voiceDigest;
    internal void FlushPackAudio(){
        ResetScene();soundProfile=-1;voiceDigest=null;
    }
#endif
    string familyVoice,performing="";
    double movedAt=-100,stepAt=-100;
    bool pendingStep;
    internal string AuditedClip {get;private set;}
    const int Hz=24000;

    internal static string Voice(int id){
        var a=AnimalBook.Get(id);
        if(a==null)return AnimalBook.Rig(id)==Cat.RedPanda?"panda":"cat";
        switch(a.Group){
            case "hamster":return "mouse";
            case "shiba":return "dog";
            case "milkfrog":return "milk";
            case "insects":case "mustelid":case "birds":return a.Kind;
            default:return a.Group;
        }
    }
    static byte[] Resource(string key,int volume){
        byte[] pcm;
#if PAW_SPLIT
        pcm=MediaStore.Sound("pal-"+key+".wav");
#else
        using(var input=typeof(Effects).Assembly.GetManifestResourceStream("pal-"+key+".wav")){
            if(input==null)throw new InvalidDataException("Missing sound "+key);
            using(var reader=new BinaryReader(input))pcm=reader.ReadBytes((int)input.Length);
        }
#endif
        if(pcm.Length<128||BitConverter.ToInt32(pcm,24)!=Hz||BitConverter.ToInt32(pcm,40)!=pcm.Length-44||
            BitConverter.ToInt16(pcm,22)!=1||BitConverter.ToInt16(pcm,34)!=16||BitConverter.ToInt16(pcm,20)!=1)
            throw new InvalidDataException("Invalid mono 24 kHz sound "+key);
        for(int i=44;i<pcm.Length;i+=2){
            int x=BitConverter.ToInt16(pcm,i)*volume/100;
            pcm[i]=(byte)x;pcm[i+1]=(byte)(x>>8);
        }
        return pcm;
    }
    partial struct Layer{
        public byte[] Data;
        public double Rate,Gain,Delay;
        public Layer(byte[] wav,double rate,double gain,double delay){
            Data=wav;Rate=rate*BitConverter.ToInt32(Data,24)/Hz;Gain=gain;Delay=delay;
        }
    }
    static Layer L(byte[] pcm,double speed,double gain){return new Layer(pcm,speed,gain,0);}
    static Layer L(byte[] pcm,double speed,double gain,double wait){return new Layer(pcm,speed,gain,wait);}
    byte[] SourceClip(string name){
#if PAW_SPLIT && !PAW_PORTABLE
        return LoadSource(name);
#else
        return players[name];
#endif
    }
    // Bound transient mixing storage even for long recordings. Replaying
    // phases in the original order preserves the exact normalized samples.
    [ThreadStatic] static double[] mixScratch;
    static byte[] RenderLayers(params Layer[] clips){
        int count=0;
        foreach(var clip in clips){
            int n=(int)Math.Ceiling(((clip.Data.Length-44)/2-1)/clip.Rate);
            count=Math.Max(count,(int)(clip.Delay*Hz)+n+1);
        }
        const int block=2048;
        double[] work=mixScratch??(mixScratch=new double[block]);
        double[] phases=new double[clips.Length];
        byte[] pcm=new byte[44+count*2];
        Array.Copy(clips[0].Data,pcm,44);
        Buffer.BlockCopy(BitConverter.GetBytes(pcm.Length-8),0,pcm,4,4);
        Buffer.BlockCopy(BitConverter.GetBytes(Hz),0,pcm,24,4);
        Buffer.BlockCopy(BitConverter.GetBytes(Hz*2),0,pcm,28,4);
        Buffer.BlockCopy(BitConverter.GetBytes(count*2),0,pcm,40,4);
        double top=1,norm=1;
        for(int pass=0;pass<2;pass++){
            if(pass!=0){
                norm=Math.Min(1,28200/top);
                Array.Clear(phases,0,phases.Length);
            }
            for(int start=0;start<count;start+=block){
                int size=Math.Min(block,count-start);
                Array.Clear(work,0,size);
                for(int k=0;k<clips.Length;k++){
                    var clip=clips[k];
                    int head=Math.Max(0,(int)(clip.Delay*Hz)-start);
                    double phase=phases[k];
                    byte[] w=clip.Data;
                    int end=(w.Length-44)/2-1;
                    for(int i=head;i<size&&phase<end;i++,phase+=clip.Rate){
                        int idx=(int)phase,offset=44+2*idx;
                        int a=(short)(w[offset]|w[offset+1]<<8),b=(short)(w[offset+2]|w[offset+3]<<8);
                        work[i]+=(a+(b-a)*(phase-idx))*clip.Gain;
                    }
                    phases[k]=phase;
                }
                if(pass==0){
                    for(int i=0;i<size;i++)top=Math.Max(top,Math.Abs(work[i]));
                }else{
                    for(int i=0;i<size;i++){
                        int j=start+i;
                        double ramp=Math.Min(1,Math.Min(j,count-1-j)/54.0);
                        int v=(int)(work[i]*norm*ramp);
                        pcm[44+j*2]=(byte)v;pcm[45+j*2]=(byte)(v>>8);
                    }
                }
            }
        }
        return pcm;
    }
#if !PAW_NATIVE_SCENE
    void Mix(string key,params Layer[] rows){players["@"+key]=RenderLayers(rows);}
    Layer FromSource(string source,double speed,double gain){return L(SourceClip(source),speed,gain);}
#endif
    void ChooseVoice(int family,int id){
        if(Volume==0)return;
        int profile=(family<<16)|id;
#if PAW_CARD_LAB
        // Several card companions intentionally use the same animation rig.
        if(family==Partner.Cat&&cardPersona>0)profile=40000+cardPersona;
#endif
#if PAW_PACKS
        var item=family==0?PawCatalog.Get(id):null;
        string digest=item==null?null:item.Digest;
        if(soundProfile==profile&&voiceDigest==digest)return;
        voiceDigest=digest;
#else
        if(soundProfile==profile)return;
#endif
        ResetScene();
        performing="";pendingStep=false;stepAt=movedAt=-100;AuditedClip=null;
        familyVoice=family==0?Voice(id):family==1?"bubu":family==2?"balls":"pair";
        lock(gate){
#if PAW_SPLIT && !PAW_PORTABLE
            players.Clear();
#else
            var evict=new List<string>();
            foreach(string key in players.Keys)if(key[0]=='@')evict.Add(key);
            foreach(string key in evict)players.Remove(key);
#endif
#if PAW_NATIVE_SCENE
            DeferBank(family,id);
#else
            BuildBank(family,id);
#endif
            soundProfile=profile;
        }
    }
    void BuildBank(int family,int id){
#if PAW_CARD_LAB
        if(family==Partner.Cat&&cardPersona>0)CardBank(cardPersona);
        else
#endif
        if(family==0)AnimalBank(id);
        else DollBank(family,id);
    }
    // Main colour changes do not change a partner's instrument. Stock
    // variations have individual formants, body sizes and foot pressures.
    void AnimalBank(int id){
        var spec=AnimalBook.Get(id);
        string name=familyVoice;
        int voiceSeed=id;
        string source=Recording(id);
#if PAW_PACKS
        var pack=PawCatalog.Get(id);
        if(pack!=null)voiceSeed=pack.Seed;
        if(spec!=null && spec.Guest!=GroveKind.None)familyVoice=name=source;
#endif
        double shape=1+.009*((voiceSeed*7)%17-8);
        if(spec!=null&&spec.Ham!=null){
            if(spec.Ham.Line=="campbell")shape*=1.046;
            if(spec.Ham.Line=="chinese")shape*=.972;
        }
        if(spec!=null&&spec.Ham!=null)shape*=spec.Ham.Size==HamSize.Large?.892:spec.Ham.Size==HamSize.Medium?1:1.142;
        bool cat=name=="cat",milk=name=="milk",mouse=name=="mouse";
        bool wings=name=="bee"||name=="butterfly"||name=="ladybird"||name=="grove.firefly";
        bool wet=name=="frog",soft=name=="rabbit"||name=="snake"||name=="butterfly";
        double feet=mouse?1.43:milk?.69:wet?1.24:wings?1.47:name=="dog"?.88:name=="panda"?.93:1.09;
        double note=shape*(name=="chick"?.95:name=="panda"?.89:name=="snake"?.83:1);
        double gain=name=="bee"?.67:name=="snake"?.48:name=="chick"||name=="panda"?.63:milk?1.067:.94;
        var texture=SurfaceSound.Of(source);
        byte[] call;
#if PAW_PACKS
        if(pack!=null&&pack.VoiceDigest!=null){
            call=pack.MixerCopy();
            for(int j=44;j<call.Length;j+=2){
                int sample=BitConverter.ToInt16(call,j)*Volume/100;
                call[j]=(byte)sample;call[j+1]=(byte)(sample>>8);
            }
            texture=new SurfaceSound(217+voiceSeed,texture.Pitch/pack.Scale,texture.Decay*pack.Scale,
                texture.Air,texture.Interval*pack.Scale);
        }else
#endif
        call=cat?SourceClip(Cat.UsesChirp(id)?"chirp":"meow"):Resource(source,Volume);
        double gap=texture.Interval;
        byte[] brief=milk?Resource("hmm",Volume):call;
        byte[] laugh=milk?Resource("laugh",Volume):call;
        byte[] impact=cat?SourceClip("tap"):texture.Make(0,Volume);
        byte[] landing=cat?SourceClip("drop"):texture.Make(1,Volume);
        byte[] brush=cat?SourceClip("rub"):texture.Make(2,Volume);
        byte[] movement=cat?SourceClip("tumble"):texture.Make(3,Volume);
        bool swims=spec!=null&&Grove.Swimmer(spec.Guest);
        bool glides=wings||name=="snake"||swims;
        byte[] motion=swims?movement:glides?call:movement;
        // Only a Syrian hamster uses the original crunchy seed sample.
        // The smaller species have shorter, individually textured bites.
        byte[] seed=source=="mouse"?Resource("seed",Volume):brush;
        double m=shape*(cat?feet:1);
        double breath=milk?.98:mouse?1.22:.92;
        Mix("reply",L(call,note,gain));
        Mix("rise",L(brief,note*(milk?1.035:1.099),.72*gain));
        Mix("left",L(impact,m,.87),L(brush,m,.28,.014));
        Mix("right",L(impact,m*.919,.97),L(landing,m,.43,.022));
        Mix("double",L(impact,m,.92),L(impact,m*.87,.84,Math.Min(.11,gap)),L(landing,m,.49,.116));
#if PAW_CARD_LAB
        if(spec!=null&&spec.Group=="birds")
            Mix("wings",L(movement,m*1.09,.34),L(brush,m*1.08,.32,.057));
        if(swims)SwimStart(spec.Guest,motion,brush,note);
        else
#endif
        if(glides)
            Mix("step",L(motion,note*1.09,gain*.46),L(brush,m*1.1,.39,.071));
        else
            Mix("step",L(movement,m*1.12,.33),L(impact,m,.41,.011),L(impact,m*1.109,.37,.011+gap),L(impact,m*1.08,.22,.026+gap*2));
        Mix("land",L(landing,m,.86),L(impact,m*.818,.47,.018),L(brush,m,.39,.043));
        Mix("wash",L(brush,shape*(soft?.84:1.13),.71),L(movement,m*1.123,.55,.128),L(brush,m*1.03,.41,.314));
        Mix("over",L(motion,m,.63*gain),L(landing,1.21*m,.7,.285),L(movement,m*.91,.7,.123));
        Mix("dizzy",L(movement,m*.76,.81),L(brush,m,.56,.14),L(landing,m,.684,.32),L(impact,m*.85,.36,.44));
#if PAW_PACKS
        if(spec!=null && spec.Guest!=GroveKind.None)
            GroveGesture(spec.Guest,call,brush,impact,note,gain);
        else
#endif
        // A swimming guest already has contacts timed to its own gesture.
        // Keep the generic glide sound for unprofiled wings and snakes.
        if(glides)Mix("rub",L(call,note*.967,.89*gain),L(brush,m,.381,.228));
        else Mix("rub",L(mouse?seed:motion,m*.943,.75*gain),L(impact,m*1.064,.59,.174),L(impact,m*.944,.64,.402),
                L(impact,m*1.064,.48,.632),L(impact,m*.941,.43,.856));
        if(mouse&&source!="mouse")
            Mix("rub",L(brush,1.08*m,.7),L(impact,1.55*m,.46,gap),L(brush,1.23*m,.77,2.04*gap),L(impact,1.45*m,.49,3*gap),L(brush,m,.75,4.4*gap),L(seed,1.35*m,.49,7.5*gap));
        if(name=="chick")Mix("rub",L(impact,1.27*m,.91),L(impact,1.41*m,.82,.255),L(impact,1.32*m,.74,.535));
        if(name=="dog"||name=="fox")Mix("rub",L(brush,.86*m,.81),L(impact,m,.74,.08),L(impact,1.03*m,.59,.137),L(brief,1.07*note,.50*gain,.289));
        if(wet)Mix("rub",L(call,.918*note,.818*gain),L(impact,.92*m,.38,.021));
        Mix("happy",L(laugh,note*(milk?.915:1.036),gain*(milk?.79:.845)),L(movement,m,.36,.086));
        Mix("love",L(brief,note*.95,.69*gain),L(brush,shape,.37,.101));
        Mix("nap",L(movement,shape*.48*breath,.29),L(brush,shape*.34*breath,.23,.60));
        if(name=="duck"){
            Mix("reply",L(call,note,.92),L(call,note*.935,.73,.438));
            Mix("rub",L(brush,.76*shape,.74),L(landing,1.29*shape,.59,.158),
                L(brush,.914*shape,.78,.395),L(impact,1.49*shape,.48,.58));
        }
        if(name=="parrot"||name=="crow"||name=="sparrow"){
            double wait=name=="sparrow"?.178:.335;
            Mix("rub",L(impact,m,.85),L(impact,m*1.05,.69,wait),L(impact,m*.96,.75,wait*2.32));
            Mix("over",L(brush,m,.93),L(brush,m*.82,.78,.137),L(movement,m,.61,.322));
        }
        if(name=="ferret"||name=="weasel")
            Mix("rub",L(brush,1.28*m,.58),L(impact,1.17*m,.5,.155),L(brief,1.09*note,gain*.52,.25));
        if(cat){
            Mix("dizzy",FromSource("fall",shape*.965,.755),L(landing,m,.684,.426));
            Mix("rub",FromSource("purr",shape,.881));
            Mix("happy",FromSource("purr",shape*1.066,.84),L(call,shape*1.06,.595,.12));
            Mix("love",FromSource("purr",shape*.967,.772));
            Mix("nap",FromSource("sleep",shape,.918));
            Mix("rise",FromSource("chirp",note,.773));
        }
        if(milk){
            Mix("rub",L(brush,.889,.72),L(brief,note*.957,.736,.24),L(brush,.941,.603,.74));
            Mix("nap",L(brief,.823*shape,.43),L(movement,.38,.17,.709));
            Mix("double",L(impact,m,.94),L(impact,m*.93,.87,.108),L(laugh,note*.905,.534,.17));
        }
    }
#if PAW_PACKS
    // The Studio's second action uses the knead slot. Place effects at the
    // visible contact within the gesture, not at the initial button press.
    void GroveGesture(GroveKind kind,byte[] call,byte[] brush,byte[] tap,double note,double gain){
        switch(kind){
            case GroveKind.Axolotl:
                Mix("rub",L(brush,note,.32,.16),L(call,note,.62,.51),L(brush,note*.86,.41,1.74));break;
            case GroveKind.Turtle:
                Mix("rub",L(brush,note*.77,.41,.14),L(call,note*1.09,.62,1.08),L(brush,note,.34,1.83));break;
            case GroveKind.Seal:
                Mix("rub",L(call,note,.71,.36),L(tap,note,.5,.90),L(tap,note*.96,.45,1.46),L(tap,note*1.06,.43,2.01));break;
            case GroveKind.Shark:
                Mix("rub",L(call,note*.98,.74,.31));break;
            case GroveKind.Octopus:
                Mix("rub",L(call,note,.77,.56),L(call,note*.84,.68,1.21),L(call,note*1.22,.47,1.78));break;
            case GroveKind.Jellyfish:
                Mix("rub",L(call,note*1.06,.72,.39),L(call,note*.89,.50,1.27));break;
            case GroveKind.Pangolin:
                Mix("rub",L(call,note,.78,.19),L(call,note*.92,.54,1.56));break;
            case GroveKind.Sloth:
                Mix("rub",L(brush,note*.91,.12,.28),L(call,note*.96,.72,.54));break;
            case GroveKind.Platypus:
                Mix("rub",L(call,note,.82,.52),L(call,note*1.15,.42,1.29));break;
            case GroveKind.Alpaca:
                Mix("rub",L(call,note,.65,.49),L(brush,note*1.21,.11,1.92));break;
            case GroveKind.Kangaroo:
                Mix("rub",L(brush,note*1.25,.22,.56),L(call,note*1.19,.74,1.02),L(call,note,.49,2.16));break;
            case GroveKind.Hermit:
                Mix("rub",L(call,note,.71,.28),L(call,note*1.17,.52,1.13),L(call,note*.93,.49,1.85));break;
            case GroveKind.Chameleon:
                Mix("rub",L(call,note,.95,1.04),L(call,note*.82,.35,1.45));break;
            case GroveKind.Mantis:
                Mix("rub",L(brush,note*1.21,.11,.19),L(call,note,.84,.96));break;
            case GroveKind.Panda:
                Mix("rub",L(brush,note,.39,.26),L(call,note,.83,.95),L(call,note*.91,.66,1.57));break;
            case GroveKind.Beaver:
                Mix("rub",L(brush,note,.38,.21),L(call,note,.91,1.31));break;
            case GroveKind.Woodpecker:
                Mix("rub",L(brush,note,.33,.09),L(call,note,.76,.48),L(call,note*.97,.68,1.43));break;
            case GroveKind.Peacock:
            case GroveKind.Firefly:
            case GroveKind.Bat:
                Mix("rub",L(brush,note,.51,.08),L(call,note,gain*.74,.34),L(brush,note*.76,.37,1.89));break;
            case GroveKind.Otter:
                Mix("rub",L(brush,note,.58,.21),L(tap,note,.6,.72),L(tap,note*.91,.47,1.1),
                    L(tap,note*1.08,.52,1.57),L(brush,note*.94,.44,1.71));break;
            case GroveKind.Skunk:
                Mix("rub",L(call,note,.59,.13),L(tap,note,.78,.95),L(tap,note*.93,.76,1.69));break;
            default:
                Mix("rub",L(brush,note,.41,.14),L(call,note,gain*.61,.66),L(brush,note*.88,.29,1.72));break;
        }
    }
#endif
    void DollBank(int family,int id){
        bool pair=family==Partner.Pair,balls=family==Partner.Balls,group=balls&&id==Shelf.AllFive;
        double k=(balls?1.083:pair?.982:.937)*(1+.021*((id*11)%13-6));
        var texture=SurfaceSound.Of(familyVoice);
        byte[] impact=texture.Make(0,Volume),light=texture.Make(2,Volume);
        byte[] pop=RenderLayers(L(SourceClip("pop"),k,.75),L(impact,k,.52)),
            soft=texture.Make(3,Volume),land=texture.Make(1,Volume),
            sweet=RenderLayers(L(SourceClip("love"),k,.83),L(light,k,.63,.07)),
            chime=RenderLayers(L(SourceClip("cheer"),k,.77),L(impact,k,.83,.075));
        Mix("pop",L(pop,k,.99),L(land,k*.856,.48,.041));
        Mix("love",L(sweet,k,.88),L(pop,k*1.35,.62,.127));
        Mix("over",L(soft,k,.95),L(land,k*.95,.76,.217),L(pop,k,.51,.314));
        Mix("cheer",L(chime,k,.96),L(pop,k*1.387,.79,.136));
        Mix("wave",L(pop,k*.94,.88),L(pop,k*1.124,.95,.126),L(pop,k*1.21,.64,.239));
        Mix("land",L(land,k,.87),L(soft,k*1.873,.44));
        Mix("dizzy",L(soft,k,.82),L(pop,.72*k,.91,.249),L(land,.61*k,.89,.34));
        Mix("nap",L(soft,.46*k,.51),L(pop,.719*k,.47,.375));
        Mix("wow",L(sweet,k*.848,.89),L(chime,k*1.25,.74,.132));
        Mix("grin",L(pop,k*1.25,.83),L(pop,k*1.17,.82,.073));
        Mix("wake",L(chime,k*1.06,.71),L(soft,k,.48));
        if(group){
            Mix("wave",L(pop,1.1,.88),L(pop,1.31,.81,.103),L(pop,1.17,.89,.211),L(pop,1.35,.828,.321),L(pop,1.02,.731,.438));
            Mix("pop",L(pop,k,.95),L(pop,k*.84,.69,.088),L(pop,k*1.13,.604,.182));
        }
        if(pair){
            Mix("pop",L(pop,k,.91),L(SourceClip("pat"),1.07,.62,.141));
            Mix("cheer",L(chime,k,.814),L(SourceClip("chirp"),1.112,.633,.141));
            Mix("love",L(sweet,k,.9),L(SourceClip("purr"),1.053,.62,.147));
            Mix("nap",L(soft,.62,.59),L(SourceClip("sleep"),1.086,.53,.32));
            Mix("chase",L(pop,k,.95),L(SourceClip("tap"),1.12,.74,.084),L(land,.95,.7,.214),L(SourceClip("tap"),.95,.61,.386));
            Mix("settle",L(land,.72,.77),L(SourceClip("purr"),1.104,.54,.18));
        }
    }
    string ResolveClip(string name){
        if(soundProfile<0)return name;
        if(soundProfile>=65536)return "@"+name;
        switch(name){
            case "meow":return "@reply";
            case "chirp":return performing=="wake"?"@rise":"@reply";
            case "pat":return "@left";
            case "tap":return "@right";
            case "both":return "@double";
            case "sleep":return "@nap";
            case "purr":return performing=="purr360"?"@happy":performing=="knead"?"@rub":"@love";
            case "roll":return "@over";
            case "fall":return "@dizzy";
            case "drop":return "@land";
            case "rub":return performing=="wake"?"@rise":"@wash";
            default:return "@"+name;
        }
    }
    public void PartnerStep(int id,string state,double now,int hit,bool voice,string motionCue){
        if(Volume==0)return;
        ChooseVoice(Partner.Cat,id);
        performing=state;
        bool walk=state=="walk"||state=="run";
        if(walk&&previous!="walk"&&previous!="run"){
            movedAt=now;pendingStep=now-stepAt>1.65;
        }
        bool fresh=state!=previous;
        Step(state,now,Cat.UsesChirp(id),hit,voice,motionCue);
        if(!walk)pendingStep=false;
#if PAW_CARD_LAB
        if(shoreQuiet&&pendingStep){
#if PAW_NATIVE_SCENE
            PrepareBank();
#endif
            if(cardPersona!=0||!players.ContainsKey("@wings"))pendingStep=false;
        }
#endif
        if(hit!=0||voice||motionCue!=null||now-lastVoice<.4||now-lastPat<.22)return;
        if(pendingStep&&now-movedAt>.13){
#if PAW_CARD_LAB
            Play(shoreQuiet?"wings":"step");
#else
            Play("step");
#endif
            stepAt=now;pendingStep=false;
        }
        if(fresh&&state=="startle")Play("chirp");
    }
    public void FigureCue(Partner role,Cue cue,double now){
        if(Volume==0)return;
        ChooseVoice(role.Kind,role.Id);
        // A landing must not cut off a just-triggered laugh or duet.
        if(now-lastFoley<(cue==Cue.None?.32:.098))return;
        string name;
        switch(cue){
            case Cue.Nap:name="nap";break;
            case Cue.Love:name="love";break;
            case Cue.Wave:name="wave";break;
            case Cue.Cheer:name="cheer";break;
            case Cue.Tumble:name="over";break;
            case Cue.Dizzy:name="dizzy";break;
            case Cue.None:name="land";break;
            case Cue.Wow:name="wow";break;
            case Cue.Grin:name="grin";break;
            case Cue.Rise:name="wake";break;
            case Cue.Chase:name=role.Duo?"chase":"wave";break;
            case Cue.Settle:name=role.Duo?"settle":"nap";break;
            default:name="pop";break;
        }
        lastFoley=now;
        Play(name);
    }
}
