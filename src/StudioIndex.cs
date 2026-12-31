#if PAW_CARD_LAB
using System;
using System.Collections.Generic;

// Small, virtualised views over the same catalogue. Matching and counts are
// independent of rendering, which only creates artwork for the visible strip.
internal sealed class StudioIndex
{
    internal const int None=0,Friends=1,Style=2,Album=3;
    internal sealed class Tile
    {
        internal PetCard Card;
        internal string Name;
        internal int Set;
        internal bool Locked,IsPacket,Star,Other;
        internal int Order;
    }
    internal static readonly string[][] Filters={
        new string[0],
        new[]{"全部伙伴","猫咪","狗狗","仓鼠","其他小宠","鸟类","水族","森林山野","草原牧场","爬宠昆虫","史前动物","神兽","经典角色"},
        new[]{"全部装扮","花色","头饰","颈饰","足迹","特效","动作"},
        new[]{"我的卡册","伙伴","花色","穿戴","足迹","特效","动作","神兽","新伙伴","星标"}
    };
    readonly StudioSession session;
    readonly CardBook book;
    Dictionary<string,CardSeries.Entry> catalogue;
    readonly Dictionary<string,string> terms=new Dictionary<string,string>();
    readonly Dictionary<string,PetCard> samples=new Dictionary<string,PetCard>();
    readonly Dictionary<string,PetCard> recent=new Dictionary<string,PetCard>();
    internal readonly List<Tile> Items=new List<Tile>();
    internal int SeenCount;
    internal StudioIndex(StudioSession s){
        session=s;book=s.Album;
    }
    string Terms(CardSeries.Entry e){
        if(e==null)return "";
        string s;
        if(!terms.TryGetValue(e.Plate,out s)){
            s=CardTags.Words(e)+ExtraTerms(e);
            if(e.Kind==RewardKind.Coat){
                switch(e.Style){
                    case 2:s+=" 牛奶曲奇";break;
                    case 3:s+=" 青提奶盖";break;
                    case 5:s+=" 蜜桃花枝";break;
                    case 7:s+=" 枫叶拿铁";break;
                    case 8:s+=" 金尾锦鲤";break;
                    case 9:s+=" 冰湖雪晶";break;
                    case 10:s+=" 熔岩焰影";break;
                    case 11:s+=" 落日彩霞";break;
                    case 14:s+=" 极昼苍穹";break;
                    case 17:s+=" 竹影青团";break;
                    case 19:s+=" 紫藤花语";break;
                    case 20:s+=" 青花瓷";break;
                    case 21:s+=" 红绸祥云";break;
                    case 22:s+=" 蒸汽齿轮";break;
                    case 23:s+=" 碧潭水泡";break;
                    case 24:s+=" 雷雨霓虹";break;
                    case 26:s+=" 琉璃花窗";break;
                    case 6:s+=" 蓝染海浪";break;case 12:s+=" 虹糖雨点";break;
                    case 13:s+=" 月蚀星环";break;case 15:s+=" 西瓜冰沙";break;
                    case 16:s+=" 樱桃野餐 玫瑰奶霜";break;case 18:s+=" 蜂蜜松饼";break;case 25:s+=" 孔雀流彩 翡翠流光";break;
                }
            }
            terms[e.Plate]=s;
        }
        return s;
    }
    internal PetCard Display(CardSeries.Entry e){return Sample(e);}
    PetCard Sample(CardSeries.Entry e){
        PetCard c;if(!samples.TryGetValue(e.Plate,out c))samples[e.Plate]=c=e.Sample();
        return c;
    }
    internal string Name(PetCard c){
        var alias=session.DraftName(c);if(alias!=null)return alias;
        if(c.Number>=0){
            if(c.Nick!=""||c.Trial||c.IsItem)return c.Name;
            if(c.IsFigure){
                var figureName=session.Prefs.Alias(c.Style);
                if(figureName!="")return figureName;
            }
            if(c.Kind==RewardKind.Pet&&c.Style==0&&c.Id>=0){
                string stock=session.Closet.NativeAlias(PetCard.Native(c.Id));
                if(stock.Length>0)return stock;
            }
            return c.Name;
        }
        if(c.IsFigure){
            string a=session.Prefs.Alias(c.Style);return a.Length==0?c.Name:a;
        }
        string n=session.Closet.NativeAlias(c);
        if(n.Length>0)return n;
        switch(c.Id){
          case 18:return "柴犬";case 20:return "白兔";case 34:return "金丝熊";
        }
        return c.Title;
    }
    static int Front(int id){
        switch(id){case 0:return 0;case 18:return 1;case 3:return 2;case 6:return 3;
        case 20:return 4;case 34:return 5;case 80:return 6;case 7:return 7;
        case 8:return 8;case 2:return 9;case 1:return 10;case 9:return 11;}
        return 99;
    }

