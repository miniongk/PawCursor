using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using Pocket;

// PawCursor Studio — modern frameless control panel with a live 60fps 3D kitten stage.
// All fonts use GraphicsUnit.Pixel inside the DPI-scaled world transform so layout
// stays crisp and identical across 100%, 125%, 150%, 175% and 200% Windows DPI.
sealed partial class StudioWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    const float LogicalW = 984f, LogicalH = 650f;
    const float TitleH = 62f, LeftW = 362f;
    const float Rx = 411, Rw = 549;
    RectangleF Stage {get{
#if PAW_CARD_LAB
        if(IsPreferences)return family==0?R(25,ToolsPage?96:125,360,267):R(25,ToolsPage?111:140,360,248);
#endif
        return family==0?R(25,101,360,267):R(25,120,360,248);
    }}

    public sealed class State
    {
        public Roster Book;
        public bool Legacy, HasKey=true, Saved=true, ArtReady=true, PrivacyReady=true;
        public bool HasPause=true, StudioKey=true, MiddleKey, Reduce, Fullscreen=true;
        public FrameLimit Limit;
        public int PauseKey=1;
        public int PointerPolicy;
        public bool KeepClear=true;
        public bool FindSpace,Cooling,SampleFailed;
        public int Distance,SampleCount;
        public double SampleMs;
        public int Coat, Size, VolumeIndex, Lang, CursorToy;
        public bool Yarn, HideFromCapture, Paused, LaserTrail, ToyReaction;
        public int PetTransparency,PetFadeDelay;
#if PAW_CARD_LAB
        public bool TalkOn,TalkReady;
        public int TalkInterval=300,TalkHold=5;
        public string TalkHost="",TalkModel="",TalkSample="";
        public CompanionTalk.Status TalkStatus;
#endif
        public string CustomCursorPath;
        public float Dpi;
    }

    public event Action<Partner> Chosen;
    public event Action PreviousRequested, HandoverRequested, MuteRequested;
    public event Action<int> RolePreviewed;
    public event Action<Kitten,int> PreviewSound;
    public event Action<Cue> FigureSound;
    public event Action<int> CursorPicked;
    public event Action CustomCursorRequested;
    public event Action LaserTrailToggled;
    public event Action ToyReactionToggled;
    public event Action<int> VolumePicked;
    public event Action YarnToggled;
    public event Action CaptureHideToggled;
    public event Action OutlineChanged;
    public event Action<int> LangPicked;
    public event Action PauseToggled;
    public event Action QuitRequested;
    public event Action<string,int> ComfortChanged;
    public event Action TryChanged;
    public bool Trying {get;private set;}

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag, Label;
        public bool On;
        public int Index;
    }

    static readonly string[] ActionKeys =
    {
        "wash", "knead", "pounce", "meow",
        "pawLeft", "pawRight", "pawBoth", "roll",
        "purr360", "spinFall", "sleep", "wake"
    };
    static readonly int[] VolLevels = { 0, 15, 35, 65, 100 };

    readonly Timer stageTimer = new Timer();
#if PAW_ANIMALS
    readonly Timer galleryIdle=new Timer {Interval=1200};
#if PAW_CARD_LAB
    CardRoom.RoomArt warmArtwork;
    internal CardRoom.RoomArt TakeWarmArtwork(){
        var art=warmArtwork;warmArtwork=null;return art;
    }
    internal bool KeepWarmArtwork(CardRoom.RoomArt art){
        if(Disposing||IsDisposed||Visible||Lounge!=null||warmArtwork!=null)return false;
        warmArtwork=art;
        // A draw can finish after HidePanel has already started or even
        // drained the idle timer. Always guarantee a release callback.
        galleryIdle.Start();
        return true;
    }
    void DropWarmArtwork(){
        if(warmArtwork!=null){warmArtwork.Dispose();warmArtwork=null;}
    }
#endif
#endif
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Companions cast = new Companions();
    readonly Random random = new Random();
    readonly Partner[] drafts = new Partner[4];
    int family,page,pressedId=-1;
    bool places,inside;
    string pressedTag="";
    RectangleF petFadeTrack;
    int dragFade=-1;
    int DisplayFade {get{return dragFade>=0?dragFade:current.PetTransparency;}}
    void SetPetFade(int value)
    {
        value=Math.Max(0,Math.Min(90,value));
        if(current.PetTransparency==value)return;
        if(ComfortChanged!=null)ComfortChanged("petFade",value);
        Invalidate();
    }
    void PreviewFade(int x)
    {
        if(petFadeTrack.Width<=0)return;
        float t=(x/dpi-petFadeTrack.Left)/petFadeTrack.Width;
        int next=(int)Math.Round(Math.Max(0,Math.Min(1,t))*90);
        if(next!=dragFade){dragFade=next;Invalidate();}
    }
    void EndFadeDrag(bool apply)
    {
        int fade=dragFade;
        dragFade=-1;
        Capture=false;
        if(apply && fade>=0)SetPetFade(fade);
        Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(!Capture && (dragFade>=0 || dragHz!=0)){
            dragFade=-1;dragHz=0;Invalidate();
        }
    }
    bool FadeKey(Keys key)
    {
        switch(key){
            case Keys.Left:case Keys.Down:SetPetFade(DisplayFade-1);break;
            case Keys.Right:case Keys.Up:SetPetFade(DisplayFade+1);break;
            case Keys.Home:SetPetFade(0);break;
            case Keys.End:SetPetFade(90);break;
            case Keys.PageDown:SetPetFade(DisplayFade-10);break;
            case Keys.PageUp:SetPetFade(DisplayFade+10);break;
            default:return false;
        }
        return true;
    }
    double now, actionEnd;
    int activeExpression=10;
    public Partner Selection { get {return drafts[family];} }
