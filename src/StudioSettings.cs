#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Pocket;

// The settings view borrows Studio's physical backdrop and stage. Neither
// the album nor its in-progress fitting is opened a second time.
internal sealed partial class CardRoom
{
    internal void PreferencesBackdrop(Graphics g)
    {
        var state=g.Save();
        g.ResetTransform();
        Afternoon(g);
        g.Restore(state);
    }
    internal void PreferencesBrand(Graphics g)
    {
        var state=g.Save();
        g.ScaleTransform(984f/W,984f/W);
        BrandHome(g);
        g.Restore(state);
    }
    internal void PreferencesStage(Graphics g,float x,float y)
    {
        const float scale=.69f;
        g.DrawImage(platform,R(x-280*scale,y-70*scale,560*scale,185*scale));
    }
    internal string PreferencesName {get{return session.Active.Title;}}
    internal void PreferencesPortrait(Graphics g,double time,double petting,float factor)
    {
        var f=session.Active;
        if(!f.Who.IsFigure&&f.Look.Buddy<=100)PlinthShadow(g,0,0,.69f);
        renderer.OnPlinth=true;
        try{PetOnStage(g,f,450f/146*.69f*(Zoom*.01f)*factor,time,reduce?0:petting);}
        finally{renderer.OnPlinth=false;}
    }
    internal static void PreferencesSheet(Graphics g,RectangleF rect)
    {
        Drop(g,rect,25,2);
        Fill(g,rect,A(C(0xfffdf9),246),25);
        Frame(g,rect,A(Color.White,196),1,25);
    }
    internal static void PreferencesGlyph(Graphics g,string symbol,float x,float y,Color paint)
    {
        Glyph(g,symbol,x,y,paint);
    }
    internal bool PackEnabled {get{return !book.Silent;}}
    internal bool PackUnavailable {get{return HostSilent;}}
    internal void TogglePackSound(){Do("sound");}
    internal void RefreshStyleArt(){ClearStudioThumbs();ClearImages();ClearFlatJackets();}
}

