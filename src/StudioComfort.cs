using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class StudioWindow
{
    int settingsTab,focus=-1;
    double tryUntil,pinAt;
    Rectangle previousStudioBounds;
    int Seconds(double deadline){return Math.Max(1,(int)Math.Ceiling(deadline-watch.Elapsed.TotalSeconds));}

    void BeginTry()
    {
        if(current.Paused || current.Legacy)
        {
            Badge(current.Legacy?words.OldHint:words.FitPaused,2.5);
            return;
        }
        if(Trying || !Visible)return;
        var area=Screen.FromControl(this).WorkingArea;
        previousStudioBounds=Bounds;
        Trying=true;
#if PAW_ANIMALS
        Outfits.Fitting=looks;
#if PAW_CARD_LAB
        CardCloset.TryingStock=ShowStock?Selection.Id:-1;
#endif
#endif
        focus=-1; places=inside=false; pinAt=0;zones.Clear();
        tryUntil=watch.Elapsed.TotalSeconds+5;
        int w=(int)Math.Ceiling(380*dpi),h=(int)Math.Ceiling(58*dpi);
        Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+14,w,h);
        stageTimer.Interval=90;
        if(TryChanged!=null)TryChanged();
        Invalidate();
    }
    public void EndTry()
    {
        if(!Trying)return;
        Trying=false;focus=-1;zones.Clear();hoverTag="";
#if PAW_ANIMALS
        Outfits.Fitting=null;
#if PAW_CARD_LAB
        CardCloset.TryingStock=-1;
#endif
#endif
        var area=Screen.FromRectangle(previousStudioBounds).WorkingArea;
        var r=previousStudioBounds;
        r.X=Math.Max(area.Left,Math.Min(r.X,area.Right-r.Width));
        r.Y=Math.Max(area.Top,Math.Min(r.Y,area.Bottom-r.Height));
        Bounds=r;
        stageTimer.Interval=16;
        lastTick=watch.Elapsed.TotalSeconds;
        if(TryChanged!=null)TryChanged();
        Invalidate();
    }
    void PaintTry(Graphics g)
    {
#if PAW_CARD_LAB
        if(IsPreferences)PreferencesPalette();else
#endif
        Colors(dark);
        SetQuality(g);g.Clear(paper);
        recording=true;zones.Clear();
        Write(g,words.Fitting+"  ·  "+Seconds(tryUntil)+" s",R(15,6,211,46),14,ink,true,true);
        Btn(g,R(228,10,138,38),words.GoBack+"   Esc","back",0,true,13);
    }

    bool CanFocusZone(int i)
    {
        if(i<0 || i>=zones.Count)return false;
        var z=zones[i];
        if(places)return z.Tag=="guardPage" || z.Tag=="spot" || z.Tag=="pin" || z.Tag=="place";
        return !String.IsNullOrEmpty(z.Label) && z.Tag!="none" && z.Tag!="stage";
    }
    void FocusNext(int delta)
    {
        for(int n=0;n<zones.Count;n++)
        {
            if(focus<0)focus=delta<0?zones.Count-1:0;
            else focus=(focus+zones.Count+delta)%zones.Count;
            if(!CanFocusZone(focus))continue;
            Invalidate();
            if(IsHandleCreated)AccessibilityNotifyClients(AccessibleEvents.Focus,ChildIndex(focus));
            return;
        }
        focus=-1;
    }
    void InvokeZone(int index)
    {
        if(!CanFocusZone(index))return;
        HitZone z=zones[index];
        focus=index;
        if(z.Tag=="place" || z.Tag=="spot" || z.Tag=="tab" || z.Tag=="family" ||
            z.Tag=="preferences" || z.Tag=="audio" || z.Tag=="page")focus=-1;
        Dispatch(z.Tag,z.Index);
        Invalidate();
    }
    void PaintFocus(Graphics g)
    {
        if(!CanFocusZone(focus))return;
        var r=zones[focus].Rect;
        r.Inflate(1.4f,1.4f);
        FillRound(g,r,10,Color.Transparent,dark?C(0x9acaff):C(0x1455a3),2);
    }
    int ChildIndex(int index)
    {
        int n=-1;
        for(int i=0;i<=index && i<zones.Count;i++)if(CanFocusZone(i))n++;
        return n;
    }

    protected override AccessibleObject CreateAccessibilityInstance()
    { return new StudioAccessibility(this); }
    sealed class StudioAccessibility : Control.ControlAccessibleObject
    {
        readonly StudioWindow window;
        public StudioAccessibility(StudioWindow owner):base(owner){window=owner;}
#if PAW_CARD_LAB
        AccessibleObject StudioPage {get{return window.homeShowing&&window.Lounge!=null?window.Lounge.AccessibilityObject:null;}}
#endif
        public override int GetChildCount(){
#if PAW_CARD_LAB
            if(StudioPage!=null)return 1;
#endif
            return window.ChildIndex(window.zones.Count-1)+1;
        }
        public override AccessibleObject GetChild(int index)
        {
#if PAW_CARD_LAB
            if(StudioPage!=null)return index==0?StudioPage:null;
#endif
            for(int i=0;i<window.zones.Count;i++)
                if(window.CanFocusZone(i) && index--==0)return new StudioItem(window,i);
            return null;
        }
        public override AccessibleObject GetFocused()
        {
#if PAW_CARD_LAB
            if(StudioPage!=null)return StudioPage.GetFocused()??StudioPage;
#endif
            if(window.CanFocusZone(window.focus))return new StudioItem(window,window.focus);
            return base.GetFocused();
        }
        public override AccessibleObject HitTest(int x,int y)
        {
#if PAW_CARD_LAB
            if(StudioPage!=null)return StudioPage.HitTest(x,y);
#endif
            for(int i=window.zones.Count-1;i>=0;i--)
                if(window.CanFocusZone(i) && window.ScreenZone(i).Contains(x,y))return new StudioItem(window,i);
            return base.HitTest(x,y);
        }
    }
    Rectangle ScreenZone(int i)
    {
        RectangleF r=zones[i].Rect;
        return RectangleToScreen(Rectangle.Ceiling(R(r.X*dpi,r.Y*dpi,r.Width*dpi,r.Height*dpi)));
    }
    sealed class StudioItem : AccessibleObject
    {
        readonly StudioWindow owner;
        readonly int index;
        readonly HitZone zone;
        public StudioItem(StudioWindow w,int i){owner=w;index=i;zone=w.zones[i];}
        bool Valid {get{return !owner.IsDisposed && owner.CanFocusZone(index) &&
            owner.zones[index].Index==zone.Index && owner.zones[index].Tag==zone.Tag;}}
        public override AccessibleObject Parent {get{return owner.AccessibilityObject;}}
        public override string Name {get{return zone.Label;} set{}}
#if PAW_CARD_LAB
        public override string Description {get{
            if(Valid){
                if(zone.Tag=="talkOn")return owner.TalkTimerNote;
                if(zone.Tag=="talkTry"){
                    string status=owner.TalkNotice();
                    if(owner.HasTalkSample)status+=" "+owner.current.TalkSample;
                    return status.Length==0?owner.TalkTryNote:status+" "+owner.TalkTryNote;
                }
                if(zone.Tag=="talkCancel")return owner.TalkNotice();
            }
            return base.Description;
        }}
#endif
        public override string Value
        {
            get
            {
                if(Valid && zone.Tag=="petFade")return owner.DisplayFade.ToString();
                if(Valid && zone.Tag=="frameRate")return owner.DisplayHz.ToString();
                return base.Value;
            }
            set
            {
                int number;
                if(!Valid || !int.TryParse(value,out number))return;
                if(zone.Tag=="petFade")owner.SetPetFade(number);
                if(zone.Tag=="frameRate")owner.ChangeRate(number);
            }
        }
        public override Rectangle Bounds {get{return Valid?owner.ScreenZone(index):Rectangle.Empty;}}
        public override AccessibleRole Role
        {
            get
            {
                switch(zone.Tag)
                {
                    case "tab": case "family": case "preferences":case "prefTool":return AccessibleRole.PageTab;
                    case "petFade":case "frameRate":return AccessibleRole.Slider;
                    case "talkInterval":case "talkHold":case "fadeSeconds":case "prefMode":case "distance":case "overText":case "vol":case "lang":case "role":case "spot":case "size":case "pauseKey":case "cursor":return AccessibleRole.RadioButton;
                    case "keepClear":case "dragGuard":case "markClick":case "findSpace":
                    case "frameAuto":case "fullscreen":case "reduce":case "middleKey":case "studioKey":case "captureHide":case "bodyOutline":
                    case "talkOn":case "fadeActive":case "packSound":case "mute":case "yarn":case "laserTrail":case "toyReaction":case "startupToggle":return AccessibleRole.CheckButton;
                    default:return AccessibleRole.PushButton;
                }
            }
        }
        public override AccessibleStates State
        {
            get
            {
                if(!Valid)return AccessibleStates.Unavailable;
                var flags=AccessibleStates.Focusable;
                if(index==owner.focus)flags|=AccessibleStates.Focused;
                if(owner.zones[index].On)flags|=Role==AccessibleRole.PageTab?AccessibleStates.Selected:AccessibleStates.Checked;
                return flags;
            }
        }
        public override void DoDefaultAction(){if(Valid)owner.InvokeZone(index);}
        public override void Select(AccessibleSelection flags)
        {
            if(Valid && (flags&AccessibleSelection.TakeFocus)!=0){owner.focus=index;owner.Invalidate();}
        }
    }
}
