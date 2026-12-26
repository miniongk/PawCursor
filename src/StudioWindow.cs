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
    RectangleF Stage {get{return family==0?R(25,101,360,267):R(25,120,360,248);}}

    public sealed class State
    {
        public Roster Book;
        public bool Legacy, HasKey=true, Saved=true, ArtReady=true, PrivacyReady=true;
        public int Coat, Size, VolumeIndex, Lang, CursorToy;
        public bool Yarn, HideFromCapture, Paused, LaserTrail, ToyReaction;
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
    public event Action<int> LangPicked;
    public event Action PauseToggled;
    public event Action QuitRequested;

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag;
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
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Companions cast = new Companions();
    readonly Random random = new Random();
    readonly Partner[] drafts = new Partner[4];
    int family,page,pressedId=-1;
    bool places,inside;
    string pressedTag="";
    double now, actionEnd;
    int activeExpression=10;
    public Partner Selection { get {return drafts[family];} }
    Roster Book {get{return current.Book;}}
    Locale Loc {get{return Locale.Get(current.Lang);}}
    Words words = new Words(0);
    readonly Kitten previewKitten = new Kitten();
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeArt();
            stageTimer.Stop();
            stageTimer.Dispose();
            if (previewCat != null) { previewCat.Dispose(); previewCat = null; }
            if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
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
        current = s;
        words = new Words(s.Lang);
        RefreshCustomThumb();
        if(!s.ArtReady && family!=0) SelectFamily(0);
        if (Visible) Invalidate();
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        BeginDraft(s);
        dark = DetectDarkTheme();
        dpi = Math.Min(Math.Max(1f,s.Dpi), Math.Min((workArea.Width-24)/LogicalW,(workArea.Height-24)/LogicalH));
        int w = (int)Math.Ceiling(LogicalW * dpi);
        int h = (int)Math.Ceiling(LogicalH * dpi);
        Size = new Size(w, h);
        if (previewCat == null) previewCat = new Cat(3);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        int cx = cursorScreen.X - w / 2, cy = cursorScreen.Y - h / 2;
        int pad = (int)Math.Round(16 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - w - pad, (x + cx * 2) / 3));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - h - pad, (y + cy * 2) / 3));
        Location = new Point(x, y);

        hoverTag = ""; hoverIndex = -1;
        stageReset = true;
        StepPreview(.016);
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        if (!Visible) Show();
        Activate();
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        stageTimer.Stop();
        if (Visible) Hide();
    }

    void BeginDraft(State s)
    {
        if(s.Book==null)
        {
            s.Book=new Roster();
            s.Book.Import(s.Coat,s.Size,s.VolumeIndex,null);
        }
        current=s;
        words=new Words(s.Lang);
        RefreshCustomThumb();
        Array.Copy(Book.Slots,drafts,4);
        activeTab=0;
        hoverTag=pressedTag=""; hoverIndex=pressedId=-1;
        SelectFamily(s.ArtReady?Book.Active:0);
    }
    void SelectFamily(int id)
    {
        if(id!=0 && !current.ArtReady)return;
        family=id;
        page=id==1?Shelf.IndexOf(Selection.Id)/12:0;
        ResetStage();
    }
    void ResetStage()
    {
        stageReset=true;
        currentActionLabel=queuedPreviewDemo="";
        activeExpression=10;
        places=inside=false;
        stagePointer=new PointF(181,178);
        if(RolePreviewed!=null)RolePreviewed(family);
        Invalidate();
    }
    void OnStageTick(object sender,EventArgs args)
    {
        if(!Visible)return;
        double time=watch.Elapsed.TotalSeconds;
        double dt=Math.Max(.004,Math.Min(.06,time-lastTick));
        lastTick=time;
        StepPreview(dt);
        bool calm=previewKitten.state=="idle" || previewKitten.state=="sit";
        stageTimer.Interval=family==0?(previewKitten.state=="sleep"?45:calm&&!inside&&currentActionLabel==""?28:16):
            cast.Actors.Sleeping?50:cast.Calm?30:16;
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
        if(family==0)
        {
            var f = new FrameInput{
                time=now,dt=dt,x=inside?Math.Max(83,Math.Min(277,stagePointer.X)):Stage.Width*.5-29.55*KittenZoom,
                y=inside?Math.Max(171,Math.Min(235,stagePointer.Y)):Stage.Height*.791+11.07*KittenZoom,
                width=Stage.Width,height=Stage.Height,unit=KittenZoom,
                toy=current.CursorToy,toyReaction=current.ToyReaction,
                demo=queuedPreviewDemo,reset=stageReset
            };
            queuedPreviewDemo="";
            previewKitten.Step(f);
            if(PreviewSound!=null)PreviewSound(previewKitten,Selection.Id);
        }
        else
        {
            var point=new Vec(stagePointer.X,stagePointer.Y);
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
            }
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
        queuedPreviewDemo=i==12?"swats3":ActionKeys[i];
        Badge(i==12?Loc.QuickChips[2]:Loc.StudioActions[i],i==10?4.1:i==0 || i==1 || i>=8 && i<12?2.55:1.2);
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
        drafts[family].Id=id;
        if(family==1)page=Shelf.IndexOf(id)/12;
        ResetStage();
    }
    void Confirm()
    {
        if(Book.Current.Equals(Selection))HidePanel();
        else if(Chosen!=null)Chosen(Selection);
    }
    void Locate(Point position)
    {
        if(!Selection.Figure)return;
        drafts[family].Pin=position;
        drafts[family].Spot=4;
        places=false; Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(e.CloseReason==CloseReason.UserClosing)
        {
            e.Cancel=true;
            HidePanel();
            return;
        }
        base.OnFormClosing(e);
    }
    protected override bool ProcessCmdKey(ref Message message,Keys key)
    {
        if(key==Keys.Escape)
        {
            if(places){places=false;Invalidate();} else HidePanel();
            return true;
        }
        if(key==Keys.F2 && Selection.Figure){Locate(Cursor.Position);return true;}
        if(key==Keys.Enter){Confirm();return true;}
        if(key==Keys.Tab||key==(Keys.Shift|Keys.Tab))
        {
            activeTab=(activeTab+(key==Keys.Tab?1:3))%4;
            places=false; Invalidate(); return true;
        }
        if(activeTab==0)
        {
            if(key==Keys.PageDown||key==Keys.PageUp)
            {
                if(family==1){page=1-page; Invalidate();}
                return true;
            }
            if(key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down)
            {
                if(family==3)return true;
                int columns=family==2?5:4;
                int total=family==0?12:family==1?23:16;
                int offset=key==Keys.Left?-1:key==Keys.Right?1:key==Keys.Up?-columns:columns;
                int currentIndex=family==0?Selection.Id:Shelf.IndexOf(Selection.Id);
                int next=(currentIndex+total+offset)%total;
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
        string tag; int index;
        FindZone(e.Location,out tag,out index);
        inside=tag=="stage";
        if(inside)stagePointer=new PointF(e.X/dpi-Stage.Left,e.Y/dpi-Stage.Top);
        if(hoverTag!=tag || hoverIndex!=index)
        {
            hoverTag=tag;hoverIndex=index;
            Cursor=tag!="" && tag!="stage"?Cursors.Hand:Cursors.Default;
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
        string tag; int id; FindZone(e.Location,out tag,out id);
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
        if(family==1 && activeTab==0 && e.X/dpi>Rx)
        {page=e.Delta<0?1:0; Invalidate(); return;}
        base.OnMouseWheel(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        FindZone(e.Location,out pressedTag,out pressedId);
        if(places && pressedTag!="spot" && pressedTag!="place")
        {
            places=false;
            pressedTag="";Invalidate();return;
        }
        if(pressedTag=="stage")
        {
            if((ModifierKeys&Keys.Alt)!=0 && e.Button==MouseButtons.Middle)return;
            int i=e.Button==MouseButtons.Middle?2:e.Button==MouseButtons.Right?1:0;
            if(family==0)DoCat(4+i);
            else DoFigure(i==2?(Selection.Group?4:3):i);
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
        string tag; int idx;
        if(e.Button!=MouseButtons.Left || !FindZone(e.Location,out tag,out idx) || tag!=pressedTag || idx!=pressedId)return;
        pressedTag="";
        Dispatch(tag,idx);
    }
    void Dispatch(string tag,int idx)
    {
        if(tag=="stage") return;
        if(tag=="audio"){activeTab=3;Invalidate();return;}
        if(tag=="apply"){Confirm();return;}
        if(tag=="previous"){if(PreviousRequested!=null)PreviousRequested();return;}
        if(tag=="legacy"){if(HandoverRequested!=null)HandoverRequested();return;}
        if(tag=="mute"){if(MuteRequested!=null)MuteRequested();return;}
        if(tag=="hide"){HidePanel();return;}
        if(tag=="pause"){if(PauseToggled!=null)PauseToggled();return;}
        if(tag=="quit"){if(QuitRequested!=null)QuitRequested();return;}
        if(tag=="tab"){activeTab=idx;places=false;Invalidate();return;}
        if(tag=="family"){SelectFamily(idx);return;}
        if(tag=="page"){page=idx;Invalidate();return;}
        if(tag=="role"){ChooseId(idx);return;}
        if(tag=="random"){ChooseId((Selection.Id+random.Next(1,12))%12);return;}
        if(tag=="size"){drafts[family].Size=idx;ResetStage();return;}
        if(tag=="place"){places=!places;Invalidate();return;}
        if(tag=="spot")
        {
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
        if (tag == "captureHide") { if (CaptureHideToggled != null) CaptureHideToggled(); return; }
        if (tag == "lang") { if (LangPicked != null) LangPicked(idx); return; }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.ScaleTransform(dpi,dpi);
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
        RenderTo(e.Graphics,dark,true);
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