sealed partial class StudioWindow
{
    // Retain the existing setting IDs for the Windows shell integration.
    const int PrefHome=-1,PrefSound=0,PrefKeys=1,PrefMode=2,PrefGuard=3,PrefPointer=5,PrefMoves=6,PrefLook=7,PrefDisplay=8,PrefTalk=9;
    static readonly int[] PrefIndex={PrefMode,PrefGuard,PrefDisplay,PrefPointer,PrefSound,PrefTalk,PrefKeys,WindowsPage,PrefMoves};
    bool previewOnPlinth,fromMode;
    double prefPat=-5;
    bool IsPreferences {get{return Lounge!=null&&!homeShowing;}}
    bool ToolsPage {get{return settingsTab==PrefMoves||settingsTab==PrefLook;}}
    void PreferencePage(int id)
    {
        if(id<PrefHome||id>PrefTalk)return;
        if(id!=PrefTalk)LeaveTalk();
        if(id!=PrefDisplay&&!painting)ReleaseFadePreview();
        if(settingsTab==PrefMoves&&id!=PrefMoves){currentActionLabel=queuedPreviewDemo="";activeExpression=10;}
        if(id!=PrefGuard||settingsTab!=PrefGuard)fromMode=id==PrefGuard&&settingsTab==PrefMode;
        settingsTab=id;
        activeTab=id==PrefLook?0:id==PrefMoves?2:id==PrefPointer?1:3;
        pinAt=0;places=inside=false;focus=-1;
        hoverTag=pressedTag="";hoverIndex=pressedId=-1;
        zones.Clear();Cursor=Cursors.Default;
        if(id==WindowsPage)ReadStartup();
        Invalidate();
    }
    void PreferenceBack()
    {
        if(pinAt>0){pinAt=0;focus=-1;Invalidate();return;}
        if(settingsTab==PrefHome)ResumeHome(false);
        else PreferencePage(fromMode?PrefMode:PrefHome);
    }
    bool PreferenceCommand(string key,int id)
    {
        if(settingsTab==PrefTalk&&TalkCommand(key,id))return true;
        if(key=="prefPet"){
            if(!current.Reduce){prefPat=watch.Elapsed.TotalSeconds;Invalidate();}
            return true;
        }
        if(key=="pref"){PreferencePage(id);return true;}
        if(key=="prefMode"){
            if(id==3&&Selection.Fixed)return true;
            Dispatch("spot",id==0?Partner.Smart:id==1?Partner.Classic:id==2?Partner.Playful:0);
            return true;
        }
        if(key=="prefTool"){PreferencePage(id==0?PrefMoves:PrefLook);return true;}
        if(key=="prefBack"){PreferenceBack();return true;}
        if(key=="guardPage"){PreferencePage(PrefGuard);return true;}
        if(key=="audio"){PreferencePage(PrefSound);return true;}
        if(key=="fadeActive"||key=="fadeSeconds"){
            int delay=key=="fadeActive"?(current.PetFadeDelay>0?0:3):fadeSeconds[id];
            if(ComfortChanged!=null)ComfortChanged("fadeDelay",delay);
            Invalidate();return true;
        }
        if(key=="packPrompt"){
            promptSaveError=!Lounge.SwitchPackNotices();
            Invalidate();return true;
        }
        if(key=="packSound"){
            if(!Lounge.PackUnavailable)Lounge.TogglePackSound();
            Invalidate();return true;
        }
        return false;
    }
    void CyclePreference(int direction)
    {
        int pos=Array.IndexOf(PrefIndex,settingsTab==PrefLook?PrefMoves:settingsTab);
        if(pos<0&&direction<0)pos=0;
        PreferencePage(PrefIndex[(pos+direction+PrefIndex.Length)%PrefIndex.Length]);
    }
    void PreferencesPalette()
    {
        Colors(false);
        paper=C(0xfffdf9);soft=Color.White;panel=C(0xf4eee6);
        ink=C(0x292736);muted=C(0x796b5e);line=C(0xede4da);
        peach=C(0xffefdd);accent=C(0xef8037);accentInk=C(0xa54a13);
        green=C(0x44815f);warning=C(0xb54b39);
    }
    void PrefPill(Graphics g,RectangleF r,string label,string key,int id,bool darkFill)
    {
        bool hot=IsHover(key,id);
        Color bg=darkFill?(hot?C(0x484451):ink):hot?peach:Color.FromArgb(208,Color.White);
        FillRound(g,r,r.Height/2,bg,darkFill?Color.Transparent:Color.FromArgb(192,Color.White),darkFill?0:1);
        Write(g,label,r,13,darkFill?Color.White:hot?accentInk:ink,true);
        AddZone(r,key,id,label);
    }
    void PreferenceHeader(Graphics g)
    {
        Lounge.PreferencesBrand(g);
        var back=R(805,24,126,38);
        bool hot=IsHover("cards",0);
        FillRound(g,back,19,hot?peach:Color.FromArgb(180,Color.White),Color.White,1);
        CardRoom.PreferencesGlyph(g,"prev",826,43,hot?accentInk:muted);
        string title=T("返回首页","Back to Studio");
        Write(g,title,R(836,24,85,38),13,hot?accentInk:ink,true);
        AddZone(back,"cards",0,title);
        if(IsHover("hide",0))Dot(g,953,43,16,Color.White);
        CardRoom.PreferencesGlyph(g,"x",953,43,IsHover("hide",0)?warning:muted);
        AddZone(R(935,24,36,38),"hide",0,T("收起 Studio","Hide Studio"));
        if(!current.Saved)Write(g,words.SaveError,R(274,24,188,38),12.5f,warning,true);
        if(current.Legacy)PrefPill(g,R(487,25,286,36),words.OldLive,"legacy",0,false);
    }
    bool PortraitTick()
    {
        if(!previewOnPlinth||currentActionLabel!=""||queuedPreviewDemo!=""||stageReset)return false;
        // Do not run an unseen action model or its audio under an idle portrait.
        bool still=current.Reduce||!ContainsFocus;
        int delay=still?180:watch.Elapsed.TotalSeconds-prefPat<1?25:50;
        if(stageTimer.Interval!=delay)stageTimer.Interval=delay;
        if(!still)Invalidate(Rectangle.Ceiling(R(28*dpi,96*dpi,349*dpi,296*dpi)));
        return true;
    }
    void PaintPreferencePet(Graphics g,RectangleF box)
    {
        if(previewOnPlinth){
            g.TranslateTransform(205,336);
            double time=watch.Elapsed.TotalSeconds,age=time-prefPat;
            double rub=age>=0&&age<.95?Math.Sin(age*Math.PI/.95):0;
            float factor=settingsTab==PrefMode?1+.13f*(Selection.Size-1):1;
            Lounge.PreferencesPortrait(g,time,rub,factor);
        }else{
            g.TranslateTransform(box.X,box.Y);
            PaintActors(g);
        }
    }
    Bitmap fadePreview;
    void ReleaseFadePreview()
    {
        if(fadePreview!=null){fadePreview.Dispose();fadePreview=null;}
    }
    void PaintFadePreview(Graphics g,RectangleF box)
    {
        // Fade only the finished character. Applying alpha to individual parts
        // would expose hidden markings and tint the platform underneath.
        var rect=new Rectangle(12,79,370,314);
        int w=(int)Math.Ceiling(rect.Width*dpi),h=(int)Math.Ceiling(rect.Height*dpi);
        if(fadePreview==null||fadePreview.Width!=w||fadePreview.Height!=h){
            ReleaseFadePreview();
            fadePreview=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        }
        using(var layer=Graphics.FromImage(fadePreview)){
            layer.Clear(Color.Transparent);
            layer.InterpolationMode=g.InterpolationMode;
            layer.SmoothingMode=g.SmoothingMode;
            layer.ScaleTransform(w/(float)rect.Width,h/(float)rect.Height);
            layer.TranslateTransform(-rect.X,-rect.Y);
            PaintPreferencePet(layer,box);
        }
        using(var attr=new ImageAttributes()){
            attr.SetColorMatrix(new ColorMatrix{Matrix33=1-DisplayFade*.01f});
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(fadePreview,rect,0,0,w,h,GraphicsUnit.Pixel,attr);
        }
    }
    void PreferenceStage(Graphics g)
    {
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        Lounge.PreferencesStage(g,205,ToolsPage?307:336);
        var box=Stage;
        var savedState=g.Save();
        try{
            var area=R(12,79,370,ToolsPage?290:314);
            g.SetClip(area,CombineMode.Intersect);
            if(settingsTab==PrefDisplay && DisplayFade>0)PaintFadePreview(g,box);
            else PaintPreferencePet(g,box);
        }finally{
            if(previewCat!=null)previewCat.OnPlinth=false;
            g.Restore(savedState);
        }
        if(previewOnPlinth)AddZone(R(76,113,258,251),"prefPet",0,T("摸摸伙伴","Pet your companion"));
        else AddZone(box,"stage",0);
        if(!String.IsNullOrEmpty(currentActionLabel)){
            var label=R(106,88,198,32);
            FillRound(g,label,16,Color.FromArgb(219,Color.White),Color.Transparent,0);
            Write(g,currentActionLabel,label,13,accentInk,true);
        }
    }
    void PreferenceCompanion(Graphics g)
    {
        bool details=activeTab==0&&family==0&&detailView;
        bool expr=family==1&&Selection.Id==0;
        bool extra=ToolsPage&&(details||CompareStock||expr);
        string title=previewOnPlinth&&!Selection.Duo?Lounge.PreferencesName:PreviewTitle();
        Write(g,title,R(28,extra?371:396,354,38),21,ink,true);
        if(extra){
            if(details)ViewButtons(g);
            else if(CompareStock)CompareButton(g);
            else ExpressionChoices(g);
        }else{
            string status=!current.Saved?words.SaveError:!current.ArtReady?words.Missing:
                HasPendingEdit?words.Pending:current.Paused?words.Paused:Lounge.HasStudioEdit?T("试搭中","Previewing"):ModeName(Selection);
            Write(g,status,R(40,437,330,25),13,!current.Saved||!current.ArtReady?warning:muted);
        }
        if(ToolsPage){
            for(int i=0;i<3;i++){
                int id=PartnerShortcut(i);
                PrefPill(g,R(36+115*i,463,109,35),family==0?PartnerAction(id):words.Moves[id],
                    family==0?"cat":"move",id,false);
            }
        }
        if(HasPendingEdit&&!places&&pinAt<=0){
            PrefPill(g,R(110,525,190,46),T("应用到桌面","Apply to desktop"),"apply",0,true);
            if(extra)Write(g,words.Pending,R(33,580,344,29),12.5f,muted);
        }else{
            PrefPill(g,R(139,522,132,40),current.Paused?T("继续陪伴","Resume"):T("暂停陪伴","Pause"),"pause",0,current.Paused);
            string other=CardCloset.PreviousName(Book.Current);
            if(other==null&&Book.HasPrevious&&(current.ArtReady||Book.Previous.Kind==0))other=words.Name(Book.Previous);
            if(other!=null&&!HasPendingEdit&&!Lounge.HasStudioEdit){
                if(other==title||other==PreviewTitle()||other==words.Name(Book.Current))other=T("上一套搭配","last outfit");
                var r=R(58,572,294,34);
                Write(g,words.Switch+"  "+other,r,12.5f,IsHover("previous",0)?accentInk:muted);
                AddZone(r,"previous",0,words.Switch+" "+other);
            }
        }
    }

