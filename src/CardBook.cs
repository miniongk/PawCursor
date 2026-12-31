#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// The collection stores a resolved outfit and stable pack key, never an index
// into today's installed packs. A temporarily missing model is still a card.
internal sealed class CardBook
{
    const int Full=31;
    readonly string path;
    internal string Folder {get{return Path.GetDirectoryName(path);}}
    readonly Random dice;
    // Only Studio reuses this read-only recipe index. Other callers get
    // independent pools, including balance checks which modify the catalogue.
    // There are no owned cards, saved settings or preview bitmaps in this index.
    internal sealed class Recipes
    {
        internal readonly CardSeries[] Sets=CardSeries.Catalog();
        internal readonly List<CardSeries.Entry> Extras=CardSeries.Extras();
        internal readonly List<CardSeries.Entry> Entries;
        internal Recipes(){
            int count=Extras.Count;
            foreach(var set in Sets)count+=set.Pool.Count;
            Entries=new List<CardSeries.Entry>(count);
            foreach(var set in Sets)Entries.AddRange(set.Pool);
            Entries.AddRange(Extras);
        }
    }
    internal readonly CardSeries[] Sets;
    internal readonly List<CardSeries.Entry> Extras,Entries;
    internal bool WelcomeDone;
    string desired;
    internal CardSeries.Entry Wish {get{return string.IsNullOrEmpty(desired)||Known.Contains(desired)?null:Entries.Find(e=>e.Plate==desired);}}
    internal string Granted {get;private set;}
    internal void Want(string plate){
        if(plate!=null&&(Known.Contains(plate)||!Entries.Exists(e=>e.Plate==plate)))return;
        string before=desired;
        desired=plate;
        try{Save();}catch{desired=before;throw;}
    }
    internal readonly List<PetCard> Cards=new List<PetCard>();
    internal readonly HashSet<string> Known=new HashSet<string>();
    internal readonly CompanionPacks Schedule;
    internal int CompletedPacks {get{return Cards.Count/5-(Pending&&!Complete?1:0);}}
    internal int Banked {get{return Schedule==null?0:Schedule.Balance(Cards.Count/5);}}
    internal bool CanTear {get{return Schedule==null||Banked>0;}}
    internal bool CanContinue {get{return Pending&&!Complete||CanTear;}}
    // Reuse the compact snapshot between redraws. The album changes only
    // on acquire/reveal; a wish does not change the set of missing IDs.
    CardPace pace;
    int paceKnown=-1,paceMask,paceCount,paceEntries;
    internal CardPace Pace {
        get{
            if(pace==null||paceKnown!=Known.Count||paceMask!=Mask||paceCount!=Cards.Count||paceEntries!=Entries.Count){
                pace=new CardPace(this);paceKnown=Known.Count;paceMask=Mask;paceCount=Cards.Count;paceEntries=Entries.Count;
            }
            return pace;
        }
    }
    internal int Mask=-1;
    internal bool Silent;
    internal bool Pending {get{return Mask>=0;}}
    internal bool Complete {get{return Mask==Full;}}
    internal int Seen {get{return Cards.Count-(Pending?5-Shown:0);}}
    internal int Shown {get{int n=0;for(int i=0;i<5;i++)if(IsOpen(i))n++;return n;}}
    internal bool IsOpen(int i){return (Mask & (1<<i))!=0;}
    internal PetCard Current(int i){return Cards[Cards.Count-5+i];}
    internal int Total {get{return Entries.Count;}}
    internal int Progress(int k){
        int count=0;foreach(var entry in k<0?Extras:Sets[k].Pool)if(Known.Contains(entry.Plate))count++;return count;
    }
    internal readonly bool Recovered;
    internal CardBook(string folder,Random random):this(folder,random,null){}
    internal CardBook(string folder,Random random,CompanionPacks schedule,bool recover=true,Recipes recipes=null){
        Schedule=schedule;
        if(recipes==null)recipes=new Recipes();
        Sets=recipes.Sets;Extras=recipes.Extras;Entries=recipes.Entries;
        path=Path.Combine(folder,"album.v2");
        dice=random;
        string source=File.Exists(path)||File.Exists(path+".bak")?path:Path.Combine(folder,"album.v1");
        if(!File.Exists(source)&&!File.Exists(source+".bak"))return;
        try{
            if(!File.Exists(source))throw new InvalidDataException();
            Read(source);
        }catch(InvalidDataException){
            if(!recover||!File.Exists(source+".bak"))throw;
            Cards.Clear();Known.Clear();
            Read(source+".bak");
            if(File.Exists(source))File.Copy(source,source+".broken-"+DateTime.UtcNow.Ticks);
            Recovered=true;
        }
        // v1 remains readable by the previous lab. Only v2 is ever written here.
        if(recover&&(source!=path||Recovered))Save(false);
    }
    static int Opaque(int v){return v|unchecked((int)0xff000000);}
    internal static PetLook Snow(int seed){
        var v=PetLook.Original(Cat.Cameo);
        v.Frost=true;v.Print=PrintType.Natural;
        v[0]=Opaque(0xf8fbff);v[2]=Opaque(0xbdd4eb);v[3]=Opaque(0x39b9f0);
        return v;
    }
    internal CardSeries.Entry Extra(RewardKind kind,int style){
        return Extras.Find(e=>e.Kind==kind&&e.Style==style);
    }
    internal PetCard Owned(string plate){
        if(!Known.Contains(plate))return null;
        for(int i=Cards.Count-1;i>=0;i--)if(Visible(i)&&Cards[i].Plate==plate)return Cards[i];
        return null;
    }
    internal bool Unlocked(RewardKind kind,int style){
        return style==0 || Known.Contains(Rewards.Key(kind)+"/"+style);
    }
    CardSeries.Entry Pick(List<CardSeries.Entry> pool,IList<CardSeries.Entry> drawn,bool fresh){
        var eligible=pool.FindAll(e=>!drawn.Contains(e));
        if(fresh){
            var unseen=eligible.FindAll(e=>!Known.Contains(e.Plate));
            if(unseen.Count!=0)eligible=unseen;
        }
        if(eligible.Count==0)throw new InvalidOperationException("卡包里没有可分配的内容。");
        return eligible[dice.Next(eligible.Count)];
    }
    // PC02 already records acquisition order. Reconstruct protection from
    // completed packs so switching themes, restarting and previewing the guide
    // cannot reset it. Never inspect a partly revealed fan.
    internal const int FreshInterval=3;
    internal const int CollectorGrade=5;
    internal int DrySharedPacks {
        get{
            if(!WelcomeDone)return 0;
            int end=Cards.Count-(Pending&&!Complete?5:0),dry=0;
            for(;end>=5&&dry<FreshInterval-1;end-=5){
                for(int j=end-5;j<end;j++)if(Cards[j].Global&&Cards[j].First)return dry;
                dry++;
            }
            return dry;
        }
    }
    // Suggest a theme only when the previous one has no unseen designs.
    // A held pack and a player's explicit choice always take precedence.
    internal int SuggestTheme(int current){
        if(Pending&&!Complete)return Current(0).Series;
        var wish=Wish;
        if(wish!=null&&!wish.Global&&Pace.Selectable(wish.Series))return wish.Series;
        if(!Pace.Selectable(current))return Pace.Resolve(current);
        if(!WelcomeDone||Progress(current)<Sets[current].Pool.Count)return current;
        int best=current,left=0;
        for(int i=0;i<Sets.Length;i++){
            int missing=Sets[i].Pool.Count-Progress(i);
            if(missing>left&&Pace.Selectable(i)){best=i;left=missing;}
        }
        return best;
    }
    internal bool FreshSlot {
        get{return Pace.GeneralSlots>0;}
    }
    internal int RemainingShared {get{return Extras.Count-Progress(-1);}}
    // The grade belongs to the design. Two ordinary draws and one
    // rare-or-better draw use these weights in both the book and the guide.
    static readonly int[][] slotWeights={new[]{46,28,14,8,3,1},new[]{0,44,28,17,8,3}};
    internal static int Weight(int tier,bool guaranteed){return slotWeights[guaranteed?1:0][tier];}
    internal CardSeries.Entry[] Welcome(int k){
        return new[]{Sets[k].Cover(k),Extra(RewardKind.Head,1),Extra(RewardKind.Trail,8),
            Extra(RewardKind.Coat,1),Extra(RewardKind.Myth,1)};
    }
    int Roll(bool guaranteed){
        int[] weights=slotWeights[guaranteed?1:0];
        int n=dice.Next(100);
        for(int i=0;i<weights.Length;i++){n-=weights[i];if(n<0)return i;}
        throw new InvalidOperationException("通用卡品质概率不完整。");
    }
    // All choices are without replacement within a pack. The first themed
    // draw and collector-grade draws prefer missing designs. A wish changes
    // the design within its own eligible group, never the grade distribution.
    internal List<CardSeries.Entry> Regular(int k){
        var plan=Pace;
        k=plan.Resolve(k);
        var pool=Sets[k].Pool;
        var picked=new List<CardSeries.Entry>(5);
        var want=Wish;
        bool wishHere=want!=null&&!want.Global&&pool.Contains(want);
        if(plan.NeedsTheme(k)){
            var first=pool.FindAll(e=>CardVolumes.Original(e.Plate)&&!Known.Contains(e.Plate));
            picked.Add(wishHere&&first.Contains(want)?want:Pick(first,picked,false));
            picked.Add(wishHere&&!picked.Contains(want)?want:Pick(pool,picked,false));
        }else{
            picked.Add(wishHere?want:Pick(pool,picked,true));
            picked.Add(Pick(pool,picked,false));
        }
        // Reserve one or two shared slots before the normal draws. Within
        // each grade the wish has priority if it belongs to the eligible pool.
        if(plan.GeneralSlots>0){
            var fresh=Extras.FindAll(e=>!Known.Contains(e.Plate)&&(plan.BaseSlots==0||CardVolumes.Original(e.Plate)));
            for(int i=0;i<plan.GeneralSlots;i++){
                var candidate=Pick(fresh,picked,false);
                picked.Add(want!=null&&want.Edition==candidate.Edition&&fresh.Contains(want)&&!picked.Contains(want)?want:candidate);
            }
        }
        for(int i=plan.GeneralSlots;i<3;i++){
            int grade=Roll(i==2);
            var tier=Extras.FindAll(e=>e.Edition==grade&&!picked.Contains(e));
            if(tier.Count==0)tier=Extras.FindAll(e=>e.Edition>=1&&!picked.Contains(e));
            picked.Add(want!=null&&tier.Contains(want)?want:Pick(tier,picked,grade==CollectorGrade));
        }
        Shuffle(picked);
        return picked;
    }
    void Shuffle(List<CardSeries.Entry> picked){
        for(int i=picked.Count-1;i>0;i--){
            int j=dice.Next(i+1);var swap=picked[j];picked[j]=picked[i];picked[i]=swap;
        }
    }
    internal bool Tear(int k){
        if(Pending||k<0||k>=Sets.Length||!CanTear)return false;
        k=Pace.Resolve(k);
        bool welcome=!WelcomeDone;
        if(Sets[k].Pool.Count<(welcome?1:2))return false;
        var picked=welcome?new List<CardSeries.Entry>(Welcome(k)):Regular(k);
        // The scheduled Studio deals even the fixed welcome in a new
        // order. Persist positions before showing the backs, including on retry.
        if(welcome&&Schedule!=null)Shuffle(picked);
        var batch=new List<PetCard>();
        foreach(var e in picked){
            var c=e.Make(dice.Next(1,int.MaxValue),Cards.Count+batch.Count+1,k);
            c.First=!Known.Contains(c.Plate);batch.Add(c);
        }
        Cards.AddRange(batch);Mask=0;WelcomeDone=true;
        try{Save();}catch{WelcomeDone=!welcome;Mask=-1;Cards.RemoveRange(Cards.Count-5,5);throw;}
        if(Schedule!=null)Schedule.AcknowledgeOffer();
        return true;
    }
    // Bulk filing for non-interactive verification and import.
    // A locked file leaves the already minted batch pending for a retry.
    internal void FileFan(){
        if(!Pending)return;
        int previous=Mask;string wanted=desired;
        for(int i=0;i<5;i++)if(Current(i).Plate==desired)desired=null;
        Mask=-1;
        try{Save();}catch{Mask=previous;desired=wanted;throw;}
        for(int i=0;i<5;i++)Known.Add(Current(i).Plate);
        Granted=null;
    }
    internal bool Flip(int i,bool fileLast=false){
        if(!Pending || i<0 || i>=5 || IsOpen(i))return false;
        int old=Mask;Mask|=1<<i;
        if(fileLast&&Complete)Mask=-1;
        var prior=desired;
        if(Current(i).Plate==prior)desired=null;
        try{Save();}catch{Mask=old;desired=prior;throw;}
        PublishFlip(i,prior);
        return true;
    }
    void PublishFlip(int i,string prior){
        if(desired!=prior)Granted=prior;
        Known.Add(Current(i).Plate);
        if(!Pending)Granted=null;
    }
    internal void Collect(){
        if(!Complete)return;
        Mask=-1;
        try{Save();}catch{Mask=Full;throw;}
        Granted=null;
    }
    internal void Edit(PetCard item,bool favorite,string nickname){
        string name=nickname.Trim();
        if(name.Length>12)throw new ArgumentException("名字最多 12 个字");
        if(item.Number<1||item.Number>Cards.Count||Cards[item.Number-1]!=item)throw new ArgumentException("请先收下这张卡片");
        bool oldPin=item.Pinned;string oldName=item.Nick;
        if(oldPin==favorite&&oldName==name)return;
        item.Pinned=favorite;item.Nick=name;
        if(rows.Count>=item.Number)rows[item.Number-1]=null;
        try{Save();}catch{item.Pinned=oldPin;item.Nick=oldName;rows.Clear();throw;}
    }
    internal void Sound(){
        Silent=!Silent;
        try{Save();}catch{Silent=!Silent;throw;}
    }
    internal bool Visible(int index){return !Pending||index<Cards.Count-5||IsOpen(index-Cards.Count+5);}
    static string Enc(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));}
    static string Dec(string value){return Encoding.UTF8.GetString(Convert.FromBase64String(value));}
    // Only a rename or a pin changes a historical record. Cache the encoded
    // lines so turning a card does not re-encode every collected companion.
    readonly List<string> rows=new List<string>();
    static string EncodeCard(PetCard c){
        return string.Join("|",c.Series,c.Seed,Rewards.StorageRank(c.Kind,c.Style),c.Style,c.Pinned?1:0,
            c.Found.ToString("yyyyMMdd",CultureInfo.InvariantCulture),Enc(c.Key),Enc(c.Title),Enc(c.Outfit),
            Enc(c.Nick),(int)c.Kind,c.Legacy);
    }
    string Header(int mask,string wanted){
        return "PC02|"+mask.ToString(CultureInfo.InvariantCulture)+"|"+(Silent?1:0)+"|"+Cards.Count+"|"+(WelcomeDone?1:0)+
            (string.IsNullOrEmpty(wanted)?"":"|"+Enc(wanted));
    }
    void CacheRows(){
        for(int i=0;i<Cards.Count;i++){
            if(rows.Count==i)rows.Add(EncodeCard(Cards[i]));
            else if(rows[i]==null)rows[i]=EncodeCard(Cards[i]);
        }
    }
    static void WriteSnapshot(string temp,string header,IList<string> snapshot){
        using(var s=new StreamWriter(temp,false,new UTF8Encoding(false),16384)){
            s.WriteLine(header);
            for(int i=0;i<snapshot.Count;i++)s.WriteLine(snapshot[i]);
        }
    }
    int revision;
    void Save(bool backup=true){
        string dir=Path.GetDirectoryName(path);
        Directory.CreateDirectory(dir);
        string temp=Path.Combine(dir,Path.GetRandomFileName());
        try{
            CacheRows();
            WriteSnapshot(temp,Header(Mask,desired),rows);
            if(File.Exists(path))ReplaceAlbum(temp,backup?path+".bak":null);
            else File.Move(temp,path);
            revision++;
        }catch{rows.Clear();throw;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static bool Busy(IOException ex){
        int code=ex.HResult&65535;
        return code==32||code==33||code==1175;
    }
    void ReplaceAlbum(string temp,string backup){
        // A scanner or indexer can briefly lock either file between two
        // flips. Never delete the user's collection to work around a lock.
        // Retry only while the original and the staged file are both intact.
        for(int n=0;;n++){
            try{File.Replace(temp,path,backup);return;}
            catch(IOException ex){
                if(n>=5||!Busy(ex)||!File.Exists(path)||!File.Exists(temp))throw;
                System.Threading.Thread.Sleep(4<<n);
            }
        }
    }
#if !PAW_PORTABLE
    // Prewrite while the back is visible. Only immutable strings cross threads.
    // The UI owns the atomic rename so abandoning a turn never races a late
    // write to the live album, even if Studio is immediately opened again.
    internal sealed class FlipWrite
    {
        readonly CardBook book;
        readonly int revision,slot,mask;
        readonly string wanted,temp;
        readonly System.Threading.Tasks.Task written;
        bool closed;
        int retries;
        double retryAt;
        internal FlipWrite(CardBook book,int index){
            if(!book.Pending||index<0||index>=5||book.IsOpen(index))throw new IOException("Invalid turn");
            this.book=book;
            slot=index;revision=book.revision;
            int next=book.Mask|(1<<index);
            mask=next==Full?-1:next;
            wanted=book.Current(index).Plate==book.desired?null:book.desired;
            string header=book.Header(mask,wanted);
            book.CacheRows();
            string[] snapshot=book.rows.ToArray();
            string file=Path.Combine(book.Folder,Path.GetRandomFileName());
            temp=file;
            written=System.Threading.Tasks.Task.Run(()=>WriteSnapshot(file,header,snapshot));
        }
        internal void Cancel(){
            if(closed)return;
            closed=true;
            written.ContinueWith(t=>{
                if(t.IsFaulted)GC.KeepAlive(t.Exception);
                try{File.Delete(temp);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            },System.Threading.Tasks.TaskScheduler.Default);
        }
        internal bool Commit(double now){
            if(closed||revision!=book.revision)throw new IOException("Stale turn");
            if(!written.IsCompleted||now<retryAt)return false;
            written.GetAwaiter().GetResult();
            try{File.Replace(temp,book.path,book.path+".bak");}
            catch(IOException ex){
                if(retries>=5||!Busy(ex))throw;
                // Never sleep on the animation thread. The next frame retries.
                retryAt=now+.004*(1<<retries++);
                return false;
            }
            closed=true;
            book.revision++;
            string prior=book.desired;
            book.desired=wanted;book.Mask=mask;
            book.PublishFlip(slot,prior);
            return true;
        }
    }
#endif
    static int Number(string text,int min,int max){
        int v;
        if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out v)){
            // Older albums wrote the idle mask with the Windows negative sign.
            // Accept that exact sentinel only; the other fields stay invariant.
            if(min==-1&&(text=="\u22121"||text==(-1).ToString(CultureInfo.CurrentCulture)))return -1;
            throw new FormatException();
        }
        if(v<min||v>max)throw new FormatException();
        return v;
    }
    void Read(string file){
        var lines=File.ReadAllLines(file);
        try{
            if(lines.Length==0)throw new FormatException();
            var head=lines[0].Split('|');
            bool legacy=head.Length==4&&head[0]=="PC01";
            if(!legacy&&((head.Length!=5&&head.Length!=6)||head[0]!="PC02"))throw new FormatException();
            desired=head.Length==6?Dec(head[5]):null;
            WelcomeDone=!legacy&&Number(head[4],0,1)==1;
            Mask=Number(head[1],-1,Full);Silent=Number(head[2],0,1)==1;
            int n=Number(head[3],0,int.MaxValue);
            if(n!=lines.Length-1||n%5!=0||Pending&&n==0)throw new FormatException();
            for(int i=0;i<n;i++){
                var p=lines[i+1].Split('|');
                if(p.Length!=(legacy?10:12))throw new FormatException();
                var c=new PetCard{Number=i+1,Series=Number(p[0],0,Sets.Length-1),Seed=Number(p[1],1,int.MaxValue),
                    Kind=legacy?RewardKind.Pet:(RewardKind)Number(p[10],0,(int)RewardKind.Tide),
                    Legacy=legacy?Number(p[2],0,2):Number(p[11],0,2),Edition=legacy?0:Number(p[2],0,5),
                    Style=Number(p[3],0,255),Pinned=Number(p[4],0,1)==1,
                    Found=DateTime.ParseExact(p[5],"yyyyMMdd",CultureInfo.InvariantCulture),Key=Dec(p[6]),
                    Title=Dec(p[7]),Outfit=Dec(p[8]),Nick=Dec(p[9])};
                if(c.Nick.Length>12 || c.Title.Length==0 || c.Key.Length==0 || c.Outfit.Length==0)throw new FormatException();
                if(!Rewards.Valid(c.Kind,c.Style)||c.Kind!=RewardKind.Pet&&c.Key!=Rewards.Key(c.Kind)||
                    c.Edition!=Rewards.StorageRank(c.Kind,c.Style))throw new FormatException();
                c.Edition=Rewards.Rank(c.Kind,c.Style);
                // Named prints keep their plate and nickname across catalogue revisions.
                if(c.Kind==RewardKind.Coat&&CardSkins.Refined(c.Style))c.Title=Rewards.Label(c.Kind,c.Style);
                // Album entries are immutable base cards. Player-selected items
                // live in CardCloset, so only strip old baked-in preset slots here.
                if(c.Kind==RewardKind.Pet){
                    int id=c.Id;PetLook v;
                    if(PetLook.ImplicitGear(id)&&PetLook.Read(id,c.Outfit,out v)){
                        var preset=PetLook.Preset(id);
                        if(v.Hat==preset.Hat&&v.Collar==preset.Collar&&(v.Hat!=HatType.None||v.Collar!=CollarType.None)){
                            v.Hat=HatType.None;v.Collar=CollarType.None;c.Outfit=v.Pack();
                        }
                    }
                }
                Cards.Add(c);
                c.First=!Known.Contains(c.Plate);
                if(!Pending||i<n-5||IsOpen(i-n+5))Known.Add(c.Plate);
            }
        }catch(FormatException){throw new InvalidDataException("卡册数据不完整。已保留原文件，请检查 "+file);}
    }
}
#endif