#if PAW_CARD_LAB
    internal bool PendingAtLaunch {get{return painting||!Enabled||Lounge!=null&&Lounge.HasStudioEdit||HasPendingEdit;}}
    bool HasPendingEdit
    {
        get
        {
#if PAW_PACKS
            if(choosingColour)return true;
#endif
            if(Trying||places||pinAt>0||ChangedLooks()||ShowStock)return true;
            if(Book==null)return false;
            if(!Book.Current.Equals(Selection))return true;
            for(int i=0;i<drafts.Length;i++)if(!Book.Slots[i].Equals(drafts[i]))return true;
            return false;
        }
    }
#endif
    Roster Book {get{return current.Book;}}
    Locale Loc {get{return Locale.Get(current.Lang);}}
    string PetAction(int key)
    {
#if PAW_ANIMALS
        if(family==Partner.Cat)return PartnerAction(key);
#endif
        if(key==12)return Loc.QuickChips[2];
        if(Selection.Id==Cat.RedPanda)
        {
            if(key==3)return words.Chirp;
            if(key==8)return words.TailHug;
        }
        return Loc.StudioActions[key];
    }
    Words words = new Words(0);
    readonly Kitten previewKitten = new Kitten();
    readonly MousePlay stagePlay = new MousePlay();
    readonly List<HitZone> zones = new List<HitZone>();
    Cat previewCat;
    Bitmap customThumb;
    string customThumbPath = "";
    State current = new State { Dpi = 1f, LaserTrail = true, ToyReaction = true };

    float dpi = 1f;
    bool dark;
    int activeTab; // 0 = Coats, 1 = Cursor, 2 = Actions, 3 = Settings
    string hoverTag = "";
    int hoverIndex = -1;
    double lastTick;
    string queuedPreviewDemo = "";
    PointF stagePointer = new PointF(184,181);
    bool stageReset = true;
    bool painting,paintAgain,releasePending;
    string currentActionLabel = "";

    public StudioWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
        // The Studio is a normal switchable window only while it is open.
        // Both transparent desktop surfaces remain taskbar-free.
        ShowInTaskbar = true;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        Text = "PawCursor Studio";

        cast.Sound+=delegate(Cue c){if(FigureSound!=null) FigureSound(c);};
        stageTimer.Interval = 16;
        stageTimer.Tick += OnStageTick;
        Activated+=delegate{RestoreStartupPin();ReadStartup();};
#if PAW_ANIMALS
        galleryIdle.Tick+=TrimGallery;
