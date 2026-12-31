#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Pocket;

internal sealed partial class CardRoom
{
    StudioWindow parentStudio;
    Func<StudioSession,string> applyFit;
    StudioSession session;
    StudioIndex strip;
    bool detailed,figuresReady,parked,hasGift;
    bool StudioPage {get{return session!=null&&!detailed;}}
    internal bool HasStudioEdit {get{return session!=null&&(session.Changed||homeEdit!=null&&homeEdit.Visible||
        detailed||modal!=0||heldTile!=null||pressed=="model");}}
    int drawer,category,startTile,keyboardTile=-1;
    string finding="",popup="",editing="",statusTip="";
    TextBox homeEdit;
    double tipEnds=-1,turnTarget=-.41,viewYaw=-.41,touchAt=-10,putOnAt=-10;
    double oldFrame=-1,focusAt=-15,lastOverAt=-5;
    double eyeShiftX,eyeShiftY;
    float patX,patY;
    float slide,tileOffset;
    bool keyboardMode;
    RewardKind focused=RewardKind.Pet;
    // modal 1 is the unopened wrapper, 2 is the resumable five-card spread.
    int modal,packet;
    double revealedAt=-10;
    bool fanCue,rarityCue;
    PetCard[] prizes;
    PetCard offer;
    StudioSession.Fit alternative,ghost;
    string cancelledEdit="";
    bool InProgress {get{return book.Pending&&!book.Complete;}}
    int ChosenPack {get{return InProgress?book.Current(0).Series:book.Pace.Resolve(!DailyMode&&session.Prefs.Held>=0?session.Prefs.Held:packet);}}
    int showCount {get{return Browsing?CapacityHome:8;}}
    internal void JoinHome(StudioWindow host,Partner role,bool ready,Func<StudioSession,string> apply){
        Text="PawCursor Studio";AccessibleName=Text;
        parentStudio=host;applyFit=apply;figuresReady=ready;
#if PAW_ANIMALS && !PAW_PORTABLE
        if(host!=null)roomArt=host.TakeWarmArtwork();
#endif
        session=new StudioSession(book,closet,role);
        strip=new StudioIndex(session);
        packet=book.SuggestTheme(DailyMode&&session.Prefs.Held>=0?session.Prefs.Held:0);
        hasGift=DailyMode?ScheduledGift:session.Prefs.Held<0&&(InProgress||!session.Prefs.Offered);
        if(session.Prefs.Unread)Notify("预览偏好正被占用，暂时无法读取寄存标记");
    }
    void EnsureHomeEditor(){
        if(homeEdit!=null)return;
        homeEdit=new TextBox{Visible=false,MaxLength=12,BorderStyle=BorderStyle.None,
            ForeColor=C(0x302e38),BackColor=Color.White,ShortcutsEnabled=true};
        homeEdit.TextChanged+=HomeTextChanged;
        homeEdit.KeyDown+=HomeEditorKey;
        Controls.Add(homeEdit);
    }
    void HomeTextChanged(object sender,EventArgs e){
        if(editing=="atlasSearch"){GuideQuery(homeEdit.Text);return;}
        if(editing!="search"||finding==homeEdit.Text)return;
        SearchChanged(homeEdit.Text);Invalidate();
    }
    void HomeEditorKey(object sender,KeyEventArgs e){
        if(EditKey(e.KeyData))e.SuppressKeyPress=true;
    }
    internal void HostOptions(bool paused,bool muted,bool quiet,bool figures){
        SetHostSound(paused,muted);
        if(session==null||IsDisposed)return;
        if(figuresReady!=figures){figuresReady=figures;FillStrip(false);}
        if(reduce!=quiet){
            reduce=quiet;renderer.CardReduced=quiet;
            if(quiet){slide=drawer==0?0:1;sideSlide=Browsing?1:0;tileOffset=0;viewYaw=turnTarget;}
            WakeRoom();Invalidate();
        }
    }
    internal void StudioFocus(bool active){
        if(IsDisposed||!liveWindow||parked)return;
        background=!active;
        if(!active){CancelHomeDrag(true);CancelTear();sounds.Stop();StillRoom();}
        else {oldFrame=-1;WakeRoom();Invalidate();}
    }
    internal void Park(){
        popup="";FinishEdit(true);CancelHomeDrag();parked=true;
        sounds.Stop();StillRoom();Hide();
    }
    internal void Unpark(){
        if(IsDisposed)return;
        bool returning=parked;
        parked=false;background=false;
        if(!Visible)Show();
        if(returning){ClearStudioThumbs();FillStrip(false);}
        liveWindow=true;oldFrame=-1;WakeRoom();Invalidate();
    }
    void DisposeHome(){
        CancelFanWrite();
        if(homeEdit!=null){
            homeEdit.TextChanged-=HomeTextChanged;
            homeEdit.KeyDown-=HomeEditorKey;
        }
        if(session==null)return;
        ReleaseStudioArt();
        strip=null;session=null;applyFit=null;parentStudio=null;
    }
    void HomeTick(){
        float dt=(float)(oldFrame<0?.016:Math.Min(.085,Math.Max(0,now-oldFrame)));oldFrame=now;
        if(notice.Length>0&&now>=notifyTo){notice="";Invalidate();}
        if(atlasOpen||modal==3){
            if(notice.Length==0)StillRoom();
            return;
        }
        bool follow=!reduce&&mx>=0&&my>=0&&Math.Abs(NormalYaw())<1.15&&popup==""&&pressed!="model";
        double gx=follow?Ease.Bound((mx-stageX)/208,-1,1)*.37:0;
        double gy=follow?Ease.Bound((stageFeet-169+Fold*40-my)/180,-1,1)*.28:0;
        double spring=1-Math.Exp(-dt*13);
        eyeShiftX+=(gx-eyeShiftX)*spring;eyeShiftY+=(gy-eyeShiftY)*spring;
        float goal=drawer==0?0:1;
        slide=reduce?goal:Math.Max(0,Math.Min(1,slide+dt*(goal>0?3.15f:-3.95f)));
        float sideTarget=Browsing?1:0;
        sideSlide=reduce?sideTarget:Math.Max(0,Math.Min(1,sideSlide+dt*(sideTarget>0?4.2f:-4.75f)));
        viewYaw=reduce?turnTarget:viewYaw+(turnTarget-viewYaw)*(1-Math.Exp(-dt*16));
        if(Math.Abs(viewYaw-turnTarget)<.001)viewYaw=turnTarget;
        tileOffset=reduce?0:tileOffset*(float)Math.Exp(-dt*19);
        if(Math.Abs(tileOffset)<.35)tileOffset=0;
        if(modal==2){
            var elapsed=now-revealedAt;
            if(fanCue&&elapsed>.19){fanCue=false;if(elapsed<.55)Sound(CardCue.Fan);}
            AdvanceFan();
        }
        bool fast=!reduce&&(slide!=goal||sideSlide!=sideTarget||tileOffset!=0||viewYaw!=turnTarget||pressed.Length!=0||
            Math.Abs(gx-eyeShiftX)+Math.Abs(gy-eyeShiftY)>.016||
            FanAnimating||modal==2&&now-revealedAt<1.08||now-touchAt<1.1||now-putOnAt<.53);
        if(reduce&&!FanAnimating&&notice.Length==0&&now>=tipEnds&&now-lastInput>1.4){Invalidate();StillRoom();return;}
        int ms=fast?16:reduce?90:now-lastInput<5.5?39:now-lastInput<21?72:130;
        if(timer.Interval!=ms)timer.Interval=ms;
        if(modal==2&&!FanAnimating&&now-revealedAt>2.25&&notice.Length==0&&pressed==""&&(over!="escape"||now-lastOverAt>.69)){
            // No animation remains on the spread. Hover/redraw and keyboard
            // input still work without polling a stationary pointer.
            StillRoom();return;
        }
        if(!fast&&now-lastInput>6&&modal==0&&popup.Length==0&&editing.Length==0&&over==""&&notice.Length==0){
            float scale=ScaleUi;
            Invalidate(Rectangle.Ceiling(Browsing?R(6*scale,75*scale,395*scale,424*scale):R(190*scale,6*scale,710*scale,(drawer==0?499:382)*scale)));
        }else Invalidate();
    }
    void Hint(string msg,double duration=2.5){
        statusTip=msg;tipEnds=now+duration;WakeRoom();Invalidate();
    }
    void RedrawHome(){
        if(IsDisposed||Disposing)return;
        if(liveWindow&&!parked&&Visible)timer.Interval=16;
        WakeRoom();Invalidate();
    }
    void FillStrip(bool reset){
        if(strip==null)return;
        shelfEpoch++;
        if(drawer==StudioIndex.Style&&session.Active.Who.IsFigure&&(category>2||scope==StudioIndex.Worn))scope=category=0;
        strip.Browse(drawer,category,finding,ChosenPack,session.Prefs.Held>=0,figuresReady,scope);
        if(reset){startTile=0;tileOffset=0;keyboardTile=-1;keyboardMode=false;tabStopKey="";}
        startTile=Math.Max(0,Math.Min(startTile,LastItem));
        if(keyboardTile>=strip.Items.Count){keyboardTile=-1;keyboardMode=false;}
    }
    void Drawer(int which){
        FinishEdit(true);popup="";offer=null;alternative=null;
        ChangeDrawer(which);
    }
    internal void ConfirmOptions(bool commit){
        popup=commit?"commitOptions":"leaveOptions";hits.Clear();over="";RedrawHome();
    }
    bool ResolvingOptions {get{return popup=="commitOptions"||popup=="leaveOptions";}}
    internal void ShowCollection(){
        if(atlasOpen)CloseAtlas();
        if(ResolvingOptions)return;
        if(detailed){if(proof!=null)CloseProof();ReturnHome();}
        if(modal==0)Drawer(StudioIndex.Album);
    }
    void ScrollStrip(int steps){
        int next=Math.Max(0,Math.Min(startTile+steps,strip.Items.Count-showCount));
        if(next==startTile)return;
        tileOffset=reduce?0:Math.Max(-260,Math.Min(260,tileOffset+(next-startTile)*ItemStride));
        startTile=next;RedrawHome();
    }
    void BrowseDetails(int dest,PetCard inspect){
        FinishEdit(true);
        if(modal!=0||!StudioPage)return;
        popup="";CancelHomeDrag();CloseProof();CancelEdit();CancelTear();
        var active=session.Active;
        if(active.Who.IsMount){
            LoadTarget(active.Who,false);draft=active.Look;
        }
        StartPage(dest);
        if(inspect!=null)Inspect(inspect);
        detailed=true;over="";hits.Clear();skipIntro=true;RedrawHome();
    }
    void ReturnHome(){
        if(!detailed)return;
        if(book.Wish!=null&&!book.Wish.Global)packet=book.Wish.Series;
        if(EditingCard)CancelEdit();
        if(proof!=null)CloseProof();
        HideSearch();CancelTear();sounds.StopPreview();
        selected=null;detailed=false;automatic=false;queuedTurn=null;
        fanSound=revealSound=false;flip=-1;notice="";ClearImages();
        ClearStudioThumbs();ClearBacks();session.Rebind();
        session.SyncNames();FillStrip(false);popup="";hits.Clear();over="";RedrawHome();
    }
    void AdoptInStudio(PetCard clothed){
        var src=clothed.Number>0&&clothed.Number<=book.Cards.Count?book.Cards[clothed.Number-1]:
            clothed.IsFigure?StudioSession.Figure(clothed.Style):PetCard.Native(clothed.Id);
        var fit=session.Get(src);PetLook look;
        if(fit==null||!clothed.Resolve(out look))return;
        fit.Look=look;
        ReturnHome();strip.Visited(src);session.Change(fit);AfterFit(src,false);Drawer(0);
        Hint("已带回预览，满意后点「用在桌面」");
    }
    int remainingGeneral,fanNew;
    bool firstCompleted,collectionComplete;
    void OpenWrapper(){
        if(!book.CanContinue){OpenSchedule();return;}
        FinishEdit(true);popup="";modal=1;packet=ChosenPack;tear=0;tabStopKey="";
        remainingGeneral=book.RemainingShared;
        heldTile=null;ghost=null;pressed="";hits.Clear();over="";
        if(DailyMode&&InProgress)StartFan(true);
        RedrawHome();
    }
    void Stash(){
        session.Prefs.Hold(packet);hasGift=false;modal=0;
        if(DailyMode)book.Schedule.AcknowledgeOffer();
        tear=0;FillStrip(false);Hint("收进卡册了，第一格就能找到");
    }
    void Reveal(){
        if(modal!=1)return;
        if(book.Complete)book.Collect();
        bool resumed=book.Pending;
        if(!book.Pending&&!book.Tear(packet)){if(!book.CanTear)OpenSchedule();else Notify("请先恢复这个主题的伙伴包");return;}
        StartFan(resumed);
    }
    void DismissFan(){
        FoldFan();
        modal=0;fanCue=rarityCue=false;prizes=null;popup="";tipEnds=-1;
        hits.Clear();over="";RedrawHome();
    }
    void AfterFit(PetCard c,bool sound){
        framedActor=null;
        focused=c.IsItem&&session.Wearing(c)?c.Kind:RewardKind.Pet;
        focusAt=now;putOnAt=now;touchAt=-10;
        if(c.Kind==RewardKind.Coat&&c.Style==13&&session.Wearing(c))TurnTo(1.28);
        else if(!c.IsItem||c.Kind==RewardKind.Coat||Math.Abs(NormalYaw())>1.23)TurnTo(-.41);
        if(sound)Sound(CardCue.Switch);
        FillStrip(false);tipEnds=-1;
        if(!session.CanUse(session.Active))Hint("正在试穿，收集后就能用在桌面",3);
        else if(c.IsItem)Hint(session.Wearing(c)?(drawer==StudioIndex.Style||drawer==StudioIndex.Album?"再点一次就能取下":"正在试用「"+c.Title+"」，满意后点「用在桌面」"):"已取下「"+c.Title+"」",2);
    }
    double NormalYaw(){return Math.IEEERemainder(turnTarget,Math.PI*2);}
    void TurnTo(double angle){
        turnTarget+=Math.IEEERemainder(angle-turnTarget,Math.PI*2);
        if(reduce)viewYaw=turnTarget;
    }
    void PickCard(PetCard c,bool toggle){
        if(c==null)return;
        if(c.IsFigure&&!figuresReady){Notify("请先恢复卜卜和五球的资源");return;}
        if(c.Id<0){Notify("未找到这个伙伴的资源，卡片会继续保留");return;}
        var f=c.IsItem&&session.ShowingPair?null:session.Preview(c,toggle);
        if(f==null){
            if(c.IsItem){
                alternative=session.HostFor(c,true);
                if(alternative!=null){offer=c;popup="offer";return;}
                Hint("还没收集到适合它的伙伴，可以去卡包图鉴找找",3);return;
            }
            Notify("当前搭配暂时不能试用这张卡");return;
        }
        if(scope!=StudioIndex.Recent)strip.Visited(c);
        session.Change(f);AfterFit(c,true);
    }
    void AcceptOffer(){
        if(offer==null||alternative==null)return;
        var f=alternative.Copy();var c=offer;popup="";alternative=null;offer=null;
        Rewards.Wear(ref f.Look,c.Kind,c.Style);
        if(!Rewards.ValidLook(f.Who.Id,f.Look))return;
        if(scope!=StudioIndex.Recent)strip.Visited(c);
        session.Change(f);AfterFit(c,true);
    }
    void UndoFit(){
        if(!session.CanUndo)return;
        session.Undo();session.Rebind();
        AfterFit(session.Active.Who,false);popup="";Hint("已撤销",1);
    }
    internal void RequestHomeClose(){
        if(atlasOpen){RunHome("escape");return;}
        if(detailed){Do("back");return;}
        if(modal!=0||editing!=""||popup!=""){RunHome("escape");return;}
        RunHome("close");
    }
    void AskClose(){
        if(session.Changed)popup="discard";
        else if(parentStudio!=null)parentStudio.HidePanel();
    }
    void Commit(){
        if(!session.Changed)return;
        if(!session.CanUse(session.Active)){
            var missing=session.Missing();
            if(missing!=null){
                bool clear=book.Wish==missing;
                book.Want(clear?null:missing.Plate);
                if(!clear&&!missing.Global&&session.Prefs.Held<0)packet=missing.Series;
                if(!clear)hasGift=DailyMode?ScheduledGift:session.Prefs.Held<0;
                FillStrip(false);Hint(clear?"已取消心愿":"已许愿「"+missing.Title+"」，可以去卡册拆包",3);
            }
            return;
        }
        if(applyFit==null)return;
        string warning=applyFit(session);
        if(!string.IsNullOrEmpty(warning))Notify(warning);
    }
}
#endif
