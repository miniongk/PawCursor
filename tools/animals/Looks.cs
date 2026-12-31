using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using Pocket;

internal enum PrintType { Natural, Blaze, Tips, Saddle, Splash, WhiteHeart=5, Socks=6, Freckles, Domino, Cap, Cheeks, Bib, Ring, Belt, Dapple, Brows, Wingmark, LynxPoint }
internal enum HatType { None, Leaf, Beret, Knit, Ribbon }
internal enum CollarType { None, Scarf, Bell, Bow, Bandana }

// Each copy is a complete draft. Zero is "use the native pigment", including
// nuanced original coats. Nonzero colours are opaque ARGB, including black.
internal struct PetLook : IEquatable<PetLook>
{
    internal PrintType Print;
    internal byte Variety;
#if PAW_CARD_LAB
    internal byte Mark;
    internal bool Frost;
    internal byte CardHead,CardNeck,CardTrail,Myth,CardCoat,CardAura,CardTrick,Buddy;
#endif
    internal bool Long;
    internal HatType Hat;
    internal CollarType Collar;
    int coat,bib,detail,eye,foot,tip,hat,neck,overlay;
    internal int this[int i] {
        get {switch(i){case 0:return coat;case 1:return bib;case 2:return detail;case 3:return eye;
            case 4:return foot;case 5:return tip;case 6:return hat;case 7:return neck;case 8:return overlay;default:throw new ArgumentException();}}
        set {switch(i){case 0:coat=value;break;case 1:bib=value;break;case 2:detail=value;break;case 3:eye=value;break;
            case 4:foot=value;break;case 5:tip=value;break;case 6:hat=value;break;case 7:neck=value;break;case 8:overlay=value;break;default:throw new ArgumentException();}}
    }
    public bool Equals(PetLook b){
#if PAW_CARD_LAB
        if(Mark!=b.Mark || Frost!=b.Frost)return false;
        if(CardHead!=b.CardHead || CardNeck!=b.CardNeck || CardTrail!=b.CardTrail || Myth!=b.Myth ||
            CardCoat!=b.CardCoat || CardAura!=b.CardAura || CardTrick!=b.CardTrick || Buddy!=b.Buddy)return false;
#endif
        if(Variety!=b.Variety||Long!=b.Long||Print!=b.Print||Hat!=b.Hat||Collar!=b.Collar)return false;
        for(int i=0;i<9;i++)if(this[i]!=b[i])return false;
        return true;
    }
    public bool IsBlush(int id){
        var a=AnimalBook.Get(id);
        return a!=null && (a.Gait==GaitType.Waddle || a.Ears==EarsType.Long&&a.Mask==MaskType.Plain);
    }
    public bool IsLining(int id){return id==0||id==Cat.WhiteCat||id==9;}
    public int Colour(int id,int k){
        if(this[k]!=0)return this[k];
        if((int)Print>=CoatPattern.First-1 && (k==0 || k==2 || k==8)){
            var pattern=CoatPattern.Resolve(id,Print);
            if(pattern!=null)return pattern.Pigment(k);
        }
        var spec=AnimalBook.Get(id);
        if(Variety!=0 && k<6){
            var coatStyle=GroveCoat.Get(spec,Variety);
            if(coatStyle!=null)return coatStyle[k];
        }
        if(id>=Outfits.Figure&&k==0)return Shelf.Tone(id-Outfits.Figure).ToArgb();
        if(id>=Outfits.Figure&&k==8)return unchecked((int)0xffffd675);
        if(k==8){
            switch(Print){
                case PrintType.Belt:case PrintType.Brows:return unchecked((int)0xfffff9e8);
                case PrintType.Wingmark:return unchecked((int)0xffb21e4a);
                case PrintType.Cheeks:return unchecked((int)0xfff49996);
                case PrintType.Socks:case PrintType.Ring:return unchecked((int)0xffffeed9);
                case PrintType.Domino:return unchecked((int)0xff6b443d);
                default:return spec==null?Cat.BaseColour(AnimalBook.Rig(id),2):spec.Gait==GaitType.Waddle?spec.Edge:spec.Detail;
            }
        }
        if(k==6)return Hat==HatType.Leaf?unchecked((int)0xff79ac56):unchecked((int)0xffd85752);
        if(k==7)return spec!=null && spec.Wear!=WearType.Leaf?spec.Accent:unchecked((int)0xff257e79);
        if(k==5&&spec!=null&&spec.Group=="mustelid")return spec.Detail;
        if(k==5&&spec!=null&&(spec.Ham!=null||spec.Muzzle==MuzzleType.Smooth))return spec.Inner;
        if(id>=Outfits.Figure)return unchecked((int)0xffffefb6);
        if(k==2 && IsLining(id))return unchecked((int)0xffff918b);
        if(k==2 && IsBlush(id))return spec.Inner;
        if(spec==null)return Cat.BaseColour(AnimalBook.Rig(id),k);
        bool bird=spec.Gait==GaitType.Waddle;
        switch(k){
            case 0:return spec.Coat;
            case 1:return spec.Cream;
            case 2:return bird?spec.Edge:spec.Detail;
            case 3:return spec.Iris;
            case 4:return bird?spec.Detail:spec.Sole;
            default:return bird?spec.Coat:spec.Bands>0?spec.Detail:spec.Cream;
        }
    }
#if PAW_CARD_LAB
    internal static bool ImplicitGear(int id){
        // Signed guest packs and replacement presets explicitly define their
        // accessories. Only plain built-in coats lose inherited gear.
#if PAW_PACKS
        if(PawCatalog.Get(id)!=null||PawCatalog.DefaultOverride(id).HasValue)return false;
#endif
        return id>=0 && id<Cat.CoatCount;
    }
#endif
    internal static PetLook Original(int id){
        var v=Preset(id);
#if PAW_CARD_LAB
        // Studio's wardrobe owns these slots. A stock coat never equips a prize.
        if(ImplicitGear(id)){v.Hat=HatType.None;v.Collar=CollarType.None;}
#endif
        return v;
    }
    internal static PetLook Preset(int id){
#if PAW_PACKS
        var revised=PawCatalog.DefaultOverride(id);
        if(revised.HasValue)return revised.Value;
#endif
        var v=new PetLook();
        var a=AnimalBook.Get(id);
        if(a!=null){
            v.Long=a.Plush;v.Hat=a.Hat;v.Collar=a.Collar;v.Print=a.DefaultPrint;
        }
        if(id==AnimalBook.Honey||id==AnimalBook.Mist){
            bool mist=id==AnimalBook.Mist;
            int[] colors=mist?new[]{0x8592a0,0xfff7ee,0x39384c,0x4b9896,0x443a4b,0xc6d9e6}:
                new[]{0xd87e37,0xffedcd,0x642f2c,0x86442c,0x64312c,0xffce7c};
            for(int i=0;i<colors.Length;i++)v[i]=colors[i]|unchecked((int)0xff000000);
        }
        return v;
    }
    internal string Pack(){
        var b=new StringBuilder(Print+" "+Hat+" "+Collar);
        for(int i=0;i<9;i++)b.Append(" "+this[i].ToString("x8",CultureInfo.InvariantCulture));
        if(Long)b.Append(" long");
        if(Variety!=0)b.Append(Variety==1?" coat1":" coat2");
#if PAW_CARD_LAB
        if(Mark!=0)b.Append(" mark"+Mark.ToString(CultureInfo.InvariantCulture));
        if(Frost)b.Append(" frost");
        if((CardHead|CardNeck|CardTrail|Myth|CardCoat|CardAura|CardTrick|Buddy)!=0){
            b.Append(" pc2-");
            foreach(byte n in new byte[]{CardHead,CardNeck,CardTrail,Myth,CardCoat,CardAura,CardTrick})
                b.Append(n.ToString("x2",CultureInfo.InvariantCulture));
            if(Buddy!=0)b.Append(Buddy.ToString("x2",CultureInfo.InvariantCulture));
        }
#endif
        return b.ToString();
    }
    internal static bool Read(int id,string text,out PetLook v){
        v=new PetLook();
#if PAW_CARD_LAB
        int suffix=text.LastIndexOf(" pc2-",StringComparison.Ordinal);
        if(suffix>=0){
            if(text.Length!=suffix+19&&text.Length!=suffix+21)return false;
            var fields2=new byte[(text.Length-suffix-5)/2];
            for(int i=0;i<fields2.Length;i++)
                if(!byte.TryParse(text.Substring(suffix+5+i*2,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out fields2[i]))return false;
            v.CardHead=fields2[0];v.CardNeck=fields2[1];v.CardTrail=fields2[2];v.Myth=fields2[3];
            v.CardCoat=fields2[4];v.CardAura=fields2[5];v.CardTrick=fields2[6];
            if(fields2.Length==8)v.Buddy=fields2[7];
            text=text.Substring(0,suffix);
        }
        if(text.EndsWith(" frost",StringComparison.Ordinal)){
            if(id!=Cat.Cameo)return false;
            v.Frost=true;text=text.Substring(0,text.Length-6);
        }
        int mark=text.LastIndexOf(" mark",StringComparison.Ordinal);
        if(mark>=0){
            if(!byte.TryParse(text.Substring(mark+5),NumberStyles.None,CultureInfo.InvariantCulture,out v.Mark))return false;
            text=text.Substring(0,mark);
        }
#endif
        if(text.EndsWith(" coat1",StringComparison.Ordinal)||text.EndsWith(" coat2",StringComparison.Ordinal)){
            var guest=AnimalBook.Get(id);
            if(guest==null||guest.Guest==GroveKind.None)return false;
            v.Variety=(byte)(text[text.Length-1]-'0');
            text=text.Substring(0,text.Length-6);
        }
        v.Long=text.EndsWith(" long",StringComparison.Ordinal);
        if(v.Long){
            var spec=AnimalBook.Get(id);
            if(spec==null||spec.Ham==null)return false;
            text=text.Substring(0,text.Length-5);
        }
        string[] fields=text.Split(' ');
        // The retired global sticker must not opt an old outfit into WhiteHeart.
        bool retired=fields[0]=="Heart"||fields[0]=="5";
        if(retired)fields[0]="Natural";
        if((fields.Length!=11&&fields.Length!=12) || !Enum.TryParse(fields[0],out v.Print) || !Outfits.PrintAllowed(id,v.Print)
            ||!Enum.TryParse(fields[1],out v.Hat) || !Enum.IsDefined(typeof(HatType),v.Hat)
            ||!Enum.TryParse(fields[2],out v.Collar) || !Enum.IsDefined(typeof(CollarType),v.Collar))return false;
        for(int i=0;i<fields.Length-3;i++){
            int c;
            if(fields[i+3].Length!=8||!int.TryParse(fields[i+3],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out c)||
                (c!=0 && (uint)c>>24!=255))return false;
            v[i]=c;
        }
        if(retired)v[8]=0;
        return true;
    }
}

internal static class Outfits
{
    internal const int Figure=256;
    internal static readonly PrintType[] Stickers={PrintType.Natural,PrintType.Freckles,PrintType.Cheeks,PrintType.Dapple};
    internal static bool PrintAllowed(int id,PrintType print){
        return id<Cat.CoatCount?Array.IndexOf(AnimalBook.Patterns(id),print)>=0:id>=Figure && id<Figure+Shelf.Count && Array.IndexOf(Stickers,print)>=0;
    }
    internal static PetLook[] Saved=Originals();
#if PAW_PACKS
    // A saved edit remains explicit even if an update happens to ship the
    // same colours. Dropping a patch must not silently drop that choice.
    static bool[] customStock=new bool[Figure+Shelf.Count];
    static PetLook[] previousDefaults=(PetLook[])Saved.Clone();
#endif
    internal static PetLook[] Fitting;
    internal static string PathName;
    static PetLook[] Originals(){
        var a=new PetLook[Figure+Shelf.Count];
        for(int k=0;k<a.Length;k++)a[k]=PetLook.Original(k);
        return a;
    }
    internal static void Load(string folder){
        PathName=Path.Combine(folder,"outfits-v1.txt");
#if PAW_NATIVE_SCENE
        // A single synchronous scene owns this table. Reload from actual
        // file contents while retaining its two fixed-size slot arrays.
        for(int i=0;i<Saved.Length;i++)Saved[i]=PetLook.Original(i);
#else
        Saved=Originals();
#endif
        Fitting=null;
#if PAW_PACKS
        Array.Clear(customStock,0,customStock.Length);
#if PAW_NATIVE_SCENE
        Array.Copy(Saved,previousDefaults,Saved.Length);
#else
        previousDefaults=(PetLook[])Saved.Clone();
#endif
        LoadPacks(folder);
#endif
        if(!File.Exists(PathName))return;
        try{
            foreach(string record in File.ReadAllLines(PathName)){
                int k=record.IndexOf(' '),id;
                PetLook item;
                if(k<1 || !int.TryParse(record.Substring(0,k),out id) || id<0 || id>=Saved.Length)continue;
#if PAW_PACKS
                if(id>=PawCatalog.BuiltInCount && id<Figure)continue;
#endif
                string saved=record.Substring(k+1);
                if(PetLook.Read(id,saved,out item) || ReadMissingPattern(id,saved,out item)){
                    Saved[id]=item;
#if PAW_PACKS
                    customStock[id]=true;
#endif
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    // When an optional bundle was removed while the app was closed, keep
    // all validated accessories and colour edits on the original coat.
    static bool ReadMissingPattern(int id,string text,out PetLook look){
        look=new PetLook();
        int at=text.IndexOf(' '),code;
        return at>0 && int.TryParse(text.Substring(0,at),NumberStyles.None,CultureInfo.InvariantCulture,out code)
            && code>=CoatPattern.First && CoatPattern.Owner(code)==id
            && PetLook.Read(id,"Natural"+text.Substring(at),out look);
    }
#if PAW_PACKS
    // The key is the address on disk. The numeric slot is only valid until
    // the next catalog swap. Keep rows for unavailable or incompatible packs.
    static Dictionary<string,string> packRows=new Dictionary<string,string>(StringComparer.Ordinal);
    static void LoadPacks(string folder){
        packRows.Clear();
        string file=Path.Combine(folder,"outfits-packs.txt");
        if(!File.Exists(file))return;
        try{
            foreach(string row in File.ReadAllLines(file)){
                int at=row.IndexOf(' ');
                if(at>0 && at<row.Length-1)packRows[row.Substring(0,at)]=row.Substring(at+1);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        RestorePacks(Saved);
    }
    static void RestorePacks(PetLook[] target){
        foreach(var row in packRows){
            int id=PawCatalog.IdFor(row.Key);
            PetLook look;
            if(id>=PawCatalog.BuiltInCount && id<Cat.CoatCount && PetLook.Read(id,row.Value,out look))target[id]=look;
        }
    }
    internal static void RefreshCatalog(int[] map){
        // Start from the new defaults so a replaced pack can change its
        // unedited appearance without changing an existing customization.
        var next=Originals();
        var defaults=(PetLook[])next.Clone();
        for(int i=0;i<next.Length;i++){
            if(i>=PawCatalog.BuiltInCount && i<Figure)continue;
            if(customStock[i] || !Saved[i].Equals(previousDefaults[i]))next[i]=Saved[i];
            if((int)next[i].Print>=CoatPattern.First && !PrintAllowed(i,next[i].Print))
                next[i].Print=PrintType.Natural;
        }
        previousDefaults=defaults;
        RestorePacks(next);
        Saved=next;
    }
    static Dictionary<string,string> EditedPacks(PetLook[] looks){
        Dictionary<string,string> next=null;
        for(int i=PawCatalog.BuiltInCount;i<Cat.CoatCount;i++){
            if(looks[i].Equals(Saved[i]) && !ReferenceEquals(looks,Saved))continue;
            string key=PawCatalog.KeyFor(i);
            if(key==null)continue;
            if(next==null)next=new Dictionary<string,string>(packRows,StringComparer.Ordinal);
            if(looks[i].Equals(PetLook.Original(i)))next.Remove(key);
            else next[key]=looks[i].Pack();
        }
        return next;
    }
    static void WritePacks(Dictionary<string,string> packs,string legacy){
        string file=Path.Combine(Path.GetDirectoryName(PathName),"outfits-packs.txt");
        var rows=new StringBuilder();
        foreach(var row in packs)rows.AppendLine(row.Key+" "+row.Value);
        string previous=legacy!=null && File.Exists(file)?File.ReadAllText(file):null;
        Roster.AtomicWrite(file,rows.ToString());
        if(legacy==null)return;
        // A mixed edit is one Save command. Roll the pack file back if
        // the legacy file was locked or replaced by a read-only file.
        try{Roster.AtomicWrite(PathName,legacy);}
        catch{
            if(previous==null)File.Delete(file);
            else Roster.AtomicWrite(file,previous);
            throw;
        }
    }
#endif
    internal static bool Save(PetLook[] looks){
#if PAW_PACKS
        var packs=EditedPacks(looks);
        var keep=(bool[])customStock.Clone();
        for(int i=0;i<looks.Length;i++){
            if(i>=PawCatalog.BuiltInCount && i<Figure)continue;
            if(!looks[i].Equals(Saved[i]))keep[i]=!looks[i].Equals(PetLook.Original(i));
            else if(!looks[i].Equals(previousDefaults[i]))keep[i]=true;
        }
#endif
        if(PathName!=null){
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(PathName));
#if PAW_PACKS
                var legacy=new StringBuilder();
                bool legacyChanged=false;
                for(int i=0;i<looks.Length;i++){
                    if(i>=PawCatalog.BuiltInCount && i<Figure)continue;
                    if(!looks[i].Equals(Saved[i]))legacyChanged=true;
                    if(keep[i])legacy.AppendLine(i+" "+looks[i].Pack());
                }
                if(packs==null)Roster.AtomicWrite(PathName,legacy.ToString());
                else WritePacks(packs,legacyChanged?legacy.ToString():null);
#else
                var rows=new List<string>();
                for(int i=0;i<looks.Length;i++)
                    if(!looks[i].Equals(PetLook.Original(i)))rows.Add(i+" "+looks[i].Pack());
                string tmp=PathName+".tmp";
                File.WriteAllLines(tmp,rows.ToArray(),new UTF8Encoding(false));
                if(File.Exists(PathName))File.Replace(tmp,PathName,null);else File.Move(tmp,PathName);
#endif
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
#if PAW_PACKS
        if(packs!=null)packRows=packs;
        customStock=keep;
#endif
        Saved=(PetLook[])looks.Clone();
        return true;
    }
}

internal sealed class AnimalFamily
{
    public string Code,Zh,En;
    public PrintType[] Designs;
    public List<int> Presets=new List<int>();
    public bool Tabs{get{return Code=="birds"||Code=="mustelid"||Code=="hamster";}}
    public AnimalFamily(string code,string zh,string en,params PrintType[] designs){
        Code=code;Zh=zh;En=en;Designs=designs;
    }
}

internal static partial class AnimalBook
{
    public const int Honey=14,Mist=15;
    public static int Rig(int id){return id==Honey||id==Mist?Cat.RedPanda:id;}
    static AnimalFamily[] families;
#if PAW_PACKS
    internal static void ResetGroups(){families=null;}
#endif
    internal static AnimalFamily[] Groups {
        get{
            if(families==null){
                var cats=new AnimalFamily("cat","猫咪","Cat",catPrints);
                var panda=new AnimalFamily("panda","小熊猫","Red panda",PrintType.Natural,PrintType.Ring,PrintType.Freckles,PrintType.Blaze,PrintType.Saddle);
                var list=new List<AnimalFamily>{cats,panda};
                for(int k=0;k<First;k++)(Rig(k)==Cat.RedPanda?panda:cats).Presets.Add(k);
                for(int i=0;i<Count;i++){
                    Creature a=Items[i];
                    bool bird=a.Gait==GaitType.Waddle;
                    string key=bird?"birds":a.Group,zh=bird?"鸟类":a.Zh,en=bird?"Birds":a.En;
#if PAW_PACKS
                    string code,customZh,customEn;
                    if(PawCatalog.TryFamily(First+i,out code,out customZh,out customEn)){
                        key=code;zh=customZh;en=customEn;
                    }
#endif
                    var f=list.Find(delegate(AnimalFamily x){return x.Code==key;});
                    if(f==null){f=new AnimalFamily(key,zh,en,a.Designs);list.Add(f);}
                    f.Presets.Add(First+i);
                }
                // Let new visitors discover flight and the duck first.
                // Existing ids stay immutable, including saved chick and penguin outfits.
                var birds=list.Find(delegate(AnimalFamily f){return f.Code=="birds";});
                if(birds!=null)birds.Presets.Sort(delegate(int l,int r){
                    int x=BirdOrder(Get(l).Kind),y=BirdOrder(Get(r).Kind);
                    return x==y?l.CompareTo(r):x.CompareTo(y);
                });
                families=list.ToArray();
            }
            return families;
        }
    }
    static int BirdOrder(string kind){
        switch(kind){
            case "duck":return 0;
            case "parrot":return 1;
            case "sparrow":return 2;
            case "crow":return 3;
            case "chick":return 4;
            default:return 5;
        }
    }
    static readonly PrintType[] catPrints={
        PrintType.Natural,PrintType.Freckles,PrintType.Splash,PrintType.Socks,PrintType.Domino
    };
    static readonly PrintType[] siamesePrints=new List<PrintType>(catPrints){PrintType.LynxPoint}.ToArray();
    static readonly PrintType[] whitePrints=new List<PrintType>(catPrints){PrintType.WhiteHeart}.ToArray();
    internal static PrintType[] StockPrints(int id){
        if(id==Cat.WhiteCat)return whitePrints;
        return id==Cat.Siamese?siamesePrints:catPrints;
    }
    internal static PrintType[] Patterns(int id){
        if(id>=0 && id<CoatPattern.Targets){
#if PAW_PACKS
            CompanionPack pack;
            if(PawCatalog.Current.Stock.TryGetValue(id,out pack) && pack.Choices!=null)return pack.Choices;
#endif
            return StockPrints(id);
        }
        var a=Get(id);
        return a==null?For(id).Designs:a.Designs;
    }
    internal static string LineKey(int id){
        var a=Get(id);
        return a.Ham!=null?a.Ham.Line:a.Kind;
    }
    internal static AnimalFamily For(int id){
        foreach(var g in Groups)if(g.Presets.Contains(id))return g;
        throw new ArgumentException("Missing animal id "+id);
    }
}

internal sealed partial class Cat
{
    internal static int BaseColour(int id,int k){
        switch(k){
            case 0:return RGB(Furs[id]);
            case 1:return RGB(id==RedPanda?0xfff4da:id==4?0xf3f4f5:0xffedcf);
            case 2:return RGB(Marks[id]);
            case 3:return RGB(Irises[id]);
            case 4:return id==RedPanda?Espresso:RGB(0xfff5e8);
            default:return RGB(id==RedPanda?0xffb864:id==3?0xf48c45:Marks[id]);
        }
    }
    internal PetLook? Preview;
    PetLook look;
    CoatPattern coatPattern;
    int bellyPaint,patternPaint,footPaint,tipPaint,hatPaint,neckPaint,overlayPaint;
    bool originalSkin,tintBlush;
    // Applying a card matching a native marking selects a second cut of
    // that marking. Never mutate the saved print or the catalogue IDs.
    bool echoPrint;
    void StartLook(int id){
        echoPrint=false;
        look=Preview??(Outfits.Fitting??Outfits.Saved)[id];
#if PAW_CARD_LAB
        cardId=id;
        if(look.Myth!=0)CardMyths.RefreshTones(ref look);
        if(look.CardCoat>=101){
            var pattern=(PrintType)(look.CardCoat-100);
            if(Outfits.PrintAllowed(id,pattern)){
                echoPrint=look.Print==pattern;
                look.Print=pattern;look[8]=0;
                if((int)pattern>=CoatPattern.First)look[0]=look[2]=0;
                if(id==0&&pattern==PrintType.Domino)look[8]=unchecked((int)0xff98745e);
                if(id==0&&(pattern==PrintType.Freckles||pattern==PrintType.Splash))
                    look[8]=unchecked((int)0xffffe1af);
            }
            look.CardCoat=0;
        }
        else if(look.CardCoat!=0)CardSkins.Apply(id,ref look);
#endif
        coatPattern=CoatPattern.Resolve(id,look.Print);
        tintBlush=look.IsBlush(id);
        overlayPaint=look.Colour(id,8);
        bellyPaint=look.Colour(id,1);patternPaint=look.Colour(id,2);
        footPaint=look.Colour(id,4);tipPaint=look.Colour(id,5);
        hatPaint=look.Colour(id,6);neckPaint=look.Colour(id,7);
        originalSkin=look.Print==PrintType.Natural&&look[0]==0&&look[1]==0&&look[2]==0&&look[4]==0&&look[5]==0;
        coat=AnimalBook.Rig(id);
    }
}