#endif
    }

    static bool DetectDarkTheme()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object val = key.GetValue("AppsUseLightTheme");
                    if (val is int) return ((int)val) == 0;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    void ApplyDwmFrame()
    {
        if (!IsHandleCreated) return;
        try
        {
            int corner = 2; // DWMWCP_ROUND (Windows 11 native rounded corners + shadow)
            DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
            int border = dark ? 0x00464050 : 0x00C8BEB4;
            DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
        }
        catch (Exception) { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmFrame();
    }

#if PAW_ANIMALS
    bool previewFigures;
    internal event Action FiguresIdle;
    // The shared Wardrobe already owns these bodies. Keep at most one set
    // of the Studio's current role choices plus the live desktop selection.
    // The idle callback recomputes the live role before evicting previews.
    internal bool KeepPreviewFigures(Partner live)
    {
        if(painting){previewFigures=true;return true;}
        if(!previewFigures)return false;
        Wardrobe.Retain(live.Kind==Partner.Cat?-1:live.ArtId,drafts[Partner.Bubu].ArtId,
            drafts[Partner.Balls].ArtId,drafts[Partner.Pair].ArtId);
        return true;
    }
    void TrimGallery(object sender,EventArgs e)
    {
        if(painting)return;
        galleryIdle.Stop();
        if(!Visible && !Disposing && !IsDisposed)
        {
#if PAW_CARD_LAB
            DropWarmArtwork();
#endif
            ClearCatalogArt();
            Shelf.Release();
            ReleaseRenderer(ref previewCat,stageScratch,false);
            if(previewFigures)
            {
                previewFigures=false;
                if(FiguresIdle!=null)FiguresIdle();
            }
        }
    }
#endif
    void RetireStudio(bool exiting)
    {
        if(painting){releasePending=true;return;}
        dragHz=0;
        dragFade=-1;
#if PAW_CARD_LAB
        ReleaseFadePreview();
        LeaveTalk();
#endif
        pinAt=0;
        stageReset=true;
        zones.Clear();
        focus=hoverIndex=pressedId=-1;
        hoverTag=pressedTag="";
#if PAW_ANIMALS
        undoLooks.Clear();
        redoLooks.Clear();
        // Keep a single small gallery through a quick tray toggle. The
        // one-shot timer runs on this same UI thread, never during drawing.
        if(exiting)galleryIcons=null;
        if(exiting || (detailView && !Selection.Duo) || art.Count>24)ClearLooks();
        if(!exiting)galleryIdle.Start();
#endif
        ReleaseStudioArt(exiting);
        if(exiting){centered.Dispose();start.Dispose();}
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        // Close, Esc, the tray shortcut and a direct Hide all leave the Form
        // alive. Release its drawing resources before notifying the desktop.
        if(!Visible && !Disposing && !IsDisposed)
        {
            RestoreStartupPin();
            if(Trying)EndTry();
            stageTimer.Stop();
#if PAW_CARD_LAB
            // Preferences borrows the room's renderer and images until FinishPaint.
            if(!painting)DropHome();
#endif
            RetireStudio(false);
        }
#if PAW_ANIMALS
        else if(Visible && !IsDisposed && !Disposing)galleryIdle.Stop();
#endif
        base.OnVisibleChanged(e);
    }
    bool disposeAfterPaint;
    protected override void Dispose(bool disposing)
    {
        if(disposing && painting){disposeAfterPaint=true;return;}
        if (disposing && !IsDisposed)
        {
#if PAW_ANIMALS
            if(Trying && ReferenceEquals(Outfits.Fitting,looks))Outfits.Fitting=null;
#endif
            Trying=false;
            stageTimer.Stop();
#if PAW_CARD_LAB
            DropHome();
#if PAW_ANIMALS
            DropWarmArtwork();
#endif
#endif
            RetireStudio(true);
#if PAW_ANIMALS
            galleryIdle.Tick-=TrimGallery;
            galleryIdle.Dispose();
#endif
            stageTimer.Tick-=OnStageTick;
            stageTimer.Dispose();
        }
        base.Dispose(disposing);
    }
    void RefreshCustomThumb()
    {
        string p = current.CustomCursorPath ?? "";
        if (String.Equals(p, customThumbPath, StringComparison.OrdinalIgnoreCase)) return;
        customThumbPath = p;
        if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
        if (!String.IsNullOrEmpty(p))
            customThumb = CursorToys.LoadCustomBitmap(p, 48);
    }

    public void SyncState(State s)
    {
        if(IsDisposed || Disposing)return;
        current = s;
        words = new Words(s.Lang);
#if PAW_CARD_LAB
        if(s.TalkReady)ClearTalkEditors();
        if(Lounge!=null)Lounge.HostOptions(s.Paused,s.Book!=null&&s.Book.Muted,s.Reduce,s.ArtReady);
#endif
        if(Visible)RefreshCustomThumb();
        if(!s.ArtReady && family!=0) SelectFamily(0);
        if(Trying && (s.Paused || s.Legacy || !s.ArtReady))EndTry();
        if (Visible) Invalidate();
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        if(IsDisposed || Disposing)return;
        BeginDraft(s);
        dark = DetectDarkTheme();
        dpi = Math.Min(Math.Max(1f,s.Dpi), Math.Min((workArea.Width-24)/LogicalW,(workArea.Height-24)/LogicalH));
        int w = (int)Math.Ceiling(LogicalW * dpi);
        int h = (int)Math.Ceiling(LogicalH * dpi);
#if PAW_CARD_LAB
        if(Lounge!=null){
            float scale=Math.Min(Math.Max(1f,s.Dpi),Math.Min((workArea.Width-32)/1080f,(workArea.Height-32)/720f));
            w=(int)Math.Round(1080*scale);h=(int)Math.Round(720*scale);
            dpi=Math.Min(w/LogicalW,h/LogicalH);
        }
#endif
        Size = new Size(w, h);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        int cx = cursorScreen.X - w / 2, cy = cursorScreen.Y - h / 2;
        int pad = (int)Math.Round(16 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - w - pad, (x + cx * 2) / 3));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - h - pad, (y + cy * 2) / 3));
        Location = new Point(x, y);

        hoverTag = ""; hoverIndex = -1;
        stageReset = true;
#if PAW_NATIVE_STUDIO
        // Home draws its own actor. Leave the separate settings preview at
        // reset until that stage is actually opened, just like a tab change.
        if(!homeShowing || Lounge==null)
#endif
        StepPreview(.016);
#if PAWCURSOR_PREVIEW
        if(family==0 && Selection.Id==Cat.RedPanda)
        {
            activeTab=2;
            if(!current.Reduce && !current.Paused)DoCat(8);
        }
#endif
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        if (!Visible) Show();
        Activate();
#if PAW_CARD_LAB
        if(homeShowing&&Lounge!=null){stageTimer.Stop();Lounge.Unpark();return;}
