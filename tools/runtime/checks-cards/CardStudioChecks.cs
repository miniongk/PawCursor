#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using Pocket;

internal static class CardStudioChecks
{
    internal static void Check(bool ok,string what){
        if(!ok)throw new InvalidOperationException(what);
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length==0)throw new ArgumentException("Output directory required");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            MediaStore.VerifyAll();
            string root=AppDomain.CurrentDomain.BaseDirectory;
            PawCatalog.Publish(new CompanionLibrary(Path.Combine(root,"Companions")).Scan());
            string dest=Path.GetFullPath(args[0]);
            string local=Path.Combine(dest,"isolated-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(local);
            string prefsDir=Path.Combine(local,"test-preferences");
            var v1=new StudioPreferences(prefsDir);
            v1.Rename(0,"丸子");v1.Hold(2);
            StudioPreferences v2;bool locked=false;
            using(File.Open(Path.Combine(prefsDir,"studio.v1"),FileMode.Open,FileAccess.Read,FileShare.None)){
                v2=new StudioPreferences(prefsDir);
                try{v2.Resize(98);}catch(IOException){locked=true;}
                Check(locked&&v2.Unread,"locked preferences cannot be overwritten");
            }
            v2.Resize(99);
            var v3=new StudioPreferences(prefsDir);
            Check(v3.Alias(0)=="丸子"&&v3.Zoom==99&&v3.Held==2,"preserved held pack and alias on retry");
            if(args.Length>1&&Directory.Exists(args[1])){
                string copy=Path.Combine(local,"upgrade");Directory.CreateDirectory(copy);
                foreach(string name in new[]{"partners.txt","settings.txt","outfits-v1.txt","album.v2","album.v2.bak","closet.v2","studio.v1"}){
                    var file=Path.Combine(args[1],name);
                    if(File.Exists(file))File.Copy(file,Path.Combine(copy,name));
                }
                var roster=new Roster();
                Check(roster.Parse(File.ReadAllText(Path.Combine(copy,"partners.txt"))),"roster parse");
                var start=File.ReadAllText(Path.Combine(copy,"album.v2"));
                var book=new CardBook(copy,new Random(619));
                Outfits.Load(copy);CardCloset.Live=new CardCloset(copy);
                CardCloset.Live.Reconcile(book);
                using(var room=new CardRoom(book,false,0,roster.Slots[0].Id,CardCloset.Live)){
                    room.JoinHome(null,roster.Current,true,null);
                    room.HomePreview(dest,true);
                }
                using(var host=new DesktopCat(copy))host.SavedPreferencesTest(dest);
                Check(start==File.ReadAllText(Path.Combine(copy,"album.v2")),"browsing altered saved cards");
            }
            DesktopCat.TestDisplayProfile(Path.Combine(local,"display"));
            CardRoom.TestDisclosures(local);
            string partial=Path.Combine(local,"owned");Directory.CreateDirectory(partial);
            Outfits.Load(partial);CardCloset.Live=new CardCloset(partial);
            using(var room=new CardRoom(new CardBook(partial,new Random(225)),false,0,0,CardCloset.Live)){
                room.JoinHome(null,Partner.New(Partner.Cat,0),true,null);room.TestOwnedOnly(dest);
            }
            string discovery=Path.Combine(local,"find");Directory.CreateDirectory(discovery);
            Outfits.Load(discovery);CardCloset.Live=new CardCloset(discovery);
            using(var room=new CardRoom(new CardBook(discovery,new Random(46)),false,0,0,CardCloset.Live)){
                room.JoinHome(null,Partner.New(Partner.Cat,0),true,null);
                room.CheckBrowser(dest);
            }
            Outfits.Load(local);CardCloset.Live=new CardCloset(local);
            var store=new CardBook(local,new Random(444));
            using(var room=new CardRoom(store,false,0,0,CardCloset.Live)){
                room.JoinHome(null,Partner.New(Partner.Cat,0),true,null);
                room.HomePreview(dest,false);
                room.TestStudioJourney(dest);room.ResumeCheck();
                if(Array.IndexOf(args,"--survey")>=0){
                    room.StageChecks(dest,true);room.StageChecks(dest,true,true);
                }
                if(Array.IndexOf(args,"--crowns")>=0)room.StageChecks(dest,false);
                if(Array.IndexOf(args,"--catalog")>=0)room.AuditStudioCatalogue(dest);
            }
            string profile=Path.Combine(local,"host");Directory.CreateDirectory(profile);
            File.WriteAllText(Path.Combine(profile,"partners.txt"),new Roster().Serialize());
            File.WriteAllText(Path.Combine(profile,"settings.txt"),"0,1,0,1,0,1,0,1,1,1,0,0,0,1,2,0,0,1,4,1");
            using(var host=new DesktopCat(profile))host.TestEmbeddedStudio(dest);
            Console.WriteLine("PASS native Studio settings, 9 groups, 4 modes, back, escape, draft and 3 scales");
            Console.WriteLine("PASS studio + isolated profile");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
internal sealed partial class CardRoom
{
    void AssertUI(bool ok,string what){CardStudioChecks.Check(ok,what);}
    void TurnRemaining(){
        AssertUI(modal==2&&book.Pending,"a sealed fan is waiting for input");
        StepHome(.72);RunHome("autoFan");StepHome(5.4);
        // The embedded Studio advances a virtual clock but prewrites each
        // turn on a real worker. Let it run without bypassing the live path.
        if(liveWindow&&WaitingFan){
            var timeout=Stopwatch.StartNew();
            while(WaitingFan&&FanAnimating&&timeout.ElapsedMilliseconds<3000){
                System.Threading.Thread.Sleep(1);
                Advance(now+1.0/32);
            }
        }
        AssertUI(!WaitingFan&&!book.Pending&&!autoFan,"all cards revealed sequentially");
    }
    void StepHome(double seconds){
        for(int j=0;j<Math.Ceiling(seconds*32);j++)Advance(now+1.0/32);
    }
    void Snapshot(string folder,string title){
        using(var bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){
            using(var g=Graphics.FromImage(bmp)){
                if(StudioPage)PaintHome(g,ScaleUi);else PaintRoom(g,ScaleUi);
            }
            if(!string.IsNullOrEmpty(title))bmp.Save(Path.Combine(folder,title+".png"));
        }
    }
    internal void HomePreview(string dest,bool prior){
        Advance(.73);Snapshot(dest,prior?"00-upgrade":"01-home");
        Console.WriteLine("Cards {0} / {1}, current {2} ({3})",book.Seen,book.Total,session.Active.Title,session.Active.Who.Id);
        AssertUI(!session.Changed,"new window cannot be dirty");
        Drawer(1);StepHome(.6);Snapshot(dest,prior?"00-newfriends":"02-friends");
        Console.WriteLine("Partners "+strip.Items.Count);
        Drawer(2);StepHome(.5);Snapshot(dest,prior?"00-wardrobe":"03-empty");
        if(!prior)ValidateStarter(dest);
        Drawer(3);StepHome(.5);Snapshot(dest,prior?"00-book":"04-book");
        Drawer(0);StepHome(.56);
        RunHome("settings");Snapshot(dest,prior?"00-options":"05-options");RunHome("dismiss");
        if(prior)return;
        RunHome("gift");Snapshot(dest,"06-gift");
        RunHome("reveal");StepHome(1.7);Snapshot(dest,"07-sealed");
        AssertUI(book.Pending&&book.Mask==0&&book.Seen==0,"wait for a deliberate first turn");
        KeyTest(Keys.D3);StepHome(.62);Snapshot(dest,"07-single");
        AssertUI(book.Mask==4&&book.Seen==1,"one selected face shown");
        TurnRemaining();Snapshot(dest,"07-fan");
        AssertUI(prizes!=null&&book.Cards.Count==5&&book.Seen==5&&!book.Pending,"starter revealed");
        RunHome("done");
        var list=new[]{book.Extra(RewardKind.Coat,18),book.Extra(RewardKind.Neck,1),book.Extras.Find(p=>p.Title=="水手领"),
            book.Extras.Find(p=>p.Title=="午后草帽"),book.Extra(RewardKind.Head,8),book.Extra(RewardKind.Coat,13)};
        foreach(var e in list)AssertUI(e!=null,"missing example");
        foreach(var e in list){
            PickCard(e.Sample(),false);StepHome(.5);Snapshot(dest,"fit-"+e.Title);
        }
        Drawer(2);StepHome(.6);Snapshot(dest,"08-style");
        RunHome("atlas");Snapshot(dest,"09-themes");RunHome("atlasClose");
        RunHome("scope0");RunHome("kind2");Snapshot(dest,"10-kind");RunHome("allResults");
        Drawer(3);Snapshot(dest,"11-book");
        AssertUI(strip.Items.TrueForAll(t=>t.IsPacket||book.Known.Contains(t.Card.Plate)),"album contains only owned entries");
        RunHome("atlas");RunHome("atlasTab1");Snapshot(dest,"12-guide");
        AssertUI(atlasRows.Count==book.Extras.Count,"shared pool entries");RunHome("atlasClose");
    }
    void CheckBrowserCounts(int total){
        int sum=0;
        for(int i=1;i<strip.Sections.Length;i++)sum+=strip.Counts[i];
        AssertUI(sum==total&&strip.Counts[0]==total,"categories must partition the current results");
        AssertUI(strip.ScopeCounts[0]==strip.Items.Count&&strip.Items.TrueForAll(t=>!t.Locked&&t.Card.Number>0&&book.Known.Contains(t.Card.Plate)),"only revealed inventory");
    }
    void SearchFor(string s){
        KeyTest(Keys.Control|Keys.F);AssertUI(editing=="search","search has focus");
        homeEdit.Text=s;KeyTest(Keys.Enter);
        AssertUI(finding==s&&editing==""&&(!Browsing||strip.Items.Count==0||keyboardTile==startTile),"search result focus");
    }
    void StarFirst(){
        var center=ElementCenter("pick0");
        OnMouseMove(PointAt(center.X,center.Y));TapElement("saveTile0");
    }
    static void CheckOdds(CardBook b){
        var odds=new CardPackOdds(b);
        CardStudioChecks.Check(odds.Available,"each quality has room for the three shared draws");
        var sums=new double[b.Sets.Length];
        var byTier=new double[Rewards.Grades.Length];
        foreach(var e in b.Entries){
            double p=odds.Chance(e);
            CardStudioChecks.Check(p>=0&&p<=1,"invalid inclusion probability for "+e.Title);
            if(e.Global)byTier[e.Edition]+=p;else sums[e.Series]+=p;
        }
        foreach(double n in sums)CardStudioChecks.Check(Math.Abs(n-2)<1e-10,"two theme draws");
        double total=0;
        for(int grade=0;grade<byTier.Length;grade++){
            double expected=odds.Slot(grade,0)+odds.Slot(grade,1)+odds.Slot(grade,2);
            CardStudioChecks.Check(Math.Abs(byTier[grade]-expected)<1e-10,"shared quality expectation "+grade);
            total+=byTier[grade];
        }
        CardStudioChecks.Check(Math.Abs(total-3)<1e-10,"three shared draws");
    }
    internal static void TestDisclosures(string folder){
        int[] regular={46,28,14,8,3,1},safe={0,44,28,17,8,3};
        for(int i=0;i<6;i++)CardStudioChecks.Check(regular[i]==CardBook.Weight(i,false)&&safe[i]==CardBook.Weight(i,true),"grade "+i);
        CardStudioChecks.Check(CardPackOdds.Percent(new CardPackOdds(new CardBook(folder,new Random(281))).AnyOfGrade(5))=="4.93%","at least one collector grade");
        CardStudioChecks.Check(CardPackOdds.Percent(.00004)=="<0.01%"&&CardPackOdds.Percent(.99997)==">99.99%","do not round to impossible or guaranteed");
        for(int k=0;k<4;k++){
            string sub=Path.Combine(folder,"odds"+k);Directory.CreateDirectory(sub);
            var b=new CardBook(sub,new Random(k+104));CheckOdds(b);
            var starter=b.Welcome(k);
            double first=2.0/b.Sets[k].Pool.Count;
            CardStudioChecks.Check(Math.Abs(new CardPackOdds(b).Chance(starter[0])-first)<1e-12,"theme denominator");
            var want=b.Sets[k].Pool.Find(e=>e!=starter[0]);
            b.Want(want.Plate);CheckOdds(b);
            CardStudioChecks.Check(b.Tear(k)&&starter.Length==5,"first five");
            for(int i=0;i<5;i++)CardStudioChecks.Check(b.Current(i).Plate==starter[i].Plate,"starter and guide mismatch");
            b.FileFan();var after=new CardPackOdds(b);
            CardStudioChecks.Check(b.Wish==want&&after.Chance(want)==1&&Math.Abs(after.Chance(starter[0])-1.0/(b.Sets[k].Pool.Count-1))<1e-12,"wish survives starter");
            CardStudioChecks.Check(b.Tear(k)&&b.Cards.Exists(c=>c.Plate==want.Plate),"next matching pack fulfills wish");
            b.FileFan();CheckOdds(b);
            var candidate=b.Extras.Find(e=>e.Edition==k&&!b.Known.Contains(e.Plate));
            b.Want(candidate.Plate);var weighted=new CardPackOdds(b);
            CardStudioChecks.Check(Math.Abs(weighted.Chance(candidate)-weighted.AnyOfGrade(k))<1e-12,"shared wish depends on grade");
            CheckOdds(b);
            b.Want(null);
            // Exercise each transition at the end of new-first selection.
            for(int left=3;left>=0;left--){
                b.Known.Clear();
                var used=new Dictionary<int,int>();
                foreach(var e in b.Entries){
                    int key=e.Global?10+e.Edition:e.Series,n;
                    used.TryGetValue(key,out n);used[key]=n+1;
                    if(n>=left)b.Known.Add(e.Plate);
                }
                CheckOdds(b);
                if(left!=0){
                    var rare=b.Extras.Find(e=>e.Edition==5&&!b.Known.Contains(e.Plate));
                    b.Want(rare.Plate);CheckOdds(b);
                    b.Want(b.Sets[k].Pool[0].Plate);CheckOdds(b);b.Want(null);
                }
            }
        }
        Console.WriteLine("PASS 4 starters, per-card odds and guarantees for all qualities, wishes and near-complete pools");
    }
    internal void TestOwnedOnly(string dest){
        Advance(.7);Drawer(1);StepHome(.6);
        var home=book.Welcome(0)[0];
        var crown=book.Extra(RewardKind.Head,8);
        foreach(var entry in new[]{home,crown}){
            session.Prefs.Favorite(entry.Plate,true);session.Prefs.Remember(entry.Plate);
        }
        for(int mode=1;mode<=2;mode++){
            Drawer(mode);
            for(int i=0;i<3;i++){RunHome("scope"+i);AssertUI(strip.Items.Count==0,"old star or history cannot reveal "+mode+"/"+i);}
            RunHome("scope0");
        }
        Drawer(1);RunHome("atlas");RunHome("atlasTab0");RunHome("atlasCard2");
        var wished=atlasDetail;
        RunHome("atlasWish");AssertUI(GuideRate(wished)=="100%"&&book.Wish==wished,"themed wish changes odds");
        RunHome("atlasUnwrap");AssertUI(modal==1&&packet==0,"prepare only");
        RunHome("reveal");TurnRemaining();RunHome("done");StepHome(.6);
        AssertUI(book.Seen==5&&book.Wish==wished&&strip.Items.Count==2&&strip.Items.TrueForAll(t=>book.Known.Contains(t.Card.Plate)),"starter refresh");
        RunHome("scope1");AssertUI(strip.Items.Count==1&&strip.Items[0].Card.Plate==home.Plate,"old native pin follows a real card");
        RunHome("scope0");Drawer(2);StepHome(.6);
        AssertUI(strip.Items.TrueForAll(t=>book.Known.Contains(t.Card.Plate)),"no unowned styles in starter");
        BrowseDetails(Dress,null);
        Do("looks");AssertUI(styling&&styledRows.Count>0,"filter inspirations");
        foreach(int i in styledRows){
            Do("lookNo"+i);AssertUI(Ready,"inspiration uses collected pieces only");
        }
        Snapshot(dest,"owned-lookbook");Do("details");Do("clear");
        var known=draft;var trial=known;Rewards.Wear(ref trial,RewardKind.Head,8);
        savedLooks.Keep(book,target,known);savedLooks.Keep(book,target,trial);
        OpenShelf(-1);
        AssertUI(shelfRows.Count==1&&shelfRows[0]==1&&savedTiles[0].Missing==0,"hide old locked recipe without deletion");
        Do("savedNo0");Do("forget");Do("confirmForget");
        AssertUI(savedLooks.Items.Count==1&&savedLooks.Items[0].Matches(book,target,trial),"deleting the visible recipe leaves the hidden one intact");
        Do("studio");RunHome("atlas");RunHome("atlasTab2");RunHome("atlasUnwrap");
        AssertUI(atlasOpen&&atlasTab==0&&book.Cards.Count==5,"starter cannot be repeated");
        RunHome("atlasSet0");RunHome("atlasUnwrap");RunHome("reveal");TurnRemaining();RunHome("done");
        AssertUI(book.Known.Contains(wished.Plate)&&book.Wish==null&&book.Seen==10,"free second pack grants wish");
        RunHome("atlas");GuideQuery("皇冠");AssertUI(atlasRows.Contains(crown),"shared hat alias");
        RunHome("atlasCard"+atlasRows.IndexOf(crown));RunHome("atlasWish");
        AssertUI(book.Wish==crown&&Math.Abs(chances.Chance(crown)-chances.AnyOfGrade(crown.Edition))<1e-12,"per-item probability refresh");
        RunHome("atlasWish");AssertUI(book.Wish==null,"cancel wish");
        RunHome("atlasClose");Drawer(1);StepHome(.55);
        var pet=book.Entries.Find(e=>e.Kind==RewardKind.Figure);
        book.Want(pet.Plate);packet=pet.Series;OpenWrapper();RunHome("reveal");TurnRemaining();RunHome("done");
        var actor=book.Owned(pet.Plate);AssertUI(actor!=null&&book.Seen==15,"free third pack");
        PickCard(actor,false);Drawer(2);
        AssertUI(strip.Costuming&&strip.Items.Count>0&&strip.Items.TrueForAll(t=>t.Card.IsFigure&&book.Known.Contains(t.Card.Plate)),"only obtained costume variants");
        Console.WriteLine("PASS old pins, history, saved outfit mapping, no trial leaks, live wishes, unlimited free packs, figure wardrobe");
    }
    void TestAtlas(string dest){
        AssertUI(strip.Items.Count==0&&book.Seen==0,"empty account cannot browse unowned friends");
        SearchFor("二哈");
        AssertUI(strip.Items.Count==0,"unowned alias stays out of the picker");
        TapElement("atlasFind");
        AssertUI(atlasOpen&&atlasText=="二哈"&&atlasRows.Exists(e=>e.Title.Contains("哈士奇")),"search carried to full guide");
        TapElement("atlasCard0");AssertUI(atlasDetail!=null&&atlasDetail.Global,"guide detail");
        TapElement("atlasLocate");AssertUI(!AtlasSearch&&atlasTab==1,"locate shared card");
        TapElement("atlasClose");AssertUI(finding=="二哈"&&!atlasOpen,"restore empty result");
        TapElement("allResults");TapElement("atlas");
        AssertUI(AtlasWelcome,"new account first goes to fixed pack");
        var size=ClientSize;
        var seen=new HashSet<string>();
        for(int k=0;k<4;k++){
            int zoom=new[]{80,100,125,150}[k];ClientSize=new Size(W*zoom/100,H*zoom/100);
            TapElement("atlasSet"+k);TapElement("atlasTab2");
            AssertUI(atlasRows.Count==5&&GuideRate(atlasRows[0])=="100%"&&atlasRows[0]==book.Welcome(k)[0],"welcome contents");
            TapElement("atlasTab0");
            AssertUI(atlasRows.Count==book.Sets[k].Pool.Count,"full theme list");
            foreach(var e in atlasRows)AssertUI(!e.Global&&e.Series==k&&seen.Add(e.Plate),"one source for each themed entry");
            Snapshot(dest,"atlas-scale-"+zoom);
            foreach(var hit in hits){
                if(hit.Value=="blank"||hit.Value=="drag")continue;
                var r=hit.Key;var p=PointAt(r.X+r.Width/2,r.Y+r.Height/2);
                AssertUI(r.Left>=0&&r.Right<=W&&r.Top>=0&&r.Bottom<=H&&Hit(p.X/ScaleUi,p.Y/ScaleUi)==hit.Value,"guide control "+hit.Value+" at "+zoom);
            }
            KeyTest(Keys.End);AssertUI(atlasPage==AtlasPages-1,"end of theme");
            KeyTest(Keys.Enter);AssertUI(atlasDetail==atlasRows[atlasRows.Count-1],"keyboard card detail");
            KeyTest(Keys.Escape);AssertUI(atlasDetail==null&&atlasPage==AtlasPages-1,"retain position");
            KeyTest(Keys.Home);AssertUI(atlasPage==0,"home in theme");
        }
        ClientSize=size;
        TapElement("atlasTab1");AssertUI(atlasRows.Count==book.Extras.Count,"all shared entries");
        foreach(var e in atlasRows)AssertUI(e.Global&&seen.Add(e.Plate),"shared pool distinct");
        AssertUI(seen.Count==book.Total,"all entries reachable");
        TapElement("atlasFilter");TapElement("atlasGroup8");
        AssertUI(atlasRows.Count>0&&atlasRows.TrueForAll(e=>e.Kind==RewardKind.Myth),"myth filter");
        TapElement("atlasMissing");AssertUI(atlasMissing,"missing toggle");
        KeyTest(Keys.Control|Keys.F);homeEdit.Text="二哈";KeyTest(Keys.Down);KeyTest(Keys.Enter);
        AssertUI(atlasDetail!=null&&atlasDetail.Title.Contains("哈士奇"),"search and keyboard");
        TapElement("atlasBack");TapElement("atlasClear");TapElement("atlasRead");
        Snapshot(dest,"atlas-chances");TapElement("atlasRead");TapElement("atlasClose");
        AssertUI(!session.Changed&&book.Cards.Count==0&&!File.Exists(Path.Combine(book.Folder,"album.v2")),"guide must not write, unlock or apply");
        // The full catalogue fixture lives only in this isolated profile.
        foreach(var e in book.Entries){
            book.Cards.Add(e.Make(700+book.Cards.Count,book.Cards.Count+1,e.Global?0:e.Series));
            book.Known.Add(e.Plate);
        }
        book.WelcomeDone=true;FillStrip(true);
        session.Applied=session.Active=session.Get(strip.Items[0].Card);
        FillStrip(true);StepHome(.6);Snapshot(null,null);
    }
    internal void CheckBrowser(string dest){
        Advance(.7);TapElement("dock1");StepHome(.6);Snapshot(null,null);
        TestAtlas(dest);
        int total=strip.Items.Count;
        AssertUI(total==book.Total-book.Extras.FindAll(e=>Rewards.Item(e.Kind)).Count,"all partners in one search");
        CheckBrowserCounts(total);
        var initial=ClientSize;
        foreach(int zoom in new[]{80,100,125,150}){
            ClientSize=new Size(W*zoom/100,H*zoom/100);
            Snapshot(dest,"browser-scale-"+zoom);
            foreach(var hit in hits){
                if(hit.Value=="blank"||hit.Value=="drag"||hit.Value=="model")continue;
                var r=hit.Key;AssertUI(r.Left>=0&&r.Right<=W&&r.Top>=0&&r.Bottom<=H,"outside browser "+hit.Value);
                var point=PointAt(r.Left+r.Width*.5f,r.Top+r.Height*.5f);
                AssertUI(Hit(point.X/ScaleUi,point.Y/ScaleUi)==hit.Value,"overlapping "+hit.Value+" at "+zoom+"%");
            }
            TapElement("search");Snapshot(null,null);
            AssertUI(homeEdit.Bounds.Left>645*ScaleUi&&homeEdit.Right<910*ScaleUi,"search field stays in its bar");
            homeEdit.Text="雪貂";KeyTest(Keys.Down);AssertUI(keyboardTile==0&&strip.Items.Count==3,"down to results");
            TapElement("clearSearch");TapElement("kind1");TapElement("kind0");
        }
        ClientSize=initial;Snapshot(null,null);
        AssertUI(hits.FindAll(x=>x.Value.StartsWith("pick")).Count==20,"grid visible capacity");
        TapElement("kind1");
        AssertUI(strip.Items.TrueForAll(t=>!t.Name.Contains("猫头鹰")&&!t.Name.Contains("熊猫")),"cats only");
        TapElement("kind2");
        AssertUI(strip.Items.Exists(t=>t.Card.Title=="柯基"&&!t.Locked)&&strip.Items.Exists(t=>t.Card.Id==18&&!t.Locked),"dogs include corgi and Shiba");
        Snapshot(dest,"browser-dogs");
        AssertUI(strip.Items.Count>0&&strip.Items.TrueForAll(t=>!t.Locked),"dogs owned");
        TapElement("kind3");AssertUI(strip.Items.Count>=25,"hamsters");
        HomeWheel(new MouseEventArgs(MouseButtons.None,0,700,350,-120));
        AssertUI(startTile==ColumnsHome,"one row per notch");
        SearchFor("雪貂");AssertUI(strip.Items.Count==3&&category==0&&scope==0,"search across filters");
        Snapshot(dest,"browser-ferrets");TapElement("clearSearch");
        AssertUI(category==3&&startTile==5,"restored hamster row");
        TapElement("allResults");TapElement("laterTiles");AssertUI(startTile==CapacityHome,"page next");
        TapElement("earlier");AssertUI(startTile==0,"page back");
        var grip=PointAt(1036,ThumbY+13);OnMouseDown(grip);
        OnMouseMove(PointAt(1036,633));OnMouseUp(PointAt(1036,633));
        AssertUI(startTile>0&&startTile==GridLast,"drag to last row");
        TapElement("jumpItem");AssertUI(startTile==0,"jump to current pet");
        KeyTest(Keys.Right);KeyTest(Keys.Down);KeyTest(Keys.Right);AssertUI(keyboardTile==6,"move through the grid");
        KeyTest(Keys.End);AssertUI(startTile==GridLast&&keyboardTile==total-1,"last reachable");
        KeyTest(Keys.PageUp);AssertUI(startTile<GridLast,"previous screen");
        KeyTest(Keys.Home);AssertUI(startTile==0&&keyboardTile==0,"return home");
        KeyTest(Keys.F);AssertUI(strip.Items[0].Star&&!session.Changed,"F stars without equipping");
        string key=strip.Items[0].Card.Plate;
        AssertUI(new CardBook(book.Folder,new Random(26)).Owned(key).Pinned,"card star reopens");
        TapElement("scope1");AssertUI(strip.Items.Count==1,"show one star");
        StarFirst();AssertUI(strip.Items.Count==0&&!new CardBook(book.Folder,new Random(26)).Owned(key).Pinned,"unstar updates filtered grid");
        Snapshot(dest,"browser-no-stars");
        TapElement("allResults");
        using(File.Open(Path.Combine(book.Folder,"album.v2"),FileMode.Open,FileAccess.Read,FileShare.None)){
            RunHome("saveTile0");AssertUI(!strip.Items[0].Card.Pinned,"star rollback on locked profile");
        }
        StepHome(4.2);
        foreach(var pair in new[]{"小黑猫|黑猫","小白猫|白猫","二哈|哈士奇","cOrGi|柯基","猫头鹰|猫头鹰","仓鼠 长毛|叙利亚","五球|兽球"}){
            var p=pair.Split('|');SearchFor(p[0]);
            AssertUI(strip.Items.Exists(t=>t.Card.Title.Contains(p[1])),"alias "+p[0]);
        }
        SearchFor("不存在的东西");KeyTest(Keys.Enter);AssertUI(strip.Items.Count==0&&!session.Changed,"empty search never applies");
        Snapshot(dest,"browser-empty");TapElement("allResults");
        SearchFor("柯基");KeyTest(Keys.Enter);StepHome(.55);
        AssertUI(!session.Active.Who.Trial&&session.CanUse(session.Active)&&session.Active.Who.Title=="柯基","owned result can be applied");
        Snapshot(dest,"browser-corgi");
        TapElement("clearSearch");TapElement("pick1");TapElement("scope2");
        AssertUI(strip.Items.Count==2&&strip.Items[0].Card.Id==18&&strip.Items[1].Card.Title=="柯基","recent order");
        TapElement("allResults");TapElement("kind5");
        AssertUI(strip.Items.Exists(t=>t.Card.Title.Contains("猫头鹰")),"owls with birds");
        Snapshot(dest,"browser-birds");
        TapElement("kind3");TapElement("laterTiles");int row=startTile;
        TapElement("dock2");StepHome(.5);
        AssertUI(strip.Items.Count>CapacityHome&&strip.Items.TrueForAll(t=>!t.Other),"wardrobe shows all compatible looks");
        CheckBrowserCounts(strip.Items.Count);
        TapElement("kind2");AssertUI(strip.Items.TrueForAll(t=>t.Card.Kind==RewardKind.Head),"hats only");
        SearchFor("火焰脚印");AssertUI(strip.Items.Count==1&&strip.Items[0].Card.Kind==RewardKind.Trail,"flame trail alias");
        KeyTest(Keys.Escape);AssertUI(category==2,"Escape restores hats");
        SearchFor("皇冠");AssertUI(strip.Items.Count==1&&strip.Items[0].Card.Style==8,"crown search");
        StarFirst();TapElement("pick0");StepHome(.55);Snapshot(dest,"browser-crown");
        AssertUI(session.Active.Look.CardHead==8&&strip.Items[0].Star,"starred hat on stage");
        TapElement("dock1");AssertUI(category==3&&startTile==row&&finding=="","friends position retained");
        TapElement("dock2");AssertUI(finding=="皇冠"&&strip.Items[0].Star,"wardrobe query retained");
        TapElement("clearSearch");AssertUI(category==2,"wardrobe local search history");
        TapElement("kind0");TapElement("scope3");
        AssertUI(strip.Items.Count>0&&strip.Items.TrueForAll(t=>session.Wearing(t.Card)),"only what is worn");
        int slot=Array.IndexOf(Rewards.Slots,RewardKind.Head);
        TapElement("takeOff"+slot);AssertUI(session.Active.Look.CardHead==0,"remove through rack");
        KeyTest(Keys.Control|Keys.Z);AssertUI(session.Active.Look.CardHead==8,"restore rack piece");
        TapElement("allResults");TapElement("scope1");AssertUI(strip.Items.Count==1&&strip.Items[0].Card.Style==8,"independent wardrobe stars");
        TapElement("dock1");SearchFor("小黄鸭");TapElement("pick0");TapElement("dock2");
        AssertUI(category==0&&scope==0&&finding=="","fresh wardrobe for another pet");
        SearchFor("焦糖渐层");AssertUI(strip.Items.Count==1&&strip.Items[0].Other,"incompatible search");
        TapElement("pick0");AssertUI(popup=="offer"&&session.Active.Who.Id==80,"no silent companion swap");
        Snapshot(dest,"browser-swap");KeyTest(Keys.Escape);
        AssertUI(session.Active.Who.Id==80,"cancel keeps current animal");
        TapElement("dock1");SearchFor("经典橙卜");TapElement("pick0");TapElement("dock2");
        AssertUI(strip.Costuming&&strip.Items.Count>20&&strip.Items.TrueForAll(t=>t.Card.IsFigure),"figure costume selection");
        TapElement("kind2");Snapshot(dest,"browser-balls");
        AssertUI(strip.Items.TrueForAll(t=>t.Card.Style>=25),"five balls variants only");
        TapElement("dock1");SearchFor("小黑猫");TapElement("pick0");TapElement("dock2");
        SearchFor("火焰脚印");TapElement("pick0");StepHome(1.23);Snapshot(dest,"browser-trail");
        TapElement("clearSearch");TapElement("kind4");Snapshot(dest,"browser-trails");
        AssertUI(book.Cards.Count==book.Total&&book.Seen==book.Total,"no search or preview should grant a reward");
        Console.WriteLine("PASS discovery: {0} partners, categories, ownership, active outfit, favorites, history, drag, search, aliases and state",total);
    }
    internal void AuditStudioCatalogue(string dest){
        const int width=174,height=152;
        int total=0,fail=0;
        var clock=Stopwatch.StartNew();
        double lookSeconds=0,stripSeconds=0,roomSeconds=0;
        using(var frame=new Bitmap(1080,720))
        using(var g=Graphics.FromImage(frame))
        using(var grid=new Bitmap(width*8,height*7))
        using(var row=Graphics.FromImage(grid)){
            PenKit.Quality(g);PenKit.Quality(row);row.Clear(C(0xfffcf7));
            session.Reset(Partner.New(Partner.Cat,0));
            Drawer(0);StepHome(.5);hasGift=true;
            foreach(var entry in book.Entries){
                var sample=entry.Sample();
                focused=sample.Kind;pressed="";ghost=null;
                StudioSession.Fit avatar=sample.IsItem?session.HostFor(sample):session.Get(sample);
                if(avatar==null){fail++;Console.WriteLine("Missing "+sample.Plate);continue;}
                if(sample.IsItem)Rewards.Wear(ref avatar.Look,sample.Kind,sample.Style);
                session.Change(avatar);viewYaw=turnTarget=sample.Kind==RewardKind.Coat&&sample.Style==13?1.28:-.41;
                now=1.17;focusAt=.45;framedActor=null;touchAt=-10;putOnAt=-10;
                previewZoom=110;slide=1;
                renderer.OnPlinth=true;hits.Clear();g.Clear(C(0xf9f3e6));Scene(g);renderer.OnPlinth=false;
                if(!avatar.Who.IsFigure&&focused!=RewardKind.Trail){
                    var shape=renderer.CheckBounds(stageX,stageFeet,studioScale);
                    if(shape.Top<19||shape.Bottom>NameY-25||shape.Left<275||shape.Right>790){fail++;Console.WriteLine("Framing "+sample.Title+": "+shape);}
                }
                int x=total%8*width,y=total%56/8*height;
                row.DrawImage(frame,new Rectangle(x+1,y+1,width-2,height-23),new Rectangle(310,1,460,345),GraphicsUnit.Pixel);
                Label(row,entry.Title,R(x+3,y+height-22,width-6,21),13,night);
                total++;
                if(total%56==0||total==book.Total){
                    grid.Save(Path.Combine(dest,"strip-"+(total/56).ToString("00")+".png"));row.Clear(C(0xfffcf7));
                }
            }
            int line=0;
            foreach(int id in new[]{0,3,6,20,76,34,18}){
                int col=0;
                foreach(int coat in new[]{18,6,12,13,15,16,25}){
                    var f=session.Get(PetCard.Native(id));f.Look=PetLook.Original(id);
                    Rewards.Wear(ref f.Look,RewardKind.Coat,coat);
                    session.Change(f);focused=RewardKind.Coat;
                    viewYaw=turnTarget=coat==13?1.28:-.41;framedActor=null;
                    renderer.OnPlinth=true;hits.Clear();g.Clear(C(0xf9f3e6));Scene(g);renderer.OnPlinth=false;
                    row.DrawImage(frame,new Rectangle(col*width,line*height,width-1,height-1),new Rectangle(342,0,396,344),GraphicsUnit.Pixel);
                    col++;
                }
                line++;
            }
            using(var crop=grid.Clone(new Rectangle(0,0,7*width,7*height),grid.PixelFormat))
                crop.Save(Path.Combine(dest,"outfit-matrix.png"));
            Console.WriteLine("Stage {0}/{1} trials in {2} ms; bad {3}",total,book.Total,clock.ElapsedMilliseconds,fail);
            AssertUI(total==book.Total&&fail==0,"whole catalogue fit");
            session.Reset(Partner.New(Partner.Cat,0));focused=RewardKind.Pet;
            viewYaw=turnTarget=-.41;previewZoom=100;
            foreach(int mode in new[]{0,1,3}){
                Drawer(mode);StepHome(.62);
                if(mode==3)FillStrip(true);
                for(int j=0;j<4;j++){now+=.05;PaintHome(g,1);}
                clock.Restart();
                for(int j=0;j<70;j++){now+=.05;PaintHome(g,1);}
                double ms=clock.Elapsed.TotalMilliseconds/70;
                if(mode==0)lookSeconds=ms;else if(mode==1)stripSeconds=ms;else roomSeconds=ms;
            }
            Console.WriteLine("Mean render (ms), home {0:0.00}, friends {1:0.00}, guide {2:0.00}",lookSeconds,stripSeconds,roomSeconds);
        }
    }
    internal void StageChecks(string dest,bool all,bool side=false){
        session.Reset(Partner.New(Partner.Cat,0));Drawer(1);BrowseReset();
        var allPets=new List<PetCard>();var seen=new HashSet<string>();
        foreach(var e in book.Entries)if(!Rewards.Item(e.Kind)&&seen.Add(e.Plate))allPets.Add(e.Sample());
        foreach(var e in book.Entries)if(!Rewards.Item(e.Kind))AssertUI(seen.Contains(e.Plate),"absent "+e.Title);
        if(!side)Drawer(3);
        sideSlide=side?1:0;previewZoom=side?110:100;framedActor=null;
        int count=0,near=0,bad=0,left=0,right=0;
        using(var writer=new StreamWriter(Path.Combine(dest,side?"side-placements.tsv":all?"placements.tsv":"crowns.tsv")))
        using(var shot=new Bitmap(1080,720))
        using(var g=Graphics.FromImage(shot))
        using(var wall=new Bitmap(10*138,((allPets.Count+9)/10)*130))
        using(var grid=Graphics.FromImage(wall)){
            PenKit.Quality(g);PenKit.Quality(grid);grid.Clear(Color.White);
            writer.WriteLine("Kind\tId\tPlate\tName\tYaw\tWidth\tHeight\tTop\tBottom\tLeft\tRight");
            foreach(var c in allPets){
                var actor=session.Get(c);if(actor==null){bad++;continue;}
                if(!all){
                    if(!session.Supports(actor,book.Extra(RewardKind.Head,8).Sample()))continue;
                    Rewards.Wear(ref actor.Look,RewardKind.Head,8);
                }
                int ix=138*(count%10),iy=130*(count/10);
                session.Change(actor);focused=RewardKind.Pet;
                foreach(var yaw in all?new[]{-.41,1.28,2.24,3.1,-1.35}:new[]{-.41}){
                    viewYaw=turnTarget=yaw;
                    renderer.OnPlinth=true;slide=1;now=2.5;
                    g.Clear(C(0xf9f3e6));hits.Clear();
                    Scene(g);renderer.OnPlinth=false;
                    if(!c.IsFigure){
                        var b=renderer.CheckBounds(stageX,stageFeet,studioScale);
                        if(!all&&renderer.HeadOnStage()==0){Console.WriteLine("Missing crown "+c.Title);bad++;}
                        if(b.Top<(side?95:13)||b.Bottom>(side?421:329))near++;
                        if(b.Left<(side?27:300))left++;if(b.Right>(side?395:782))right++;
                        writer.WriteLine(string.Join("\t",c.Kind,c.Id,c.Plate,c.Title,yaw,(int)b.Width,(int)b.Height,(int)b.Top,(int)b.Bottom,(int)b.Left,(int)b.Right));
                    }
                    if(yaw==-.41){
                        grid.DrawImage(shot,new Rectangle(ix,iy,138,114),side?new Rectangle(5,82,416,344):new Rectangle(332,0,416,344),GraphicsUnit.Pixel);
                        Label(grid,c.Title,R(ix,iy+112,138,18),11,night);
                    }
                }
                count++;
            }
            wall.Save(Path.Combine(dest,side?"side-characters.png":all?"characters.png":"crowns.png"));
        }
        previewZoom=0;
        Console.WriteLine((side?"Side viewer ":"")+"Stage models {0}, outside {1}, unavailable {2}, left {3}, right {4}",count,near,bad,left,right);
        AssertUI(near==0&&left==0&&right==0&&bad==0,"framing on the stage");
    }
    MouseEventArgs PointAt(float x,float y){
        return new MouseEventArgs(MouseButtons.Left,1,(int)Math.Round(x*ScaleUi),(int)Math.Round(y*ScaleUi),0);
    }
    void Tap(float x,float y,string expect){
        Snapshot(null,null);
        string actual=Hit(x,y);AssertUI(actual==expect,"click "+x+","+y+": expected "+expect+" found "+actual);
        var e=PointAt(x,y);OnMouseDown(e);OnMouseUp(e);
    }
    PointF ElementCenter(string op){
        Snapshot(null,null);
        for(int i=hits.Count-1;i>=0;i--){
            if(hits[i].Value!=op)continue;
            var r=hits[i].Key;var pt=new PointF(r.X+r.Width*.5f,r.Y+r.Height*.5f);
            AssertUI(Hit(pt.X,pt.Y)==op,"obstructed "+op);return pt;
        }
        throw new InvalidOperationException("missing control "+op+" in drawer "+drawer);
    }
    void TapElement(string op){
        var pt=ElementCenter(op);Tap(pt.X,pt.Y,op);
    }
    void KeyTest(Keys k){AssertUI(HomeKey(k,false),"not handled "+k);}
    void TapPart(int desired){
        Snapshot(null,null);
        for(int y=10;y<425;y++)for(int x=0;x<W;x++)
            if(StudioPart(x,y)==desired&&Hit(x,y)=="model"){
                Tap(x,y,"model");return;
            }
        throw new InvalidOperationException("accessory not reachable "+desired);
    }
    void ValidateStarter(string dest){
        AssertUI(strip.Items.Count==0&&strip.ScopeCounts[0]==0,"empty wardrobe has no trials");
        SearchFor("皇冠");AssertUI(strip.Items.Count==0,"missing hat absent");
        TapElement("atlasFind");AssertUI(atlasRows.Count>0&&atlasRows[0].Kind==RewardKind.Head&&atlasRows[0].Style==8,"wardrobe search prioritizes the hat over a costumed figure");
        Snapshot(dest,"03-starter");TapElement("atlasClose");
        AssertUI(book.Seen==0&&!session.Changed,"first visit never changes look");
        TapElement("allResults");
    }
    internal void VerifyAccessibility(){
        Snapshot(null,null);
        var host=parentStudio.AccessibilityObject;
        AssertUI(host.GetChildCount()==1&&host.GetChild(0)==AccessibilityObject,"one active accessibility tree");
        var a=host.GetChild(0);int pages=0;
        for(int i=0;i<a.GetChildCount();i++){
            var child=a.GetChild(i);
            AssertUI(child!=null&&child.Name!=""&&!child.Bounds.IsEmpty,"visible controls have names");
            if(child.Role==AccessibleRole.PageTab)pages++;
        }
        AssertUI(pages==3,"three top-level sections");
        KeyTest(Keys.Tab);AssertUI(tabStopKey!="","Tab focus");
        for(int n=0;n<25&&tabStopKey!="dock1";n++)KeyTest(Keys.Tab);
        AssertUI(tabStopKey=="dock1","all tabs reachable");
        KeyTest(Keys.Enter);StepHome(.65);AssertUI(drawer==1,"Enter on tab");
        TapElement("collapse");StepHome(.64);
        SetHostVolume(35);AssertUI(level==35,"active volume follows desktop");
        SetHostVolume(0);AssertUI(!Audible,"zero volume follows desktop");
        Console.WriteLine("PASS accessible tree, Tab, keyboard activation and volume refresh");
    }
    internal void TestStudioJourney(string dest){
        AssertUI(!hasGift&&new StudioPreferences(book.Folder).Offered,"no duplicate welcome");
        session.Reset(Partner.New(Partner.Cat,0));Drawer(0);StepHome(.65);
        Tap(539,529,"name");homeEdit.Text="墨宝";KeyTest(Keys.Enter);
        AssertUI(session.Active.Title=="墨宝"&&session.Changed,"alias preview");
        Tap(542,640,"dock2");StepHome(.6);
        AssertUI(strip.SeenCount>1,"wearable starter pieces");
        int hat=strip.Items.FindIndex(i=>i.Card.Kind==RewardKind.Head);
        AssertUI(hat>=0,"missing orange");
        var orange=strip.Items[hat].Card;
        AssertUI(orange.Number>0,"earned hat");
        GridStar(hat);
        AssertUI(orange.Pinned&&new CardBook(book.Folder,new Random(11)).Cards[orange.Number-1].Pinned,"star shared with album on disk");
        GridStar(hat);AssertUI(!orange.Pinned,"album pin removed");
        var pt=ElementCenter("pick"+hat);
        float hx=pt.X;
        Snapshot(null,null);
        OnMouseDown(PointAt(hx,pt.Y));OnMouseMove(PointAt(207,241));
        AssertUI(ghost!=null&&session.Active.Look.CardHead==0,"hover is transient");
        OnMouseUp(PointAt(810,390));AssertUI(session.Active.Look.CardHead==0,"cancel drop");
        OnMouseDown(PointAt(hx,pt.Y));OnMouseMove(PointAt(225,243));Snapshot(null,null);
        OnMouseUp(PointAt(225,243));StepHome(.5);
        AssertUI(session.Active.Look.CardHead==1,"drag to wear");
        TapPart(1);AssertUI(session.Active.Look.CardHead==0,"remove on head");
        KeyTest(Keys.Control|Keys.Z);AssertUI(session.Active.Look.CardHead==1,"Ctrl+Z wear");
        var neck=book.Extras.Find(p=>p.Title=="水手领").Sample();
        PickCard(neck,false);AssertUI(session.Active.Look.CardHead==1&&session.Wearing(neck),"independent slots");
        AssertUI(!session.CanUse(session.Active),"unearned neck cannot go live");
        TapPart(2);AssertUI(!session.Wearing(neck)&&session.CanUse(session.Active),"remove neck only");
        TapElement("dock1");StepHome(.5);TapElement("pick1");StepHome(.5);
        AssertUI(session.Active.Who.Kind==RewardKind.Myth&&session.Active.Title!="墨宝","starter myth has own identity");
        KeyTest(Keys.Control|Keys.Z);AssertUI(session.Active.Title=="墨宝"&&session.Active.Look.CardHead==1,"kept per-pet draft");
        OnMouseDown(PointAt(210,263));OnMouseMove(PointAt(433,263));OnMouseUp(PointAt(433,263));
        AssertUI(Math.Abs(viewYaw)>2,"turn by drag");
        KeyTest(Keys.Space);StepHome(.55);
        AssertUI(Math.Abs(NormalYaw()+.41)<.01,"turn back");
        TapElement("dock3");StepHome(.5);
        Tap(114,508,"pick0");Tap(765,310,"packNext");Tap(541,586,"later");
        AssertUI(modal==0&&new StudioPreferences(book.Folder).Held==1&&book.Cards.Count==5,"sealed packet persists");
        Tap(114,508,"pick0");AssertUI(packet==1,"retrieve held pack");
        Snapshot(null,null);OnMouseDown(PointAt(412,179));OnMouseMove(PointAt(483,179));OnMouseUp(PointAt(483,179));
        AssertUI(modal==1&&book.Cards.Count==5,"partial swipe cancels");
        OnMouseDown(PointAt(412,179));OnMouseMove(PointAt(578,178));OnMouseUp(PointAt(578,178));
        AssertUI(modal==2&&book.Mask==0&&book.Seen==5,"swipe shows the five new backs");
        TurnRemaining();
        AssertUI(modal==2&&!book.Pending&&book.Seen==10,"one full swipe adds exactly five");
        RunHome("reveal");AssertUI(book.Cards.Count==10&&new StudioPreferences(book.Folder).Held==-1,"no double opening");
        StepHome(1.1);Tap(540,366,"prize2");StepHome(.55);
        if(popup=="offer")RunHome("dismiss");
        KeyTest(Keys.Control|Keys.Z);AssertUI(book.Seen==10&&new CardBook(book.Folder,new Random()).Cards.Count==10,"undo never removes cards");
        RunHome("dock2");StepHome(.5);KeyTest(Keys.OemQuestion);homeEdit.Text="蜂蜜松饼";KeyTest(Keys.Enter);
        AssertUI(strip.Items.Count==0,"not acquired despite alias");
        TapElement("atlasFind");AssertUI(atlasRows.Exists(e=>e.Title=="焦糖渐层"),"old search term maps to new coat");
        TapElement("atlasClose");TapElement("clearSearch");AssertUI(finding=="","clear search");
        RunHome("dock3");StepHome(.5);TapElement("atlas");TapElement("atlasTab1");
        KeyTest(Keys.End);StepHome(.55);AssertUI(atlasPage==AtlasPages-1,"last shared entry");
        KeyTest(Keys.Home);StepHome(.5);TapElement("atlasClose");
        TapElement("details");AssertUI(detailed&&tab==Album,"in-window collection");
        Do("tab2");AssertUI(atlasOpen&&!detailed,"same guide within collection");TapElement("atlasClose");
        AssertUI(detailed&&tab==Album,"back to collection");
        Snapshot(dest,"13-management");Do("studio");AssertUI(!detailed,"return from management");
        RunHome("dock2");StepHome(.5);TapElement("details");
        AssertUI(detailed&&tab==Dress,"in-window fitting");
        AssertUI(choices.TrueForAll(e=>book.Known.Contains(e.Plate)),"fine editor cannot show unowned styles");
        var prev=draft;Do("tab2");TapElement("atlasClose");
        AssertUI(detailed&&tab==Dress&&draft.Equals(prev),"fine editor preserves draft");
        Do("picker");AssertUI(picker&&bodies.TrueForAll(c=>c.Number>0&&book.Known.Contains(c.Plate)),"fine picker only owned");Do("back");
        Snapshot(dest,"14-fine");
        Do("studio");RunHome("settings");Tap(939,144,"zoom");
        AssertUI(session.Prefs.Zoom==102,"zoom");
        RunHome("dismiss");
        var missing=book.Entries.Find(e=>e.Kind==RewardKind.Coat&&e.Style==18);
        session.Change(session.Get(PetCard.Native(80)));PickCard(missing.Sample(),false);
        AssertUI(popup=="offer"&&session.Active.Who.Id==80&&alternative!=null,"incompatible kept current");
        RunHome("confirm");AssertUI(session.Active.Who.Id!=80&&session.Active.Look.CardCoat==18,"opt in alternative");
        if(!session.CanUse(session.Active)){
            RunHome("apply");AssertUI(book.Wish!=null,"wish instead of using trial");
        }
        int unavailable=0;
        foreach(var e in book.Extras)if(Rewards.Item(e.Kind)){
            if(!session.Supports(session.Active,e.Sample())&&session.HostFor(e.Sample())==null){
                Console.WriteLine("Missing host for "+e.Title);unavailable++;
            }
        }
        AssertUI(unavailable==0,"missing hosts "+unavailable);
        session.Reset(Partner.New(Partner.Cat,0));Drawer(0);StepHome(.7);
        Console.WriteLine("PASS drag, direct removal, search, keyboard, wishes, undo, 560 entries and pack resume");
    }
    internal void ResumeCheck(){
        AssertUI(book.Tear(2)&&book.Flip(1)&&book.Flip(4),"seed partial pack");
        var entries=new string[5];for(int i=0;i<5;i++)entries[i]=book.Current(i).Serial;
        int n=book.Cards.Count;
        Drawer(1);StepHome(.6);
        AssertUI(strip.Items.TrueForAll(t=>book.Visible(t.Card.Number-1)&&book.Known.Contains(t.Card.Plate)),"no leak from partially opened cards");
        OpenWrapper();TapElement("atlas");TapElement("atlasSet0");
        AssertUI(GuideRate(atlasRows[0])=="开完更新","pending pack does not disclose hidden draws");
        TapElement("atlasUnwrap");AssertUI(modal==1&&packet==2&&book.Cards.Count==n,"partial pack takes precedence");
        RunHome("reveal");StepHome(.7);
        using(File.Open(Path.Combine(book.Folder,"album.v2"),FileMode.Open,FileAccess.Read,FileShare.None)){
            RunHome("prize0");StepHome(.72);
            AssertUI(modal==2&&book.Mask==18&&book.Seen==n-3,"lock restores partial mask");
        }
        TurnRemaining();
        AssertUI(book.Cards.Count==n&&book.Seen==n&&modal==2,"no re-roll when resuming");
        for(int i=0;i<5;i++)AssertUI(prizes[i].Serial==entries[i],"same card after retry");
        RunHome("done");StepHome(.5);
        AssertUI(modal==0,"reshow stage after an interrupted reveal");
        Console.WriteLine("PASS interrupted pack and locked file retry");
    }
}
internal sealed partial class Cat
{
    internal int HeadOnStage(){
        int count=0;
        for(int y=yMin;y<=yMax;y++)for(int x=xMin;x<=xMax;x++){
            int id=parts[y*w+x];if(id>=HBase&&id<=HGlow)count++;
        }
        return count;
    }
    internal RectangleF CheckBounds(float cx,float cy,float scale){
        var b=new RectangleF(cx+(xMin/(float)samples-X0)*scale,cy+(yMin/(float)samples-Y0)*scale,(xMax-xMin)*scale/samples,(yMax-yMin)*scale/samples);
        return b;
    }
}

// Exercise the production form hierarchy and the application callback against
// an isolated desktop profile. No global hotkeys, real tray, mouse hook or
// autostart change. Nothing is shown in the interactive desktop work area.
partial class DesktopCat
{
    internal DesktopCat(string profile){
        watchedSessions=new string[0]; // Never touch an unrelated interactive desktop session.
        config=Path.Combine(profile,"settings.txt");
        icon=(Icon)SystemIcons.Application.Clone();
        effects=new Effects(true);Outfits.Load(profile);CardCloset.Live=new CardCloset(profile);
        ConnectPartners();LoadOptions();
        // The hidden Studio must cover a cold start without making a real
        // network request, even when the host is running on an offline CI VM.
        companionPacks=new CompanionPacks(profile);
        rewardClock=new PackDayClock(clock,false);
    }
    static void VerifyWindow(bool v,string msg){CardStudioChecks.Check(v,msg);}
    static int Handles(){
        using(var proc=Process.GetCurrentProcess())return proc.HandleCount;
    }
    internal void SavedPreferencesTest(string dest)
    {
        PrepareHomePage();
        VerifyWindow(studio.Lounge!=null,"restored Studio");
        studio.OpenHiddenForTest(BuildStudioState(1),1);
        studio.Lounge.SavedPreferencesCheck(dest);
        studio.HidePanel();
    }
    bool CheckLimit(bool enabled,int hz=FrameLimit.Default)
    {
        return frameLimit.Enabled==enabled && frameLimit.Hz==hz;
    }
    internal static void TestDisplayProfile(string folder)
    {
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"settings.txt");
        const string baseline="0,1,35,1,0,1,0,1,1,1,0,0,0,1,2,0,0,1,4,1";
        File.WriteAllText(file,baseline);
        using(var first=new DesktopCat(folder)){
            VerifyWindow(first.petTransparency==0 && first.FadePet(255)==255,"default companion stays opaque");
            first.SetComfort("frameRate",144);
            first.SetComfort("petFade",45);
            VerifyWindow(first.FadePet(0)==0 && first.FadePet(198)==109,"respect hiding and trail strength");
        }
        using(var again=new DesktopCat(folder)){
            VerifyWindow(again.petTransparency==45 && again.FadePet(255)==140 &&
                again.BuildStudioState(1).PetTransparency==45,"saved companion transparency");
            VerifyWindow(again.CheckLimit(true,144),"saved rate independent of opacity");
            again.SetComfort("frameRate",0);
            again.SetComfort("fadeDelay",3);
            var tick=new Input{pointer=new Point(80,90),time=1,dt=.04};
            again.TrackPetFade(tick);
            VerifyWindow(again.FadePet(255)==255,"a stationary pointer stays opaque");
            for(int i=0;i<4;i++){tick.pointer.X+=2;tick.time+=tick.dt;again.TrackPetFade(tick);}
            VerifyWindow(again.FadePet(255)==140,"mouse movement fades");
            tick.time+=2.98;again.TrackPetFade(tick);
            VerifyWindow(again.FadePet(255)==140,"honour idle delay");
            tick.time+=.04;again.TrackPetFade(tick);
            VerifyWindow(again.FadePet(255)>140 && again.FadePet(255)<255,"restore gradually");
            for(int i=0;i<8;i++){tick.time+=tick.dt;again.TrackPetFade(tick);}
            VerifyWindow(again.FadePet(255)==255,"restore after inactivity");
            again.reducedMotion=true;tick.scroll=120;again.TrackPetFade(tick);
            VerifyWindow(again.FadePet(255)==140,"wheel and reduced motion");
        }
        using(var restored=new DesktopCat(folder)){
            VerifyWindow(restored.petFadeDelay==3 && restored.petTransparency==45,"activity delay saved");
            VerifyWindow(restored.CheckLimit(false,144),"auto preserves chosen rate");
        }
        File.WriteAllText(file,baseline+",1");
        using(var old=new DesktopCat(folder))
            VerifyWindow(old.CheckLimit(true) && old.petTransparency==0,"old rate flag");
        File.WriteAllText(file,baseline+",45");
        using(var old=new DesktopCat(folder))
            VerifyWindow(old.CheckLimit(false) && old.petTransparency==45,"standalone opacity profile");
        File.WriteAllText(file,baseline+",1,60");
        using(var old=new DesktopCat(folder))
            VerifyWindow(old.CheckLimit(true,60) && old.petTransparency==0,"standalone rate profile");
        File.WriteAllText(file,baseline+",1,201,99,12");
        using(var bad=new DesktopCat(folder))
            VerifyWindow(bad.CheckLimit(false) && bad.petTransparency==0 && bad.petFadeDelay==0,"invalid values ignored");
        File.WriteAllText(file,baseline+",1,oops,35,5");
        using(var damaged=new DesktopCat(folder))
            VerifyWindow(damaged.CheckLimit(false) && damaged.petTransparency==35 && damaged.petFadeDelay==5 &&
                damaged.guide.KeepClear,"broken frame rate does not discard other options");
        Console.WriteLine("PASS  companion opacity, delayed recovery, hiding and profile migration");
    }
    static void TestTrayGesture(){
        // Dispatch the same WinForms notifications without installing a real icon.
        using(var icon=new NotifyIcon()){
            int toggles=0;
            AttachStudioShortcut(icon,delegate{toggles++;});
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var down=typeof(NotifyIcon).GetMethod("WmMouseDown",flags);
            var up=typeof(NotifyIcon).GetMethod("WmMouseUp",flags);
            foreach(int count in new[]{1,2,1}){
                down.Invoke(icon,new object[]{new Message(),MouseButtons.Left,count});
                up.Invoke(icon,new object[]{new Message(),MouseButtons.Left});
                if(count==2)VerifyWindow(toggles==1,"tray double click toggled twice");
            }
            VerifyWindow(toggles==2,"single click and subsequent separate click");
        }
    }
    internal void TestEmbeddedStudio(string dest){
        TestTrayGesture();
        var recipes=StudioRecipes();
        VerifyWindow(ReferenceEquals(recipes,StudioRecipes()),"reuse recipes on Studio reopen");
#if PAW_PACKS
        PawCatalog.Publish(PawCatalog.Current);
        VerifyWindow(!ReferenceEquals(recipes,StudioRecipes())&&recipes.Entries.Count==StudioRecipes().Entries.Count,
            "reload recipes when packs are republished");
#endif
        var folder=Path.GetDirectoryName(config);
        int baseline=0,after=0;
        string snapshot=File.ReadAllText(PartnerFile),settings=File.ReadAllText(config);
        for(int n=0;n<9;n++){
            PrepareHomePage();var page=studio.Lounge;
            VerifyWindow(page!=null&&page.Parent==studio&&!page.TopLevel,"must be a single window");
            studio.OpenHiddenForTest(BuildStudioState(1),n%3==0?1:n%3==1?.8f:1.25f);
            VerifyWindow(page.Visible&&page.ClientSize==studio.ClientSize,"child fitted");
            VerifyWindow(studio.IsHomeTest(),"only child clock is active");
            var draft=page.TestSession;
            if(n==0){
                VerifyWindow(!studio.PendingAtLaunch,"fresh home should have no draft");
                VerifyWindow(companionPacks.Phase==PackPhase.Checking&&draft.Album.Banked==0,"cold host before calibration");
                page.CheckClockBeforeSync();
                rewardClock.Accept(new DateTime(2026,12,30,1,0,0,DateTimeKind.Utc),clock.ElapsedMilliseconds);
                int added=companionPacks.Pulse(rewardClock.At(clock.ElapsedMilliseconds),clock.ElapsedMilliseconds,0,true);
                page.PackRefresh(added>0);
                VerifyWindow(added==1&&draft.Album.Banked==1,"async first grant while Studio is open");
                page.InspectHiddenWindow(dest);
                VerifyWindow(studio.PendingAtLaunch,"protect draft when reopened from tray");
                ReopenCardLab();VerifyWindow(studio.Lounge==page&&studio.Visible,"no duplicate editor");
                VerifyWindow(snapshot==File.ReadAllText(PartnerFile)&&settings==File.ReadAllText(config),"preview wrote desktop settings");
                var name=Path.Combine(folder,"closet.v2");
                foreach(var path in new[]{config,PartnerFile,name}){
                    using(File.Open(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                        VerifyWindow(!string.IsNullOrEmpty(UseStudioFit(draft)),"write should be blocked");
                        VerifyWindow(studio.Visible&&draft.Changed,"failed apply keeps preview");
                    }
                }
                VerifyWindow(snapshot==File.ReadAllText(PartnerFile)&&settings==File.ReadAllText(config),"blocked apply altered files");
                page.ApplyHidden();
                VerifyWindow(!studio.Visible&&studio.Lounge==null,"normal application closes Studio");
                VerifyWindow(page.IsDisposed,"form not released on accepted fit");
                VerifyWindow(saved&&roster.Current.Id==0,"accepted role");
                var reloaded=new CardCloset(folder);
                var album=new CardBook(folder,new Random());
                var current=reloaded.Current(album,0);
                VerifyWindow(current.Number<0&&reloaded.NativeAlias(current)=="煤球"&&reloaded.Outfit(current).CardHead==1,
                    "native name and outfit on disk");
                CardCloset.Live=reloaded;
            }else if(n==1){
                VerifyWindow(draft.Active.Title=="煤球"&&draft.Active.Look.CardHead==1&&!draft.Changed,"reopen applied outfit");
                var c=draft.Album.Cards.Find(x=>x.Kind==RewardKind.Pet);draft.Change(draft.Get(c));draft.Rename("黑糖");
                var cardPath=Path.Combine(folder,"album.v2");
                using(var file=File.Open(cardPath,FileMode.Open,FileAccess.Read,FileShare.None))
                    VerifyWindow(!string.IsNullOrEmpty(UseStudioFit(draft))&&studio.Visible,"rename lock protects desktop");
                page.ApplyHidden();
                VerifyWindow(!studio.Visible&&new CardBook(folder,new Random()).Cards[c.Number-1].Nick=="黑糖","numbered rename saved");
            }else if(n==2){
                VerifyWindow(draft.Active.Title=="黑糖"&&draft.Active.Who.Number==draft.Album.Cards.Find(x=>x.Kind==RewardKind.Pet).Number,"numbered card restored");
                draft.Change(draft.Get(PetCard.Native(18)));
                page.ApplyHidden();VerifyWindow(!studio.Visible&&roster.Current.Id==18,"dog applied");
            }else if(n==7){
                // A close can be delivered by a nested UI message during a render.
                // Keep drawing resources alive until the outer frame unwinds.
                page.CloseDuringFrame(studio.HidePanel);
            }else{
                VerifyWindow(roster.Current.Id==18&&draft.Active.Who.Id==18&&!draft.Changed,"dog restored");
                if(n==6)page.CheckParentKeyboard(true);
                page.HiddenCycle(dest,n);studio.HomeOption("settings");studio.ScaleOptionsCheck(dest,n);
                if(n==6)page.CheckParentKeyboard(false);
                studio.HidePanel();
            }
            VerifyWindow(studio.Lounge==null&&page.IsDisposed,"detached home disposed");
            Application.DoEvents();
            if(n==3||n==8){
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                if(n==3)baseline=Handles();else after=Handles();
            }
        }
        Console.WriteLine("PASS real WinForms hierarchy + apply/reopen, locks and disposal, handle counts {0} -> {1}",baseline,after);
        VerifyWindow(after<baseline+38,"reopen handle growth");
    }
}
sealed partial class StudioWindow
{
    protected override bool ShowWithoutActivation {get{return true;}}
    void PreferenceFrame(string path,string file)
    {
        CardStudioChecks.Check(IsPreferences&&Visible&&!Lounge.Visible,"preferences must stay in the Studio host");
        using(var b=new Bitmap(ClientSize.Width,ClientSize.Height)){
            using(var g=Graphics.FromImage(b)){
                g.ScaleTransform(dpi,dpi);
                RenderTo(g,false,true);
            }
            if(path!=null&&file!=null)b.Save(Path.Combine(path,file+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        CardStudioChecks.Check(!zones.Exists(z=>z.Tag=="tab"||z.Tag=="preferences"||z.Tag=="place"),
            "legacy navigation in "+file);
        foreach(var z in zones){
            CardStudioChecks.Check(z.Rect.Left>=0&&z.Rect.Top>=0&&z.Rect.Right<=LogicalW&&z.Rect.Bottom<=LogicalH,
                "control outside Studio: "+z.Tag);
        }
    }
    void PrefClick(string tag,int id)
    {
        int i=zones.FindIndex(z=>z.Tag==tag&&z.Index==id);
        CardStudioChecks.Check(i>=0,"missing in Studio: "+tag+"/"+id);
        RectangleF r=zones[i].Rect;
        var pos=new Point((int)((r.X+r.Width/2)*dpi),(int)((r.Y+r.Height/2)*dpi));
        string actual;int key;
        CardStudioChecks.Check(FindZone(pos,out actual,out key)&&tag==actual&&id==key,"obstructed "+tag);
        var click=new MouseEventArgs(MouseButtons.Left,1,pos.X,pos.Y,0);
        OnMouseMove(click);OnMouseDown(click);OnMouseUp(click);
    }
    void PrefCheckPage(string path,int pageId,string label,string commands)
    {
        PrefClick("pref",pageId);
        PreferenceFrame(path,label);
        CardStudioChecks.Check(settingsTab==pageId,"wrong pane "+label);
        foreach(string key in commands.Split(' '))CardStudioChecks.Check(zones.Exists(z=>z.Tag==key),label+" lacks "+key);
        if(pageId==PrefMode){
            var original=Selection;
            for(int mode=0;mode<4;mode++){
                PrefClick("prefMode",mode);PreferenceFrame(path,label+"-"+mode);
                CardStudioChecks.Check(mode==0?Selection.Spot==Partner.Smart:mode==1?Selection.Spot==Partner.Classic:
                    mode==2?Selection.Spot==Partner.Playful:Selection.Fixed,"follow mode mapping "+mode);
                if(mode==0)CardStudioChecks.Check(zones.Exists(z=>z.Tag=="findSpace")&&zones.Exists(z=>z.Tag=="distance"),"smart controls");
            }
            PrefClick("spot",2);PreferenceFrame(null,null);
            CardStudioChecks.Check(Selection.Spot==2,"corner");
            PrefClick("pin",0);
            CardStudioChecks.Check(pinAt>0,"start pin");
            Message msg=new Message();
            ProcessCmdKey(ref msg,Keys.Escape);
            CardStudioChecks.Check(pinAt==0&&settingsTab==PrefMode,"cancel pin in place");
            PrefClick("size",original.Size==2?0:2);PreferenceFrame(null,null);
            CardStudioChecks.Check(HasPendingEdit&&zones.Exists(z=>z.Tag=="apply"),"desktop change surfaced");
            drafts[family]=original;ResetStage();
        }
        if(pageId==PrefMoves){
            PrefClick("prefTool",1);PreferenceFrame(path,"27-style");
            CardStudioChecks.Check(settingsTab==PrefLook&&activeTab==0,"styles page");
            PrefClick("lookCurrent",0);PreferenceFrame(path,"27-style-detail");
            PrefClick("lookAll",0);PreferenceFrame(null,null);
            PrefClick("prefTool",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(settingsTab==PrefMoves&&activeTab==2,"actions page");
        }
        if(pageId==PrefDisplay)VerifyDisplayPage(path);
        if(pageId==PrefTalk)VerifyTalkPage(path);
        if(pageId==PrefGuard){
            if(Lounge.DailyMode){
                bool enabled=Lounge.PackNotices;
                PrefClick("packPrompt",0);PreferenceFrame(null,null);
                CardStudioChecks.Check(Lounge.PackNotices!=enabled,"desktop pack toggle");
                PrefClick("packPrompt",0);PreferenceFrame(null,null);
                CardStudioChecks.Check(Lounge.PackNotices==enabled,"desktop prompt restore");
            }
            Message msg=new Message();
            ProcessCmdKey(ref msg,Keys.Escape);
        }else PrefClick("prefBack",0);
        PreferenceFrame(null,null);
        CardStudioChecks.Check(settingsTab==PrefHome,"return to settings");
    }
    void VerifyTalkPage(string path)
    {
        var original=current;
        var probe=CheckTalk;
        var change=TalkChange;
        int requests=0,edits=0,previews=0,cancels=0,clears=0;
        const string sample="local-test-key";
        try{
            CardStudioChecks.Check(!current.TalkOn&&!current.TalkReady&&talkFields!=null,"AI speech starts off");
            var fields=talkFields;
            CardStudioChecks.Check(fields.Length==3&&fields[2].UseSystemPasswordChar&&!zones.Exists(z=>z.Tag=="talkOn"||z.Tag=="talkTry"),
                "no unverified toggle or plain key");
            CheckTalk=(url,model,key)=>{
                CardStudioChecks.Check(key==sample&&url=="https://provider.invalid/v1"&&model=="mock","probe settings");
                ++requests;current.TalkStatus=CompanionTalk.Status.Checking;
            };
            TalkChange=(command,id)=>{
                if(command=="talkTry"){
                    previews++;current.TalkStatus=CompanionTalk.Status.Checking;return;
                }
                if(command=="talkCancel"){
                    cancels++;current.TalkStatus=CompanionTalk.Status.None;return;
                }
                if(command=="talkClear"){
                    CardStudioChecks.Check(current.TalkSample==""&&current.TalkStatus==CompanionTalk.Status.None,"clear the view before notifying the host");
                    clears++;return;
                }
                if(command=="talkOn")current.TalkOn=!current.TalkOn;
                else if(command=="talkHold")current.TalkHold=CompanionTalk.Durations[id];
                else if(command=="talkInterval")current.TalkInterval=CompanionTalk.Intervals[id];
                else if(command!="talkForget")throw new InvalidDataException(command);
                edits++;
            };
            fields[0].Text="https://other.invalid";fields[2].Text=sample;
            fields[0].Text="https://provider.invalid/v1";
            CardStudioChecks.Check(fields[2].TextLength==0&&!fields[2].CanUndo,"no credential transfer to another address");
            fields[1].Text="mock";fields[2].Text=sample;
            PrefClick("talkCheck",0);
            Dispatch("talkCheck",0);
            PreferenceFrame(null,null);
            CardStudioChecks.Check(requests==1&&!current.TalkOn&&!fields[2].CanUndo&&fields[2].TextLength==0
                &&!fields[0].Enabled&&!zones.Exists(z=>z.Tag=="talkCheck"||z.Label.Contains(sample)),"single explicit masked probe");
            current.TalkReady=true;current.TalkHost="provider.invalid";current.TalkModel="mock";
            current.TalkStatus=CompanionTalk.Status.Connected;
            SyncState(current);
            PreferenceFrame(path,"23-talk-saved");
            CardStudioChecks.Check(fields[2].IsDisposed&&talkFields==null&&edits==0&&!current.TalkOn,"safe probe completion");
            PrefClick("talkTry",0);Dispatch("talkTry",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(previews==1&&!current.TalkOn&&zones.Exists(z=>z.Tag=="talkCancel")&&!zones.Exists(z=>z.Tag=="talkTry"),
                "only one preview request while disabled");
            PrefClick("talkCancel",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(cancels==1&&zones.Exists(z=>z.Tag=="talkTry"),"preview can be cancelled and retried");
            focus=zones.FindIndex(z=>z.Tag=="talkTry");
            var keyMessage=new Message();
            ProcessCmdKey(ref keyMessage,Keys.Enter);
            CardStudioChecks.Check(previews==2&&current.TalkStatus==CompanionTalk.Status.Checking,"preview by keyboard");
            current.TalkStatus=CompanionTalk.Status.Connected;
            current.TalkSample="今天的云朵像一团软绵绵的毛线。";
            PreferenceFrame(path,"23-talk-preview");
            var preview=AccessibilityObject.GetChild(ChildIndex(focus));
            CardStudioChecks.Check(preview.Role==AccessibleRole.PushButton&&preview.Description.Contains(current.TalkSample)
                &&preview.Description.Contains(TalkTryNote)&&!preview.Description.Contains(sample)&&!current.TalkOn&&edits==0,
                "readable preview without enabling scheduled requests");
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(clears==1&&current.TalkSample=="","leaving removes preview");
            PrefClick("pref",PrefTalk);PreferenceFrame(null,null);
            PrefClick("talkInterval",2);PrefClick("talkHold",2);
            PrefClick("talkOn",0);
            current.TalkStatus=CompanionTalk.Status.None;
            PreferenceFrame(path,"23-talk-enabled");
            CardStudioChecks.Check(current.TalkOn&&current.TalkHold==8&&current.TalkInterval==600&&edits==3,"speech controls");
            PrefClick("talkTry",0);PreferenceFrame(null,null);
            ProcessCmdKey(ref keyMessage,Keys.Escape);PreferenceFrame(null,null);
            CardStudioChecks.Check(previews==3&&cancels==2&&current.TalkOn&&edits==3,"leaving cancels a preview and preserves the schedule");
            PrefClick("pref",PrefTalk);PreferenceFrame(null,null);
            PrefClick("talkOn",0);PrefClick("talkForget",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(!current.TalkOn&&edits==4,"first click must not delete");
            PrefClick("talkForget",0);
            CardStudioChecks.Check(edits==5,"confirm deletion");
        }finally{
            original.TalkReady=original.TalkOn=false;
            original.TalkHost=original.TalkModel=original.TalkSample="";
            original.TalkInterval=300;original.TalkHold=5;
            original.TalkStatus=CompanionTalk.Status.None;
            CheckTalk=probe;TalkChange=change;
            SyncState(original);
            PreferenceFrame(null,null);
        }
    }
    void VerifyDisplayPage(string path)
    {
        var old=ComfortChanged;
        int transparency=current.PetTransparency,delay=current.PetFadeDelay;
        var oldLimit=current.Limit;
        int writes=0;
        try{
            ComfortChanged=(key,id)=>{
                if(key=="petFade")current.PetTransparency=id;
                else if(key=="fadeDelay")current.PetFadeDelay=id;
                else if(key=="frameRate")current.Limit=new FrameLimit(id==0?current.Limit.Hz:id,id!=0);
                else throw new InvalidOperationException(key);
                writes++;
            };
            current.PetTransparency=current.PetFadeDelay=0;
            PreferenceFrame(null,null);
            CardStudioChecks.Check(!zones.Exists(z=>z.Tag=="fadeSeconds"),"hide delay by default");
            int fadeY=(int)Math.Round((petFadeTrack.Y+4)*dpi);
            int fadeX=(int)Math.Round((petFadeTrack.X+petFadeTrack.Width/2)*dpi);
            var half=new MouseEventArgs(MouseButtons.Left,1,fadeX,fadeY,0);
            var end=new MouseEventArgs(MouseButtons.Left,1,fadeX+1000,fadeY,0);
            OnMouseDown(half);OnMouseMove(end);
            CardStudioChecks.Check(DisplayFade==90 && writes==0,"preview without disk writes");
            Message msg=new Message();
            ProcessCmdKey(ref msg,Keys.Escape);
            CardStudioChecks.Check(DisplayFade==0 && writes==0 && settingsTab==PrefDisplay,"Esc cancels drag in place");
            OnMouseDown(half);OnMouseMove(end);Capture=false;
            CardStudioChecks.Check(DisplayFade==0 && writes==0,"capture loss cancels drag");
            OnMouseDown(half);OnMouseMove(end);OnMouseUp(half);
            CardStudioChecks.Check(DisplayFade==45 && writes==1,"save only once at release");
            var reader=AccessibilityObject.GetChild(ChildIndex(focus));
            CardStudioChecks.Check(reader.Role==AccessibleRole.Slider && reader.Value=="45","opacity accessible value");
            ProcessCmdKey(ref msg,Keys.End);ProcessCmdKey(ref msg,Keys.PageDown);ProcessCmdKey(ref msg,Keys.Right);
            CardStudioChecks.Check(DisplayFade==81,"opacity keyboard");
            reader.Value="45";
            PrefClick("fadeActive",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(current.PetFadeDelay==3 && zones.FindAll(z=>z.Tag=="fadeSeconds").Count==4,"delay choices");
            int initial=writes;
            var track=zones.Find(z=>z.Tag=="frameRate").Rect;
            var rate=new MouseEventArgs(MouseButtons.Left,1,(int)Math.Round(RateX(144)*dpi),(int)((track.Y+12)*dpi),0);
            OnMouseDown(rate);OnMouseMove(end);
            CardStudioChecks.Check(DisplayHz==200 && writes==initial,"rate preview");
            ProcessCmdKey(ref msg,Keys.Escape);
            CardStudioChecks.Check(writes==initial && settingsTab==PrefDisplay && dragHz==0,"cancel rate without leaving settings");
            OnMouseDown(rate);OnMouseMove(end);OnMouseUp(rate);
            CardStudioChecks.Check(DisplayHz==144 && writes==initial+1,"one frame rate change");
            var rateReader=AccessibilityObject.GetChild(ChildIndex(focus));
            CardStudioChecks.Check(rateReader.Role==AccessibleRole.Slider && rateReader.Value=="144","rate accessible value");
            ProcessCmdKey(ref msg,Keys.PageDown);ProcessCmdKey(ref msg,Keys.Right);
            CardStudioChecks.Check(DisplayHz==135,"rate keyboard");
            rateReader.Value="144";
            PrefClick("frameAuto",0);
            CardStudioChecks.Check(!current.Limit.Enabled && DisplayHz==144,"auto keeps the limit");
            PrefClick("frameAuto",0);
            CardStudioChecks.Check(current.Limit.Enabled && DisplayHz==144,"restore the limit");
            PrefClick("fadeSeconds",2);PreferenceFrame(path,"21-display-active");
            CardStudioChecks.Check(current.PetFadeDelay==5 && DisplayFade==45,"choose idle delay");
            PrefClick("fadeActive",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(current.PetFadeDelay==0 && !zones.Exists(z=>z.Tag=="fadeSeconds"),"disable delay");
        }finally{
            ComfortChanged=old;current.PetTransparency=transparency;current.PetFadeDelay=delay;
            current.Limit=oldLimit;dragHz=0;dragFade=-1;Capture=false;
        }
    }
    internal void CheckNewPreferences(string path){
        PreferenceFrame(path,"19-settings");
        CardStudioChecks.Check(zones.FindAll(z=>z.Tag=="pref").Count==9,"settings entry count");
        PrefCheckPage(path,PrefMode,"20-follow","prefMode size try");
        PrefCheckPage(path,PrefGuard,"21-guard","fullscreen captureHide keepClear dragGuard markClick overText");
        PrefCheckPage(path,PrefDisplay,"21-display","petFade fadeActive frameRate frameAuto rateStep bodyOutline reduce");
        PrefCheckPage(path,PrefPointer,"22-pointer","cursor cursorImport laserTrail toyReaction yarn");
        PrefCheckPage(path,PrefSound,"23-audio","mute vol listen lang");
        PrefCheckPage(path,PrefTalk,"23-talk","talkField talkCheck");
        PrefCheckPage(path,PrefKeys,"24-keys","studioKey middleKey pauseKey");
        PrefCheckPage(path,WindowsPage,"25-system","quit");
        CardStudioChecks.Check(startupEntry!=null,"startup entry read on demand");
        PrefCheckPage(path,PrefMoves,"26-actions","prefTool");
        VerifyPreferenceBindings();
        CardStudioChecks.Check(!HasPendingEdit,"leaked settings draft");
        PrefClick("cards",0);
        CardStudioChecks.Check(IsHomeTest(),"return to home control");
    }
    internal void SavedOptionsPhotos(string path)
    {
        PreferenceFrame(path,"00-settings");
        PrefClick("pref",PrefSound);PreferenceFrame(path,"00-sound");
        PrefClick("prefBack",0);PreferenceFrame(null,null);
        PrefClick("pref",PrefMoves);PreferenceFrame(path,"00-actions");
        PrefClick("cards",0);
    }
    internal void ScaleOptionsCheck(string path,int n)
    {
        PreferenceFrame(path,n<6?"28-settings-"+n:null);
        PrefClick("pref",PrefMode);PreferenceFrame(path,n<6?"29-follow-"+n:null);
        PrefClick("prefBack",0);PreferenceFrame(null,null);
        PrefClick("pref",PrefDisplay);PreferenceFrame(path,n<6?"30-display-"+n:null);
        PrefClick("prefBack",0);PreferenceFrame(null,null);
        // A small desktop or a DPI transition can constrain the real HWND
        // after the requested size has already been recorded.
        if(n==8){ClientSize=new Size(900,590);PreferenceFrame(null,null);}
        PrefClick("pref",PrefTalk);PreferenceFrame(path,n<6||n==8?"31-talk-"+n:null);
        for(int i=0;i<talkFields.Length;i++){
            var field=talkFields[i];
            var hit=zones.Find(z=>z.Tag=="talkField"&&z.Index==i).Rect;
            var zone=new RectangleF(hit.Left*dpi,hit.Top*dpi,hit.Width*dpi,hit.Height*dpi);
            CardStudioChecks.Check(ClientRectangle.Contains(field.Bounds)&&zone.Contains(field.Bounds),
                "AI speech input outside scaled Studio "+n+" client "+ClientSize+" field "+field.Bounds+" scale "+dpi);
        }
        var keyField=talkFields[2];keyField.Text="discard";
        PrefClick("prefBack",0);PreferenceFrame(null,null);
        CardStudioChecks.Check(talkFields==null&&keyField.IsDisposed,"leaving speech must retire inputs");
        if(n==8)VerifySmallTalkPreview(path);
        PrefClick("pref",PrefGuard);PreferenceFrame(null,null);
        Message msg=new Message();
        ProcessCmdKey(ref msg,Keys.Escape);
        PreferenceFrame(null,null);
        ProcessCmdKey(ref msg,Keys.Escape);
        CardStudioChecks.Check(IsHomeTest(),"escape from settings root");
    }
    void VerifySmallTalkPreview(string path)
    {
        var size=ClientSize;
        int language=current.Lang;
        try{
            ClientSize=new Size(689,455); // 70% of the logical Studio surface.
            current.TalkReady=true;current.TalkHost="provider.invalid";current.TalkModel="mock";
            PreferenceFrame(null,null);PrefClick("pref",PrefTalk);
            for(int i=0;i<5;i++){
                current.Lang=i;
                current.TalkStatus=CompanionTalk.Status.Connected;
                current.TalkSample=Speech("我把今天的阳光藏进了尾巴尖，等到夜晚再轻轻抖落一地暖洋洋的小星星。|我把今天的陽光藏進了尾巴尖，等到夜晚再輕輕抖落一地暖洋洋的小星星。|I tucked a little sunshine into my tail for a rainy day.|しっぽの先にお日さまの光を少しだけしまっておいたよ。|꼬리 끝에 햇살을 조금 담아 뒀어요.");
                SyncState(current);PreferenceFrame(path,"31-talk-preview-"+i);
                var button=zones.Find(z=>z.Tag=="talkTry");
                var forget=zones.Find(z=>z.Tag=="talkForget");
                CardStudioChecks.Check(!String.IsNullOrEmpty(button.Label)&&!String.IsNullOrEmpty(forget.Label)
                    &&!button.Rect.IntersectsWith(forget.Rect),"scaled preview and forget controls "+i);
                current.TalkSample="";
                var notices=new HashSet<string>();
                foreach(var status in new[]{CompanionTalk.Status.Timeout,CompanionTalk.Status.NotFound,CompanionTalk.Status.Unusable}){
                    current.TalkStatus=status;
                    CardStudioChecks.Check(TalkNotice().Length>0&&notices.Add(TalkNotice()),"distinct speech failure notice "+i);
                }
            }
        }finally{
            ClientSize=size;
            current.Lang=language;current.TalkReady=false;current.TalkStatus=CompanionTalk.Status.None;
            current.TalkHost=current.TalkModel=current.TalkSample="";
            SyncState(current);
            PreferencePage(PrefHome);PreferenceFrame(null,null);
        }
    }
    void VerifyPreferenceBindings()
    {
        // Replace the real system commands so these clicks never register
        // a shortcut, modify Windows, replace a pointer or change the profile.
        var oldComfort=ComfortChanged;var oldVolume=VolumePicked;
        var oldChoice=CursorPicked;var oldPrivacy=CaptureHideToggled;
        var oldOutline=OutlineChanged;bool outline=Cat.BodyOutline;
        var calls=new List<string>();
        try{
            ComfortChanged=(tag,id)=>calls.Add(tag+"/"+id);
            VolumePicked=id=>calls.Add("volume/"+id);
            CursorPicked=id=>calls.Add("cursor/"+id);
            CaptureHideToggled=()=>calls.Add("hide");
            OutlineChanged=()=>calls.Add("outline");
            PrefClick("pref",PrefKeys);PreferenceFrame(null,null);
            PrefClick("studioKey",0);PrefClick("middleKey",0);PrefClick("pauseKey",2);
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            PrefClick("pref",PrefSound);PreferenceFrame(null,null);
            PrefClick("vol",2);PrefClick("prefBack",0);PreferenceFrame(null,null);
            PrefClick("pref",PrefDisplay);PreferenceFrame(null,null);PrefClick("reduce",0);
            PrefClick("bodyOutline",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(Cat.BodyOutline!=outline,"outline must be live");
            PrefClick("bodyOutline",0);PrefClick("prefBack",0);PreferenceFrame(null,null);
            PrefClick("pref",PrefPointer);PreferenceFrame(null,null);PrefClick("cursor",1);
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            PrefClick("pref",PrefGuard);PreferenceFrame(null,null);
            PrefClick("captureHide",0);PrefClick("overText",2);
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(String.Join(",",calls)=="studioKey/0,middleKey/0,pauseKey/2,volume/2,reduce/0,outline,outline,cursor/1,hide,overText/2","wrong command bindings");
            // Verify the accessibility route follows the same breadcrumb.
            Message msg=new Message();
            ProcessCmdKey(ref msg,Keys.Control|Keys.Tab);
            PreferenceFrame(null,null);
            CardStudioChecks.Check(settingsTab==PrefMode,"cycle from settings home");
            var original=Selection;
            PrefClick("prefMode",1);PreferenceFrame(null,null);
            PrefClick("guardPage",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(settingsTab==PrefGuard,"jump to guard");
            ProcessCmdKey(ref msg,Keys.Escape);PreferenceFrame(null,null);
            CardStudioChecks.Check(settingsTab==PrefMode,"return to original follow section");
            drafts[family]=original;ResetStage();
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            int i=zones.FindIndex(z=>z.Tag=="pref"&&z.Index==PrefPointer);
            var reader=AccessibilityObject.GetChild(ChildIndex(i));
            CardStudioChecks.Check(reader!=null&&reader.Name.StartsWith(PrefTitle(PrefPointer)),"settings accessibility");
            reader.DoDefaultAction();PreferenceFrame(null,null);
            CardStudioChecks.Check(settingsTab==PrefPointer,"activate by accessible name");
            PrefClick("prefBack",0);PreferenceFrame(null,null);
            CardStudioChecks.Check(previewOnPlinth&&zones.Exists(z=>z.Tag=="prefPet"),"preserve Studio portrait");
        }finally{
            ComfortChanged=oldComfort;VolumePicked=oldVolume;CursorPicked=oldChoice;
            CaptureHideToggled=oldPrivacy;Cat.BodyOutline=outline;OutlineChanged=oldOutline;
        }
    }
    internal void ChangeOptionsForTest(bool apply){
        if(!apply){drafts[family].Size=Selection.Size==0?1:0;ResumeHome(false);}
        else Confirm();
    }
    internal bool IsHomeTest(){return homeShowing&&!stageTimer.Enabled&&Lounge.ClientSize==ClientSize;}
    internal void RouteTestWheel(MouseEventArgs e){OnMouseWheel(e);}
    internal bool RouteTestKey(Control source,Keys key){
        var msg=Message.Create(source.Handle,0x100,(IntPtr)(key&Keys.KeyCode),IntPtr.Zero);
        return ProcessCmdKey(ref msg,key);
    }
    internal void OpenHiddenForTest(State s,float sc){
        BeginDraft(s);ShowInTaskbar=false;TopMost=false;
        ClientSize=new Size((int)(1080*sc),(int)(720*sc));
        Location=new Point(-26300,-25400);dpi=ClientSize.Width/LogicalW;
        stageReset=true;StepPreview(.016);Show();Lounge.Unpark();Application.DoEvents();
    }
}
internal sealed partial class CardRoom
{
    internal void CheckParentKeyboard(bool checkSearch){
        Snapshot(null,null);
        parentStudio.ActiveControl=null;
        parentStudio.Focus();
        AssertUI(!ContainsFocus&&parentStudio.ActiveControl==null,"parent owns keyboard focus");
        tabStopKey="";
        AssertUI(parentStudio.RouteTestKey(parentStudio,Keys.Tab)&&tabStopKey!="",
            checkSearch?"Tab on first open":"Tab after returning from settings");
        if(!checkSearch)return;
        double beforeWheel=turnTarget;
        var scroll=new HandledMouseEventArgs(MouseButtons.None,0,500,300,120);
        parentStudio.RouteTestWheel(scroll);
        AssertUI(scroll.Handled&&Math.Abs(turnTarget-beforeWheel-.4)<.0001,"host wheel routed once to home");
        scroll=new HandledMouseEventArgs(MouseButtons.None,0,500,300,-120);
        OnMouseWheel(scroll);
        AssertUI(scroll.Handled&&Math.Abs(turnTarget-beforeWheel)<.0001,"child wheel consumed before bubbling");
        AssertUI(parentStudio.RouteTestKey(parentStudio,Keys.Control|Keys.F)&&editing=="search"&&homeEdit.Visible,
            "Ctrl+F from host opens search");
        homeEdit.Text="小黑";
        // A bubbled key from the editor must never run the page shortcut again.
        parentStudio.RouteTestKey(homeEdit,Keys.Escape);
        AssertUI(editing=="search"&&homeEdit.Visible&&homeEdit.Text=="小黑","host leaves editor keystrokes alone");
        var msg=Message.Create(homeEdit.Handle,0x100,(IntPtr)Keys.Escape,IntPtr.Zero);
        AssertUI(ProcessCmdKey(ref msg,Keys.Escape)&&editing==""&&!homeEdit.Visible&&Visible&&drawer!=0,
            "one Escape closes only the search editor");
        RunHome("collapse");StepHome(.65);
    }
    internal void CloseDuringFrame(Action close){
        bool fired=false;
        Paint+=delegate{
            if(fired)return;
            fired=true;close();
            CardStudioChecks.Check(!IsDisposed&&renderer!=null&&session!=null,"released an in-flight Studio frame");
        };
        using(var bmp=new Bitmap(1080,720))
        using(var g=Graphics.FromImage(bmp))
        using(var ev=new PaintEventArgs(g,new Rectangle(0,0,1080,720)))OnPaint(ev);
        CardStudioChecks.Check(fired&&IsDisposed&&renderer==null&&session==null,"deferred page cleanup");
    }
    internal StudioSession TestSession {get{return session;}}
    internal void SavedPreferencesCheck(string path)
    {
        Snapshot(null,null);Tap(1005,47,"settings");Tap(849,338,"moreSettings");
        parentStudio.SavedOptionsPhotos(path);
        AssertUI(Visible&&timer.Enabled&&parentStudio.IsHomeTest(),"settings closed on the saved profile");
    }
    internal void CheckClockBeforeSync(){
        Snapshot(null,null);
        AssertUI(!hasGift&&Hit(353,47)=="pace"&&ActionName("pace").Contains("校准"),"cold desktop without invented credit");
        Tap(353,47,"pace");AssertUI(modal==3&&!book.CanContinue,"check progress before network");
        RunHome("escape");AssertUI(modal==0,"leave pending progress");
    }
    internal void InspectHiddenWindow(string path){
        AssertUI(IsHandleCreated&&Visible&&timer.Enabled,"clock running");
        VerifyAccessibility();
        // The native child processes input itself, including in-place editors.
        Tap(729,392,"gift");Tap(538,308,"tear");StepHome(1.4);TurnRemaining();
        RunHome("done");
        Tap(535,530,"name");AssertUI(homeEdit.Visible,"name field");
        homeEdit.Text="煤球";KeyTest(Keys.Enter);
        Tap(532,640,"dock2");StepHome(.67);int i=strip.Items.FindIndex(it=>it.Card.Kind==RewardKind.Head);
        TapElement("pick"+i);
        AssertUI(session.Active.Title=="煤球"&&session.CanUse(session.Active),"editable fit");
        Tap(1005,47,"settings");Tap(849,338,"moreSettings");
        AssertUI(!Visible&&parentStudio.Visible&&!timer.Enabled&&parked,"extra settings in same window");
        parentStudio.CheckNewPreferences(path);
        AssertUI(Visible&&timer.Enabled&&session.Active.Title=="煤球"&&session.Active.Look.CardHead==1,"preserve fit in settings");
        AssertUI(popup=="","no unrelated question on returning from preferences");
        Tap(1005,47,"settings");Tap(849,338,"moreSettings");
        parentStudio.ChangeOptionsForTest(false);
        AssertUI(popup=="leaveOptions"&&Visible,"guard pending settings");
        RunHome("dismiss");AssertUI(parked&&!Visible,"resume editing advanced settings");
        parentStudio.ChangeOptionsForTest(true);
        AssertUI(popup=="commitOptions"&&Visible,"protect the current home fit from settings apply");
        KeyTest(Keys.Escape);AssertUI(parked&&!Visible,"cancel settings apply safely");
        parentStudio.ResumeHome(false);Tap(602,560,"acceptOptions");
        AssertUI(popup==""&&session.Active.Title=="煤球"&&parentStudio.IsHomeTest(),"discard only nested settings edit");
        Snapshot(path,"15-draft");
        TapElement("dock3");Tap(983,427,"search");
        AssertUI(homeEdit.Visible,"search field");homeEdit.Text="蜜橘";KeyTest(Keys.Enter);
        AssertUI(strip.Items.Count==1,"one matching card");
        Tap(954,426,"clearSearch");
    }
    internal void ApplyHidden(){
        Snapshot(null,null);Tap(903,47,"apply");
        if(!IsDisposed)throw new InvalidOperationException("apply did not close: "+notice+" "+statusTip);
    }
    internal void HiddenCycle(string path,int i){
        Tap(666,643,"dock3");StepHome(.62);Tap(940,427,"details");
        AssertUI(!StudioPage,"native management open");Do("studio");
        AssertUI(StudioPage,"native management closed");
        Tap(420,643,"dock1");StepHome(.44);
        Snapshot(path,i==3?"16-home":i==4?"17-compact":i==5?"18-large":null);
        TapElement("dock2");StepHome(.42);Snapshot(null,null);
    }
}
#endif
