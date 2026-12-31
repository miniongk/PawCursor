#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

internal sealed partial class CardRoom
{
    float downX,downY;
    double beginYaw;
    int touchedPart;
    bool moved;
    StudioIndex.Tile heldTile;
    int previewZoom;
    int Zoom {get{return previewZoom>0?previewZoom:session.Prefs.Zoom;}}
    void PlaceEditor(){
        if(editing.Length==0)return;
        float sc=ScaleUi;
        bool name=editing=="name";
        int size=Math.Max(10,(int)Math.Round((name?drawer==0?22:17:14)*sc));
        homeEdit.Font=Type(size,name);
        var rect=editing=="atlasSearch"?R(655,32,302,32):name?R(CenterHome-117,NameY-16,234,32):Browsing?R(654+682*(1-SideFold),105,254,29):R(736,413,204,30);
        homeEdit.Bounds=new Rectangle((int)Math.Round(rect.X*sc),(int)Math.Round((rect.Y+rect.Height/2)*sc-homeEdit.PreferredHeight/2),
            (int)Math.Round(rect.Width*sc),homeEdit.PreferredHeight);
    }
    void BeginEdit(bool name){
        if(name&&(session.ShowingPair||session.Active.Who.Trial)){Hint("换成已拥有的单个伙伴后就能取名了");return;}
        if(!name&&drawer==0)Drawer(StudioIndex.Friends);
        EnsureHomeEditor();
        popup="";editing=name?"name":"search";
        if(!name)cancelledEdit=finding;
        homeEdit.AccessibleName=name?"伙伴名字":"搜索当前列表";
        homeEdit.MaxLength=name?12:50;homeEdit.TextAlign=name?HorizontalAlignment.Center:HorizontalAlignment.Left;
        homeEdit.Text=name?session.Active.Title:finding;
        PlaceEditor();homeEdit.Visible=true;homeEdit.BringToFront();
        homeEdit.Focus();homeEdit.SelectAll();RedrawHome();
    }
    bool EditKey(Keys key){
        if(editing=="")return false;
        if(editing=="atlasSearch"){
            if(key==(Keys.Control|Keys.F)){homeEdit.SelectAll();return true;}
            if(key!=Keys.Escape&&key!=Keys.Enter&&key!=Keys.Down)return false;
            FinishEdit(key!=Keys.Escape);
            if(key!=Keys.Escape&&atlasRows.Count>0)FocusOperation("atlasCard"+(atlasPage*GuideSize));
            return true;
        }
        bool find=editing=="search"&&Browsing;
        if(find&&key==(Keys.Control|Keys.F)){homeEdit.SelectAll();return true;}
        if(key!=Keys.Escape&&key!=Keys.Enter&&!(find&&key==Keys.Down))return false;
        FinishEdit(key!=Keys.Escape);
        // Exiting search should focus a result, never apply a pending look.
        if(find&&key!=Keys.Escape&&strip.Items.Count>0){
            keyboardTile=startTile;keyboardMode=true;tabStopKey="";RedrawHome();
        }
        return true;
    }
    void FinishEdit(bool save){
        if(editing.Length==0)return;
        var which=editing;editing="";
        homeEdit.Visible=false;
        if(which=="atlasSearch"&&!save)GuideQuery(cancelledEdit);
        if(which=="name"&&save){
            session.Rename(homeEdit.Text);FillStrip(false);
        }else if(which=="search"&&!save){
            SearchChanged(cancelledEdit);
        }
        if(Visible&&!IsDisposed)Focus();
        RedrawHome();
    }
    static int Suffix(string op,int length){
        int n;return op.Length>length&&int.TryParse(op.Substring(length),NumberStyles.None,CultureInfo.InvariantCulture,out n)?n:-1;
    }
    StudioIndex.Tile GetTile(string op){
        int i=op.StartsWith("pick",StringComparison.Ordinal)?Suffix(op,4):-1;
        return i<0||i>=strip.Items.Count?null:strip.Items[i];
    }
    void TrackHome(MouseEventArgs e){
        string old=over;
        mx=e.X/ScaleUi;my=e.Y/ScaleUi;over=Hit(mx,my);
        if(over!=old)lastOverAt=now;
        Cursor=over=="search"||over=="atlasSearch"?Cursors.IBeam:over=="zoom"||pressed=="zoom"?Cursors.SizeWE:over=="name"?Cursors.IBeam:
            pressed=="model"&&moved||heldTile!=null&&moved?Cursors.SizeAll:
            over==""||over=="blank"||over=="dismiss"||over=="drag"?Cursors.Default:Cursors.Hand;
    }
    void SetSlider(){previewZoom=78+(int)Math.Round(Sat((mx-805)/181)*32);}
    void HomeDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left&&e.Button!=MouseButtons.Right)return;
        TrackHome(e);keyboardMode=false;tabStopKey="";WakeRoom();
        if(editing.Length!=0){
            bool same=over==editing;
            FinishEdit(true);if(same)return;
        }
        var h=GetTile(over);
        if(e.Button==MouseButtons.Right){
            if(h!=null&&!h.IsPacket)BrowseDetails(h.Locked?Guide:Album,h.Card);
            else if(over=="model"&&session.Active.Who.IsMount)BrowseDetails(Dress,null);
            return;
        }
        if(over=="drag"&&parentStudio!=null){
            pressed="";parentStudio.HomeDrag();return;
        }
        pressed=over;downX=mx;downY=my;moved=false;beginYaw=viewYaw;
        touchedPart=over=="model"?StudioPart(mx,my):0;
        heldTile=h!=null&&!h.IsPacket?h:null;
        if(pressed=="scrollGrid"){
            scrollGrip=my>=ThumbY&&my<=ThumbY+ThumbLength?my-ThumbY:ThumbLength/2;
            DragGrid();
        }
        if(pressed=="zoom")SetSlider();
        if(pressed=="tear"){Sound(CardCue.Grip);tear=0;pulled=false;}
        if(liveWindow&&(pressed=="scrollGrid"||pressed=="model"||pressed=="tear"||pressed=="zoom"||heldTile!=null))Capture=true;
        RedrawHome();
    }
    bool InDropArea {get{return mx>stageX-206&&mx<stageX+206&&(!Browsing||mx<400)&&my>10&&my<stageFeet+39;}}
    void HomeMove(MouseEventArgs e){
        var old=over;TrackHome(e);
        if(pressed!=""&&Math.Abs(mx-downX)+Math.Abs(my-downY)>5)moved=true;
        if(pressed=="scrollGrid")DragGrid();
        else if(pressed=="model"&&moved){
            focused=RewardKind.Pet;
            turnTarget=viewYaw=beginYaw+(mx-downX)*.013;
        }else if(heldTile!=null&&moved){
            if(InDropArea){if(ghost==null)ghost=session.Preview(heldTile.Card,false);}
            else ghost=null;
        }else if(pressed=="tear"){
            tear=Sat((mx-downX)/213);
            if(tear>.09&&!pulled){pulled=true;Sound(CardCue.Pull);}
        }else if(pressed=="zoom")SetSlider();
        if(old!=over||pressed.Length>0||!reduce)WakeRoom();
        if(old!=over||pressed.Length>0)Invalidate();
    }
    void CancelHomeDrag(bool cancelled=false){
        if(cancelled&&pressed=="model")turnTarget=beginYaw;
        ghost=null;heldTile=null;pressed="";moved=false;previewZoom=0;tear=0;pulled=false;
        if(Capture)Capture=false;
        if(!IsDisposed)Invalidate();
    }
    void HomeUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        TrackHome(e);
        string op=pressed;
        bool dragged=moved||Math.Abs(mx-downX)+Math.Abs(my-downY)>5;
        bool ripped=tear>=.48||mx-downX>=103;
        var tile=heldTile;int v=previewZoom;
        CancelHomeDrag();
        if(op=="zoom"){
            if(v>0)Protect(delegate{session.Prefs.Resize(v);});
        }else if(op=="tear"){
            if(ripped||!dragged&&over==op)RunHome("reveal");
        }else if(tile!=null&&dragged){
            if(InDropArea)Protect(delegate{PickCard(tile.Card,false);});
        }else if(op=="model"&&dragged){
            if(Math.Abs(NormalYaw())>1.1)Hint("点一下回到正面");
        }else if(op==over&&op.Length>0)RunHome(op);
        RedrawHome();
    }
    int wheelRemainder,wheelSurface=-1;
    double wheelAt;
    void HomeWheel(MouseEventArgs e){
        if(e.Delta==0||pressed!=""||heldTile!=null)return;
        if(atlasOpen?!AtlasList||atlasMenu!="":modal!=0||popup!=""||editing=="name")return;
        // Precision trackpads may emit many fractions of one detent.
        int surface=atlasOpen?9:drawer;
        if(surface!=wheelSurface||now-wheelAt>.4||Math.Sign(wheelRemainder)!=Math.Sign(e.Delta))wheelRemainder=0;
        wheelSurface=surface;wheelAt=now;
        int unit=Math.Max(1,SystemInformation.MouseWheelScrollDelta);
        wheelRemainder+=e.Delta;
        int steps=wheelRemainder/unit;wheelRemainder%=unit;
        if(steps==0)return;
        if(atlasOpen){AtlasMove(atlasPage-steps);return;}
        if(Browsing)BrowseRow(startTile-steps*ColumnsHome,false);
        else if(drawer!=0){keyboardMode=false;keyboardTile=-1;tabStopKey="";ScrollStrip(-steps*3);}
        else{turnTarget+=steps*.4;RedrawHome();}
    }
    void Pat(){
        if(!session.ShowingPair&&!session.Active.Who.IsFigure){
            RewardKind piece=touchedPart==1?RewardKind.Head:RewardKind.Neck;
            if(touchedPart!=0&&Rewards.Wearing(session.Active.Look,piece)>0){
                session.Remove(piece);AfterFit(session.Active.Who,true);Hint("已取下，点撤销可以戴回去");return;
            }
        }
        if(Math.Abs(NormalYaw()+.41)>.58){TurnTo(-.41);Hint("转回来啦",1);return;}
        if(focused==RewardKind.Trail||focused==RewardKind.Trick||focused==RewardKind.Aura)focused=RewardKind.Pet;
        patX=actorTarget.Contains(mx,my)?mx:stageX+40;
        patY=actorTarget.Contains(mx,my)?my:stageFeet-160+40*Fold;
        touchAt=now;
        if(reduce)Hint("轻轻摸了摸「"+session.Active.Title+"」",1.5);
    }
    void EscapeHome(){
        if(pressed!=""){CancelHomeDrag(true);return;}
        if(editing!=""){FinishEdit(false);return;}
        if(popup=="updates"||popup=="rotation"){popup="settings";return;}
        if(popup!=""){popup="";return;}
        if(modal==2){DismissFan();return;}
        if(modal==1||modal==3){modal=0;hits.Clear();over="";return;}
        if(finding!=""){SearchChanged("");return;}
        if(drawer!=0){Drawer(0);return;}
        AskClose();
    }
    void Protect(Action action){
        try{action();}
        catch(Exception ex){
            if(!(ex is IOException||ex is UnauthorizedAccessException||ex is InvalidDataException||ex is ArgumentException))throw;
            if(InProgress&&modal==1)packet=ChosenPack;
            Notify("未能保存，进度已保留，请稍后重试");
        }
        RedrawHome();
    }
    void RunHome(string op){
        if(IsDisposed||!StudioPage||op=="")return;
        Protect(delegate{HomeAction(op);});
    }
    void HomeAction(string op){
        if(ResolvingOptions){
            if(op=="acceptOptions"||op=="dismiss"||op=="escape"){
                bool commit=popup=="commitOptions";popup="";hits.Clear();
                parentStudio.ResolveOptions(commit,op=="acceptOptions");
            }
            return;
        }
        if(atlasOpen){AtlasAction(op);return;}
        if((op=="atlas"||op=="atlasFind")&&modal!=2){OpenAtlas(op=="atlasFind");return;}
        if(op=="escape"){EscapeHome();return;}
        if(op=="dismiss"){popup="";return;}
        if(op=="blank")return;
        if(modal==3){
            if(op=="paceOpen"&&book.CanContinue)OpenWrapper();
            else if(op=="paceDone")EscapeHome();
            return;
        }
        if(modal==1){
            if(op=="reveal")Reveal();
            else if(op=="later")Stash();
            else if((op=="packNext"||op=="packPrev")&&!FixedTheme){
                packet=book.Pace.Cycle(packet,op=="packNext"?1:-1);Sound(CardCue.Switch);
            }
            return;
        }
        if(modal==2){FanAction(op);return;}
        if(op=="confirm"){AcceptOffer();return;}
        if(op=="abandon"){if(parentStudio!=null)parentStudio.HidePanel();return;}
        if(op=="settings"){popup=popup=="settings"?"":"settings";return;}
        if(DailyMode&&(op=="rotation"||popup=="rotation")){
            if(op=="rotationBack"){popup="settings";return;}
            var policy=book.Schedule.Rotation;
            if(op=="rotation")popup="rotation";
            else if(op=="rotateTry"){
                var picks=CompanionRotation.Choices(session,figuresReady,policy.Stars);
                if(picks.Count>1)picks.RemoveAll(c=>c.Plate==session.Active.Who.Plate);
                if(picks.Count>0){popup="";PickCard(picks[new Random().Next(picks.Count)],false);}
                return;
            }
            else if(op=="rotateStars")policy.Configure(policy.Mode,!policy.Stars);
            else foreach(int m in CompanionRotation.Options)
                if(op=="rotate"+m){policy.Configure(m,policy.Stars);return;}
            rotationChoices=CompanionRotation.Choices(session,figuresReady,policy.Stars).Count;
            return;
        }
        if(op=="updates"&&parentStudio!=null&&parentStudio.UpdateOptions!=null){popup="updates";return;}
        if(popup=="updates"&&parentStudio!=null&&parentStudio.UpdateOptions!=null){
            var prefs=parentStudio.UpdateOptions;
            if(op=="updateBack"){popup="settings";return;}
            if(op=="updateDaily")parentStudio.UpdateChoice(!prefs.Automatic,prefs.Source);
            else if(op=="updateApp"||op=="updatePets")parentStudio.CheckForUpdates(op=="updatePets");
            else if(op=="updateSource0"||op=="updateSource1"||op=="updateSource2")
                parentStudio.UpdateChoice(prefs.Automatic,op[op.Length-1]-'0');
            return;
        }
        if(op=="filter"){if(!Browsing)popup=popup=="filter"?"":"filter";return;}
        if(Browsing&&BrowserAction(op)){popup="";return;}
        if(op.StartsWith("kind",StringComparison.Ordinal)){
            int n=Suffix(op,4);
            if(n>=0&&n<StudioIndex.Filters[drawer].Length){
                popup="";category=n;finding="";FillStrip(true);
            }
            return;
        }
        if(op=="quiet"){Do("sound");return;}
        if(op=="outline"||op=="motion"){
            if(parentStudio!=null)parentStudio.HomeOption(op=="outline"?"bodyOutline":"reduce");
            RefreshStyleArt();return;
        }
        if(op=="moreSettings"){if(parentStudio!=null)parentStudio.HomeOption("settings");return;}
        popup="";
        if(op=="close"){AskClose();return;}
        if(op=="undo"){UndoFit();return;}
        if(op=="apply"){Commit();return;}
        if(op=="name"||op=="search"){BeginEdit(op=="name");return;}
        if(op=="clearSearch"){SearchChanged("");return;}
        if(op=="model"){Pat();return;}
        if(op=="gift"){OpenWrapper();return;}
        if(op=="pace"){OpenSchedule();return;}
        if(op=="collapse"){Drawer(0);return;}
        if(op=="earlier"||op=="laterTiles"){ScrollStrip((op=="earlier"?-1:1)*(showCount-1));return;}
        if(op=="details"){BrowseDetails(drawer==StudioIndex.Style?Dress:Album,null);return;}
        if(op=="friends"){Drawer(StudioIndex.Friends);return;}
        if(op.StartsWith("dock",StringComparison.Ordinal)){
            int n=Suffix(op,4);if(n>=1&&n<=3)Drawer(drawer==n?0:n);return;
        }
        var tile=GetTile(op);
        if(tile!=null){
            if(tile.IsPacket)OpenWrapper();
            else PickCard(tile.Card,drawer==StudioIndex.Style||drawer==StudioIndex.Album);
        }
    }
    bool HomeKey(Keys keys,bool repeat){
        if(editing.Length!=0)return EditKey(keys);
        if(atlasOpen)return AtlasKeys(keys,repeat);
        if(keys==Keys.Escape){tabStopKey="";if(!repeat)RunHome("escape");return true;}
        if(NavigateHome(keys,repeat))return true;
        if(keys==Keys.Space||keys==Keys.Enter){
            if(repeat||pressed!="")return true;
            if(popup=="offer")RunHome("confirm");
            else if(popup!="")RunHome("dismiss");
            else if(modal==1)RunHome("reveal");
            else if(modal==2)RunHome(WaitingFan?"nextFace":"done");
            else if(modal==3)RunHome(book.CanContinue?"paceOpen":"paceDone");
            else if(keys==Keys.Enter&&keyboardMode&&keyboardTile>=0)RunHome("pick"+keyboardTile);
            else if(keys==Keys.Enter&&drawer!=0&&strip.Items.Count==0)return true;
            else if(keys==Keys.Enter&&session.Changed)RunHome("apply");
            else{touchedPart=0;RunHome("model");}
            return true;
        }
        if(popup!="")return false;
        if(modal!=0){
            if(modal==1&&(keys==Keys.Left||keys==Keys.Right)){RunHome(keys==Keys.Left?"packPrev":"packNext");return true;}
            if(modal==2&&keys>=Keys.NumPad1&&keys<=Keys.NumPad5){if(!repeat)RunHome("prize"+((int)keys-(int)Keys.NumPad1));return true;}
            if(modal==2&&keys>=Keys.D1&&keys<=Keys.D5){if(!repeat)RunHome("prize"+((int)keys-(int)Keys.D1));return true;}
            return false;
        }
        if(keys==(Keys.Control|Keys.Z)){RunHome("undo");return true;}
        if(keys==(Keys.Control|Keys.F)||keys==Keys.OemQuestion||keys==Keys.Divide){RunHome("search");return true;}
        if(keys==Keys.F2){RunHome("name");return true;}
        if(keys==(Keys.Control|Keys.S)){
            if(!repeat&&session.Active.Who.IsMount){BrowseDetails(Dress,null);Do("camera");}
            return true;
        }
        if(keys==(Keys.Control|Keys.Tab)||keys==(Keys.Control|Keys.Shift|Keys.Tab)){
            Drawer((drawer+(keys==(Keys.Control|Keys.Tab)?0:1))%3+1);return true;
        }
        if(keys>=Keys.D1&&keys<=Keys.D3){if(!repeat)RunHome("dock"+((int)keys-(int)Keys.D0));return true;}
        if(BrowserKeys(keys,repeat))return true;
        if(keys==Keys.Left||keys==Keys.Right||keys==Keys.Home||keys==Keys.End){
            int inc=keys==Keys.Left?-1:1;
            if(drawer==0){
                if(keys==Keys.Home||keys==Keys.End)TurnTo(-.41);
                else turnTarget+=.37*inc;
            }else if(strip.Items.Count>0){
                if(!keyboardMode||keyboardTile<0)keyboardTile=startTile;
                else keyboardTile+=inc;
                if(keys==Keys.Home)keyboardTile=0;if(keys==Keys.End)keyboardTile=strip.Items.Count-1;
                keyboardTile=Math.Max(0,Math.Min(strip.Items.Count-1,keyboardTile));keyboardMode=true;
                if(keyboardTile<startTile)ScrollStrip(keyboardTile-startTile);
                if(keyboardTile>=startTile+showCount)ScrollStrip(keyboardTile-startTile-showCount+1);
            }
            RedrawHome();return true;
        }
        return false;
    }
}
#endif
