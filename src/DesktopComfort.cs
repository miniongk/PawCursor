using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Changing the DPI rebuilds the desktop surface. At a mixed-scale seam a
// one-pixel tremor should not repeatedly resize the companion. Only hold in
// a narrow shared strip, never for a deliberate move or a click.
internal struct MonitorHandoff
{
    Rectangle candidate;
    double since;
    internal void Reset(){candidate=Rectangle.Empty;}
    internal bool Hold(Rectangle from,Rectangle to,Point point,float current,float next,double time,bool interrupt)
    {
        if(!interrupt && current!=next && current>0 && next>0 && !from.IsEmpty && to.Contains(point))
        {
            int band=(int)Math.Ceiling(12*current);
            bool across=point.Y>=from.Top && point.Y<from.Bottom &&
                ((to.Right==from.Left && point.X>=from.Left-band) ||
                 (to.Left==from.Right && point.X<from.Right+band));
            bool along=point.X>=from.Left && point.X<from.Right &&
                ((to.Bottom==from.Top && point.Y>=from.Top-band) ||
                 (to.Top==from.Bottom && point.Y<from.Bottom+band));
            if(across || along)
            {
                if(candidate!=to || time<since){candidate=to;since=time;}
                if(time<since+.10-1e-7)return true;
            }
        }
        Reset();
        return false;
    }
}

partial class DesktopCat
{
    // User pause, automatic fullscreen suspension and the five-second desktop
    // preview have separate lifetimes. Closing a movie must never undo Pause.
    bool pauseRegistered, middleShortcut, reducedMotion, fullscreen, systemMenu;
    bool studioShortcut=true, hideFullscreen, findSpace;
    readonly SpaceProbe probe=new SpaceProbe(LocalContrast.Desktop);
    IntPtr foreground;
    double menuUntil;
    Point lastPointer;
    bool havePointer;
    int pauseKey=1;
    double inspectAt,checkScreenAt;
    RectangleF caret;
    bool PanelOpen {get{
#if PAW_CARD_LAB
        if(cards!=null&&cards.Visible)return true;
#endif
        return studio.Visible && !studio.Trying;
    }}
    Partner DesktopRole {get{return studio.Trying?studio.Selection:roster.Current;}}

    [StructLayout(LayoutKind.Sequential)]
    struct Edges { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct GuiState
    {
        public int size,flags;
        public IntPtr active,focus,capture,menu,move,caret;
        public Edges rect;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id, ref GuiState state);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window,ref Point p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Edges r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int capacity);

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowBand(IntPtr window,out uint band);
    [DllImport("user32.dll",EntryPoint="LoadCursorW")] static extern IntPtr SystemShape(IntPtr instance,IntPtr name);
    bool bandSupported=true, covered;
    double nextSurfaceCheck;
    Point checkedAt;
    IntPtr checkedRoot;
    // Only inspect the system cursor identifier and the window under the tip.
    // Don't ask other processes for their text, images or accessibility tree.
    bool ReservedSurface(Point p,double now)
    {
        if(now<nextSurfaceCheck && p==checkedAt)return covered;
        checkedAt=p;
        IntPtr window=WindowFromPoint(p);
        IntPtr root=window==IntPtr.Zero?IntPtr.Zero:GetAncestor(window,2);
        if(root==checkedRoot && now<nextSurfaceCheck)return covered;
        checkedRoot=root;
        nextSurfaceCheck=now+.12;
        if(root==IntPtr.Zero)return covered=true;
        // An overlay reported during a click-through hit test must never
        // hide itself and then come back in a loop.
        if(root==Handle || (overlay!=null && overlay.IsHandleCreated && root==overlay.Handle))return covered=false;
        if(bandSupported)
        {
            try
            {
                uint zone;
                if(GetWindowBand(root,out zone))return covered=zone>1;
            }
            catch(EntryPointNotFoundException){bandSupported=false;}
        }
        return covered=false;
    }
    static bool OrdinaryCursor(IntPtr value)
    {
        if(value==IntPtr.Zero)return false;
        // A WinForms hand can have a different handle from the system hand.
        return value==Cursors.Arrow.Handle || value==Cursors.Default.Handle ||
            value==Cursors.Hand.Handle || value==Cursors.WaitCursor.Handle ||
            value==Cursors.AppStarting.Handle || value==SystemShape(IntPtr.Zero,new IntPtr(32649)) ||
            value==SystemShape(IntPtr.Zero,new IntPtr(32512));
    }

