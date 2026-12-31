#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed partial class CardRoom : Form
{
    const int W=1080,H=720;
    const int Pack=0,Album=1,Guide=2,Dress=3;
    readonly CardBook book;
    readonly CardCloset closet;
    bool reduce;
    int level;
    bool hostPaused,hostMuted;
    readonly PackSounds sounds;
    Action<CardCue> play;
    int turnSound;
    bool pulled,fanSound,revealSound;
    readonly Timer timer=new Timer();
    readonly Stopwatch watch=Stopwatch.StartNew();
    bool liveWindow,background;
    double lastInput;
    // A hidden WinForms TextBox still creates a finalizable native window
    // wrapper. Only allocate editors when a user enters the matching view.
    TextBox nameEditor;
    bool EditingCard {get{return nameEditor!=null&&nameEditor.Visible;}}
    TextBox input {
        get{
            if(nameEditor==null){
                nameEditor=new TextBox{Visible=false,MaxLength=12,TextAlign=HorizontalAlignment.Left};
                nameEditor.KeyDown+=CardNameKey;
                Controls.Add(nameEditor);
            }
            return nameEditor;
        }
    }
    void CardNameKey(object sender,KeyEventArgs e){
        if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Escape){
            e.SuppressKeyPress=true;
            if(e.KeyCode==Keys.Enter)Do("save");else CancelEdit();
        }
    }
    [ThreadStatic] static WeakReference<Cat> roomScratch;
    static Cat TakeRenderer(){
        Cat c;
        if(roomScratch!=null&&roomScratch.TryGetTarget(out c)){
            roomScratch.SetTarget(null);return c;
        }
        return new Cat(Environment.ProcessorCount>=4?3:2);
    }
    Cat renderer=TakeRenderer();
    readonly Dictionary<int,Bitmap> portraits=new Dictionary<int,Bitmap>();
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    readonly List<KeyValuePair<RectangleF,string>> hits=new List<KeyValuePair<RectangleF,string>>();
    internal Func<PetCard,bool> PrepareChoice {get;set;}
    internal PetCard Choice;
    int tab,series,page,filter,flip=-1,grade=-1,source=-1;
    readonly Dictionary<string,int> copies=new Dictionary<string,int>();
    readonly List<PetCard> siblings=new List<PetCard>();
    bool stackCards=true;
    int stackable,matchedCards,sibling;
    bool pinnedOnly,byFinish,dragging,automatic,back;
    double now,entered,opened=-10,flipped=-10,lastTime,chosen,notifyTo,fanAt=-10,burstAt=-10;
    int burstSlot;
    bool skipIntro;
    float mx=-1,my=-1,tear,origin;
    string pressed="",over="",notice="";
    PetCard selected;
    readonly List<PetCard> items=new List<PetCard>();
    readonly List<CardSeries.Entry> plates=new List<CardSeries.Entry>();
    readonly Dictionary<string,PetCard> examples=new Dictionary<string,PetCard>();
    float ScaleUi {get{return Math.Min(ClientSize.Width/(float)W,ClientSize.Height/(float)H);}}
    double Duration {get{return reduce?.02:flip>=0?.32+book.Current(flip).Edition*.073:.32;}}
    bool Dealing {get{return !reduce && now-fanAt<.67;}}
    internal CardRoom(CardBook collection,bool quiet,int volume,int native=0,CardCloset wardrobe=null){
        book=collection;reduce=quiet;level=volume;
        savedLooks=new CardSavedLooks(book.Folder);
        closet=wardrobe??new CardCloset(null);
        originId=native;
        LoadTarget(closet.Current(book,native));
        renderer.CardReduced=reduce;
        sounds=new PackSounds(level);play=sounds.Play;
        if(book.Pending)series=book.Current(0).Series;
        else if(book.Wish!=null&&!book.Wish.Global)series=book.Wish.Series;
        SuggestRecipe();
        Text="PawCursor   ·   伙伴卡册";
#if !PAW_PORTABLE
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;KeyPreview=true;
        FormBorderStyle=FormBorderStyle.FixedSingle;MinimizeBox=false;MaximizeBox=false;
#endif
        BackColor=C(0xfffbf1);ClientSize=new Size(W,H);
        timer.Tick+=RoomTick;
        Shown+=RoomShown;
        Reindex();
    }
    void RoomTick(object sender,EventArgs e){Advance(watch.Elapsed.TotalSeconds);}
    void RoomShown(object sender,EventArgs e){
        liveWindow=true;watch.Restart();WakeRoom();
        if(book.Recovered)Notify("已从上次备份恢复卡册");
        if(closet.Damaged)Notify("无法读取上次的搭配。卡片仍在，原搭配文件会保留。");
    }
    internal void FitTo(Rectangle area,float dpi){
        float scale=Math.Min(dpi,Math.Min((area.Width-54f)/W,(area.Height-86f)/H));
        ClientSize=new Size((int)(W*scale),(int)(H*scale));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
    }
    // Waiting for the raster workers on an STA can dispatch the tray or
    // close message. A detached room still owns its renderer until the
    // outer frame (including the wearable hit mask) has finished.
    bool renderingRoom,disposeAfterFrame;
    protected override void Dispose(bool disposing){
        if(disposing && !IsDisposed){
            liveWindow=false;
            if(renderingRoom){disposeAfterFrame=true;timer.Stop();return;}
            Shown-=RoomShown;
            timer.Tick-=RoomTick;
            if(nameEditor!=null)nameEditor.KeyDown-=CardNameKey;
            UnhookSearch();
            DisposeHome();CloseProof();timer.Dispose();sounds.Dispose();CardTrailPreview.Release(renderer);
            renderer.ReleasePicture();
            if(roomScratch==null)roomScratch=new WeakReference<Cat>(null);
            roomScratch.SetTarget(renderer);renderer=null;
            live.Dispose();ClearImages();
            CardWear.ReleasePreview();
            ClearFlatJackets();
            ClearBacks();
            foreach(var jacket in jackets)if(jacket!=null)jacket.Dispose();
            foreach(var font in fonts.Values)font.Dispose();
            fonts.Clear();
            hits.Clear();
        }
        base.Dispose(disposing);
    }
    void ClearImages(){
        foreach(var pair in faces)pair.Value.Dispose();
        faces.Clear();
        foreach(var pair in portraits)pair.Value.Dispose();
        portraits.Clear();
    }
    bool Match(RewardKind kind,int edition,int set){
        return (filter==0||Rewards.Category(kind)==filter)&&(grade<0||edition==grade)&&
            (source<0||set==source);
    }
    static int Priority(PetCard card){
        return (card.Pinned?2:0)+(card.Nick.Length!=0?1:0);
    }
    bool IncludesCopy(PetCard c){
        return (tab!=Album||Match(c.Kind,c.Edition,c.Series)&&(!pinnedOnly||c.Pinned))&&Named(c.Plate,c.Title,c.Nick);
    }
    void Reindex(){
        items.Clear();plates.Clear();examples.Clear();copies.Clear();siblings.Clear();
        stackable=matchedCards=0;
        if(tab!=Album&&tab!=Guide)return;
        for(int i=book.Cards.Count-1;i>=0;i--){
            if(!book.Visible(i))continue;
            var c=book.Cards[i];
            if(!IncludesCopy(c))continue;
            var key=c.Plate;
            int count;copies.TryGetValue(key,out count);copies[key]=count+1;
            if(count==0||Priority(c)>Priority(examples[key]))examples[key]=c;
            if(tab!=Album)continue;
            matchedCards++;
            if(count!=0&&!c.IsItem)stackable++;
            if(count==0||!c.IsItem&&!stackCards)items.Add(c);
        }
        if(tab==Album){
            for(int i=0;i<items.Count;i++){
                var c=items[i];
                if(c.IsItem||stackCards)items[i]=examples[c.Plate];
            }
            if(byFinish)items.Sort((a,b)=>a.Edition!=b.Edition?b.Edition-a.Edition:b.Number-a.Number);
        }else{
            foreach(var e in book.Entries){
                if(!Match(e.Kind,e.Edition,e.Global?-1:e.Series)||missingOnly&&book.Known.Contains(e.Plate))continue;
                if(!examples.ContainsKey(e.Plate)){
                    if(!Named(e.Plate,e.Title,""))continue;
                    // A card from an older catalogue may have a different
                    // printed name. Still show the real, numbered copy.
                    if(book.Known.Contains(e.Plate))examples[e.Plate]=book.Owned(e.Plate);
                }
                plates.Add(e);
            }
            if(byFinish)plates.Sort((a,b)=>a.Edition!=b.Edition?b.Edition-a.Edition:
                a.Kind!=b.Kind?(int)a.Kind-(int)b.Kind:string.CompareOrdinal(a.Plate,b.Plate));
        }
        page=Math.Max(0,Math.Min(page,Pages-1));
    }
    void FindCopies(PetCard item){
        siblings.Clear();sibling=0;
        int count;
        if((tab!=Guide&&tab!=Album)||item.Trial||!copies.TryGetValue(item.Plate,out count)||count<2)return;
        for(int i=book.Cards.Count-1;i>=0;i--){
            var copy=book.Cards[i];
            if(!book.Visible(i)||copy.Plate!=item.Plate||!IncludesCopy(copy))continue;
            if(copy==item)sibling=siblings.Count;
            siblings.Add(copy);
        }
    }
    void InspectCopy(int step){
        if(siblings.Count<2)return;
        sibling=(sibling+step+siblings.Count)%siblings.Count;
        sounds.StopPreview();ResetFrame();selected=siblings[sibling];back=false;
        entered=now;SetDetail(selected);TurnSound();
    }
    int Pages {get{return Math.Max(1,((tab==Guide?plates.Count:items.Count)+11)/12);}}
    void Notify(string msg){notice=msg;notifyTo=now+3;WakeRoom();Invalidate();}
    // Tray actions can change while the modal album is open. Keep the
    // user's own album switch intact across a temporary pause or mute.
    internal void SetHostVolume(int value){
        if(IsDisposed||Disposing||level==value)return;
        sounds.Volume(value);level=value;
        if(value<=0)fanSound=revealSound=fanCue=rarityCue=false;
        Invalidate();
    }
    internal void SetHostSound(bool paused,bool muted){
        if(IsDisposed||Disposing||hostPaused==paused&&hostMuted==muted)return;
        if(notice==SoundHint)notice="";
        hostPaused=paused;hostMuted=muted;
        if(paused||muted){fanSound=revealSound=fanCue=rarityCue=false;sounds.Stop();}
        Invalidate();
    }
    bool HostSilent {get{return hostPaused||hostMuted||level<=0;}}
    bool Audible {get{return !HostSilent&&!book.Silent;}}
    string SoundHint {get{
        if(hostPaused)return "桌面已暂停，请右键托盘图标，选择「继续」";
        if(hostMuted)return "已全部静音，请右键托盘图标，选择「恢复声音」";
        if(level<=0)return "桌面伙伴所在组已静音，请在控制台选中该组，调高「伙伴音量」";
        return "卡册已静音，点右上角的「已静音」即可开启音效";
    }}
    void Sound(CardCue cue){if(Audible)play(cue);}
    void TurnSound(){
        Sound((CardCue)((int)CardCue.Turn1+turnSound));
        turnSound=(turnSound+1)%5;
    }
    void SoundFrame(){
        if(fanSound && now>=fanAt){
            fanSound=false;
            if(now-fanAt<.32)Sound(CardCue.Fan);
        }
        if(revealSound && flip>=0 && now>=flipped+Duration*.5){
            revealSound=false;
            if(now-flipped<Duration+.24)Sound(PackSounds.Reveal(book.Current(flip).Edition));
        }
    }
    // Hold the animation clock on a still page. A mouse move wakes the
    // pack at its previous tilt and shine, without skipping a reveal.
    void WakeRoom(){
        lastInput=now;
        if(!liveWindow||background&&Choice==null||IsDisposed||!Visible)return;
        watch.Start();
        // Wake a settled Studio page without waiting for its slow (up to
        // 130 ms) timeout. Never restart a pending 16 ms tick on mouse move.
        if(!timer.Enabled||StudioPage&&timer.Interval>16){
            timer.Interval=16;
            if(!timer.Enabled)timer.Start();
        }
    }
    void StillRoom(){
        ClearBacks();
        if(liveWindow){timer.Stop();watch.Stop();}
    }
    void CancelTear(){
        queuedTurn=null;
        pressed="";
        if(!dragging)return;
        dragging=false;tear=0;pulled=false;
        if(Capture)Capture=false;
        Cursor=Cursors.Default;
        Invalidate();
    }
    protected override void OnDeactivate(EventArgs e){
        base.OnDeactivate(e);
        if(!liveWindow||Choice!=null)return;
        background=true;CancelTear();sounds.Stop();StillRoom();
    }
    protected override void OnActivated(EventArgs e){
        base.OnActivated(e);
        background=false;WakeRoom();
    }
    int RoomInterval(){
        if(proof!=null)return 0;
        if(Dealing||flip>=0||automatic||queuedTurn!=null||Choice!=null||now-entered<.42||now-burstAt<.82||Delivering||dragging)return 16;
        if(!reduce&&(selected!=null||tab==Dress&&!picker||tab==Pack&&now-lastInput<5.6))return 40;
        if(now-lastTime<.5)return 80;
        return notice.Length>0?160:0;
    }
    void Advance(double time){
        now=time;
        if(StudioPage){HomeTick();return;}
        if(proof!=null){StillRoom();return;}
        if(Choice!=null && now-chosen>(reduce?.05:.88)){
            timer.Stop();DialogResult=DialogResult.OK;Close();return;
        }
        SoundFrame();
        if(flip>=0&&now-flipped>Duration)flip=-1;
        if(queuedTurn!=null && !Dealing && flip<0){
            string reveal=queuedTurn;queuedTurn=null;
            if(tab==Pack && selected==null && book.Pending && !book.Complete)Do(reveal);
        }
        if(automatic && !Dealing && flip<0 && now-flipped>Duration+(reduce?0:.09)&&
            (reduce||now-burstAt>=.64||book.Current(burstSlot).Edition<3))Do("next");
        if(notice.Length>0 && now>=notifyTo){notice="";Invalidate();}
        int ms=RoomInterval();
        if(ms==0){StillRoom();return;}
        if(timer.Interval!=ms)timer.Interval=ms;
        if(ms<160)Invalidate();
    }
    void StartPage(int destination){
        if(session!=null&&destination==Pack){ReturnHome();OpenWrapper();return;}
        queuedTurn=null;
        ClearFlatJackets();
        ClearBacks();
        sounds.StopPreview();
        fanSound=revealSound=false;burstAt=-10;
        HideSearch();query="";missingOnly=false;
        if(flip>=0)flip=-1;
        tab=destination;selected=null;back=false;page=0;automatic=false;entered=now;
        onShelf=checkingLook=false;removeLook=-1;notice="";
        pinnedOnly=byFinish=false;filter=0;grade=source=-1;picker=styling=false;ResetFrame();
        if(tab==Dress)ListSlots();
        if(tab==Pack)SuggestRecipe();
        Reindex();ClearImages();
    }
    void Inspect(PetCard item){
        ResetFrame();CancelEdit();HideSearch();
        FindCopies(item);
        selected=item;back=false;automatic=false;entered=now;
        SetDetail(item);
    }
    void CancelEdit(){if(nameEditor!=null)nameEditor.Visible=false;ActiveControl=null;Invalidate();}
    void Do(string action){
        if(action=="" || Choice!=null)return;
        skipIntro=true;
        if(EditingCard && action!="save" && action!="cancel"){CancelEdit();return;}
        try{Execute(action);}
        catch(Exception e){
            if(!(e is UnauthorizedAccessException||e is IOException||e is ArgumentException))throw;
            automatic=false;Notify("未能保存，原进度已保留。请检查卡册目录。");
        }
        savedIndex=-2;
        lastTime=now;
        if(!IsDisposed){timer.Interval=16;WakeRoom();Invalidate();}
    }
    void Execute(string action){
        if(proof!=null){PhotoCommand(action);return;}
        if(action=="camera"){
            if(selected!=null?!selected.Trial&&selected.Id>=0:tab==Dress&&!picker)OpenProof();
            return;
        }
        if(action=="search"){BeginSearch();return;}
        if(Searching)HideSearch();
        if(action=="emptySearch"){Search("");return;}
        if(action=="studio"){if(session!=null)ReturnHome();else Close();return;}
        if(session!=null&&action=="tab2"){DetailAtlas();return;}
        if(session!=null&&(action=="tab0"||action=="gotoPack")){ReturnHome();OpenWrapper();return;}
        if(action=="sound"){
            if(HostSilent){Notify(SoundHint);return;}
            book.Sound();
            if(notice==SoundHint)notice="";
            if(book.Silent){fanSound=revealSound=false;sounds.Stop();}
            else Sound(CardCue.Star);
            return;
        }
        if(action=="back"){
            sounds.StopPreview();
            if(onShelf){
                if(checkingLook){checkingLook=false;ClearImages();}
                else if(removeLook>=0)removeLook=-1;
                else CloseShelf();
                return;
            }
            if(picker){picker=false;query="";ClearImages();return;}
            if(styling){styling=false;ClearImages();ListSlots();return;}
            if(selected!=null){selected=null;Reindex();return;}
            if(session!=null){ReturnHome();return;}
            if(tab!=Pack){StartPage(Pack);return;}
            Close();return;
        }
        if(action.StartsWith("tab")){
            if(action=="tab0"&&tab==Pack&&selected==null)return;
            StartPage(action[3]-'0');return;
        }
        if(selected!=null){
            if(action=="older"||action=="newer"){InspectCopy(action=="older"?1:-1);return;}
            if(action=="listen"&&selected.IsMount){
                PetLook value;
                if(!Audible)Notify(SoundHint);
                else if(selected.Resolve(out value))sounds.Listen(selected.Id,value);
                return;
            }
            if(selected.Trial&&action=="wish"){
                bool cancel=IsWish(selected);
                book.Want(cancel?null:selected.Plate);
                if(!cancel&&!selected.Global&&!book.Pending)series=selected.Series;
                Sound(cancel?CardCue.Switch:CardCue.Star);
                Notify(cancel?"已取消心愿":"已记住你的心愿「"+selected.Title+"」");
            }
            if(!selected.Trial&&action=="pin"){book.Edit(selected,!selected.Pinned,selected.Nick);Sound(selected.Pinned?CardCue.Star:CardCue.Switch);}
            if(action=="turn"){back=!back;TurnSound();}
            if(!selected.Trial&&!selected.IsItem&&action=="rename"){
                input.Text=selected.Nick;float s=ScaleUi;
                input.Font=Type((int)Math.Round(s*19),true);
                input.Bounds=new Rectangle((int)(594*s),(int)(190*s),(int)(236*s),(int)(38*s));
                input.Visible=true;input.SelectAll();input.Focus();
            }
            if(action=="cancel")CancelEdit();
            if(!selected.Trial&&!selected.IsItem&&action=="save"){
                string name=input.Text.Trim();
                if(name.Length>0&&char.IsHighSurrogate(name[name.Length-1]))name=name.Substring(0,name.Length-1);
                book.Edit(selected,selected.Pinned,name);CancelEdit();Notify("名字已保存");
                try{closet.Retitle(selected);}
                catch(Exception e){
                    if(!(e is IOException||e is UnauthorizedAccessException))throw;
                    Notify("卡册已改名。重新带到桌面后，控制台也会显示新名字。");
                }
            }
            if(action=="try")TryDetail();
            if(action=="needPartner"&&modelCard!=null&&modelCard.Trial)Inspect(modelCard);
            if(action=="choose")ChooseDetail();
            if(action=="find"){
                int k=selected.Global?series:selected.Series;
                if(session!=null){
                    ReturnHome();if(!InProgress&&session.Prefs.Held<0)packet=k;
                    OpenWrapper();return;
                }
                StartPage(Pack);
                if(!book.Pending)series=k;
                else Notify("先翻完手中的卡包，随时能回来继续。");
            }
            return;
        }
        if(tab==Dress){DressCommand(action);return;}
        if(tab!=Pack){
            if(action=="prev" || action=="more"){
                page=Math.Max(0,Math.Min(Pages-1,page+(action=="prev"?-1:1)));ClearImages();return;
            }
            if(action.StartsWith("item")){
                int index=page*12+int.Parse(action.Substring(4));
                if(tab==Album && index<items.Count)Inspect(items[index]);
                if(tab==Guide && index<plates.Count){
                    PetCard card;
                    if(!examples.TryGetValue(plates[index].Plate,out card))card=plates[index].Sample();
                    Inspect(card);
                }
                return;
            }
            if(action.StartsWith("set")){filter=action[3]-'0';source=-1;}
            if(action.StartsWith("grade")){int n=action[5]-'0';grade=n==grade?-1:n;}
            if(action=="source"){
                source=source==book.Sets.Length-1?-1:source+1;
                if(source>=0&&tab==Guide)filter=1;
            }
            if(action=="stars")pinnedOnly=!pinnedOnly;
            if(action=="stack"&&tab==Album)stackCards=!stackCards;
            if(action=="missing")missingOnly=!missingOnly;
            if(action=="order")byFinish=!byFinish;
            if(action=="reset"){source=grade=-1;filter=0;pinnedOnly=byFinish=missingOnly=false;query="";stackCards=true;}
            page=0;ClearImages();Reindex();
            return;
        }
        if(!book.Pending){
            if(action=="wishInfo"&&book.Wish!=null){Inspect(book.Wish.Sample());return;}
            if(action.StartsWith("set")){
                int next=action[3]-'0';
                if(next!=series){series=next;entered=now;Sound(CardCue.Switch);}
            }
            if(action=="open"){
                bool starter=!book.WelcomeDone;
                if(book.Tear(series)){
                    openingWelcome=starter;openingRip=tear;
                    openingTilt=tear>0?0:PacketLean();
                    Sound(CardCue.Tear);
                    opened=now;fanAt=now+(reduce?0:.32);flip=-1;burstAt=-10;automatic=false;
                    fanSound=Audible && !reduce;
                }
                else Notify(book.CanTear?"当前主题内容不足，请先恢复伙伴包":book.Schedule.Status);
            }
            return;
        }
        if(Dealing||flip>=0){
            // Keep one deliberate next choice, never a backlog of key
            // repeats. A second click on the turning card must not open it
            // in detail, and no queued action may collect or open a pack.
            if(!automatic&&!book.Complete&&(action=="next"||action=="all"||
                action.Length==5&&action.StartsWith("flip",StringComparison.Ordinal)&&
                action[4]>='0'&&action[4]<='4'&&!book.IsOpen(action[4]-'0')))
                queuedTurn=action;
            return;
        }
        if(action=="resumeFit"&&FreshFit()){
            int recipe=CurrentFit()?-1:savedPrize;
            book.Collect();Sound(CardCue.File);StartPage(Dress);
            if(recipe>=0){OpenShelf(recipe);if(browsedLook>=0)SelectLook(browsedLook%6);}
            Notify(Ready?"刚刚收集到的卡片已经用上啦。":"已保留试穿，未收集的单品标有「试」。");
            return;
        }
        if(action=="collect"||action=="again"){
            if(!book.Complete)return;
            book.Collect();Sound(CardCue.File);filter=0;pinnedOnly=byFinish=false;
            StartPage(action=="again"?Pack:Album);return;
        }
        if(action=="all"){
            automatic=true;action="next";
            if(reduce)Sound(CardCue.Fan);
        }
        if(action=="next"){
            if(book.Complete){automatic=false;return;}
            for(int i=0;i<5;i++)if(!book.IsOpen(i)){action="flip"+i;break;}
        }
        if(action.StartsWith("flip")){
            int i=action[4]-'0';
            if(book.IsOpen(i)){Inspect(book.Current(i));return;}
            if(book.Flip(i)){
                AdoptTrialDraft(book.Current(i));
                flip=i;flipped=now;burstAt=-10;
                if(!reduce||!automatic)TurnSound();
                revealSound=Audible && book.Current(i).Edition>0 && (!reduce||!automatic||book.Complete);
                if(book.Current(i).Edition>0 && !reduce){burstAt=now+Duration*.5;burstSlot=i;}
                if(book.Complete){automatic=false;SuggestRecipe();}
            }
        }
    }
    string Hit(float x,float y){
        for(int i=hits.Count-1;i>=0;i--)if(hits[i].Key.Contains(x,y))return hits[i].Value;
        return "";
    }
    void Pointer(MouseEventArgs e){
        mx=e.X/ScaleUi;my=e.Y/ScaleUi;over=Hit(mx,my);
        Cursor=dragging?Cursors.SizeWE:over==""?Cursors.Default:Cursors.Hand;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(StudioPage){HomeDown(e);return;}
        if(e.Button!=MouseButtons.Left || Choice!=null)return;
        WakeRoom();
        Pointer(e);pressed=over;
        if(Delivering){
            // The header is already visible and interactive during the
            // handoff. A tap on the stage only skips the introduction.
            skipIntro=true;Invalidate();
            if(pressed=="")return;
        }
        if(pressed=="seal"){
            dragging=true;origin=mx;tear=0;pulled=false;
            if(liveWindow)Capture=true;
            Sound(CardCue.Grip);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);if(StudioPage){HomeMove(e);return;}
        string old=over;Pointer(e);
        if(tab==Pack&&!reduce&&proof==null)WakeRoom();
        if(dragging){
            tear=Sat((mx-origin)/213);
            if(tear>.08f && !pulled){pulled=true;Sound(CardCue.Pull);}
        }
        if(dragging||over!=old)Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e){
        base.OnMouseLeave(e);if(StudioPage&&Capture)return;
        over="";mx=my=-1;Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(StudioPage&&!Capture&&MouseButtons!=MouseButtons.None)CancelHomeDrag(true);
        if(!Capture && dragging && MouseButtons!=MouseButtons.None){dragging=false;tear=0;}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);if(StudioPage){HomeUp(e);return;}
        if(e.Button!=MouseButtons.Left)return;
        Pointer(e);
        string action=pressed;pressed="";
        if(dragging){
            bool open=tear>=.50f || mx-origin>=106;
            dragging=false;if(liveWindow)Capture=false;
            if(open)Do("open");else Notify("按住封口向右撕，或直接点下方的拆包按钮");
            tear=0;
        }else if(over==action)Do(action);
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        DispatchRoomWheel(e);
    }
    internal void DispatchRoomWheel(MouseEventArgs e){
        // Consume the wheel once, whether Windows sends it to the focused
        // Studio host or to the page under the pointer.
        var handled=e as HandledMouseEventArgs;
        if(handled!=null)handled.Handled=true;
        if(StudioPage){HomeWheel(e);return;}
        if(proof!=null)return;
        if(tab!=Pack && selected==null)Do(e.Delta<0?"more":"prev");
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        return DispatchRoomKey(keys,(msg.LParam.ToInt64()&(1L<<30))!=0)||base.ProcessCmdKey(ref msg,keys);
    }
    internal bool DispatchRoomKey(Keys keys,bool repeat){
        if(StudioPage)return HomeKey(keys,repeat);
        bool cycle=keys==(Keys.Control|Keys.Tab)||keys==(Keys.Control|Keys.Shift|Keys.Tab);
        int number=keys>=Keys.D1&&keys<=Keys.D5?(int)keys-(int)Keys.D1:
            keys>=Keys.NumPad1&&keys<=Keys.NumPad5?(int)keys-(int)Keys.NumPad1:-1;
        // Bit 30 means the key was already down. Never let one press
        // finish a pack, collect it and then open the next one.
        // Preserve normal repeating characters and arrow keys in editors.
        if(!EditingCard&&!Searching&&repeat&&
            (keys==Keys.Enter||keys==Keys.Space||keys==Keys.Escape||
             keys==(Keys.Control|Keys.S)||cycle||number>=0))return true;
        if(dragging){
            if(keys==Keys.Escape)CancelTear();
            if(keys==Keys.Escape||keys==Keys.Enter||keys==Keys.Space||keys==Keys.Left||keys==Keys.Right||cycle)return true;
        }
        if(proof!=null){
            if(keys==Keys.Escape)Do("back");
            else if(keys==Keys.Enter||keys==(Keys.Control|Keys.S))Do("photoSave");
            else if(keys==Keys.Left||keys==Keys.Right){
                int count=OnlyTrial?3:4;
                Do("photo"+((paper+(keys==Keys.Left?count-1:1))%count));
            }
            else return false;
            return true;
        }
        if(keys==(Keys.Control|Keys.S)&&!EditingCard&&!Searching){
            Do("camera");return true;
        }
        if(EditingCard)return false;
        if(Searchable&&keys==(Keys.Control|Keys.F)){BeginSearch();return true;}
        if(Searching){
            if(keys==Keys.Escape||keys==Keys.Enter){
                HideSearch();if(keys==Keys.Escape)Search("");return true;
            }
            return false;
        }
        if(cycle&&selected==null){
            Do("tab"+((tab+((keys&Keys.Shift)==0?1:3))%4));return true;
        }
        if(keys==Keys.Escape){Do("back");return true;}
        if(selected!=null&&siblings.Count>1&&(keys==Keys.PageUp||keys==Keys.PageDown)){
            Do(keys==Keys.PageUp?"newer":"older");return true;
        }
        if(keys==Keys.Enter||keys==Keys.Space){
            Do(selected!=null?"turn":tab==Dress?"apply":tab!=Pack?"tab0":!book.Pending?"open":book.Complete?"collect":"next");
            return true;
        }
        if(keys==Keys.Left||keys==Keys.Right){
            if(selected!=null)Do("turn");
            else if(tab!=Pack)Do(keys==Keys.Left?"prev":"more");
            else if(!book.Pending)Do("set"+((series+(keys==Keys.Left?3:1))%4));
            return true;
        }
        if(tab==Pack&&book.Pending&&selected==null&&number>=0){
            Do("flip"+number);return true;
        }
        return false;
    }
    protected override void OnPaint(PaintEventArgs e){
        if(IsDisposed||Disposing||disposeAfterFrame)return;
        if(renderingRoom){paintAfter=true;return;}
        renderingRoom=true;
        try{
            base.OnPaint(e);
            if(disposeAfterFrame)return;
            if(StudioPage)PaintHome(e.Graphics,ScaleUi);else PaintRoom(e.Graphics,ScaleUi);
#if PAW_NATIVE_STUDIO
            if(parentStudio!=null)DesktopCat.NativeEndJit();
#endif
        }finally{
            renderingRoom=false;
            if(disposeAfterFrame)Dispose();
            else if(paintAfter){paintAfter=false;Invalidate();}
        }
    }
}
#endif
