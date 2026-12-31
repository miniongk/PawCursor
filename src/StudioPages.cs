using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Pocket;

sealed partial class StudioWindow
{
    void Gallery(Graphics g)
    {
#if PAW_ANIMALS
        CompanionGallery(g);
#else
        string[] names=words.Families;
        string[] suffix={"   "+Cat.CoatCount,"   23","   15 + 1",""};
        for(int i=0;i<4;i++)
        {
            var tab=R(Rx+i*139,138,132,33);
            if(!current.ArtReady && i!=0){Write(g,names[i],tab,13,muted);continue;}
            bool selected=i==family;
            if(IsHover("family",i) || selected)
                FillRound(g,tab,10,selected?peach:panel,Color.Transparent,0);
            Write(g,names[i]+suffix[i],tab,13,selected?accentInk:muted,selected);
            AddZone(tab,"family",i,names[i],selected);
        }
        if(Selection.Duo)PairPage(g);
        else if(family==2)
        {
            var team=R(Rx,184,Rw,65);
            bool selected=Selection.Group, hover=IsHover("role",40);
            FillRound(g,team,13,selected||hover?peach:soft,selected||hover?accent:line,selected?1.6f:1);
            Shelf.Paint(g,40,Rx+107,220,54);
            Write(g,words.AllFive,R(Rx+213,188,274,27),14,selected?accentInk:ink,true,true);
            Write(g,words.GroupTip,R(Rx+213,214,295,25),11.5f,muted,false,true);
            if(selected) Check(g,team.Right-21,team.Top+21);
            AddZone(team,"role",40,words.AllFive,selected);
            Grid(g,5,15,0,259,96,8);
        }
        else
        {
            Write(g,family==0?Loc.CoatSection:words.Title,R(Rx,181,241,32),14,ink,true,true);
            if(family==0)Btn(g,R(Rx+405,182,144,28),Loc.RandomCoat,"random",0,false,12);
            else
            {
                Btn(g,R(Rx+421,181,32,29),"‹","page",0,page==0,17);
                Write(g,(page+1)+"  /  2",R(Rx+454,182,60,27),12.5f,muted,true);
                Btn(g,R(Rx+517,181,32,29),"›","page",1,page==1,17);
            }
            if(family==0)Grid(g,5,Cat.CoatCount,0,222,108,9);
            else Grid(g,4,page==1?11:12,page*12,222,108,9);
        }
#endif
        Divider(g,Rx,579,Rx+Rw);
        Write(g,words.Label,R(Rx,589,40,38),13,muted,true,true);
        Bar(g,R(Rx+41,589,172,38),Loc.Sizes,Selection.Size,"size",12.5f);
        string mode=ModeName(Selection);
        Btn(g,R(Rx+225,589,202,38),mode+"    ▾","place",0,true,13);
        Btn(g,R(Rx+438,589,111,38),words.TrySize,"try",0,false,12.5f);
        if(places)PositionMenu(g);
    }
    void Grid(Graphics g,int columns,int total,int first,float top,float height,int gap)
    {
        for(int i=0;i<total;i++)
        {
            // Give the last row the full width for long, localized names.
            int across=family==0?Math.Min(columns,total-i+i%columns):columns;
            float width=(Rw-(across-1)*gap)/across;
            Partner card=Selection;
            card.Id=family==0?first+i:Shelf.IdAt(family==2,first+i);
            bool selected=Selection.Id==card.Id,hover=IsHover("role",card.Id);
            var tile=R(Rx+(i%columns)*(width+gap),top+(i/columns)*(height+gap),width,height);
            FillRound(g,tile,13,selected||hover?peach:soft,selected||hover?accent:line,selected?1.75f:1);
            float cx=tile.X+width*.5f;
            if(family==0)
                Portrait(g,card.Id,R(cx-40,tile.Y+1,80,80));
            else
            {
                float size=family==1?78:68;
                Shelf.Paint(g,card.Id,cx,tile.Y+size*.5+3,size);
            }
            Write(g,words.Name(card),R(tile.X+4,tile.Bottom-30,width-8,23),columns==4?12.5f:12,selected?accentInk:ink,selected);
            if(selected)Check(g,tile.Right-15,tile.Y+15);
            AddZone(tile,"role",card.Id,words.Name(card),selected);
        }
    }
    void PairPage(Graphics g)
    {
        var box=R(Rx,190,Rw,120);
        FillRound(g,box,17,peach,accent,1.35f);
        Portrait(g,6,R(Rx+20,206,86,86));
        Shelf.Paint(g,0,Rx+141,253,90);
        Write(g,words.PairTitle,R(Rx+206,206,320,36),18,ink,true,true);
        Write(g,words.PairInfo,R(Rx+206,244,318,25),13.5f,accentInk,true,true);
        Write(g,words.PairClose,R(Rx+206,269,320,24),12,muted,false,true);
        Check(g,box.Right-19,box.Top+20);
        Write(g,words.Mouse,R(Rx,325,340,29),14,ink,true,true);
        for(int i=0;i<4;i++)GestureCard(g,i,words.DuetNotes[i],i==2?3:i==3?2:i,364,62);
        Btn(g,R(Rx,514,269,46),words.Moves[8],"move",8,true,14);
        Btn(g,R(Rx+279,514,270,46),words.Moves[9],"move",9,false,14);
    }
    string ModeName(Partner p)
    {
        if(p.Spot==Partner.Smart)return words.Smart;
        if(p.Spot==Partner.Playful)return words.Play;
        if(p.Spot==Partner.Classic)return words.Classic;
        return words.Park+" · "+words.Scenes[p.Spot+1];
    }
    void PositionMenu(Graphics g)
    {
        var box=R(Rx+70,141,479,433);
        var shadow=box;shadow.Offset(0,4);
        FillRound(g,shadow,17,Color.FromArgb(38,0,0,0),Color.Transparent,0);
        FillRound(g,box,17,paper,line,1);
        AddZone(box,"none",0);
        float x=box.X+17;
        Write(g,words.Mode,R(x,150,277,29),15,ink,true,true);
        Btn(g,R(x+296,148,149,32),words.Guard+"  ›","guardPage",0,false,12.5f);
        for(int i=0;i<3;i++)
        {
            int spot=i==0?Partner.Smart:i==1?Partner.Playful:Partner.Classic;
            string title=i==0?words.Smart:i==1?words.Play:words.Classic;
            bool on=Selection.Spot==spot;
            var r=R(x,188+61*i,445,54);
            FillRound(g,r,11,on||IsHover("spot",spot)?peach:soft,on?accent:line,on?1.5f:1);
            Write(g,title,R(x+13,r.Top+3,373,24),13,on?accentInk:ink,true,true);
            Write(g,i==0?words.SmartTip:i==1?words.PlayTip:words.ClassicTip,R(x+13,r.Top+26,416,23),12,muted,false,true);
            if(on)Check(g,r.Right-21,r.Top+19);
            AddZone(r,"spot",spot,title,on);
        }
        Write(g,words.Park,R(x,374,445,25),13,ink,true,true);
        Write(g,words.ParkTip,R(x,398,445,22),12,muted,false,true);
        for(int i=0;i<4;i++)Btn(g,R(x+i*113,428,106,37),words.Scenes[i+1],"spot",i,Selection.Spot==i,12.5f);
        string label=Selection.Spot==4?Selection.Pin.X+", "+Selection.Pin.Y:words.Scenes[5];
        Write(g,label+"    F2",R(x,474,222,37),13,Selection.Spot==4?accentInk:ink,true,true);
        Btn(g,R(x+239,474,206,37),pinAt>0?Seconds(pinAt)+" s":words.PinLater,"pin",0,pinAt>0,13);
        Write(g,words.PinHint,R(x,520,445,34),12,muted,false,true);
    }
    void Flag(Graphics g,float y,string label,string tag,bool on,float height=46)
    {
        RectangleF row=R(Rx,y,Rw,height);
        bool hover=IsHover(tag,0);
        FillRound(g,row,11,hover?peach:soft,hover?accent:line,1);
        Write(g,label,R(Rx+14,y,Rw-80,height),13,ink,true,true);
        float x=Rx+Rw-57,cy=y+height/2;
        FillRound(g,R(x,cy-11,42,22),11,on?accent:C(dark?0x596270:0xc3c7ce),Color.Transparent,0);
        Dot(g,x+(on?31:11),cy,8,Color.White);
        AddZone(row,tag,0,label,on);
    }
    void Toys(Graphics g)
    {
        Write(g,Loc.CursorSection,R(Rx,142,Rw,34),15,ink,true,true);
#if PAW_ANIMALS
        Write(g,T("小伙伴可以追着指针玩具跑","Your companion can follow pointer toys."),R(Rx,173,Rw,24),12.5f,muted,false,true);
#else
        Write(g,words.CatCursor,R(Rx,173,Rw,24),12.5f,muted,false,true);
#endif
        for(int i=0;i<8;i++)
        {
            var box=R(Rx+(i%2)*280,207+(i/2)*57,269,48);
            bool import=i==7, selected=current.CursorToy==i;
            string tag=import?"cursorImport":"cursor";
            int index=import?0:i;
            bool hover=IsHover(tag,index);
            FillRound(g,box,12,selected||hover?peach:import?panel:soft,selected||hover?accent:line,selected?1.6f:1);
            var icon=R(box.X+12,box.Y+9,30,30);
            if(!import)CursorToys.DrawToyIcon(g,icon,i,dark,customThumb);
            else Write(g,"+",icon,21,accentInk,true);
            string title=import?Loc.CursorImport:Loc.Cursors[i];
            if(i==CursorToys.Custom && !String.IsNullOrEmpty(current.CustomCursorPath))
                title=System.IO.Path.GetFileNameWithoutExtension(current.CustomCursorPath);
            Write(g,title,R(box.X+53,box.Y,box.Width-82,48),13,selected?accentInk:ink,true,true);
            if(selected)Check(g,box.Right-19,box.Y+24);
            AddZone(box,tag,index,title,selected);
        }
        Flag(g,441,Loc.LaserTrailLabel,"laserTrail",current.LaserTrail);
        Flag(g,497,Loc.ToyReactionLabel,"toyReaction",current.ToyReaction);
        Flag(g,553,Loc.YarnLabel,"yarn",current.Yarn);
        Write(g,Loc.CursorSafeNote,R(Rx,604,Rw,26),12,muted,false,true);
    }
    void GestureCard(Graphics g,int i,string title,int key,float top,float height)
    {
        var box=R(Rx+(i%2)*280,top+(i/2)*(height+9),269,height);
        string tag=family==0?"cat":"move";
        bool hover=IsHover(tag,key);
        FillRound(g,box,12,hover?peach:soft,hover?accent:line,1);
        RectangleF pill=R(box.X+11,box.Y+height*.5f-13,74,26);
        FillRound(g,pill,8,panel,Color.Transparent,0);
        Write(g,words.Keys[i],pill,11.5f,muted,true);
        Write(g,title,R(box.X+89,box.Y,175,height),13,hover?accentInk:ink,true);
        AddZone(box,tag,key,title);
    }
    void Actions(Graphics g)
    {
        Write(g,words.Mouse+"    ·    "+words.Name(Selection),R(Rx,140,Rw,36),15,ink,true,true);
        for(int i=0;i<4;i++)
        {
            int key=family==0?4+i:i==2?(Selection.Group?4:3):i==3?2:i;
            string title=family==0?PetAction(key):family==3?words.DuetNotes[i]:words.Moves[key];
            GestureCard(g,i,title,key,184,60);
        }
        Write(g,words.Gestures,R(Rx,327,Rw,32),14,ink,true,true);
        if(family==0)Write(g,words.ChaseHint,R(Rx+126,327,Rw-126,32),12,muted,false,true);
        if(family==0)
        {
            int[] moves={0,1,2,3,8,9,10,11,12};
            for(int i=0;i<moves.Length;i++)
            {
                int key=moves[i];
                Btn(g,R(Rx+(i%3)*186,365+(i/3)*66,176,56),PetAction(key),"cat",key,false,13);
            }
        }
        else
        {
            int[] list=family==3?new[]{8,9,6,7,5,10}:Selection.Id==0?new[]{6,7,5,10}:new[]{5,10};
            for(int i=0;i<list.Length;i++)
            {
                int key=list[i];
                var box=R(Rx+(i%2)*280,366+(i/2)*63,269,54);
                if(key==6 || key==7)
                {
                    bool hover=IsHover("move",key);
                    FillRound(g,box,12,hover?peach:soft,hover?accent:line,1);
                    Shelf.PaintExpression(g,key-4,box.X+50,box.Y+27);
                    Write(g,words.Moves[key],R(box.X+76,box.Y,170,54),13,ink,true);
                    AddZone(box,"move",key,words.Moves[key]);
                }
                else Btn(g,box,key==10?words.Normal:words.Moves[key],"move",key,false,13);
            }
            if(list.Length<=2)
            {
                if(Selection.Group)Shelf.Paint(g,40,Rx+274,490,90);
                else Shelf.Paint(g,Selection.Id,Rx+274,489,109);
                Write(g,Selection.Group?words.GroupTip:words.Help,R(Rx,542,Rw,26),12.5f,muted);
            }
        }
        Divider(g,Rx,582,Rx+Rw);
        Write(g,words.StageOnly,R(Rx,593,Rw,31),12.5f,muted,false,true);
    }
    string SamplingStatus()
    {
        bool waiting=current.Reduce || Book.Current.Spot!=Partner.Smart || current.Paused;
        return !current.FindSpace?words.ShapeOnly:current.Paused?words.Paused:waiting?words.SampleIdle:
            current.SampleCount==0?words.SampleReady:current.SampleFailed?words.SampleFailed:
            String.Format(words.SampleCount,current.SampleCount,current.SampleMs.ToString("F2"))+
                (current.Cooling?"   ·   "+words.SampleCool:"");
    }
    void PlaceOptions(Graphics g)
    {
        Write(g,words.FollowSpace,R(Rx,194,Rw,31),15,ink,true,true);
        Bar(g,R(Rx,234,Rw,41),words.Distances,current.Distance,"distance",13);
        Write(g,words.ShapeHint,R(Rx,282,Rw,29),12.5f,muted,false,true);
        Flag(g,327,words.FindSpace,"findSpace",current.FindSpace);
        Write(g,words.SampleHint,R(Rx,386,Rw,26),12.5f,ink,false,true);
        Write(g,words.LocalHint,R(Rx,413,Rw,26),12.5f,muted,false,true);
        Write(g,words.LimitHint,R(Rx,440,Rw,26),12.5f,muted,false,true);
        bool waiting=current.Reduce || Book.Current.Spot!=Partner.Smart || current.Paused;
        bool on=current.FindSpace && !waiting;
        string status=SamplingStatus();
        FillRound(g,R(Rx,483,Rw,44),10,on?peach:soft,Color.Transparent,0);
        Dot(g,Rx+17,505,3.8f,on?(current.Cooling?accent:green):muted);
        Write(g,status,R(Rx+30,484,Rw-40,42),12.5f,on?accentInk:muted,true,true);
    }
    void GuardOptions(Graphics g)
    {
        int flags=current.PointerPolicy;
        Write(g,words.Classic,R(Rx,190,Rw,29),15,ink,true,true);
        Write(g,words.GuardHint,R(Rx,217,Rw,28),12.5f,muted,false,true);
        Flag(g,251,words.ClearTip,"keepClear",current.KeepClear);
        Flag(g,303,words.DragGuard,"dragGuard",(flags&1)==0);
        Flag(g,355,words.MarkTip,"markClick",(flags&8)==0);
        Write(g,words.TextRegion,R(Rx,410,Rw,30),14,ink,true,true);
        Bar(g,R(Rx,445,Rw,39),words.TextChoices,(flags&6)/2,"overText",13);
        Write(g,words.TextHint,R(Rx,489,Rw,36),12.5f,muted,false,true);
    }
    const int WindowsPage=4;
    WindowsStartup startup;
    WindowsStartup.Entry startupEntry;
    string startupError;
    bool restoreStartupPin;
    void RestoreStartupPin()
    {
        if(!restoreStartupPin)return;
        restoreStartupPin=false;
        TopMost=true;
    }
    void ReadStartup()
    {
        if(activeTab!=3||settingsTab!=WindowsPage)return;
        if(startup==null)startup=DesktopCat.StartupSettings();
        startupEntry=startup.Read();startupError=null;
        Invalidate();
    }
    bool StartupCommand(string tag,int idx)
    {
        if(!tag.StartsWith("startup",StringComparison.Ordinal))return false;
        if(activeTab!=3||settingsTab!=WindowsPage||startupEntry==null||Trying)return true;
        var entry=startupEntry;
        bool different=entry.State==WindowsStartup.LinkState.Different;
        if(tag=="startupManage"||tag=="startupFolder")
        {
            // Let Settings or Explorer open in front of this normally
            // topmost window, without dismissing the current Studio draft.
            if(Visible&&TopMost){restoreStartupPin=true;TopMost=false;}
            startupError=startup.Open(tag=="startupManage")?null:words.StartupOpenFailed;
            if(startupError!=null)RestoreStartupPin();
            Invalidate();return true;
        }
        if(tag=="startupRefresh"){ReadStartup();return true;}
        bool toggle=tag=="startupToggle"&&!entry.Paused&&
            (entry.State==WindowsStartup.LinkState.Off||entry.State==WindowsStartup.LinkState.Current);
        bool repair=tag=="startupRepair"&&different&&!entry.Paused;
        bool remove=tag=="startupRemove"&&entry.Owned&&(different||entry.Paused);
        if((toggle||repair||remove)&&idx==(int)entry.State)
        {
            var result=startup.Change(entry,repair||toggle&&!entry.Owned);
            ReadStartup();
            if(result!=WindowsStartup.Result.Done)
                startupError=result==WindowsStartup.Result.Changed?words.StartupChanged:words.StartupFailed;
        }
        return true;
    }
    void StartupPath(Graphics g,float y,string label,string path)
    {
        Write(g,label,R(Rx+16,y,111,28),12,muted,true,true);
        using(var format=new StringFormat(start){Trimming=StringTrimming.EllipsisPath})
        using(var brush=new SolidBrush(ink))
            g.DrawString(path,TypeFace(12.5f,false),brush,R(Rx+136,y,Rw-151,28),format);
    }
    void WindowsOptions(Graphics g)
    {
        // Refresh on navigation/activation, never from the animation loop.
        if(startupEntry==null)return;
        var entry=startupEntry;
        int kind=(int)entry.State;
        bool on=entry.State==WindowsStartup.LinkState.Current&&!entry.Paused;
        bool off=entry.State==WindowsStartup.LinkState.Off;
        bool moved=entry.State==WindowsStartup.LinkState.Different;
        bool conflict=entry.State==WindowsStartup.LinkState.Conflict;
        string status=entry.Paused?words.StartupStopped:on?words.StartupOn:off?words.Off:
            moved?words.StartupMoved:conflict?words.StartupConflict:words.StartupUnknown;
        string note=entry.Paused?(moved?words.StartupOldPaused:words.StartupPausedHint):on?words.StartupWillRemove:off?words.StartupWillAdd:
            moved?words.StartupMovedHint:conflict?words.StartupConflictHint:words.StartupFailed;
#if PAW_CARD_LAB
        if(IsPreferences){StartupPane(g,status,note,on,off,moved);return;}
#endif
        var tile=R(Rx,195,Rw,83);
        bool hover=(on||off)&&IsHover("startupToggle",kind);
        FillRound(g,tile,14,hover?peach:soft,hover?accent:line,1);
        Dot(g,Rx+37,236,21,hover?soft:peach);
        using(var pen=new Pen(accentInk,2.1f){StartCap=LineCap.Round,EndCap=LineCap.Round})
        {
            g.DrawArc(pen,R(Rx+27,227,20,20),-51,282);
            g.DrawLine(pen,Rx+37,224,Rx+37,235);
        }
        Write(g,words.StartupTitle,R(Rx+72,204,240,31),16,ink,true,true);
        Write(g,words.StartupHint,R(Rx+72,235,356,29),12.5f,muted,false,true);
        if(on||off)
        {
            float x=Rx+Rw-64;
            Write(g,status,R(x-61,220,55,32),12.5f,on?accentInk:muted,true);
            FillRound(g,R(x,224,46,24),12,on?accent:C(dark?0x596270:0xb6bdc6),Color.Transparent,0);
            Dot(g,x+(on?34:12),236,9,Color.White);
            AddZone(tile,"startupToggle",kind,words.StartupTitle+" · "+status,on);
        }
        else Write(g,status,R(Rx+328,204,209,30),13,warning,true);

        Write(g,startup.Title,R(Rx+2,291,366,32),15,ink,true,true);
        FillRound(g,R(Rx+392,293,157,28),14,panel,Color.Transparent,0);
        Write(g,words.StartupUser,R(Rx+396,293,149,28),12,muted,true);
        FillRound(g,R(Rx,330,Rw,81),12,panel,Color.Transparent,0);
        StartupPath(g,336,words.StartupPath,startup.Executable);
        Divider(g,Rx+15,370,Rx+Rw-15);
        StartupPath(g,377,moved?words.StartupTarget:words.StartupLink,moved?entry.Target:startup.Name);
        Write(g,note,R(Rx+1,417,Rw-2,32),12.5f,on||off?ink:warning,false,true);
        if(moved||entry.Paused){
            Btn(g,R(Rx,454,178,38),entry.Paused?words.StartupManage:words.StartupRepair,
                entry.Paused?"startupManage":"startupRepair",kind,false,13);
            Btn(g,R(Rx+186,454,178,38),words.StartupRemove,"startupRemove",kind,false,13);
            Btn(g,R(Rx+372,454,177,38),words.StartupFolder,"startupFolder",kind,false,13);
        }
        else{
            Btn(g,R(Rx,454,269,38),on||off?words.StartupManage:words.StartupRefresh,
                on||off?"startupManage":"startupRefresh",kind,false,13);
            Btn(g,R(Rx+280,454,269,38),words.StartupFolder,"startupFolder",kind,false,13);
        }
        Write(g,startupError??(entry.Paused?"":words.StartupSystemHint),R(Rx+1,498,Rw-2,34),
            12,startupError==null?muted:warning,false,true);
    }
    void Options(Graphics g)
    {
        Bar(g,R(Rx,139,Rw,39),new[]{words.Basics,words.Focus,words.Smart,words.Guard,"Windows"},settingsTab,"preferences",12.5f);
        if(settingsTab==0)
        {
#if PAW_ANIMALS
            Write(g,words.Audio+"   ·   "+(family==0?T("动物和奶蛙","Animals & Milk Frog"):words.Families[family]),R(Rx,190,Rw-185,35),15,ink,true,true);
#else
            Write(g,words.Audio+"   ·   "+words.Families[family],R(Rx,190,Rw-185,35),15,ink,true,true);
#endif
            Btn(g,R(Rx+379,190,170,35),Book.Muted?words.SoundOn:words.MuteAll,"mute",0,Book.Muted,12.5f);
            Bar(g,R(Rx,228,Rw,40),new[]{Loc.Mute,"15%","35%","65%","100%"},Book.Levels[family],"vol",13);
            string reason=current.Paused?words.WaitPause:Book.Muted?words.WaitAll:Book.Levels[family]==0?words.WaitGroup:words.SoundTip;
            Write(g,reason,R(Rx,269,Rw-116,42),12.5f,muted,false,true);
            Btn(g,R(Rx+445,274,104,33),words.TrySound,"listen",0,false,12.5f);
            Flag(g,316,words.BodyOutline,"bodyOutline",Cat.BodyOutline);
            Flag(g,368,words.Privacy,"captureHide",current.HideFromCapture);
            bool error=current.HideFromCapture && !current.PrivacyReady;
            if(error)Write(g,words.HideError,R(Rx,415,Rw,23),12,warning,false,true);
            Write(g,Loc.LanguageSection,R(Rx,error?437:424,Rw,28),14,ink,true,true);
            Bar(g,R(Rx,error?465:455,Rw,40),Locale.NativeNames,current.Lang,"lang",12.5f);
            Write(g,words.AutoApply+"    ·    "+words.TrayTip,R(Rx,508,Rw,32),12.5f,muted,false,true);
        }
        else if(settingsTab==2)PlaceOptions(g);
        else if(settingsTab==3)GuardOptions(g);
        else if(settingsTab==WindowsPage)WindowsOptions(g);
        else
        {
            RateSlider(g);
            Flag(g,284,words.Reduce,"reduce",current.Reduce,40);
            Flag(g,329,words.Fullscreen,"fullscreen",current.Fullscreen,40);
            Flag(g,374,words.HotkeyOpen,"studioKey",current.StudioKey,40);
            Flag(g,419,words.Middle,"middleKey",current.MiddleKey,40);
            Write(g,words.PauseKey,R(Rx,467,142,38),13,ink,true,true);
            Bar(g,R(Rx+148,467,Rw-148,38),words.PauseKeys,current.PauseKey,"pauseKey",12.5f);
            bool unavailable=current.StudioKey&&!current.HasKey || current.PauseKey!=0&&!current.HasPause;
            Write(g,unavailable?words.LostKey:words.TrayTip,R(Rx,508,Rw,32),12.5f,unavailable?warning:muted,false,true);
        }
        Divider(g,Rx,546,Rx+Rw);
        Write(g,DesktopCat.Edition,R(Rx,565,273,43),12.5f,muted,true,true);
        var exit=R(Rx+315,565,234,43);
        FillRound(g,exit,11,IsHover("quit",0)?peach:soft,line,1);
        Write(g,Loc.Quit,exit,13,warning,true);
        AddZone(exit,"quit",0,Loc.Quit);
    }
}