    int workAreaPoll;
    MonitorHandoff handoff;
    bool displayChanged;
    bool RefreshWorkArea(Partner role,Input sample)
    {
        Point reference=role.Fixed?role.Pin:sample.pointer;
        IntPtr mon=MonitorFromPoint(reference,2);
        bool refresh=displayChanged;
        displayChanged=false;
        if(!ready || mon==monitor || refresh)handoff.Reset();
        if(!refresh && ready && mon==monitor && ++workAreaPoll%80!=0)return false;
        Screen screen=test?null:Screen.FromPoint(reference);
        Rectangle work=test ? SystemInformation.VirtualScreen : screen.WorkingArea;
        uint dx,dy;
        float next=!test && GetDpiForMonitor(mon,0,out dx,out dy)==0 ? dx/96f : 1;
        // A refresh-rate-only change need not invalidate any geometry.
        if(ready && monitor==mon && work==pocketArea && next==dpi)
        {
            if(refresh && !test)autoHz=DisplayRate(screen.DeviceName);
            return false;
        }
        bool interrupt=refresh||!ready||test||role.Spot!=Partner.Classic||sample.reset||
            sample.press!=0||sample.raw!=0||sample.leftHeld||sample.dragging||sample.grab||
            sample.scroll!=0||sample.volume!=0||sample.menu||sample.noPointer;
        if(handoff.Hold(pocketArea,work,reference,dpi,next,sample.time,interrupt))return false;
        // Only adopt a new monitor clock once the edge handoff has committed.
        if(!test)autoHz=DisplayRate(screen.DeviceName);
        monitor=mon; dpi=next; pocketArea=work; ready=true;
        return true;
    }
    static bool IsPrecise(IntPtr cursor,bool drag)
    {
        return cursor==Cursors.Cross.Handle || cursor==Cursors.SizeNS.Handle || cursor==Cursors.SizeWE.Handle ||
            cursor==Cursors.SizeNESW.Handle || cursor==Cursors.SizeNWSE.Handle || cursor==Cursors.SizeAll.Handle ||
            (drag && cursor==Cursors.IBeam.Handle);
    }
    static bool CoversScreen(Edges r,Rectangle screen)
    {
        return r.Left<=screen.Left && r.Top<=screen.Top && r.Right>=screen.Right && r.Bottom>=screen.Bottom;
    }
    static bool IsFullscreen(Point? at=null)
    {
        IntPtr w=GetForegroundWindow();
        Edges r;
        if(w==IntPtr.Zero || w==GetShellWindow() || w==GetDesktopWindow() || !GetWindowRect(w,out r))return false;
        Rectangle screen=(at.HasValue?Screen.FromPoint(at.Value):Screen.FromHandle(w)).Bounds;
        if(!CoversScreen(r,screen))return false;
        var name=new System.Text.StringBuilder(96);
        GetClassName(w,name,name.Capacity);
        string cls=name.ToString();
        return cls!="Progman" && cls!="WorkerW" && cls!="Shell_TrayWnd" && cls!="Shell_SecondaryTrayWnd";
    }
    // Games commonly lock a hidden pointer to the screen centre. Check the
    // display with the companion on it, before substituting a parked cursor.
    // A failed query has no usable coordinates and cannot start a suspension.
    bool gameHidden;
    Point gameDisplay;
    int gameButtons,gameVolume;
    static readonly Func<Point,bool> fullscreenAt=p=>IsFullscreen(p);
    static bool CursorShowing(CursorState cursor)
    {
        return cursor.flags==1 && cursor.cursor!=IntPtr.Zero;
    }
    bool SuspendForPointer(bool known,CursorState cursor,Partner role,Func<Point,bool> covers)
    {
        if(!known && !gameHidden)return false;
        if(known)
        {
            if(CursorShowing(cursor)){gameHidden=false;return false;}
            gameDisplay=role.Fixed?role.Pin:havePointer?lastPointer:cursor.pos;
        }
        if(!covers(gameDisplay)){gameHidden=false;return false;}
        if(!gameHidden)Withdraw(false);
        gameHidden=true;
        priorButtons=rawPress=wheel=0;
        priorVol=0;
        dragging=false;
        demo="";
        last=clock.Elapsed.TotalSeconds;
        timer.Interval=24;
        return true;
    }
    bool SuspendForFullscreen()
    {
        double now=clock.Elapsed.TotalSeconds;
        if(now>=checkScreenAt || studio.Visible)
        {
            checkScreenAt=now+.24;
            bool was=fullscreen;
            fullscreen=hideFullscreen && !studio.Visible && IsFullscreen();
            if(was!=fullscreen)
            {
                Rearm();
                if(fullscreen)timer.Interval=120;
            }
        }
        if(fullscreen)return true;
        // Get native menu flags and the insertion rectangle only. No hooks,
        // selection, text, window title or screen capture is needed.
        if(now>=inspectAt)
        {
            inspectAt=now+.07;
            if(findSpace)foreground=GetForegroundWindow();
            var state=new GuiState{size=Marshal.SizeOf(typeof(GuiState))};
            bool ok=GetGUIThreadInfo(0,ref state);
            systemMenu=ok && (state.flags&0x1e)!=0;
            caret=RectangleF.Empty;
            if(ok && state.caret!=IntPtr.Zero && state.rect.Bottom>state.rect.Top)
            {
                var pt=new Point(state.rect.Left,state.rect.Top);
                if(ClientToScreen(state.caret,ref pt))
                    caret=new RectangleF(pt.X,pt.Y,Math.Max(1,state.rect.Right-state.rect.Left),state.rect.Bottom-state.rect.Top);
            }
        }
        return false;
    }
    void ObserveBackground(Input input, Partner role, bool reset)
    {
        guide.Nearby=null;
        if(reset){probe.Stop();menuUntil=0;}
        if(!findSpace || test || studio.Visible || role.Spot!=Partner.Smart || reducedMotion ||
            paused || fullscreen || shuttingDown || !pocketArea.Contains(input.pointer))
        {
            probe.Stop();
            return;
        }
        if((input.raw&2)!=0)menuUntil=input.time+1.8;
        bool busy=input.noPointer || input.menu || input.dragging || input.precision || input.busy ||
            input.time<menuUntil || priorButtons!=0 || input.scroll!=0;
        // Ignore our own position on hosts that composite layered windows
        // into the desktop. No temporary hiding or capture exclusion switch.
        RectangleF mask=reset || (hideFromCapture && privacyReady)?RectangleF.Empty:guide.Footprint;
        guide.Nearby=probe.Update(input.time,input.pointer,pocketArea,dpi,role,busy,
            input.scroll!=0,foreground,mask);
    }
    void ClearShortcuts()
    {
#if !PAW_NATIVE_STUDIO
        if(hotkeyRegistered)UnregisterHotKey(Handle,1);
        if(pauseRegistered)UnregisterHotKey(Handle,2);
#endif
        hotkeyRegistered=pauseRegistered=false;
    }
    void RegisterShortcut()
    {
        if(test || legacy)return;
#if PAW_NATIVE_STUDIO
        NativeRefreshStatus(false);
#else
        if(studioShortcut && !hotkeyRegistered)hotkeyRegistered=RegisterHotKey(Handle,1,0x4001,0x50);
        if(pauseKey!=0 && !pauseRegistered)
            pauseRegistered=RegisterHotKey(Handle,2,pauseKey==1?0x4005u:0x4003u,0x50);
#endif
    }
    void UpdateTrayHint()
    {
        var w=new Words(lang);
        string message=ProductLabel+" · "+(paused?w.Paused:w.Name(roster.Current));
        if(pauseRegistered)message+="   "+w.PauseKeys[pauseKey];
        else if(hotkeyRegistered)message+="   Alt + P";
        tray.Text=message.Length>63?message.Substring(0,63):message;
    }
    static bool ValidFadeDelay(int seconds){return seconds==0||seconds==1||seconds==3||seconds==5||seconds==10;}
    void SetComfort(string option,int id)
    {
        bool keys=option=="pauseKey" || option=="studioKey";
        if(keys)ClearShortcuts();
        if(option=="petFade" || option=="fadeDelay")
        {
            if(option=="petFade")petTransparency=Math.Min(90,Math.Max(0,id));
            else if(ValidFadeDelay(id))petFadeDelay=id;
            else return;
            hasFadeSample=false;fadeUntil=fadeAmount=0;
        }
        if(option=="pauseKey")pauseKey=id;
        if(option=="studioKey")studioShortcut=!studioShortcut;
        if(option=="middleKey"){
            middleShortcut=!middleShortcut;
            if(started && !test)ParkPointer(CanParkPointer);
        }
        if(option=="reduce")reducedMotion=!reducedMotion;
        if(option=="frameRate")
        {
            if(id<0 || id>FrameLimit.Max)return;
            frameLimit=new FrameLimit(id==0?frameLimit.Hz:id,id!=0);
            ReleasePacer();
            if(started && !shuttingDown)timer.Start();
        }
        if(option=="distance" && id>=0 && id<3)guide.Distance=id;
        if(option=="keepClear")guide.KeepClear=!guide.KeepClear;
        if(option=="dragGuard")guide.Policy^=Pocket.ClassicFollow.AllowDrag;
        if(option=="markClick")guide.Policy^=Pocket.ClassicFollow.NoMark;
        if(option=="overText" && id>=0 && id<3)guide.Policy=(guide.Policy&~6)|(id<<1);
        if(option=="findSpace"){findSpace=!findSpace;probe.Stop();inspectAt=0;}
        if(option=="fullscreen"){hideFullscreen=!hideFullscreen;checkScreenAt=0;}
        if(keys)RegisterShortcut();
        SaveOptions(); SyncStudio();
    }
}