    // Category is a property of the actual character. A reward may use a
    // completely different animal's rig to render its poses.
    const int Cats=1,Dogs=2,Hamsters=3,Small=4,Birds=5,Sea=6,Wild=7,Fields=8,Terra=9,Ancient=10,Legends=11,Classic=12;
    internal const int All=0,Stars=1,Recent=2,Worn=3;
    internal static readonly string[] Scopes={"全部","星标","最近试过","已穿戴"};
    internal static readonly string[] Costumes={"全部造型","经典卜卜","五球"};
    internal bool Costuming {get{return mode==Style&&session.Active.Who.IsFigure&&!session.ShowingPair;}}
    internal string[] Sections {get{return Costuming?Costumes:Filters[mode];}}
    internal readonly int[] Counts=new int[Filters[Friends].Length],ScopeCounts=new int[Scopes.Length];
    internal int Scope;
    internal int OtherCount;
    readonly Dictionary<string,int> species=new Dictionary<string,int>();
    readonly List<Tile> others=new List<Tile>();
    static int Species(PetCard c){
        if(c.IsFigure)return Classic;
        if(c.Kind==RewardKind.Myth)return Legends;
        int v=c.Style;
        if(c.Kind==RewardKind.Home){
            if(v<=CardHome.Pug||v>=CardHome.Collie&&v<=CardHome.Sheepdog||
                v>=CardHome.Husky&&v<=CardHome.Bichon||v==CardHome.Papillon)return Dogs;
            if(v==CardHome.Sphynx||v==CardHome.Fold||v==CardHome.Persian||v==CardHome.Bengal)return Cats;
            if(v==CardHome.Chinchilla||v==CardHome.Cavy||v==CardHome.Glider||v==CardHome.Jerboa)return Small;
            if(v==CardHome.Pony||v==CardHome.Donkey||v==CardHome.Camel||v==CardHome.Serval||v==CardHome.Anteater)return Fields;
            return Wild;
        }
        if(c.Kind==RewardKind.Tide){
            if(v<=CardTide.Puffin||v>=CardTide.Hummer&&v<=CardTide.Pelican)return Birds;
            if(v>=CardTide.Rex&&v<=CardTide.Ankylo)return Ancient;
            if(v==CardTide.Salamander||v==CardTide.Dragonfly||v==CardTide.HornedFrog||
                v==CardTide.Croc||v==CardTide.Cobra||v==CardTide.Maratus||v==CardTide.Beetle||v==CardTide.Luna)return Terra;
            return Sea;
        }
        if(c.Id<0||c.Id>=Cat.CoatCount)return Wild;
        var code=AnimalBook.For(c.Id).Code;
        const string prefix="pack.grove.";
        if(code.StartsWith(prefix,StringComparison.Ordinal))code=code.Substring(prefix.Length);
        switch(code){
            case "cat":return Cats;
            case "shiba":return Dogs;
            case "hamster":return Hamsters;
            case "mustelid":case "rabbit":case "squirrel":case "hedgehog":return Small;
            case "alpaca":case "sheep":case "cow":case "pig":case "lion":case "giraffe":
            case "elephant":case "kangaroo":return Fields;
            case "birds":case "owl":case "peacock":case "woodpecker":return Birds;
            case "beaver":case "capybara":case "seal":case "shark":case "octopus":case "jellyfish":case "hermit":
            case "platypus":case "otter":case "axolotl":case "turtle":return Sea;
            case "insects":case "frog":case "snake":case "gecko":case "chameleon":
            case "firefly":case "mantis":return Terra;
            case "milkfrog":return Classic;
            default:return Wild;
        }
    }
    static int KindFilter(RewardKind k){
        switch(k){case RewardKind.Coat:return 1;case RewardKind.Head:return 2;
        case RewardKind.Neck:return 3;case RewardKind.Trail:return 4;
        case RewardKind.Aura:return 5;case RewardKind.Trick:return 6;default:return -1;}
    }
    static string ExtraTerms(CardSeries.Entry e){
        if(e.Kind==RewardKind.Head){
            switch(e.Style){
                case 8:return " 皇冠 王冠 小皇冠 头冠 crown";
                case 104:return " 蝴蝶结 发带 丝带 ribbon";
                case 1:return " 橘子 桔子 橙子 orange";
                case 11:return " 草帽 遮阳帽 straw hat";
            }
            return " 头饰 发饰 head hat";
        }
        if(e.Kind==RewardKind.Neck)return " 项圈 颈饰 collar necklace"+(e.Style==101||e.Style==4||e.Style==9?" 围巾 围脖 scarf":"");
        if(e.Kind==RewardKind.Trail)return " 足迹 脚印 爪印"+(e.Style==8?" 火焰 烈火 踩火 火脚印":"");
        if(e.Kind==RewardKind.Aura)return " 光效 发光 互动 特效";
        if(e.Kind==RewardKind.Trick)return " 动作 彩蛋";
        if(e.Kind==RewardKind.Coat)return " 皮肤 花色 毛色";
        if(e.Kind==RewardKind.Figure)return " 经典角色 公仔"+(e.Style<25?" 卜卜 bubu":" 五球 五颗球 五月天 five balls");
        string tags="";
        if(e.Kind==RewardKind.Pet&&e.Id>=0&&e.Id<Cat.CoatCount){
            if(e.Id==0)tags+=" 小黑猫 黑猫咪 黑猫猫";
            if(e.Id==1)tags+=" 小橘猫 大橘 橘子猫";
            if(e.Id==2)tags+=" 小白猫 白猫咪 白猫猫";
            if(e.Id==3)tags+=" 三花猫";
            var a=AnimalBook.Get(e.Id);
            if(a!=null&&a.Ham!=null){
                if(a.Kind=="hamster-robo"||e.Title.StartsWith("罗伯"))tags+=" 罗伯罗夫斯基 老公公 robo";
                if(e.Title.Contains("叙利亚"))tags+=" 熊类 金丝熊 syrian";
                if(e.Title.Contains("加卡利亚"))tags+=" 三线 winter white";
                if(e.Title.Contains("坎贝尔"))tags+=" 一线 campbell";
            }
            if(AnimalBook.For(e.Id).Code=="shiba")tags+=" 柴犬 柴柴 小柴 dog";
        }
        if(e.Title.Contains("雪貂"))tags+=" 貂类 雪貂 ferret";
        if(e.Title.Contains("小熊猫"))tags+=" 红熊猫 red panda";
        if(e.Title.Contains("缅因"))tags+=" 缅因猫 缅因库恩 maine coon";
        if(e.Title.Contains("美短"))tags+=" 美国短毛猫 american shorthair";
        if(e.Title.Contains("英短"))tags+=" 英国短毛猫 british shorthair";
        if(e.Title.Contains("暹罗"))tags+=" 暹罗猫 挖煤 重点色 siamese";
        if(e.Title.Contains("守宫"))tags+=" 壁虎";
        if(e.Title.Contains("奶蛙"))tags+=" 奶蛙 milk frog";
        if(e.Title.Contains("小黄鸭"))tags+=" 鸭子 小鸭 黄鸭 duck";
        if(e.Title.Contains("兔"))tags+=" 兔子";
        if(e.Title.Contains("金毛"))tags+=" 金毛犬";
        if(e.Title.Contains("柯基"))tags+=" 柯基犬 小短腿";
        if(e.Title.Contains("小企鹅"))tags+=" 企鹅 penguin";
        if(Rewards.NewFriend(e.Kind))tags+=" 新伙伴";
        return tags;
    }
    static readonly char[] wordBreaks={' ','\t','\n','\r','　','·','-','_','，',',','/','、'};
    int mode,group;
    string term;
    string[] tokens;
    bool Matches(PetCard c,string name,int sec){
        if(tokens.Length==0)return true;
        // The normal home page and unfiltered views never need a search
        // index. Allocate once on the first query, sized for this catalogue.
        if(catalogue==null){
            catalogue=new Dictionary<string,CardSeries.Entry>(book.Entries.Count);
            foreach(var entry in book.Entries)catalogue[entry.Plate]=entry;
        }
        CardSeries.Entry e;catalogue.TryGetValue(c.Plate,out e);
        var text=name+" "+c.Title+" "+c.Nick+" "+Terms(e);
        if(c.Kind==RewardKind.Pet&&c.Id==0)text+=" 小黑";
        if(sec>0&&(mode==Style||sec!=Terra))text+=" "+Sections[sec];
        foreach(var word in tokens){
            if(mode==Friends&&(word=="猫"||word=="猫咪"||word=="小猫"||word=="猫猫")){
                if(sec!=Cats)return false;
            }else if(mode==Friends&&(word=="狗"||word=="狗狗"||word=="小狗")){
                if(sec!=Dogs)return false;
            }else if(text.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0)return false;
        }
        return true;
    }
    internal static string[] SearchTerms(string text){
        return (text??"").Trim().Split(wordBreaks,StringSplitOptions.RemoveEmptyEntries);
    }
    internal bool InGuide(CardSeries.Entry e,string[] words){
        if(words.Length==0)return true;
        var source=Terms(e);
        foreach(var word in words){
            if(word=="猫"||word=="猫咪"||word=="小猫"||word=="猫猫"){
                if(Rewards.Item(e.Kind)||Species(Sample(e))!=Cats)return false;
            }else if(word=="狗"||word=="狗狗"||word=="小狗"){
                if(Rewards.Item(e.Kind)||Species(Sample(e))!=Dogs)return false;
            }else if(source.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0)return false;
        }
        return true;
    }
    int SectionOf(PetCard c){
        if(mode==Style)return c.IsFigure?c.Style<25?1:2:KindFilter(c.Kind);
        int k;
        if(!species.TryGetValue(c.Plate,out k))species[c.Plate]=k=Species(c);
        return k;
    }
    static string ItemKey(PetCard c){
        // A trial and the piece it becomes share their position in history.
        return c.IsItem||c.IsFigure||c.Number==0||c.Kind!=RewardKind.Pet||c.Style!=0?c.Plate:
            c.Number>0?c.Plate+"#"+c.Number:c.Plate;
    }
    internal void Visited(PetCard c){
        if(c!=null)session.Prefs.Remember(ItemKey(c));
    }
    string PinKey(PetCard c){
        // A pin from the old stock catalog follows one real copy once
        // a player obtains it. An old pin alone never grants ownership.
        PetCard latest;
        if(c.Kind==RewardKind.Pet&&c.Style==0&&c.Number>0&&session.Prefs.Favorite(c.Plate)&&
           recent.TryGetValue(c.Plate,out latest)&&latest==c)return c.Plate;
        return ItemKey(c);
    }
    internal bool Starred(PetCard c){
        return c.Pinned||session.Prefs.Favorite(PinKey(c));
    }
    internal void ToggleStar(PetCard c){
        if(c==null)return;
        string key=PinKey(c);
        if(session.Prefs.Favorite(key)){
            // A saved trial may since have been collected and pinned from
            // the album. One toggle removes both marks.
            session.Prefs.Favorite(key,false);
            if(c.Number>0&&c.Pinned)book.Edit(c,false,c.Nick);
        }
        else if(c.Number>0)book.Edit(c,!c.Pinned,c.Nick);
        else session.Prefs.Favorite(key,true);
    }
    void Add(PetCard c,int set,bool locked){
        if(c==null)return;
        if(mode==Album){
            if(group>0&&group<9&&Rewards.Category(c.Kind)!=group)return;
            string label=Name(c);
            if(Matches(c,label,0))Items.Add(new Tile{Card=c,Name=label,Set=set,Locked=locked});
            return;
        }
        // Only a revealed, owned card may enter either picker, even by
        // search, a saved outfit, an old pin or a restored history entry.
        if(locked||c.Number<=0||!book.Known.Contains(c.Plate)||!session.Earned(c))return;
        bool switchPet=false;
        if(mode==Style&&!Costuming){
            if(session.ShowingPair||!c.IsItem)return;
            if(!session.Supports(session.Active,c)){
                if(tokens.Length==0&&Scope!=Stars&&Scope!=Recent)return;
                switchPet=true;
            }
        }
        int sec=SectionOf(c);
        string name=Name(c);
        if(!Matches(c,name,sec))return;
        int place=session.Prefs.History(ItemKey(c));
        bool wearing=!session.ShowingPair&&session.Wearing(c),star=Starred(c);
        if(group==0||sec==group){
            ScopeCounts[All]++;
            if(star)ScopeCounts[Stars]++;
            if(place>=0)ScopeCounts[Recent]++;
            if(wearing)ScopeCounts[Worn]++;
        }
        if(Scope==Stars&&!star||
            Scope==Recent&&place<0||Scope==Worn&&!wearing)return;
        Counts[0]++;Counts[sec]++;
        if(group!=0&&sec!=group)return;
        var tile=new Tile{Card=c,Name=name,Set=set,Locked=locked,Other=switchPet,Star=star,Order=place};
        if(switchPet)others.Add(tile);
        else Items.Add(tile);
    }
    void BringNamesForward(List<Tile> list){
        // Prefer names over a broad tag match, keeping the order of ties
        // stable so repeated try-ons do not move the user's target.
        int next=0;
        for(int i=0;i<list.Count;i++){
            var tile=list[i];
            if(!string.Equals(tile.Name,term,StringComparison.OrdinalIgnoreCase)&&
                !string.Equals(tile.Card.Title,term,StringComparison.OrdinalIgnoreCase))continue;
            if(i!=next){list.RemoveAt(i);list.Insert(next,tile);}
            next++;
        }
    }
    internal void Browse(int drawer,int category,string search,int packet,bool held,bool figures,int scope=All){
        mode=drawer;group=category;term=(search??"").Trim();
        Scope=scope;tokens=SearchTerms(term);
        others.Clear();OtherCount=0;Array.Clear(Counts,0,Counts.Length);Array.Clear(ScopeCounts,0,ScopeCounts.Length);
        Items.Clear();recent.Clear();SeenCount=0;
        if(drawer==None)return;
        for(int i=book.Cards.Count-1;i>=0;i--){
            var c=book.Cards[i];if(!book.Visible(i)||recent.ContainsKey(c.Plate))continue;
            recent[c.Plate]=c;
        }
        if(Costuming){
            if(figures)foreach(var e in book.Sets[3].Pool){
                PetCard c;
                if(e.Kind==RewardKind.Figure&&recent.TryGetValue(e.Plate,out c))Add(c,c.Series,false);
            }
        }else if(mode==Friends){
            var choices=new List<PetCard>();
            for(int k=book.Cards.Count-1;k>=0;k--){
                var c=book.Cards[k];
                if(!book.Visible(k)||c.Id<0||c.IsItem||c.IsFigure&&!figures)continue;
                if(recent[c.Plate]==c||!c.IsFigure&&(c.Nick.Length>0||c.Pinned||
                    session.Active.Who.Number==c.Number||Scope==Recent&&session.Prefs.History(ItemKey(c))>=0))
                    choices.Add(c);
            }
            choices.Sort(delegate(PetCard a,PetCard b){
                int fa=a.Kind==RewardKind.Pet?Front(a.Id):100,fb=b.Kind==RewardKind.Pet?Front(b.Id):100;
                return fa!=fb?fa-fb:b.Number.CompareTo(a.Number);
            });
            foreach(var c in choices)Add(c,c.Series,false);
            if(group>0&&Scope!=Recent){
                // Keep each animal's prints together within its family. Use
                // the actual reward key for guest species that share a rig.
                var byAnimal=new Dictionary<string,List<Tile>>();
                var order=new List<List<Tile>>();
                foreach(var tile in Items){
                    var c=tile.Card;
                    string id=c.Kind==RewardKind.Pet?c.Key:c.Plate;
                    List<Tile> line;
                    if(!byAnimal.TryGetValue(id,out line)){
                        byAnimal[id]=line=new List<Tile>();order.Add(line);
                    }
                    line.Add(tile);
                }
                Items.Clear();foreach(var line in order)Items.AddRange(line);
            }
        }else if(mode==Style){
            var added=new HashSet<string>();
            {
                // Lead with the saved outfit, then the partner's original
                // pieces. Never reshuffle the row when the user tries a hat.
                var who=session.Active.Who;
                PetLook original;
                if(who.IsMount&&who.Resolve(out original)){
                    var saved=session.Closet.Outfit(who);
                    foreach(var outfit in new[]{saved,original}){
                        foreach(var k in Rewards.Slots){
                            int n=Rewards.Wearing(outfit,k);
                            var e=n==0?null:book.Extra(k,n);
                            if(e==null||!added.Add(e.Plate))continue;
                            PetCard known;
                            if(recent.TryGetValue(e.Plate,out known))Add(known,known.Series,false);
                        }
                    }
                }
                for(int i=book.Cards.Count-1;i>=0;i--){
                    var c=book.Cards[i];if(!c.IsItem||!book.Visible(i)||!added.Add(c.Plate))continue;
                    Add(c,c.Series,false);
                }
            }
        }else if(mode==Album){
            if(group==0&&term.Length==0)Items.Add(new Tile{IsPacket=true,Set=packet,
                Name=book.Pending&&!book.Complete?"继续开包":book.Schedule!=null?book.Banked>0?"待拆 "+book.Banked+" 包":"领取进度":held?"待拆卡包":"拆一包"});
            {
                var added=new HashSet<string>();
                for(int i=book.Cards.Count-1;i>=0;i--){
                    var c=book.Cards[i];if(!book.Visible(i)||group==9&&!c.Pinned||!added.Add(c.Plate))continue;
                    Add(c,c.Series,false);
                }
            }
        }
        if(tokens.Length>0&&mode!=Album&&Scope!=Recent){
            BringNamesForward(Items);BringNamesForward(others);
        }
        OtherCount=others.Count;
        if(OtherCount>0)Items.AddRange(others);
        if(mode!=Album&&Scope==Recent)
            Items.Sort(delegate(Tile a,Tile b){return a.Order.CompareTo(b.Order);});
        SeenCount=Items.Count-(Items.Count>0&&Items[0].IsPacket?1:0);
    }
}
#endif