    string PrefTitle(int id)
    {
        switch(id){
            case PrefMode:return words.Mode;
            case PrefGuard:return words.Guard;
            case PrefDisplay:return words.Display;
            case PrefPointer:return T("指针与玩具","Pointer & toys");
            case PrefSound:return words.SoundLanguage;
            case PrefTalk:return TalkTitle;
            case PrefKeys:return T("快捷键","Shortcuts");
            case WindowsPage:return T("启动与系统","Startup & system");
            case PrefMoves:case PrefLook:return T("动作与造型","Actions & styles");
            default:return words.Settings;
        }
    }
    string PrefSummary(int id)
    {
        switch(id){
            case PrefMode:return ModeName(Selection)+"   ·   "+Loc.Sizes[Selection.Size];
            case PrefGuard:return T("全屏、截图、拖选文字","Full screen, capture, selection");
            case PrefDisplay:return words.DisplayHint;
            case PrefPointer:return PointerTitle(current.CursorToy);
            case PrefTalk:return TalkSummary;
            case PrefSound:return (Book.Muted?words.MutedAll:VolLevels[Book.Levels[family]]+"%")+"   ·   "+Locale.NativeNames[current.Lang];
            case PrefKeys:return current.StudioKey?"Alt + P":words.PauseKey;
            case WindowsPage:return words.StartupTitle+"   ·   Windows";
            case PrefMoves:return T("试动作、调花色","Preview gestures and coats");
            default:return "";
        }
    }
    static void SettingIcon(Graphics g,int id,float x,float y,Color color)
    {
        var state=g.Save();g.TranslateTransform(x,y);
        using(var p=new Pen(color,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            switch(id){
                case PrefMode:
                    g.DrawEllipse(p,-3,-3,6,6);
                    g.DrawEllipse(p,-8,-8,16,16);
                    g.DrawLine(p,0,-10,0,-7);g.DrawLine(p,0,7,0,10);
                    g.DrawLine(p,-10,0,-7,0);g.DrawLine(p,7,0,10,0);break;
                case PrefGuard:
                    g.DrawBezier(p,2,-9,-11,-9,-12,8,0,9);
                    g.DrawBezier(p,0,9,6,9,9,5,9,1);
                    g.DrawBezier(p,9,1,3,4,-2,-3,2,-9);break;
                case PrefDisplay:
                    g.DrawRectangle(p,-9,-7,18,12);g.DrawLine(p,-5,9,5,9);
                    g.DrawLine(p,0,5,0,9);break;
                case PrefPointer:
                    g.DrawPolygon(p,new[]{new Point(-7,-9),new Point(9,-2),new Point(3,0),new Point(9,6),
                        new Point(6,9),new Point(0,3),new Point(-2,9)});break;
                case PrefSound:
                    g.DrawPolygon(p,new[]{new Point(-9,-3),new Point(-5,-3),new Point(0,-8),
                        new Point(0,8),new Point(-5,3),new Point(-9,3)});
                    g.DrawArc(p,-5,-5,10,10,-45,90);g.DrawArc(p,-9,-9,18,18,-50,100);break;
                case PrefTalk:
                    using(var chat=RoundedRect(R(-9,-8,18,14),5))g.DrawPath(p,chat);
                    g.DrawLine(p,-3,6,-6,9);
                    for(int i=-1;i<=1;i++)Dot(g,4.5f*i,-1,1.15f,color);
                    break;
                case PrefKeys:
                    using(var shape=RoundedRect(R(-10,-7,20,14),3))g.DrawPath(p,shape);
                    for(int i=-1;i<=1;i++)Dot(g,4.5f*i,-2,1,color);
                    g.DrawLine(p,-4,3,4,3);break;
                case WindowsPage:
                    g.DrawLine(p,0,-10,0,-1);g.DrawArc(p,-8,-7,16,16,-56,292);break;
                case PrefMoves:
                    using(var shape=new GraphicsPath()){
                        shape.AddBezier(-6,5,-6,3,-3,-1,0,-1);
                        shape.AddBezier(0,-1,3,-1,6,3,6,5);
                        shape.AddBezier(6,5,6,10,2,7,0,7);
                        shape.AddBezier(0,7,-2,7,-6,10,-6,5);g.DrawPath(p,shape);
                    }
                    for(int i=0;i<4;i++)g.DrawEllipse(p,-9+i*5f,i==0||i==3?-4:-8,3,4);
                    break;
            }
        }
        g.Restore(state);
    }
    void PreferenceMenu(Graphics g)
    {
        Write(g,words.Settings,R(424,91,260,44),23,ink,true,true);
        for(int i=0;i<PrefIndex.Length;i++){
            int id=PrefIndex[i];
            bool hot=IsHover("pref",id);
            float y=166+i*53;
            var zone=R(406,y-25,549,50);
            if(hot)FillRound(g,zone,16,C(0xfbf2e7),Color.Transparent,0);
            if(i!=0)Divider(g,475,y-26.5f,933);
            Dot(g,442,y,18,hot?C(0xffe4c4):C(0xf6eee3));
            SettingIcon(g,id,442,y,hot?accentInk:C(0x99643e));
            string title=PrefTitle(id),summary=PrefSummary(id);
            Write(g,title,R(475,y-20,185,40),15.5f,ink,true,true);
            Color tone=hot?accentInk:muted;
            using(var format=new StringFormat(centered){Alignment=StringAlignment.Far,Trimming=StringTrimming.EllipsisCharacter})
            using(var brush=new SolidBrush(tone))
                g.DrawString(summary,TypeFace(13,false),brush,R(660,y-20,237,40),format);
            CardRoom.PreferencesGlyph(g,"next",925,y,tone);
            AddZone(zone,"pref",id,title+" · "+summary);
        }
    }
    void PreferenceHeading(Graphics g)
    {
        bool hot=IsHover("prefBack",0);
        var back=R(404,88,96,38);
        if(hot)FillRound(g,back,19,panel,Color.Transparent,0);
        CardRoom.PreferencesGlyph(g,"prev",423,107,hot?accentInk:muted);
        Write(g,fromMode?words.GoBack:words.Settings,R(435,88,65,38),14,hot?accentInk:muted,true,true);
        AddZone(back,"prefBack",0,fromMode?words.GoBack:T("返回设置","Back to settings"));
        if(ToolsPage){
            Bar(g,R(561,88,247,38),new[]{words.Actions,T("造型","Style")},settingsTab==PrefMoves?0:1,"prefTool",13);
        }else{
            Write(g,PrefTitle(settingsTab),R(506,84,347,44),19,ink,true);
            Divider(g,425,137,934);
        }
    }
    void RenderPreferences(Graphics g)
    {
        PreferencesPalette();g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        Lounge.PreferencesBackdrop(g);
        PreferenceHeader(g);
        previewOnPlinth=!ToolsPage&&Selection.Kind==Book.Current.Kind&&Selection.Id==Book.Current.Id&&
            !ChangedLooks()&&!ShowStock;
        PreferenceStage(g);
        PreferenceCompanion(g);
        CardRoom.PreferencesSheet(g,R(390,73,580,566));
        if(settingsTab==PrefHome)PreferenceMenu(g);
        else{
            PreferenceHeading(g);
            switch(settingsTab){
                case PrefMode:FollowPane(g);break;
                case PrefGuard:GuardPane(g);break;
                case PrefDisplay:DisplayPane(g);break;
                case PrefPointer:PointerPane(g);break;
                case PrefSound:SoundPane(g);break;
                case PrefTalk:TalkPane(g);break;
                case PrefKeys:ShortcutsPane(g);break;
                case WindowsPage:SystemPane(g);break;
                case PrefMoves:Actions(g);break;
                case PrefLook:CompanionGallery(g);break;
            }
        }
        if(recording)PaintFocus(g);
    }

    const float Px=428,Pw=504;
    void SettingRow(Graphics g,float y,string label,string command,bool enabled,string note="",bool available=true,int id=0)
    {
        var area=R(Px-10,y,Pw+20,note.Length==0?47:64);
        bool hot=available&&IsHover(command,id);
        if(hot)FillRound(g,area,13,panel,Color.Transparent,0);
        float cy=y+area.Height/2;
        Write(g,label,R(Px,y+(note.Length==0?2:4),Pw-60,note.Length==0?43:29),14,available?ink:muted,true,true);
        if(note.Length>0)Write(g,note,R(Px,y+29,Pw-55,29),12.5f,muted,false,true);
        float sx=Px+Pw-40;
        FillRound(g,R(sx,cy-11,40,22),11,!available?C(0xebe4dd):enabled?accent:C(0xd6cdc4),Color.Transparent,0);
        Dot(g,sx+(enabled?29:11),cy,8.6f,Color.White);
        if(available)AddZone(area,command,id,note.Length==0?label:label+" · "+note,enabled);
    }
    void SettingNote(Graphics g,float y,string label,bool error=false)
    {
        Write(g,label,R(Px,y,Pw,29),12.5f,error?warning:muted,false,true);
    }
    void SettingTitle(Graphics g,float y,string label)
    {
        Write(g,label,R(Px,y,Pw,31),14,ink,true,true);
    }
    void FollowPane(Graphics g)
    {
        var item=Selection;
        int mode=item.Fixed?3:item.Spot==Partner.Smart?0:item.Spot==Partner.Classic?1:2;
        Bar(g,R(Px,160,Pw,43),new[]{words.Smart,words.Classic,words.Play,words.Park},mode,"prefMode",13);
        SettingNote(g,209,mode==0?words.SmartTip:mode==1?words.ClassicTip:mode==2?words.PlayTip:words.ParkTip);
        Divider(g,Px,249,Px+Pw);
        if(mode==0){
            SettingTitle(g,265,words.FollowSpace);
            Bar(g,R(Px+135,262,Pw-135,40),words.Distances,current.Distance,"distance",13);
            SettingRow(g,312,words.FindSpace,"findSpace",current.FindSpace);
            SettingNote(g,363,words.SampleHint);
            SettingNote(g,390,words.LocalHint);
            SettingNote(g,417,words.LimitHint);
            string status=SamplingStatus();
            Write(g,status,R(Px,452,Pw,28),12.5f,current.FindSpace?accentInk:muted,true,true);
        }else if(mode==3){
            SettingTitle(g,270,words.PositionTip);
            Bar(g,R(Px,310,Pw,41),new[]{words.Scenes[1],words.Scenes[2],words.Scenes[3],words.Scenes[4]},item.Spot,"spot",13);
            Write(g,item.Spot==Partner.Custom?item.Pin.X+", "+item.Pin.Y:words.Scenes[5],R(Px,370,258,42),
                14,item.Spot==Partner.Custom?accentInk:ink,true,true);
            PrefPill(g,R(Px+292,370,Pw-292,42),pinAt>0?Seconds(pinAt)+" s   ·   "+T("取消","Cancel"):words.PinLater,"pin",0,true);
            SettingNote(g,426,words.PinHint);
        }else{
            if(mode==1){
                SettingRow(g,261,words.ClearTip,"keepClear",current.KeepClear);
                SettingRow(g,314,words.DragGuard,"dragGuard",(current.PointerPolicy&1)==0);
                SettingRow(g,367,words.MarkTip,"markClick",(current.PointerPolicy&8)==0);
            }else{
                SettingRow(g,267,words.Fullscreen,"fullscreen",current.Fullscreen);
                SettingRow(g,325,words.Privacy,"captureHide",current.HideFromCapture);
                SettingNote(g,380,T("可随时暂停陪伴，没有声音，也不会挡住你。","Pause any time to hide and silence your companion."));
            }
            Divider(g,Px,428,Px+Pw);
            OptionLink(g,439,T("更多防干扰设置","More focus settings"),"guardPage",0);
        }
        Divider(g,Px,500,Px+Pw);
        Write(g,T("桌面大小","Desktop size"),R(Px,524,113,40),14,ink,true,true);
        Bar(g,R(Px+117,523,236,41),Loc.Sizes,item.Size,"size",13);
        PrefPill(g,R(Px+374,523,130,41),words.TrySize,"try",0,false);
        SettingNote(g,578,T("陪伴方式和大小需应用到桌面，其他设置即时生效。","Apply size and mode to the desktop. Other settings take effect immediately."));
    }
    void OptionLink(Graphics g,float y,string title,string command,int id)
    {
        var r=R(Px-10,y,Pw+20,45);
        bool hot=IsHover(command,id);
        if(hot)FillRound(g,r,12,panel,Color.Transparent,0);
        Write(g,title,R(Px,y,Pw-28,45),13.5f,hot?accentInk:ink,true,true);
        CardRoom.PreferencesGlyph(g,"next",Px+Pw-9,y+22,muted);
        AddZone(r,command,id,title);
    }
    bool promptSaveError;
    void PetFadeRow(Graphics g,float y)
    {
        int value=DisplayFade;
        Write(g,words.PetFade,R(Px,y,Pw-70,28),14,ink,true,true);
        Write(g,value+"%",R(Px+Pw-44,y,50,28),14,accentInk,true);
        petFadeTrack=R(Px,y+32,Pw,8);
        FillRound(g,petFadeTrack,4,C(0xe6ddd3),Color.Transparent,0);
        float fill=petFadeTrack.Width*value/90f;
        if(fill>0)FillRound(g,R(petFadeTrack.X,petFadeTrack.Y,Math.Max(8,fill),petFadeTrack.Height),4,accent,Color.Transparent,0);
        float thumb=petFadeTrack.X+fill;
        Dot(g,thumb,petFadeTrack.Y+4,IsHover("petFade",0)||dragFade>=0?9:8,Color.White);
        Dot(g,thumb,petFadeTrack.Y+4,IsHover("petFade",0)||dragFade>=0?7:6,accent);
        var hit=R(Px-8,y+22,Pw+16,28);
        AddZone(hit,"petFade",0,words.PetFade+" "+value+"%");
    }
    static readonly int[] fadeSeconds={1,3,5,10};
    void DisplayPane(Graphics g)
    {
        PetFadeRow(g,157);
        SettingRow(g,220,words.FadeActive,"fadeActive",current.PetFadeDelay>0);
        if(current.PetFadeDelay>0){
            Write(g,words.FadeWait,R(Px,274,215,38),13,muted,false,true);
            Bar(g,R(Px+220,274,Pw-220,38),new[]{"1 s","3 s","5 s","10 s"},
                Array.IndexOf(fadeSeconds,current.PetFadeDelay),"fadeSeconds",13);
        }
        else SettingNote(g,272,words.FadeHint);
        Divider(g,Px,332,Px+Pw);
        RateSlider(g,357);
        Divider(g,Px,475,Px+Pw);
        SettingRow(g,494,words.BodyOutline,"bodyOutline",Cat.BodyOutline);
        SettingRow(g,552,words.ReduceMotion,"reduce",current.Reduce);
    }
    void GuardPane(Graphics g)
    {
        int flags=current.PointerPolicy;
        SettingRow(g,151,words.Fullscreen,"fullscreen",current.Fullscreen);
        if(Lounge.DailyMode)SettingRow(g,198,promptSaveError?T("暂时无法保存，请重试","Save failed, try again"):T("在桌面提示新卡包","Show new packs on the desktop"),"packPrompt",Lounge.PackNotices);
        SettingRow(g,Lounge.DailyMode?245:204,words.Privacy,"captureHide",current.HideFromCapture);
        bool error=current.HideFromCapture&&!current.PrivacyReady;
        if(error)SettingNote(g,Lounge.DailyMode?288:249,words.HideError,true);
        Divider(g,Px,Lounge.DailyMode?319:281,Px+Pw);
        Write(g,T("仅在经典跟随时生效","Classic mode only"),R(Px,Lounge.DailyMode?322:294,Pw,27),12.5f,accentInk,true,true);
        SettingRow(g,Lounge.DailyMode?347:329,words.ClearTip,"keepClear",current.KeepClear);
        SettingRow(g,Lounge.DailyMode?394:376,words.DragGuard,"dragGuard",(flags&1)==0);
        SettingRow(g,Lounge.DailyMode?441:423,words.MarkTip,"markClick",(flags&8)==0);
        SettingTitle(g,Lounge.DailyMode?494:489,words.TextRegion);
        Bar(g,R(Px,532,Pw,41),words.TextChoices,(flags&6)/2,"overText",13);
        SettingNote(g,583,words.TextHint);
    }
    void ShortcutsPane(Graphics g)
    {
        string open=T("打开或收起 Studio","Open or hide Studio");
        SettingRow(g,159,open,"studioKey",current.StudioKey,"Alt + P");
        Divider(g,Px,234,Px+Pw);
        SettingRow(g,248,T("用鼠标呼出 Studio","Toggle Studio with the mouse"),"middleKey",current.MiddleKey,T("Alt + 鼠标中键","Alt + Middle click"));
        Divider(g,Px,326,Px+Pw);
        SettingTitle(g,351,words.PauseKey);
        Bar(g,R(Px,397,Pw,42),words.PauseKeys,current.PauseKey,"pauseKey",13);
        bool failed=current.StudioKey&&!current.HasKey || current.PauseKey!=0&&!current.HasPause;
        SettingNote(g,449,failed?words.LostKey:words.TrayTip,failed);
        Divider(g,Px,502,Px+Pw);
        SettingTitle(g,521,T("在 Studio 里","Inside Studio"));
        SettingNote(g,562,T("Esc 返回上一级，Tab 切换焦点，回车确认。","Esc goes back, Tab moves focus, Enter activates."));
    }

    void SoundPane(Graphics g)
    {
        string group=family==0?T("动物和奶蛙","Animals & Milk Frog"):words.Families[family];
        SettingRow(g,157,words.MuteAll,"mute",Book.Muted);
        Write(g,words.Audio+"   ·   "+group,R(Px,223,380,35),14,ink,true,true);
        PrefPill(g,R(Px+414,222,90,35),words.TrySound,"listen",0,false);
        Bar(g,R(Px,270,Pw,40),new[]{Loc.Mute,"15%","35%","65%","100%"},Book.Levels[family],"vol",13);
        string hint=current.Paused?T("继续陪伴后可试听。","Resume to hear the preview."):
            Book.Muted?words.WaitAll:Book.Levels[family]==0?words.WaitGroup:words.SoundTip;
        SettingNote(g,324,hint);
        bool off=Lounge.PackUnavailable;
        SettingRow(g,381,T("卡包音效","Pack sounds")+(off?T("  ·  已静音","  ·  Muted"):""),
            "packSound",Lounge.PackEnabled&&!off,"",!off);
        Divider(g,Px,460,Px+Pw);
        SettingTitle(g,490,Loc.LanguageSection);
        Bar(g,R(Px,537,Pw,43),Locale.NativeNames,current.Lang,"lang",12.5f);
    }
    void PointerPane(Graphics g)
    {
        SettingTitle(g,151,T("鼠标指针","Cursor"));
        for(int i=0;i<8;i++){
            var box=R(Px+(i%2)*257,194+(i/2)*51,247,44);
            bool import=i==7,selected=!import&&current.CursorToy==i;
            string key=import?"cursorImport":"cursor";
            int id=import?0:i;
            bool hot=IsHover(key,id);
            FillRound(g,box,13,selected?peach:hot?panel:soft,selected?accent:line,selected?1.35f:1);
            var icon=R(box.X+11,box.Y+8,28,28);
            if(import)Write(g,"+",icon,20,accentInk,true);
            else CursorToys.DrawToyIcon(g,icon,i,false,customThumb);
            string title=import?Loc.CursorImport:PointerTitle(i);
            Write(g,title,R(box.X+48,box.Y,box.Width-78,44),13,selected?accentInk:ink,true,true);
            if(selected)Check(g,box.Right-20,box.Y+22);
            AddZone(box,key,id,title,selected);
        }
        SettingRow(g,412,Loc.LaserTrailLabel,"laserTrail",current.LaserTrail);
        SettingRow(g,462,T("伙伴会追着玩具跑","Chase pointer toys"),"toyReaction",current.ToyReaction);
        SettingRow(g,512,Loc.YarnLabel,"yarn",current.Yarn);
        Divider(g,Px,570,Px+Pw);
        SettingNote(g,584,Loc.CursorSafeNote);
    }
    string PointerTitle(int i)
    {
        if(i==CursorToys.Custom&&!String.IsNullOrEmpty(current.CustomCursorPath))
            return System.IO.Path.GetFileNameWithoutExtension(current.CustomCursorPath);
        return Loc.Cursors[i];
    }
    void StartupPane(Graphics g,string status,string note,bool on,bool off,bool moved)
    {
        var entry=startupEntry;
        int kind=(int)entry.State;
        bool toggle=(on||off)&&!entry.Paused;
        SettingRow(g,153,words.StartupTitle+(toggle?"":"  ·  "+status),"startupToggle",on,
            words.StartupHint+"   "+words.StartupUser,toggle,kind);
        SettingNote(g,233,note,!toggle);
        Divider(g,Px,274,Px+Pw);
        SettingTitle(g,292,startup.Title);
        FillRound(g,R(Px-5,333,Pw+10,77),13,panel,Color.Transparent,0);
        StartupPath(g,338,words.StartupPath,startup.Executable);
        Divider(g,Px+12,371,Px+Pw-12);
        StartupPath(g,377,moved?words.StartupTarget:words.StartupLink,moved?entry.Target:startup.Name);
        if(moved||entry.Paused){
            Btn(g,R(Px,433,163,39),entry.Paused?words.StartupManage:words.StartupRepair,
                entry.Paused?"startupManage":"startupRepair",kind,false,12.5f);
            Btn(g,R(Px+171,433,162,39),words.StartupRemove,"startupRemove",kind,false,12.5f);
            Btn(g,R(Px+341,433,163,39),words.StartupFolder,"startupFolder",kind,false,12.5f);
        }else{
            Btn(g,R(Px,433,246,39),toggle?words.StartupManage:words.StartupRefresh,
                toggle?"startupManage":"startupRefresh",kind,false,13);
            Btn(g,R(Px+258,433,246,39),words.StartupFolder,"startupFolder",kind,false,13);
        }
        SettingNote(g,490,startupError??(entry.Paused?"":words.StartupSystemHint),startupError!=null);
    }
    void SystemPane(Graphics g)
    {
        WindowsOptions(g);
        Divider(g,Px,546,Px+Pw);
        Write(g,"PawCursor Studio   ·   "+Application.ProductVersion,R(Px,564,318,42),12.5f,muted,true,true);
        var quit=R(Px+331,564,173,42);
        if(IsHover("quit",0))FillRound(g,quit,21,peach,Color.Transparent,0);
        Write(g,Loc.Quit,quit,13,warning,true);
        AddZone(quit,"quit",0,Loc.Quit);
    }
}
#endif