#endif
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        if(IsDisposed || Disposing)return;
        if(Trying)EndTry();
        pinAt=0;
        stageTimer.Stop();
        if (Visible) Hide();
    }

    void BeginDraft(State s)
    {
#if PAW_ANIMALS
        galleryIdle.Stop();
#endif
        if(s.Book==null)
        {
            s.Book=new Roster();
            s.Book.Import(s.Coat,s.Size,s.VolumeIndex,null);
        }
        current=s;
        words=new Words(s.Lang);
        RefreshCustomThumb();
        Array.Copy(Book.Slots,drafts,4);
#if PAW_ANIMALS
        StartDress();
#endif
        activeTab=settingsTab=0;
        pinAt=0;
        focus=-1;
        hoverTag=pressedTag=""; hoverIndex=pressedId=-1;
        SelectFamily(s.ArtReady?Book.Active:0);
#if PAW_ANIMALS
        // Start browsing at home without changing the user's active pet.
        page=0;returnFromPair=0;
#endif
    }
    void SelectFamily(int id)
    {
        if(id!=0 && !current.ArtReady)return;
#if PAW_CARD_LAB
        if(id!=family)viewStock=-1;
#endif
        family=id;
        page=id==1?Shelf.IndexOf(Selection.Id)/12:0;
#if PAW_ANIMALS
        ShowSpecies();
#endif
        ResetStage();
    }
    void ResetStage()
    {
        stageReset=true;
        stagePlay.Clear();
        currentActionLabel=queuedPreviewDemo="";
        activeExpression=10;
        places=inside=false;pinAt=0;
        stagePointer=new PointF(181,178);
        if(RolePreviewed!=null)RolePreviewed(family);
        Invalidate();
    }
    void OnStageTick(object sender,EventArgs args)
    {
        if(!Visible || painting || Disposing || IsDisposed)return;
        double time=watch.Elapsed.TotalSeconds;
        double dt=Math.Max(.004,Math.Min(.06,time-lastTick));
        lastTick=time;
        if(Trying)
        {
            if(time>=tryUntil)EndTry();else Invalidate();
            return;
        }
        if(pinAt>0)
        {
            if(time>=pinAt)Locate(Cursor.Position);
            else Invalidate();
        }
#if PAW_CARD_LAB
        if(IsPreferences&&PortraitTick())return;
#endif
        StepPreview(dt);
        bool calm=previewKitten.state=="idle" || previewKitten.state=="sit";
        stageTimer.Interval=family==0?(previewKitten.state=="sleep"?45:calm&&!inside&&currentActionLabel==""?28:16):
            cast.Actors.Sleeping?50:cast.Calm?30:16;
#if PAW_CARD_LAB
        if(IsPreferences){
            if(!inside&&currentActionLabel=="")stageTimer.Interval=Math.Max(stageTimer.Interval,current.Reduce?110:42);
            Invalidate(Rectangle.Ceiling(R(12*dpi,79*dpi,370*dpi,(ToolsPage?290:314)*dpi)));
            return;
        }
#endif
        Invalidate(Rectangle.Ceiling(new RectangleF(24*dpi,Stage.Top*dpi,LeftW*dpi,(Stage.Height+1)*dpi)));
    }
    void StepPreview(double dt)
    {
        now+=dt;
        if(now>actionEnd && (currentActionLabel!="" || activeExpression!=10))
        {
            currentActionLabel=""; activeExpression=10;
            Invalidate();
        }
        Vec point=new Vec(stagePointer.X,stagePointer.Y);
#if PAW_ANIMALS
        if(Inspecting&&!stageReset&&queuedPreviewDemo=="")return;
#endif
        bool hand=inside && !stageReset && !current.Reduce && !current.Paused &&
            String.IsNullOrEmpty(queuedPreviewDemo);
        if(family==0)
        {
            // Use the visible feet and unbounded stage pointer. Projection
            // and edge clamps on the follow goal would flatten a real loop.
            Vec feet=StageFoot();
            bool dizzy=stagePlay.Push(point,feet,KittenZoom,1,now,hand && previewKitten.CanWatchMouse);
            var f = new FrameInput{
                time=now,dt=dt,x=inside?Math.Max(83,Math.Min(277,stagePointer.X)):Stage.Width*.5-29.55*KittenZoom,
                y=inside?Math.Max(171,Math.Min(235,stagePointer.Y)):Stage.Height*.791+11.07*KittenZoom,
                width=Stage.Width,height=Stage.Height,unit=KittenZoom,
                gazeX=previewKitten.x+point.X-feet.X,gazeY=previewKitten.y+point.Y-feet.Y,
                animal=Selection.Id,onStage=true,fastPull=stagePlay.Flick,
                toy=current.CursorToy,toyReaction=current.ToyReaction,
                demo=queuedPreviewDemo,reset=stageReset
            };
            queuedPreviewDemo="";
            if(dizzy || stagePlay.Watching)previewKitten.WatchMouse(ref f,dizzy,stagePlay.Clockwise);
            if(dizzy)Badge(PetAction(9),3.6);
            string before=previewKitten.state;
#if PAW_CARD_LAB
            previewKitten.CardRider(looks==null?new PetLook():PreviewOutfit(Selection.Id),current.Reduce);
#endif
            previewKitten.Step(f);
            if(before!="pounce" && previewKitten.state=="pounce")Badge(PetAction(2),1.1);
            if(PreviewSound!=null)PreviewSound(previewKitten,Selection.Id);
        }
        else
        {
            if(stageReset)
            {
                try{cast.Start(Selection,new RectangleF(0,0,Stage.Width,Stage.Height),1,point,true);}
                catch(Exception)
                {
                    current.ArtReady=false;
                    SelectFamily(0);
                    StepPreview(dt);
                    return;
                }
#if PAW_ANIMALS
                previewFigures=true;
#endif
            }
            bool tumbling=cast.Duet.Tumble;
            cast.WatchCat(stagePlay,point,1,now,hand);
            if(Selection.Duo && !tumbling && cast.Duet.Tumble)Badge(PetAction(9),3.6);
            cast.Step(dt,point,inside);
        }
        stageReset=false;
    }
    void Badge(string name,double seconds)
    {
        currentActionLabel=name;
        actionEnd=now+seconds;
        Invalidate();
    }
    void DoCat(int i)
    {
#if PAW_ANIMALS
        if(Inspecting){view=0;stageReset=true;}
#endif
        queuedPreviewDemo=i==12?"swats3":ActionKeys[i];
        Badge(PetAction(i),i==10?4.1:i==9?3.6:i==0 || i==1 || i>=8 && i<12?2.55:1.2);
    }
    void DoFigure(int key)
    {
        if(stageReset) StepPreview(.016);
        if(family==0) return;
        int direction=stagePointer.X<Stage.Width*.5?-1:1;
        cast.Demo(key,direction);
        activeExpression=key==6||key==7?key:10;
        Badge(key==10?"":words.Moves[key],key==8?6.25:key==4?1.9:key==5?2.75:1.18);
    }
    public void TrySound()
    {
        if(family==0) DoCat(3);
        else DoFigure(0);
    }
    void ChooseId(int id)
    {
        if(family==3)return;
#if PAW_CARD_LAB
        if(id!=Selection.Id)viewStock=-1;
#endif
        drafts[family].Id=id;
        if(family==1)page=Shelf.IndexOf(id)/12;
#if PAW_ANIMALS
        if(family==0)RememberPreset(id);else if(family==1||family==2)KeepCostume(id);
#endif
        ResetStage();
    }
    void Confirm()
    {
#if PAW_CARD_LAB
        if(!homeShowing&&Lounge!=null&&Lounge.HasStudioEdit){ReturnFromOptions(false,true);return;}
#endif
        ApplyOptions();
    }
    void ApplyOptions()
    {
#if PAW_CARD_LAB
        if(!ConfirmStock())return;
#endif
#if PAW_ANIMALS
        if(ChangedLooks()&&!SaveDress())return;
#endif
        if(Book.Current.Equals(Selection))HidePanel();
        else if(Chosen!=null)Chosen(Selection);
    }
    void Locate(Point position)
    {
        pinAt=0;focus=-1;
        drafts[family].Pin=position;
        drafts[family].Spot=4;
        places=false; Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(e.CloseReason==CloseReason.UserClosing)
        {
            e.Cancel=true;
#if PAW_CARD_LAB
            if(homeShowing&&Lounge!=null){Lounge.RequestHomeClose();return;}
            if(ReturnToDraft())return;
#endif
            HidePanel();
            return;
        }
        base.OnFormClosing(e);
    }
    protected override bool ProcessCmdKey(ref Message message,Keys key)
    {
        if(dragFade>=0){if(key==Keys.Escape)EndFadeDrag(false);return true;}
        if(dragHz!=0){if(key==Keys.Escape)EndRateDrag(false);return true;}
#if PAW_CARD_LAB
        if(TalkTyping())return TalkEditorKey(ref message,key);
        if(homeShowing){
            // The top-level window can keep focus until the user edits a field.
            // Child controls already route unhandled commands back to us.
            if(Lounge!=null&&!Lounge.ContainsFocus&&
               Lounge.DispatchRoomKey(key,(message.LParam.ToInt64()&(1L<<30))!=0))return true;
            return base.ProcessCmdKey(ref message,key);
        }
        if(IsPreferences&&key==Keys.Escape&&!Trying&&!places){PreferenceBack();return true;}
#endif
        if(Trying)
        {
            if(key==Keys.Escape || key==Keys.Enter || key==Keys.Space){EndTry();return true;}
            return base.ProcessCmdKey(ref message,key);
        }
#if PAW_ANIMALS
        if(!places&&activeTab==0&&DressKey(key))return true;
#endif
        if(key==Keys.Escape)
        {
            pinAt=0;focus=-1;
            if(places){places=false;Invalidate();} else HidePanel();
            return true;
        }
#if PAW_CARD_LAB
        if(IsPreferences&&key==Keys.F2&&settingsTab!=PrefMode)return true;
        if(IsPreferences&&key==Keys.Enter&&!CanFocusZone(focus)&&!HasPendingEdit)return true;
#endif
        if(key==Keys.F2){Locate(Cursor.Position);return true;}
        if(key==Keys.Tab || key==(Keys.Shift|Keys.Tab))
        {FocusNext(key==Keys.Tab?1:-1);return true;}
        if((key==Keys.Space || key==Keys.Enter) && CanFocusZone(focus))
        {InvokeZone(focus);return true;}
        if(key==Keys.Enter){if(!places)Confirm();return true;}
        if(key==(Keys.Control|Keys.Tab)||key==(Keys.Control|Keys.Shift|Keys.Tab))
        {
            focus=-1;pinAt=0;
#if PAW_CARD_LAB
            if(IsPreferences){CyclePreference((key&Keys.Shift)==0?1:-1);return true;}
#endif
            activeTab=(activeTab+((key&Keys.Shift)==0?1:3))%4;
            places=false; Invalidate(); return true;
        }
        if(CanFocusZone(focus) && zones[focus].Tag=="petFade" && FadeKey(key))return true;
        if(CanFocusZone(focus) && zones[focus].Tag=="frameRate" && RateKey(key))return true;
        if(CanFocusZone(focus) && (key==Keys.Left || key==Keys.Up || key==Keys.Down || key==Keys.Right))
        {FocusNext(key==Keys.Left||key==Keys.Up?-1:1); return true;}
        if(places)return base.ProcessCmdKey(ref message,key);
        if(activeTab==0)
        {
            if(key==Keys.PageDown||key==Keys.PageUp)
            {
#if PAW_ANIMALS
                TurnCollection(key==Keys.PageDown?1:-1);
#else
                if(family==1){page=1-page; Invalidate();}
#endif
                return true;
            }
            if(key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down)
            {
                if(family==3)return true;
                int columns=family==1?4:5;
                int total=family==0?Cat.CoatCount:family==1?23:16;
                int offset=key==Keys.Left?-1:key==Keys.Right?1:key==Keys.Up?-columns:columns;
                int currentIndex=family==0?Selection.Id:Shelf.IndexOf(Selection.Id);
                int next=(currentIndex+total+offset)%total;
                if(family==0 && (key==Keys.Up || key==Keys.Down))
                {
                    int rows=(total+columns-1)/columns;
                    int row=(currentIndex/columns+rows+(key==Keys.Up?-1:1))%rows;
                    next=Math.Min(total-1,row*columns+currentIndex%columns);
                }
                ChooseId(family==0?next:Shelf.IdAt(family==2,next));
                return true;
            }
        }
        return base.ProcessCmdKey(ref message,key);
    }
    bool FindZone(Point clientPt, out string tag, out int idx)
    {
        float lx = clientPt.X / dpi, ly = clientPt.Y / dpi;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            if (zones[i].Rect.Contains(lx, ly))
            {
                tag = zones[i].Tag;
                idx = zones[i].Index;
                return true;
            }
        }
        tag = ""; idx = -1;
        return false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(dragFade>=0){PreviewFade(e.X);return;}
        if(dragHz!=0){PreviewRate(e.X);return;}
        string tag; int index;
        FindZone(e.Location,out tag,out index);
        inside=tag=="stage";
        if(inside)stagePointer=new PointF(e.X/dpi-Stage.Left,e.Y/dpi-Stage.Top);
        if(hoverTag!=tag || hoverIndex!=index)
        {
            hoverTag=tag;hoverIndex=index;
            Cursor=tag=="petFade"||tag=="frameRate"?Cursors.SizeWE:tag!="" && tag!="stage"?Cursors.Hand:Cursors.Default;
            Invalidate();
        }
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        inside=false;hoverTag="";hoverIndex=-1; Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
#if PAW_CARD_LAB
        if(homeShowing&&Lounge!=null){Lounge.DispatchRoomWheel(e);return;}
