#if PAW_CARD_LAB
using System;
using System.IO;

sealed partial class Effects
{
    int cardPersona;
    internal static int Persona(PetLook value){
        return value.Myth==0?value.Buddy:200+value.Myth;
    }
    internal void CardStep(int id,PetLook value,string state,double now,int hit,bool voice,string motionCue){
        if(Volume==0)return;
        cardPersona=Persona(value);
        try{PartnerStep(id,state,now,hit,voice,motionCue);}
        finally{cardPersona=0;}
    }
    internal void CardReply(int id,PetLook value){
        if(Volume==0)return;
        cardPersona=Persona(value);
        try{ChooseVoice(Partner.Cat,id);Play("meow");}
        finally{cardPersona=0;}
    }
    enum Feet{Paw,Tiny,Hoof,Wing,Sea,Wet,Shell,Scale,Star,Gear,Stone}
    sealed class CardSound
    {
        internal readonly Feet Foot;
        internal readonly string Clip,Detail;
        internal readonly double Speed;
        internal CardSound(Feet foot,string clip,double speed,string detail=null){
            Foot=foot;Clip=clip;Speed=speed;Detail=detail;
        }
    }
    // A code describes what the player hears, not a claim about a field
    // recording. Quiet companions answer with fur, paw or water foley.
    static readonly CardSound[] homeCalls={
        null,
        new CardSound(Feet.Paw,"dog",1.14),
        new CardSound(Feet.Paw,"dog",1.27),
        new CardSound(Feet.Paw,"dog",1.02),
        new CardSound(Feet.Paw,"dog",.88),
        new CardSound(Feet.Paw,"dog",1.05),
        new CardSound(Feet.Paw,"dog",.84),
        new CardSound(Feet.Paw,"dog",1.08),
        new CardSound(Feet.Paw,"dog",.94),
        new CardSound(Feet.Tiny,"ruffle",1.19,"twig"),
        new CardSound(Feet.Tiny,"brush",1.12,"hop"),
        new CardSound(Feet.Tiny,"feathers",.98,"velvet"),
        new CardSound(Feet.Paw,"chirp",1.12),
        new CardSound(Feet.Paw,"cat",.96),
        new CardSound(Feet.Hoof,"brush",.86,"leaves"),
        new CardSound(Feet.Paw,"leaves",1.15,"hop"),
        new CardSound(Feet.Tiny,"hop",1.38),
        new CardSound(Feet.Paw,"dog",.95),
        new CardSound(Feet.Paw,"dog",.99),
        new CardSound(Feet.Paw,"dog",.79),
        new CardSound(Feet.Paw,"serval",1.03),
        new CardSound(Feet.Paw,"rustle",1.11,"dust"),
        new CardSound(Feet.Tiny,"ruffle",1.08,"hop"),
        new CardSound(Feet.Hoof,"camel",1),
        new CardSound(Feet.Hoof,"donkey",1.05),
        new CardSound(Feet.Paw,"dog",.91),
        new CardSound(Feet.Paw,"dog",1.37),
        new CardSound(Feet.Paw,"dog",.83),
        new CardSound(Feet.Paw,"dog",1.21),
        new CardSound(Feet.Paw,"cat",.89),
        new CardSound(Feet.Paw,"chirp",1.22),
        new CardSound(Feet.Paw,"batfox",1.08),
        new CardSound(Feet.Paw,"wombat",.99),
        new CardSound(Feet.Tiny,"marmot",1.02),
        new CardSound(Feet.Paw,"badger",1.04),
        new CardSound(Feet.Paw,"brush",.73,"ice"),
        new CardSound(Feet.Paw,"wolf",.92),
        new CardSound(Feet.Paw,"dog",1.31,"brush"),
        new CardSound(Feet.Paw,"lynx",1.04),
        new CardSound(Feet.Hoof,"pony",.91,"hooves"),
        new CardSound(Feet.Stone,"bear",.85,"brush"),
        new CardSound(Feet.Tiny,"dust",.91,"rustle"),
        new CardSound(Feet.Paw,"twig",.89,"ruffle")
    };
    static readonly CardSound[] tideCalls={
        null,
        new CardSound(Feet.Wing,"eagle",1.25),
        new CardSound(Feet.Wing,"flamingo",.83),
        new CardSound(Feet.Wing,"toucan",1),
        new CardSound(Feet.Wing,"dove",1.14),
        new CardSound(Feet.Wing,"cockatoo",1.11),
        new CardSound(Feet.Wing,"crane",.71),
        new CardSound(Feet.Wing,"kingfisher",.88),
        new CardSound(Feet.Wing,"puffin",1),
        new CardSound(Feet.Sea,"dolphin",1.05),
        new CardSound(Feet.Sea,"whale",1.06),
        new CardSound(Feet.Sea,"blub",1.13),
        new CardSound(Feet.Sea,"wash",.89,"glide"),
        new CardSound(Feet.Sea,"bubble",1.17),
        new CardSound(Feet.Wet,"splash",1.24),
        new CardSound(Feet.Shell,"claw",1.08),
        new CardSound(Feet.Sea,"drop",1.04),
        new CardSound(Feet.Wing,"hum",1.24),
        new CardSound(Feet.Wing,"swallow",1.24),
        new CardSound(Feet.Wing,"pearl",.75),
        new CardSound(Feet.Wing,"dragonfly",1.42),
        new CardSound(Feet.Wet,"pool",.72,"wash"),
        new CardSound(Feet.Sea,"echo",1),
        new CardSound(Feet.Wet,"pool",1.46),
        new CardSound(Feet.Wet,"frog",1.03),
        new CardSound(Feet.Hoof,"rex",1.24),
        new CardSound(Feet.Hoof,"horn",.88),
        new CardSound(Feet.Hoof,"plate",.98),
        new CardSound(Feet.Hoof,"sauropod",1.13),
        new CardSound(Feet.Wing,"ptero",1.13),
        new CardSound(Feet.Hoof,"armor",1.15),
        new CardSound(Feet.Wet,"croc",.98),
        new CardSound(Feet.Scale,"rustle",.79),
        new CardSound(Feet.Shell,"spring",.93),
        new CardSound(Feet.Sea,"glide",.91),
        new CardSound(Feet.Sea,"wash",1.21),
        new CardSound(Feet.Sea,"blub",.68),
        new CardSound(Feet.Tiny,"hop",1.29,"dust"),
        new CardSound(Feet.Shell,"beetle",.91,"hum"),
        new CardSound(Feet.Wing,"feathers",1.49,"velvet"),
        new CardSound(Feet.Sea,"spray",1.1,"glide"),
        new CardSound(Feet.Sea,"bubble",.86,"plip"),
        new CardSound(Feet.Sea,"pool",.69,"echo")
    };
    static readonly CardSound[] mythCalls={
        null,
        new CardSound(Feet.Tiny,"moon",1.23,"plip"),
        new CardSound(Feet.Hoof,"bell",.96,"dust"),
        new CardSound(Feet.Paw,"jewel",1.14,"spring"),
        new CardSound(Feet.Wing,"flare",.94,"embers"),
        new CardSound(Feet.Paw,"velvet",1.17,"ice"),
        new CardSound(Feet.Sea,"splash",.91,"jewel"),
        new CardSound(Feet.Paw,"ruffle",.85,"bell"),
        new CardSound(Feet.Shell,"pool",.88,"nectar"),
        new CardSound(Feet.Hoof,"dust",.86,"flare"),
        new CardSound(Feet.Paw,"blub",.86,"glow"),
        new CardSound(Feet.Wing,"feathers",1.22,"embers"),
        new CardSound(Feet.Hoof,"pixie",1.15,"velvet"),
        new CardSound(Feet.Sea,"glide",.77,"moon"),
        new CardSound(Feet.Wing,"feathers",.74,"windup"),
        new CardSound(Feet.Tiny,"dust",1.25,"pearl"),
        new CardSound(Feet.Star,"glow",.91,"plip"),
        new CardSound(Feet.Tiny,"drop",.83,"twig"),
        new CardSound(Feet.Shell,"bubble",.88,"pearl"),
        new CardSound(Feet.Gear,"spring",1.35,"windup"),
        new CardSound(Feet.Hoof,"bell",1.06,"ice"),
        new CardSound(Feet.Tiny,"leaves",.84,"nectar"),
        new CardSound(Feet.Wing,"pixie",1.23,"hum"),
        new CardSound(Feet.Stone,"embers",.81,"bubble"),
        new CardSound(Feet.Wing,"fold",1.32,"star"),
        new CardSound(Feet.Shell,"blub",1.12,"plip"),
        new CardSound(Feet.Sea,"wash",.92,"moon"),
        new CardSound(Feet.Stone,"hop",.74,"bell"),
        new CardSound(Feet.Sea,"jewel",.83,"spray"),
        new CardSound(Feet.Paw,"dog",.8,"moon"),
        new CardSound(Feet.Wet,"pool",1.08,"plip"),
        new CardSound(Feet.Paw,"chirp",1.09,"velvet"),
        new CardSound(Feet.Hoof,"thunder",1.12,"armor"),
        new CardSound(Feet.Stone,"snow",.95,"ice"),
        new CardSound(Feet.Star,"glow",.86,"pixie"),
        new CardSound(Feet.Gear,"chest",1.17,"jewel"),
        new CardSound(Feet.Wing,"flame",.85,"embers")
    };
    static CardSound CardSoundFor(int persona){
        var group=persona>200?mythCalls:persona>100?tideCalls:homeCalls;
        int n=persona%100;
        if(n==0||n>=group.Length)throw new InvalidDataException("Unregistered companion: "+persona);
        return group[n];
    }

