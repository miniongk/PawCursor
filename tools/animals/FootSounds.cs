using System;
using System.IO;
using System.Text;

// A material contains no field recording. Its taps, rustles and settling
// noises are excited separately for this body before it enters the scene.
sealed partial class Effects
{
    internal static string Recording(int id)
    {
        var a=AnimalBook.Get(id);
#if PAW_PACKS
        // A skeleton is not an audio identity. The signed family selects
        // the contact profile as well as the reference recording.
        if(a!=null && a.Guest!=GroveKind.None)return PawCatalog.Get(id).Family;
#endif
        return a==null?Voice(id):a.Voice;
    }
    struct SurfaceSound
    {
        public readonly double Pitch,Decay,Air,Interval;
        public readonly int Seed;
        public SurfaceSound(int seed,double hz,double tail,double air,double interval)
        {Seed=seed;Pitch=hz;Decay=tail;Air=air;Interval=interval;}
        public static SurfaceSound Of(string source)
        {
            switch(source)
            {
                case "grove.squirrel":    return new SurfaceSound(223,875,.039,.59,.055);
                case "grove.hedgehog":    return new SurfaceSound(227,712,.048,.78,.079);
                case "grove.owl":         return new SurfaceSound(229,481,.059,.81,.108);
                case "grove.capybara":    return new SurfaceSound(233,307,.091,.38,.149);
                case "grove.panda":       return new SurfaceSound(239,216,.118,.51,.176);
                case "grove.koala":       return new SurfaceSound(241,338,.076,.69,.162);
                case "grove.deer":        return new SurfaceSound(251,545,.042,.22,.094);
                case "grove.otter":       return new SurfaceSound(257,519,.061,.72,.078);
                case "grove.bat":         return new SurfaceSound(263,991,.043,.93,.067);
                case "grove.axolotl":     return new SurfaceSound(269,463,.072,.68,.107);
                case "grove.turtle":      return new SurfaceSound(271,486,.057,.21,.209);
                case "grove.firefly":     return new SurfaceSound(277,1266,.051,.96,.038);
                case "grove.lion":        return new SurfaceSound(281,289,.078,.45,.113);
                case "grove.tiger":       return new SurfaceSound(283,239,.082,.62,.137);
                case "grove.elephant":    return new SurfaceSound(293,148,.135,.27,.219);
                case "grove.giraffe":     return new SurfaceSound(307,364,.078,.23,.162);
                case "grove.sheep":       return new SurfaceSound(311,407,.068,.51,.114);
                case "grove.cow":         return new SurfaceSound(313,257,.094,.32,.181);
                case "grove.pig":         return new SurfaceSound(317,587,.043,.26,.071);
                case "grove.monkey":      return new SurfaceSound(331,648,.056,.53,.067);
                case "grove.beaver":      return new SurfaceSound(337,337,.073,.58,.118);
                case "grove.skunk":       return new SurfaceSound(347,592,.063,.67,.082);
                case "grove.woodpecker":  return new SurfaceSound(349,1059,.039,.29,.059);
                case "grove.peacock":     return new SurfaceSound(353,568,.065,.74,.127);
            case "grove.seal":        return new SurfaceSound(359,334,.064,.63,.124);
            case "grove.shark":       return new SurfaceSound(367,196,.108,.93,.165);
            case "grove.octopus":     return new SurfaceSound(373,492,.056,.62,.084);
            case "grove.jellyfish":   return new SurfaceSound(379,660,.097,.91,.163);
            case "grove.pangolin":    return new SurfaceSound(383,415,.055,.53,.072);
            case "grove.sloth":       return new SurfaceSound(389,302,.104,.67,.165);
            case "grove.platypus":    return new SurfaceSound(397,384,.061,.53,.105);
            case "grove.alpaca":      return new SurfaceSound(401,478,.052,.37,.133);
            case "grove.kangaroo":    return new SurfaceSound(409,177,.095,.46,.162);
            case "grove.hermit":      return new SurfaceSound(419,783,.039,.31,.075);
            case "grove.chameleon":   return new SurfaceSound(421,642,.055,.72,.129);
            case "grove.mantis":      return new SurfaceSound(431,1183,.037,.6,.048);
                case "panda":     return new SurfaceSound(11,285,.066,.48,.140);
                case "dog":       return new SurfaceSound(13,405,.055,.25,.106);
                case "fox":       return new SurfaceSound(17,441,.064,.57,.097);
                case "rabbit":    return new SurfaceSound(19,278,.078,.58,.049);
                case "raccoon":   return new SurfaceSound(23,545,.060,.41,.128);
                case "penguin":   return new SurfaceSound(29,258,.098,.39,.198);
                case "chick":     return new SurfaceSound(31,970,.046,.34,.079);
                case "mouse":     return new SurfaceSound(37,827,.041,.65,.083);
                case "winter":    return new SurfaceSound(41,967,.032,.73,.065);
                case "campbell":  return new SurfaceSound(43,1080,.029,.57,.071);
                case "robo":      return new SurfaceSound(47,1291,.026,.77,.048);
                case "chinese":   return new SurfaceSound(53,956,.037,.67,.060);
                case "milk":      return new SurfaceSound(59,172,.139,.22,.216);
                case "frog":      return new SurfaceSound(61,649,.076,.26,.075);
                case "dart":      return new SurfaceSound(67,821,.054,.28,.060);
                case "pond":      return new SurfaceSound(71,416,.095,.37,.102);
                case "snake":     return new SurfaceSound(73,906,.113,.97,.104);
                case "corn":      return new SurfaceSound(79,745,.136,.96,.121);
                case "king":      return new SurfaceSound(83,618,.125,.94,.148);
                case "gecko":     return new SurfaceSound(89,751,.042,.58,.065);
                case "wall":      return new SurfaceSound(97,864,.052,.48,.059);
                case "bee":       return new SurfaceSound(101,775,.047,.84,.042);
                case "butterfly": return new SurfaceSound(103,985,.095,.98,.095);
                case "ladybird":  return new SurfaceSound(107,1125,.036,.51,.084);
                case "ferret":    return new SurfaceSound(137,542,.052,.62,.088);
                case "weasel":    return new SurfaceSound(139,743,.048,.66,.062);
                case "duck":      return new SurfaceSound(149,285,.081,.47,.17);
                case "parrot":    return new SurfaceSound(151,736,.042,.46,.122);
                case "sparrow":   return new SurfaceSound(157,1360,.038,.39,.064);
                case "crow":      return new SurfaceSound(163,585,.053,.43,.142);
                case "cat":       return new SurfaceSound(109,370,.059,.46,.113);
                case "bubu":      return new SurfaceSound(113,334,.103,.22,.173);
                case "balls":     return new SurfaceSound(127,627,.071,.18,.098);
                case "pair":      return new SurfaceSound(131,409,.105,.33,.131);
                default:throw new InvalidDataException("No contact profile for "+source);
            }
        }
        // 0 pad, 1 landing, 2 brushing, 3 a short succession of soft scuffs.
        public byte[] Make(int form,int volume)
        {
            bool brush=form>=2;
            double decay=Decay*(form==3?3.65:form==2?2.7:form==1?1.43:.93)+(brush?.036:0);
            int count=(int)(Hz*decay*1.56);
#if PAW_NATIVE_SCENE
            var native=NativeFoley.TryRender(Seed,form,volume,Pitch,Decay,Air,count);
            if(native!=null)return native;
#endif
            var signal=new double[count];
            var rng=new Random(Seed*539+form*103);
            double resin=Pitch*(brush?.55:form==1?.65:1);
            double breath=brush?.965:Air,phase=0,high=0,low=0,soft=0,grain=0,peak=1e-6;
            for(int i=0;i<count;i++)
            {
                double t=i/(double)Hz,u=t/decay;
                double a=rng.NextDouble()*2-1;
                high+=.41*(a-high);low+=(brush?.135:.27)*(high-low);
                soft+=(brush?.11:.34)*(low-soft);
                grain+=.025*(soft-grain);
                phase+=Ease.Tau/Hz*resin*(1.06+.43*Math.Exp(-13*u)-.25*u);
                double envelope=Math.Min(1,t/(brush?.021:.0023))*Math.Exp(-(brush?2.19:4.0)*u);
                if(brush)envelope*=.79+.21*Math.Sin(t*(57+Seed*.22));
                double contact=.74*Math.Sin(phase)+.19*Math.Sin(phase*1.88)+.07*Math.Sin(phase*3.42);
                double friction=brush?.78*soft+.21*grain+.055*(high-soft):.68*soft+.13*low+.08*(high-low);
                double x=signal[i]=envelope*((1-breath)*contact+breath*friction);
                peak=Math.Max(peak,Math.Abs(x));
            }
            using(var result=new MemoryStream())
            using(var writer=new BinaryWriter(result))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+2*count);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);
                writer.Write(Hz);writer.Write(Hz*2);writer.Write((short)2);writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(2*count);
                for(int i=0;i<count;i++)writer.Write((short)(signal[i]*(brush?64:105)*volume/peak*Math.Min(1,(count-i-1)/88.0)));
                return result.ToArray();
            }
        }
    }
}