#endif
        string tag; int id; FindZone(e.Location,out tag,out id);
        if(tag=="petFade"){
            if(dragFade<0 && e.Delta!=0)SetPetFade(DisplayFade+Math.Sign(e.Delta));
            return;
        }
        if(tag=="frameRate")
        {
            if(dragHz==0 && e.Delta!=0)ChangeRate(current.Limit.Hz+Math.Sign(e.Delta));
            return;
        }
        if(tag=="stage")
        {
            if(family==0)DoCat(7);
            else
            {
                if(stageReset)StepPreview(.016);
                cast.React(0,-e.Delta,new Vec(stagePointer.X,stagePointer.Y));
                Badge(words.Moves[2],1.1);
            }
            return;
        }
#if PAW_ANIMALS
        if(!places && activeTab==0 && e.X/dpi>Rx && e.Y/dpi>139 && e.Y/dpi<578)
        {TurnCollection(e.Delta<0?1:-1);return;}
#endif
        if(family==1 && activeTab==0 && e.X/dpi>Rx)
        {page=e.Delta<0?1:0; Invalidate(); return;}
        base.OnMouseWheel(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        focus=-1;
        FindZone(e.Location,out pressedTag,out pressedId);
        if(places && pressedTag!="spot" && pressedTag!="place" && pressedTag!="pin" && pressedTag!="guardPage")
        {
            places=false;pinAt=0;
            pressedTag="";Invalidate();return;
        }
        if(pressedTag=="frameRate" && e.Button==MouseButtons.Left)
        {
            focus=zones.FindIndex(z=>z.Tag=="frameRate");
            pressedTag="";
            Capture=true;
            PreviewRate(e.X);
            return;
        }
        if(pressedTag=="stage")
        {
            if((ModifierKeys&Keys.Alt)!=0 && e.Button==MouseButtons.Middle)return;
            int i=e.Button==MouseButtons.Middle?2:e.Button==MouseButtons.Right?1:0;
            if(family==0)DoCat(4+i);
            else DoFigure(i==2?(Selection.Group?4:3):i);
            return;
        }
        if(pressedTag=="petFade" && e.Button==MouseButtons.Left)
        {
            focus=zones.FindIndex(z=>z.Tag=="petFade");
            pressedTag="";
            Capture=true;
            PreviewFade(e.X);
            return;
        }
        if(pressedTag=="" && e.Button==MouseButtons.Left && e.Y/dpi<=TitleH)
        {
            ReleaseCapture();
            SendMessage(Handle,0xA1,2,0);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(dragFade>=0 && e.Button==MouseButtons.Left)
        {
            PreviewFade(e.X);
            EndFadeDrag(true);
            return;
        }
        if(dragHz!=0 && e.Button==MouseButtons.Left)
        {
            PreviewRate(e.X);
            EndRateDrag(true);
            return;
        }
        string tag; int idx;
        if(e.Button!=MouseButtons.Left || !FindZone(e.Location,out tag,out idx) || tag!=pressedTag || idx!=pressedId)return;
        pressedTag="";
        Dispatch(tag,idx);
    }
    void Dispatch(string tag,int idx)
    {
#if PAW_CARD_LAB
        if(IsPreferences&&!Trying&&PreferenceCommand(tag,idx))return;
#endif
#if PAW_PACKS
        // A color dialog runs a nested message loop. Keep its target id
        // stable until the command has either committed or been canceled.
        if(activeTab==0 && (tag=="lookMore" || tag=="lookHex"))
        {
            choosingColour=true;
            try{DressCommand(tag,idx);}finally{choosingColour=false;}
            return;
        }
#endif
#if PAW_ANIMALS
        if(activeTab==0 && DressCommand(tag,idx))return;
#endif
        if(tag=="stage") return;
        if(tag=="audio"){activeTab=3;settingsTab=0;Invalidate();return;}
        if(tag=="guardPage"){places=false;activeTab=settingsTab=3;focus=-1;Invalidate();return;}
        if(tag=="preferences"){settingsTab=idx;ReadStartup();Invalidate();return;}
        if(StartupCommand(tag,idx))return;
        if(tag=="try"){BeginTry();return;}
        if(tag=="back"){EndTry();return;}
        if(tag=="pin"){pinAt=pinAt>0?0:watch.Elapsed.TotalSeconds+3;Invalidate();return;}
        if(tag=="listen")
        {
            if(!current.Paused && !Book.Muted && Book.Levels[family]!=0)TrySound();
            else Badge(current.Paused?words.Paused:Book.Muted?words.MutedAll:words.SilentGroup,1.7);
            return;
        }
        if(tag=="frameAuto"){ChangeRate(current.Limit.Hz,current.Limit.Enabled);return;}
        if(tag=="frameRate" || tag=="rateStep"){ChangeRate(current.Limit.Hz+idx);return;}
        if(tag=="keepClear" || tag=="dragGuard" || tag=="overText" || tag=="markClick" ||
            tag=="distance" || tag=="findSpace" || tag=="reduce" || tag=="fullscreen" || tag=="pauseKey" || tag=="middleKey" || tag=="studioKey")
        {if(ComfortChanged!=null)ComfortChanged(tag,idx);return;}
#if PAW_CARD_LAB
        if(tag=="cards"){if(Lounge!=null)ResumeHome(false);else if(RequestCards!=null)RequestCards();return;}
        if(tag=="stockPreview"&&CompareStock){viewStock=ShowStock?-1:Selection.Id;ResetStage();Invalidate();return;}
#endif
        if(tag=="apply"){Confirm();return;}
        if(tag=="previous"){if(PreviousRequested!=null)PreviousRequested();return;}
        if(tag=="legacy"){if(HandoverRequested!=null)HandoverRequested();return;}
        if(tag=="mute"){if(MuteRequested!=null)MuteRequested();return;}
#if PAW_CARD_LAB
        if(tag=="hide"&&ReturnToDraft())return;
#endif
        if(tag=="hide"){HidePanel();return;}
        if(tag=="pause"){if(PauseToggled!=null)PauseToggled();return;}
        if(tag=="quit"){if(QuitRequested!=null)QuitRequested();return;}
        if(tag=="tab"){activeTab=idx;places=false;ReadStartup();Invalidate();return;}
        if(tag=="family"){SelectFamily(idx);return;}
        if(tag=="page"){page=idx;Invalidate();return;}
        if(tag=="role"){ChooseId(idx);return;}
        if(tag=="random"){ChooseId((Selection.Id+random.Next(1,Cat.CoatCount))%Cat.CoatCount);return;}
        if(tag=="size"){drafts[family].Size=idx;ResetStage();return;}
        if(tag=="place"){pinAt=0;places=!places;Invalidate();return;}
        if(tag=="spot")
        {
            pinAt=0;
            if(idx!=4)
            {
                drafts[family].Spot=idx;
                if(idx>=0)drafts[family].Pin=new Point(Left+Width/2,Top+Height/2);
                places=false;
            }
            Invalidate();return;
        }
        if(tag=="cat"){DoCat(idx);return;}
        if(tag=="move"){DoFigure(idx);return;}
        if (tag == "cursor")
        {
            if (idx == CursorToys.Custom && String.IsNullOrEmpty(current.CustomCursorPath))
            {
                if (CustomCursorRequested != null) CustomCursorRequested();
            }
            else if (CursorPicked != null) CursorPicked(idx);
            return;
        }
        if (tag == "cursorImport") { if (CustomCursorRequested != null) CustomCursorRequested(); return; }
        if (tag == "laserTrail") { if (LaserTrailToggled != null) LaserTrailToggled(); return; }
        if (tag == "toyReaction") { if (ToyReactionToggled != null) ToyReactionToggled(); return; }
        if (tag == "vol") { if (VolumePicked != null) VolumePicked(idx); return; }
        if (tag == "yarn") { if (YarnToggled != null) YarnToggled(); return; }
        if(tag=="bodyOutline")
        {
            Cat.BodyOutline=!Cat.BodyOutline;
#if PAW_CARD_LAB
            if(IsPreferences)Lounge.RefreshStyleArt();
#endif
            ClearCatalogArt();
            if(OutlineChanged!=null)OutlineChanged();
            Invalidate();
            return;
        }
        if (tag == "captureHide") { if (CaptureHideToggled != null) CaptureHideToggled(); return; }
        if (tag == "lang") { if (LangPicked != null) LangPicked(idx); return; }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(!Visible || Disposing || IsDisposed)return;
#if PAW_CARD_LAB
        if(homeShowing)return;
#endif
        if(painting){paintAgain=true;return;}
        painting=true;
        try{PaintPanel(e);}
        finally{FinishPaint();}
    }
    void PaintPanel(PaintEventArgs e)
    {
        e.Graphics.ScaleTransform(dpi,dpi);
        if(Trying){PaintTry(e.Graphics);return;}
#if PAW_CARD_LAB
        if(IsPreferences){
            if(!stageReset&&e.ClipRectangle.Right<388*dpi&&e.ClipRectangle.Top>75*dpi&&e.ClipRectangle.Bottom<396*dpi){
                recording=false;SetQuality(e.Graphics);
                Lounge.PreferencesBackdrop(e.Graphics);
                PreferenceStage(e.Graphics);return;
            }
            RenderPanel(e.Graphics,false,true);return;
        }
#endif
        if(!stageReset && e.ClipRectangle.Right <= (Rx-6)*dpi && e.ClipRectangle.Top > 94*dpi && e.ClipRectangle.Bottom<382*dpi)
        {
            recording=false;
            SetQuality(e.Graphics);
            // A physical invalidation can extend one pixel beyond a fractional
            // DPI boundary. Paint the full clip before drawing the warm stage.
            using(var fill=new SolidBrush(paper)) e.Graphics.FillRectangle(fill,e.Graphics.ClipBounds);
            PaintStage(e.Graphics,false);
            return;
        }
        RenderPanel(e.Graphics,dark,true);
    }
    void FinishPaint()
    {
        // An STA wait inside Parallel.For can pump another WM_PAINT. Never
        // render into, or release, a scratch image while the outer draw owns it.
        painting=false;
        if(disposeAfterPaint){disposeAfterPaint=false;Dispose();return;}
        if(releasePending){
            releasePending=false;
            if(!Visible || Disposing || IsDisposed){
#if PAW_CARD_LAB
                DropHome();
#endif
                RetireStudio(Disposing || IsDisposed);
            }
        }
        if(paintAgain){
            paintAgain=false;
            if(Visible && !Disposing && !IsDisposed)Invalidate();
        }
    }
    public Bitmap Snapshot(State s,int tab,bool darkMode)
    {
        BeginDraft(s); activeTab=tab;
        now=1;StepPreview(.016);
        return Frame(Math.Max(1f,s.Dpi),darkMode);
    }
    internal Bitmap Frame(float sc,bool darkMode)
    {
        var bmp=new Bitmap((int)Math.Ceiling(LogicalW*sc),(int)Math.Ceiling(LogicalH*sc),PixelFormat.Format32bppPArgb);
        bmp.SetResolution(96*sc,96*sc);
        using(var g=Graphics.FromImage(bmp))
        {
            g.ScaleTransform(sc,sc);
            RenderTo(g,darkMode,true);
        }
        return bmp;
    }
}