    // One soft disturbance at the start of a swim. PartnerStep still owns
    // the cooldown. Never replay the animal's call on a fin or bell stroke.
    void SwimStart(GroveKind kind,byte[] motion,byte[] brush,double pitch){
        string clip;
        double rate,level,delay;
        switch(kind){
            case GroveKind.Jellyfish:clip="bubble";rate=.96;level=.181;delay=.071;break;
            case GroveKind.Octopus:clip="plip";rate=1.06;level=.163;delay=.043;break;
            case GroveKind.Axolotl:clip="bubble";rate=1.17;level=.173;delay=.048;break;
            case GroveKind.Seal:clip="pool";rate=.91;level=.156;delay=.06;break;
            case GroveKind.Shark:clip="splash";rate=.86;level=.129;delay=.024;break;
            default:clip="drop";rate=.93;level=.163;delay=.059;break;
        }
        var ripple=PackSounds.Read("Cards.palcard-"+clip+".wav",Volume);
        Mix("step",L(motion,pitch*1.24,.131),L(brush,pitch*1.19,.205,.027),L(ripple,rate,level,delay));
    }

    // Action material and call are independent. A small fin stirs a bubble,
    // a fluke sweeps through water, and hovering wings have no landing thump.
    struct CardMotionSound
    {
        internal readonly double Pitch;
        internal readonly string Pass,Touch,Land;
        internal CardMotionSound(double pitch,string pass,string touch=null,string land=null){
            Pitch=pitch;Pass=pass;Touch=touch;Land=land;
        }
    }
    static CardMotionSound CardMotionFor(int persona){
        if(persona>200)switch(persona-200){
            case CardMyths.Dragon:return new CardMotionSound(.877,"wash","pool","splash");
            case CardMyths.Tortoise:return new CardMotionSound(.804,"glide","drop","pool");
            case CardMyths.CloudWhale:return new CardMotionSound(.851,"glide","bubble","pool");
            case CardMyths.KunPeng:return new CardMotionSound(.792,"wash","plip","splash");
            case CardMyths.Merling:return new CardMotionSound(1.073,"glide","drop","bubble");
            case CardMyths.Kappa:return new CardMotionSound(1.147,"pool","plip","drop");
            case CardMyths.Phoenix:return new CardMotionSound(.972,"feathers");
            case CardMyths.SunCrow:return new CardMotionSound(1.082,"feathers");
            case CardMyths.Pegasus:return new CardMotionSound(.936,"feathers");
            case CardMyths.Griffin:return new CardMotionSound(.891,"feathers");
            case CardMyths.Blossom:return new CardMotionSound(1.187,"leaves");
            case CardMyths.Firefly:return new CardMotionSound(1.163,"hum");
            case CardMyths.Crane:return new CardMotionSound(1.138,"fold");
            case CardMyths.Ember:return new CardMotionSound(1.018,"feathers");
        }else if(persona>100)switch(persona-100){
            case CardTide.Eagle:return new CardMotionSound(.854,"feathers");
            case CardTide.Flamingo:return new CardMotionSound(.942,"feathers");
            case CardTide.Toucan:return new CardMotionSound(1.033,"feathers");
            case CardTide.Dove:return new CardMotionSound(1.116,"feathers");
            case CardTide.Cockatoo:return new CardMotionSound(1.061,"feathers");
            case CardTide.Crane:return new CardMotionSound(.908,"feathers");
            case CardTide.Kingfisher:return new CardMotionSound(1.223,"feathers");
            case CardTide.Puffin:return new CardMotionSound(1.168,"feathers");
            case CardTide.Hummer:return new CardMotionSound(1.271,"hum");
            case CardTide.Swallow:return new CardMotionSound(1.194,"feathers");
            case CardTide.Pelican:return new CardMotionSound(.822,"feathers");
            case CardTide.Dragonfly:return new CardMotionSound(1.306,"dragonfly");
            case CardTide.Pterosaur:return new CardMotionSound(.798,"velvet");
            case CardTide.Luna:return new CardMotionSound(1.173,"velvet");
            case CardTide.Dolphin:return new CardMotionSound(1.019,"glide","plip","splash");
            case CardTide.Humpback:return new CardMotionSound(.741,"wash","pool","splash");
            case CardTide.Puffer:return new CardMotionSound(1.112,"bubble","plip","pool");
            case CardTide.Manta:return new CardMotionSound(.912,"glide","pool","splash");
            case CardTide.Clownfish:return new CardMotionSound(1.237,"glide","bubble","plip");
            case CardTide.Fiddler:return new CardMotionSound(1.152,"pool");
            case CardTide.Seahorse:return new CardMotionSound(1.195,"bubble","drop","plip");
            case CardTide.Walrus:return new CardMotionSound(.763,"wash","plip","splash");
            case CardTide.Narwhal:return new CardMotionSound(.812,"glide","plip","pool");
            case CardTide.Mudskipper:return new CardMotionSound(1.213,"pool","drop","splash");
            case CardTide.Croc:return new CardMotionSound(.837,"wash","pool","splash");
            case CardTide.Lobster:return new CardMotionSound(.974,"pool");
            case CardTide.Sunfish:return new CardMotionSound(.902,"wash","bubble","pool");
            case CardTide.Hammerhead:return new CardMotionSound(.951,"glide","pool","splash");
            case CardTide.Manatee:return new CardMotionSound(.786,"glide","bubble","splash");
            case CardTide.Glaucus:return new CardMotionSound(1.094,"glide","drop","pool");
            case CardTide.Bobtail:return new CardMotionSound(1.262,"bubble","plip","drop");
            case CardTide.Angler:return new CardMotionSound(.982,"pool","bubble","drop");
        }
        return new CardMotionSound();
    }
    static SurfaceSound CardTexture(Feet f,int seed){
        switch(f){
            case Feet.Hoof:return new SurfaceSound(seed,351,.067,.30,.143);
            case Feet.Wing:return new SurfaceSound(seed,830,.048,.86,.081);
            case Feet.Wet:return new SurfaceSound(seed,629,.062,.64,.112);
            case Feet.Sea:return new SurfaceSound(seed,307,.095,.85,.153);
            case Feet.Tiny:return new SurfaceSound(seed,913,.038,.61,.059);
            case Feet.Shell:return new SurfaceSound(seed,708,.046,.29,.087);
            case Feet.Gear:return new SurfaceSound(seed,988,.037,.36,.063);
            case Feet.Star:return new SurfaceSound(seed,1190,.082,.72,.093);
            case Feet.Scale:return new SurfaceSound(seed,413,.076,.91,.127);
            case Feet.Stone:return new SurfaceSound(seed,221,.096,.28,.166);
            default:return new SurfaceSound(seed,545,.056,.44,.095);
        }
    }
    byte[] CardSoundPart(string key,byte[] impact,byte[] brush,byte[] movement){
        switch(key){
            // Retain the original family calls for domestic cats and dogs.
            case "dog":return Resource("dog",Volume);
            case "cat":return SourceClip("meow");
            case "chirp":return SourceClip("chirp");
            case "brush":return brush;
            case "ruffle":return RenderLayers(L(brush,1.19,.69),L(movement,1.07,.86,.084),L(brush,.92,.47,.245));
            case "rustle":return RenderLayers(L(movement,.85,.69),L(brush,.71,.89,.134));
            case "hop":return RenderLayers(L(impact,.91,.91),L(impact,1.12,.82,.114),L(brush,1.13,.44,.151));

            case "glow":return PackSounds.Clip(CardCue.Foil,Volume);
            case "star":return PackSounds.Clip(CardCue.Star,Volume);

            default:return PackSounds.Read("Cards.palcard-"+key+".wav",Volume);
        }
    }
    // Rebuilt only when the active individual, pack or volume changes. The
    // audio thread still consumes the same immutable WAVs as the base app.
    static void BalanceCardReply(byte[] pcm,int volume){
        // Normalize against the strongest 60 ms. A perceptible bounce should
        // never become a startle, even if the recording has a long quiet tail.
        const int block=Hz*60/1000;
        double peak=1,energy=0,best=1;
        for(int i=44;i<pcm.Length;i+=2){
            int n=BitConverter.ToInt16(pcm,i);
            peak=Math.Max(peak,Math.Abs(n));energy+=n*n;
            if(i>=44+2*block){
                n=BitConverter.ToInt16(pcm,i-2*block);energy-=n*n;
            }
            best=Math.Max(best,energy);
        }
        double scale=Math.Min(1.65,Math.Min(volume*94/peak,volume*22/Math.Sqrt(best/block)));
        for(int i=44;i<pcm.Length;i+=2){
            int n=(int)(BitConverter.ToInt16(pcm,i)*scale);
            pcm[i]=(byte)n;pcm[i+1]=(byte)(n>>8);
        }
    }
    void CardBank(int persona){
        CardSound sound=CardSoundFor(persona);
        familyVoice="card."+persona;
        int seed=1201+persona*13;
        var texture=CardTexture(sound.Foot,seed);
        bool wing=sound.Foot==Feet.Wing,creep=sound.Foot==Feet.Scale;
        var body=CardMotionFor(persona);
        bool floating=body.Pass!=null||persona>200&&CardMyths.Floats(persona-200);
        double speed=sound.Speed,step=1+.012*((seed*7)%19-9);
        double gap=texture.Interval*step;
        byte[] impact=texture.Make(0,Volume),landing=texture.Make(1,Volume),
            brush=texture.Make(2,Volume),movement=texture.Make(3,Volume);
        byte[] voice=CardSoundPart(sound.Clip,impact,brush,movement);
        double level=sound.Clip=="dog"?.77:sound.Clip=="cat"||sound.Clip=="chirp"?.91:1;
        if(body.Pass!=null)
            movement=body.Pass==sound.Clip?voice:CardSoundPart(body.Pass,impact,brush,movement);
        else if(persona==CardHome.Pony)
            movement=CardSoundPart("hooves",impact,brush,movement);
        if(body.Touch!=null)impact=CardSoundPart(body.Touch,impact,brush,movement);
        if(body.Land!=null)landing=CardSoundPart(body.Land,impact,brush,movement);
        if(sound.Detail!=null){
            var extra=CardSoundPart(sound.Detail,impact,brush,movement);
            Mix("reply",L(voice,speed,.9),L(extra,step,.54,.092+gap),L(brush,step,.23));
        }else if(sound.Clip=="dog"||sound.Clip=="cat"||sound.Clip=="chirp"){
            Mix("reply",L(voice,speed,level),L(brush,step,.22,.038));
        }else Mix("reply",L(voice,speed,level));
#if PAW_NATIVE_SCENE
        MaterializeReply();
#endif
        var reply=players["@reply"];
        BalanceCardReply(reply,Volume);
        Mix("rise",L(brush,step,.43),L(reply,1.052,.64,.062));
        Mix("love",L(reply,.97,.68),L(brush,step*.83,.58,.027));
        Mix("happy",L(reply,1.043,.77),L(movement,step,.35,.146));
        Mix("nap",L(brush,step*.43,.31),L(brush,step*.38,.23,.56));
        // Vary contact pitch and settling time together. In particular,
        // two different flippers can share a drop but displace it differently.
        double touch=body.Pitch>0?body.Pitch:1+.63*(step-1)+.26*(speed-1);
        double spacing=texture.Interval/touch;
        double settle=.010+.127*spacing+.016*(speed-1);
        Mix("left",L(impact,touch,.82),L(brush,touch,.31,.013));
        Mix("right",L(impact,touch*.881,.67),L(landing,touch,.42,settle),L(brush,touch,.23,settle*.7));
        Mix("double",L(impact,touch,.83),L(impact,touch*.85,.66,spacing),L(landing,touch,.42,spacing+settle));
        if(floating)step=touch;
        if(floating||wing||creep){
            Mix("step",L(movement,step*(wing?1.21:.91),.52),L(brush,step,.27,.064));
            Mix("rub",L(movement,step,.59),L(brush,step,.54,.091),L(movement,step*.86,.41,.289));
        }else{
            Mix("step",L(movement,step,.31),L(impact,step,.37,.014),L(impact,step*1.091,.31,.014+gap));
            Mix("rub",L(movement,step,.69),L(impact,step,.52,gap),L(brush,step*.89,.5,.161),L(impact,step*1.08,.53,.379),L(brush,step,.39,.568));
        }
        Mix("land",L(landing,step,.78),L(impact,step*.82,.45,.014),L(brush,step,.36,.039));
        Mix("wash",L(brush,step,.66),L(movement,step,.48,.136),L(brush,step*.935,.38,.318));
        Mix("over",L(movement,step,.45),L(brush,step*.89,.56,.116),L(landing,step,.67,.302));
        Mix("dizzy",L(movement,step*.93,.62),L(brush,step,.52,.15),L(landing,step,.61,.31),L(impact,step,.32,.438));
    }
}
#endif
