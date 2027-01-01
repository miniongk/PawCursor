using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;
using System.IO;
using System.Drawing.Drawing2D;
using System.Collections.Generic;

[assembly: System.Reflection.AssemblyTitle("PawCursor")]
[assembly: System.Reflection.AssemblyProduct("PawCursor")]
#if PAW_RELEASE_CHANNEL
[assembly: System.Reflection.AssemblyVersion("2.7.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.7.0.0")]
#else
[assembly: System.Reflection.AssemblyVersion("2.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.5.0.0")]
#endif

#if PAW_CARD_LAB && !PAW_RELEASE_CHANNEL
[assembly: System.Reflection.AssemblyInformationalVersion("2.5.0-cards-local.15")]
#elif PAW_ANIMAL_LAB
[assembly: System.Reflection.AssemblyInformationalVersion("2.5.0-animals-local.1")]
#elif PAWCURSOR_PREVIEW
[assembly: System.Reflection.AssemblyInformationalVersion("2.4.3-redpanda-preview.1")]
#else
[assembly: System.Reflection.AssemblyInformationalVersion("2.7.0")]
#endif
partial class DesktopCat : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState
    {
        public int size, flags; public IntPtr cursor; public Point pos;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int size, width, height;
        public short planes, depth;
        public int format, length, x, y, used, important;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte op, flags, opacity, alpha;
    }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState c);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, int mode);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint mode);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr z, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
            return p;
        }
    }
    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }
    protected override void WndProc(ref Message m)
    {
        // Re-read work area and scale on the next draw after a display,
        // taskbar or DPI change, without reallocating from inside WndProc.
#if PAW_CARD_LAB
        if(m.Msg==0x2b1||m.Msg==0x218){
            bool resting=SessionAtRest;
            PackWindowMessage(m.Msg,m.WParam.ToInt32());
            if(resting!=SessionAtRest && started && !shuttingDown){
                // Avoid rendering or changing windows inside a power message.
                timer.Interval=10;
                nextPaint=motionUntil=0;
            }
        }
#endif
        if(m.Msg==0x007e || m.Msg==0x001a || m.Msg==0x02e0)displayChanged=true;
        if (m.Msg == FrameReadyMessage)
        {
            if(framePacer!=null)framePacer.Dispatch();
            return;
        }
        if (m.Msg == 0xff)
            ReadWheel(m.LParam);
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1)
        {
            ToggleStudio();
            return;
        }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == 2)
        {
            if(!shuttingDown && !legacy)TogglePause();
            return;
        }
        if (m.Msg == 0x84)
        {
            m.Result = new IntPtr(-1);
            return;
        }
        base.WndProc(ref m);
    }
    IntPtr dc, dib, dibPixels, previous, monitor;
    Bitmap bitmap;
    Graphics bmpGraphics;
    readonly byte[] rawBuf = new byte[64];
    int side, selected = 1;
    Rectangle area;
    float scale, dpi = 1;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly EventWaitHandle quit;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly StudioWindow studio = new StudioWindow();
    readonly LaserOverlay laserOverlay = new LaserOverlay();
    readonly Icon icon,smallIcon;
    readonly bool test;
    bool hotkeyRegistered, firstRun, loginStart;
    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public ushort page, usage; public uint flags; public IntPtr target;
    }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] dev, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint command, byte[] data, ref uint size, uint header);
    bool rawParked;
    long retryPointerAt;
    bool ListenForPointer(bool listen)
    {
        var device=new Device{page=1,usage=2,flags=listen?0x100u:1u,target=listen?Handle:IntPtr.Zero};
        return RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf(typeof(Device)));
    }
    bool CanParkPointer {
        get{return SessionAtRest || legacy || !middleShortcut&&(paused || fullscreen || PanelOpen);}
    }
    void ParkPointer(bool park)
    {
        if(park){
            // RIDEV_REMOVE needs a null target. A hidden in-game pointer
            // still needs raw edge tracking and is deliberately excluded.
            if(rawListening && ListenForPointer(false)){
                rawParked=true;rawListening=false;
            }
        }else if(rawParked && clock.ElapsedMilliseconds>=retryPointerAt){
            // Poll buttons during a transient registration failure and retry
            // gently so wheel events can return without restarting the app.
            rawListening=ListenForPointer(true);
            rawParked=!rawListening;
            retryPointerAt=rawListening?0:clock.ElapsedMilliseconds+2000;
        }
    }
    void ReadWheel(IntPtr h)
    {
        // WM_INPUT can arrive at 8000 Hz. Leave cleanup to DefWindowProc,
        // without copying each packet while the desktop is suspended.
        if(test || shuttingDown || SessionAtRest || legacy || menuOpen)return;
        if(!middleShortcut && (paused || fullscreen || studio.Visible))return;
        uint offset = (uint)(8 + 2 * IntPtr.Size), len = 64;
        uint read = GetRawInputData(h, 0x10000003, rawBuf, ref len, offset);
        if (read == UInt32.MaxValue || read < offset + 8 || len > 64 || rawBuf[0] != 0)
            return;
        int pos = (int)offset + 4;
        int flags = BitConverter.ToUInt16(rawBuf, pos);
        int pressed = (flags & 1) | ((flags & 4) >> 1) | ((flags & 16) >> 2);
        if (middleShortcut && (pressed & 4) != 0 && Down(0x12))
        {
            if (!legacy && !menuOpen) BeginInvoke((Action)ToggleStudio);
            return;
        }
        if (paused || fullscreen || legacy || menuOpen || studio.Visible || clock.Elapsed.TotalSeconds < ignoreThrough) return;
        int delta=(flags&0x400)!=0?BitConverter.ToInt16(rawBuf,pos+2):0;
        bool active=!gameHidden;
        if(gameHidden)
        {
            if(pressed==0 && delta==0)return;
            var cursor=new CursorState{size=Marshal.SizeOf(typeof(CursorState))};
            active=GetCursorInfo(ref cursor) && CursorShowing(cursor);
        }
        QueuePointer(pressed,delta,active);
    }
    void QueuePointer(int pressed,int delta,bool active)
    {
        if(!active){gameButtons|=pressed;return;}
        rawPress |= pressed;
        wheel -= delta;
        WakeForInput(pressed!=0 || delta!=0);
    }

    static readonly string[] actions = { "idle", "walk", "run", "pawLeft", "pawRight", "pawBoth", "stretch", "loading", "roll", "meow", "purr360", "spinFall", "sit", "lieDown", "sleep", "wake" };
    static readonly int[] levels = { 0, 15, 35, 65, 100 };
    readonly Effects effects;
    readonly HashSet<string> seen = new HashSet<string>();
    // Album previews use a separate profile. Releases keep the 2.x profile.
#if PAW_CARD_LAB && !PAW_RELEASE_CHANNEL
    internal const string Edition="PawCursor   ·   伙伴卡册";
    const string Profile="PawCursor-CardLab", Channel=@"Local\PawCursor.CardLab.", ProductLabel="PawCursor Card Lab";
#elif PAW_ANIMAL_LAB
#if PAW_PACKS
    internal const string Edition="PawCursor   ·   林间小队";
    const string Profile="PawCursor-GrovePreview", Channel=@"Local\PawCursor.AnimalLab.", ProductLabel="PawCursor Animal Lab";
#else
    internal const string Edition="PawCursor   ·   Animal Lab";
    const string Profile="PawCursor-AnimalLab", Channel=@"Local\PawCursor.AnimalLab.", ProductLabel="PawCursor Animal Lab";
#endif
#elif PAWCURSOR_PREVIEW
    internal const string Edition="PawCursor   2.4  ·  Red Panda";
    const string Profile="PawCursorFusion-RedPanda", Channel=@"Local\PawCursor.RedPanda.", ProductLabel="PawCursor Red Panda";
#else
    internal const string Edition="PawCursor   2.7.0";
    const string Profile="PawCursorFusion", Channel=@"Local\PawCursor.Fusion.", ProductLabel="PawCursor";
#endif
#if PAW_NATIVE_STUDIO
    internal static WindowsStartup StartupSettings(){
        string host=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PawCursor.exe");
        return NativeOffline
            ?new WindowsStartup("",host,Profile,ProductLabel,delegate{return false;},delegate{})
            :WindowsStartup.ForUser(Profile,ProductLabel);
    }
    readonly string config=Path.Combine(NativeProfile,"settings.txt");
#else
    internal static WindowsStartup StartupSettings(){return WindowsStartup.ForUser(Profile,ProductLabel);}
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Profile, "settings.txt");
#endif
    static string ReadPreference(string local)
    {
#if PAWCURSOR_PREVIEW && !PAW_CARD_LAB
        if(!File.Exists(local))
        {
            string baseDir=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string previous=Path.Combine(baseDir,"PawCursorFusion-Preview",Path.GetFileName(local));
            return File.Exists(previous)?previous:Path.Combine(baseDir,"PawCursorFusion",Path.GetFileName(local));
        }
#endif
        return local;
    }
    static readonly int TestFrames = 512 + 24 * Cat.CoatCount;
    bool paused, ready, drawing, started, yarn = true, hideFromCapture = true, laserTrail = true, toyReaction = true;
    int petTransparency,petFadeDelay;
    bool hasFadeSample;
    Point fadePointer;
    double fadeUntil,fadeAmount;
    int coat, lang, cursorToy, wheel, count, priorButtons, priorVol;
    string customCursorPath = "";
    double last, raise, lastVolume = -1;
    Point anchor;
    bool dragging;
    string demo = "";
    struct Input
    {
        public Point pointer;
        public int press, raw, scroll, volume, toy;
        public bool grab, busy, reset, toyReaction, dragging, precision, textPointer, menu, noPointer, leftHeld, obscured;
        public string demo;
        public double time, dt;
    }
    struct Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public string motionCue;
        public PointF? ball;
    }
    StudioWindow.State BuildStudioState(float monitorDpi)
    {
#if PAW_NATIVE_STUDIO
        if(!NativeWorker)NativeRefreshStatus(false);
#endif
        return new StudioWindow.State
        {
            Book = roster, Legacy = legacy, HasKey = hotkeyRegistered, Saved = saved,
            PauseKey=pauseKey, HasPause=pauseRegistered, StudioKey=studioShortcut, MiddleKey=middleShortcut,
            Reduce=reducedMotion, Limit=frameLimit, Fullscreen=hideFullscreen,
            FindSpace=findSpace, Distance=guide.Distance, PointerPolicy=guide.Policy, KeepClear=guide.KeepClear,
#if PAW_NATIVE_STUDIO
            SampleCount=NativeState.Count, SampleMs=NativeState.Micros/1000.0,
            Cooling=NativeState.Cooling, SampleFailed=NativeState.Failed,
#else
            SampleCount=probe.Gate.Count,
            SampleMs=probe.Gate.LastMs, Cooling=probe.Gate.Cooling(clock.Elapsed.TotalSeconds),
            SampleFailed=probe.Gate.Failed,
#endif
            ArtReady = artReady, PrivacyReady = privacyReady,
            Coat = coat,
            Size = selected,
            VolumeIndex = roster.Levels[roster.Active],
            Lang = lang,
            CursorToy = cursorToy,
            Yarn = yarn,
            HideFromCapture = hideFromCapture,
            PetTransparency = petTransparency, PetFadeDelay = petFadeDelay,
            LaserTrail = laserTrail,
            ToyReaction = toyReaction,
            CustomCursorPath = customCursorPath,
            Paused = paused,
#if PAW_CARD_LAB
            TalkOn=talk.Enabled, TalkReady=talk.Ready, TalkStatus=talkStatus, TalkSample=talkSample,
            TalkModel=talk.Model, TalkHost=talk.Ready?new Uri(talk.Url).Authority:"",
            TalkInterval=talk.Interval, TalkHold=talk.Hold,
#endif
            Dpi = monitorDpi
        };
    }
    void ApplyCaptureAffinity()
    {
        if (test || !IsHandleCreated) return;
        // WDA_EXCLUDEFROMCAPTURE (0x11) hides the overlay from screenshots/recordings on Win10 2004+ & Win11.
        // Never fall back to WDA_MONITOR (0x01) which would paint a black box in captures.
        bool excluded = Pocket.Native.CaptureExclusion(Handle,hideFromCapture);
        overlay.SetCapture(hideFromCapture);
        privacyReady=!hideFromCapture || (excluded && overlay.Excluded);
        laserOverlay.SetCaptureHide(hideFromCapture);
    }
    void ApplyCursorToy()
    {
#if PAW_NATIVE_STUDIO
        // The resident core owns the system cursor for its whole lifetime.
        return;
#else
        if (test) return;
        if (paused || fullscreen || legacy || studio.Visible || roster.Active!=Partner.Cat || cursorToy == CursorToys.Default)
        {
            CursorToys.Restore();
            laserOverlay.HideOverlay();
            return;
        }
        if (!CursorToys.Apply(cursorToy, customCursorPath, test))
        {
            cursorToy = CursorToys.Default;
            CursorToys.Restore();
            laserOverlay.HideOverlay();
        }
        else if (cursorToy != CursorToys.Laser || !laserTrail)
        {
            laserOverlay.HideOverlay();
        }
#endif
    }
    void PickCustomCursor()
    {
        if (test) return;
        bool wasTop = studio.TopMost;
        try
        {
            studio.TopMost = false;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = Locale.Get(lang).CursorDialogTitle;
                dlg.Filter = "Cursor / Image (*.cur;*.ico;*.png)|*.cur;*.ico;*.png|All Files (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (!String.IsNullOrEmpty(customCursorPath) && Directory.Exists(Path.GetDirectoryName(customCursorPath)))
                    dlg.InitialDirectory = Path.GetDirectoryName(customCursorPath);
                if (dlg.ShowDialog(studio) == DialogResult.OK)
                {
                    customCursorPath = dlg.FileName;
                    cursorToy = CursorToys.Custom;
                    ApplyCursorToy();
                    SaveOptions();
                    SyncStudio();
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.TopMost = wasTop;
        }
    }
    void SyncStudio()
    {
#if PAW_CARD_LAB
        if(cards!=null)cards.SetHostSound(paused,roster.Muted);
        if(studio.Lounge!=null)studio.Lounge.SetHostVolume(levels[roster.Levels[roster.Active]]);
#endif
        UpdateTrayHint();
        studio.SyncState(BuildStudioState(dpi));
    }
    void ToggleStudio()
    {
        if (test || shuttingDown || Disposing || IsDisposed || studio.IsDisposed || studio.Disposing) return;
#if PAW_CARD_LAB
        if(cards!=null){if(!cards.IsDisposed)cards.Activate();return;}
#endif
        if (studio.Visible)
        {
            ToggleExistingStudio(studio);
            return;
        }
        Point pt = Cursor.Position;
        IntPtr mon = MonitorFromPoint(pt, 2);
        uint dx, dy;
        float monDpi = GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96f : 1f;
        Rectangle work = Screen.FromPoint(pt).WorkingArea;
#if PAW_CARD_LAB
        PrepareHomePage();
#endif
        studio.OpenNear(pt, work, BuildStudioState(monDpi));
#if PAW_NATIVE_STUDIO
        if(legacy&&studio.Lounge!=null&&!studio.PendingAtLaunch)studio.HomeOption("settings");
#endif
    }
    internal static void ToggleExistingStudio(StudioWindow editor)
    {
        if(editor.Trying)editor.EndTry();
#if PAW_CARD_LAB
        else if(editor.PendingAtLaunch)editor.Activate();
#endif
        else editor.HidePanel();
    }
#if PAW_CARD_LAB
    // Run on the UI thread, after the current click/timer has finished.
    // An existing card room or pending Studio draft must stay intact.
    void ReopenCardLab()
    {
        if(test||shuttingDown||IsDisposed||studio.IsDisposed)return;
        RouteManualOpen(cards,studio.Visible?studio:null,ShowStudioHome);
    }
    internal static void RouteManualOpen(CardRoom active,StudioWindow editor,Action open)
    {
        if(active!=null){if(!active.IsDisposed)active.Activate();return;}
        if(editor!=null&&editor.PendingAtLaunch){editor.Activate();return;}
        open();
    }
#endif
    // Only mouse activity affects the optional fade. The GUI clock does not
    // advance on the desktop, and the desktop does not depend on wall time.
    void TrackPetFade(Input input)
    {
        if(petFadeDelay==0 || petTransparency==0)return;
        bool active=!input.noPointer && ((hasFadeSample && input.pointer!=fadePointer) ||
            input.scroll!=0 || input.press!=0 || input.raw!=0 || input.leftHeld || input.dragging);
        fadePointer=input.pointer;
        hasFadeSample=!input.noPointer;
        if(active)fadeUntil=input.time+petFadeDelay;
        bool fading=input.time<fadeUntil;
        if(reducedMotion)fadeAmount=fading?1:0;
        else fadeAmount=fading?Math.Min(1,fadeAmount+input.dt/.12):Math.Max(0,fadeAmount-input.dt/.28);
    }
    internal byte FadePet(byte alpha)
    {
        if(alpha==0 || petTransparency==0)return alpha;
        double factor=petFadeDelay==0?1:fadeAmount;
        return (byte)Math.Round(alpha*(1-petTransparency*factor/100));
    }
    void SaveOptions()
    {
#if PAW_NATIVE_STUDIO
        if(NativeWorker)return;
#endif
        if (test)
            return;
        try
        {
            saved = false;
            int settingsId=coat;
#if PAW_PACKS
            if(settingsId>=PawCatalog.BuiltInCount)settingsId=0;
#endif
            string line1 = String.Join(",", settingsId, selected, levels[roster.Levels[0]], yarn ? 1 : 0, lang, hideFromCapture ? 1 : 0, cursorToy, laserTrail ? 1 : 0, toyReaction ? 1 : 0, pauseKey, middleShortcut?1:0, reducedMotion?1:0, hideFullscreen?1:0, studioShortcut?1:0, 2, guide.Distance, findSpace?1:0, Cat.BodyOutline?1:0, guide.Policy, guide.KeepClear?1:0,
                frameLimit.Enabled?1:0, frameLimit.Hz, petTransparency, petFadeDelay);
            string body = String.IsNullOrEmpty(customCursorPath) ? line1 : line1 + Environment.NewLine + customCursorPath;
            Roster.AtomicWrite(config, body);
            Roster.AtomicWrite(PartnerFile, roster.Serialize());
            saved=true;
#if PAW_NATIVE_STUDIO
            NativeNotify("Settings");
#endif
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    void LoadOptions()
    {
        int volume = 35;
        lang = Locale.Detect();
        string source = ReadPreference(config);
        firstRun = !test && !File.Exists(source);
#if PAW_NATIVE_STUDIO
        // firstRun describes the destination, not the legacy source.
        if(firstRun)source=NativeOptionsSource(source);
#elif !PAW_CARD_LAB || PAW_RELEASE_CHANNEL
        if (!File.Exists(source))
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCursor");
            string previousMain = Path.Combine(dir, "settings.txt");
            string prev = Path.Combine(dir, "options-independent.txt");
            string legacy = Path.Combine(dir, "options.txt");
            if (File.Exists(previousMain)) source=previousMain;
            else if (File.Exists(prev))
                source = prev;
            else if (File.Exists(legacy))
                source = legacy;
        }
#endif
        if (!test && File.Exists(source))
        {
            try
            {
                string[] lines = File.ReadAllLines(source);
                if (lines.Length > 0)
                {
#if PAW_NATIVE_STUDIO
                    string[] fields=NativeOptionFields(lines[0],source,config);
#else
                    string[] fields=lines[0].Split(',');
#endif
                    int[] values=new int[fields.Length];
                    for(int field=0;field<fields.Length;field++)
                    {
                        // A malformed optional display option must not discard older preferences.
                        if(field<20)values[field]=int.Parse(fields[field]);
                        else if(!int.TryParse(fields[field],out values[field]))values[field]=int.MinValue;
                    }
                    if (values.Length >= 4 && values[0] >= 0 && values[0] < Cat.CoatCount && values[1] >= 0 && values[1] < 3 && Array.IndexOf(levels, values[2]) >= 0)
                    {
                        coat = values[0];
                        selected = values[1];
                        volume = values[2];
                        yarn = values[3] != 0;
                        if (Path.GetFileName(source) == "settings.txt" && values.Length >= 5 && values[4] >= 0 && values[4] < Locale.Count)
                            lang = values[4];
                        if (Path.GetFileName(source) == "settings.txt" && values.Length >= 6)
                            hideFromCapture = values[5] != 0;
                        if (Path.GetFileName(source) == "settings.txt" && values.Length >= 7 && values[6] >= 0 && values[6] < CursorToys.Count)
                            cursorToy = values[6];
                        if (Path.GetFileName(source) == "settings.txt" && values.Length >= 8)
                            laserTrail = values[7] != 0;
                        if (Path.GetFileName(source) == "settings.txt" && values.Length >= 9)
                            toyReaction = values[8] != 0;
                        if(source==ReadPreference(config) && values.Length>=14)
                        {
                            if(values[9]>=0 && values[9]<=2)pauseKey=values[9];
                            middleShortcut=values[10]!=0;
                            reducedMotion=values[11]!=0;
                            // Automatic fullscreen hiding is opt-in. Older preview builds
                            // enabled it without asking, including for maximized windows.
                            hideFullscreen=values.Length>=15 && values[12]!=0;
                            studioShortcut=values[13]!=0;
                            if(values.Length>=17 && values[14]==2)
                            {
                                if(values[15]>=0 && values[15]<=2)guide.Distance=values[15];
                                // Permission to inspect pixels belongs to this profile only.
                                findSpace=source==config && values[16]==1;
                                Cat.BodyOutline=Cat.ReadOutline(values);
                                if(values.Length>=19)
                                {
                                    int flags=Pocket.ClassicFollow.Sanitize(values[18]);
                                    if(values.Length==19 && (flags&6)==0)flags|=Pocket.ClassicFollow.HideOnText;
                                    guide.Policy=flags;
                                    if(values.Length>=20)guide.KeepClear=values[19]!=0;
                                    frameLimit=FrameLimit.Read(values);
                                    // A 21-field preview profile contained either the old 160 Hz
                                    // flag (0/1) or a standalone opacity setting from #20.
                                    int fade=values.Length>=23?values[22]:
                                        values.Length==21 && values[20]>1?values[20]:0;
                                    if(fade>=0 && fade<=90)petTransparency=fade;
                                    if(values.Length>=24 && ValidFadeDelay(values[23]))petFadeDelay=values[23];
                                }
                            }
                        }
                    }
                    if (Path.GetFileName(source) == "settings.txt" && lines.Length >= 2)
                    {
                        string p = lines[1].Trim();
#if PAW_NATIVE_STUDIO
                        if (NativeCursorExists(p,source!=config)) customCursorPath = p;
#else
                        if (File.Exists(p)) customCursorPath = p;
#endif
                        else if (cursorToy == CursorToys.Custom) cursorToy = CursorToys.Default;
                    }
                    else if (cursorToy == CursorToys.Custom)
                    {
                        cursorToy = CursorToys.Default;
                    }
                }
            }
            catch (Exception) {/* Invalid or unavailable settings use defaults. */}
        }
        LoadPartners(volume);
#if PAW_ANIMAL_LAB && !PAW_CARD_LAB
            if(!test && !File.Exists(PartnerFile))
            {
                roster.Select(Partner.New(Partner.Cat,0));
            SyncCoat();firstRun=true;
        }
#elif PAWCURSOR_PREVIEW && !PAW_CARD_LAB
        if(!test && !File.Exists(PartnerFile))
        {
            roster.Select(Partner.New(Partner.Cat,Cat.RedPanda));
            SyncCoat();
            firstRun=true;
        }
#endif
        UseSound(roster.Active);
        UpdateTrayHint();
    }
    DesktopCat(EventWaitHandle stop, EventWaitHandle reopen, bool testing)
    {
        test = testing;
#if PAW_NATIVE_STUDIO
        // Only the empty WinForms controls can be built concurrently with
        // verification. The model catalogue is published on this thread
        // before outfits, settings or any dependent data are loaded.
        NativePublishPackages();
#endif
#if PAW_ANIMALS
        if(!test)Outfits.Load(Path.GetDirectoryName(config));
#if PAW_CARD_LAB
        if(!test)CardCloset.Live=new CardCloset(Path.GetDirectoryName(config));
#endif
#endif
        quit = stop;
        openRequested = reopen;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-20000, -20000, 1, 1);
        AutoScaleMode = AutoScaleMode.None;
        Text = "PawCursor";
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(var images=typeof(DesktopCat).Assembly.GetManifestResourceStream("cat.ico"))
            if(images!=null)smallIcon=new Icon(images,SystemInformation.SmallIconSize);
        tray.Icon = smallIcon??icon;
        studio.Icon = icon;
        effects = new Effects(test);
        ConnectPartners();
        studio.CursorPicked += id =>
        {
            cursorToy = id;
            ApplyCursorToy();
            SaveOptions();
            SyncStudio();
        };
        studio.CustomCursorRequested += delegate
        {
            PickCustomCursor();
        };
        studio.LaserTrailToggled += delegate
        {
            laserTrail = !laserTrail;
            if (!laserTrail) laserOverlay.HideOverlay();
            SaveOptions();
            SyncStudio();
        };
        studio.ToyReactionToggled += delegate
        {
            toyReaction = !toyReaction;
            SaveOptions();
            SyncStudio();
        };
        studio.YarnToggled += delegate
        {
            yarn = !yarn;
            SaveOptions();
            SyncStudio();
        };
        studio.OutlineChanged += delegate
        {
            SaveOptions();
            SyncStudio();
        };
        studio.CaptureHideToggled += delegate
        {
            hideFromCapture = !hideFromCapture;
            ApplyCaptureAffinity();
            SaveOptions();
            SyncStudio();
        };
        studio.LangPicked += id =>
        {
            lang = id;
            SaveOptions();
            SyncStudio();
        };
        studio.PauseToggled += TogglePause;
        studio.QuitRequested += delegate
        {
            Close();
        };
        LoadOptions();
#if PAW_CARD_LAB
        ConnectTalk();
#endif
        int testHz;
        if(test && int.TryParse(Environment.GetEnvironmentVariable("PAWCURSOR_ACTIVE_FPS"), out testHz) &&
            testHz>=FrameLimit.Min && testHz<=FrameLimit.Max)
            frameLimit=new FrameLimit(testHz,true);
#if PAW_NATIVE_STUDIO
        timer.Interval=120;
        timer.Tick+=NativeTick;
        Shown+=NativeStart;
        if(!NativeWorker)ConnectPackages();
#else
        tray.Visible = !test;
        timer.Interval = 10;
        timer.Tick += ScheduleFrame;
        Shown += Start;
#if PAW_PACKS
        if(!test)ConnectPackages();
#endif
#endif
        FormClosed += delegate
        {
            shuttingDown = true;
#if PAW_CARD_LAB
            ParkTalk(true);
            EndCompanionPacks();
#endif
#if !PAW_NATIVE_STUDIO
            CursorToys.Restore();
#endif
            laserOverlay.HideOverlay();
            EndRenderer();
        };
    }
    void Start(object sender, EventArgs args)
    {
        try
        {
            if (!test)
            {
                WatchCommands();
                rawListening=ListenForPointer(true);
                CheckLegacy(true);
                if (!legacy) RegisterShortcut();
                UpdateTrayHint();
                ApplyCaptureAffinity();
                ApplyCursorToy();
            }
            timer.Start();
            started = true;
#if PAW_CARD_LAB
            StartCompanionPacks();
#endif
            if (!test && (firstRun || !File.Exists(config))) SaveOptions();
            if (!test && !studio.Visible && WindowsStartup.ShowStudio(loginStart,openOnLaunch,legacy,firstRun,startOnDesktop)) ToggleStudio();
#if PAW_CARD_LAB
            if(!test && !startOnDesktop)BeginInvoke((Action)ReopenCardLab);
#endif
        }
        catch (Exception ex) { Fail(ex); }
    }
    void Fail(Exception ex)
    {
        if (IsDisposed)
            return;
        timer.Stop();
        count = -1;
        if (test)
            ReportTestError(ex);
        else
            MessageBox.Show(ex.Message, "PawCursor");
        Close();
    }
    void Release()
    {
        if (bmpGraphics != null)
        {
            bmpGraphics.Dispose();
            bmpGraphics = null;
        }
        if (bitmap != null)
        {
            bitmap.Dispose();
            bitmap = null;
        }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, previous);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero;
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
#if !PAW_NATIVE_STUDIO
            CursorToys.Restore();
            if (pauseRegistered && IsHandleCreated)UnregisterHotKey(Handle,2);
            if (hotkeyRegistered && IsHandleCreated)
            {
                UnregisterHotKey(Handle, 1);
                hotkeyRegistered = false;
            }
#endif
            shuttingDown=true;
#if PAW_CARD_LAB
            ParkTalk(true);
            EndCompanionPacks();
#endif
#if PAW_PACKS
            StopPackages();
#endif
            StopCommands();
            probe.Stop();
            ReleasePacer();
            timer.Dispose();
            effects.Dispose();
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
            studio.Dispose();
            overlay.Dispose();
            laserOverlay.Dispose();
            if(smallIcon!=null)smallIcon.Dispose();
            icon.Dispose();
            Pocket.Art.Release();
            Pocket.Shelf.Release();
            Release();
        }
        base.Dispose(disposing);
    }
    void CreateSurface()
    {
        scale = DesktopRole.Duo ? (float)companions.Unit/dpi : DesktopRole.CatScale;
        if(!test && !DesktopRole.Duo && DesktopRole.Spot==Partner.Classic)
            scale=DesktopRole.ClassicScale;
        int n = Math.Min(960, (int)Math.Ceiling(216 * scale * dpi));
        if (n == side)
            return;
        Release();
        side = n;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var h = new Header { size = 40, width = n, height = -n, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref h, 0, out dibPixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
            throw new Win32Exception();
        previous = SelectObject(dc, dib);
        bitmap = new Bitmap(n, n, n * 4, PixelFormat.Format32bppPArgb, dibPixels);
        bmpGraphics = Graphics.FromImage(bitmap);
        bmpGraphics.SmoothingMode = SmoothingMode.AntiAlias;
        bmpGraphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        bmpGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }
    unsafe void ClearDib()
    {
        if (dibPixels == IntPtr.Zero || side <= 0) return;
        int total = side * side;
        long* p = (long*)dibPixels;
        int quads = total >> 1;
        while (quads >= 8)
        {
            p[0] = 0; p[1] = 0; p[2] = 0; p[3] = 0;
            p[4] = 0; p[5] = 0; p[6] = 0; p[7] = 0;
            p += 8; quads -= 8;
        }
        while (quads-- > 0) *p++ = 0;
        if ((total & 1) != 0) *(int*)p = 0;
    }


    static bool Down(int button)
    {
        return GetAsyncKeyState(button) < 0;
    }
    static int MouseButtonsDown()
    {
        return (Down(1)?1:0)|(Down(2)?2:0)|(Down(4)?4:0);
    }
    static int VolumeKey()
    {
        return Down(0xAF)?1:Down(0xAE)?-1:Down(0xAD)?-2:0;
    }
    Input Sample(CursorState cursor)
    {
        double now = clock.Elapsed.TotalSeconds;
        var input = new Input { pointer = cursor.pos, time = now, dt = Math.Max(.001, Math.Min(now - last, .06)), demo = demo, toy = cursorToy, toyReaction = toyReaction };
        demo = "";
        last = now;
        if (test)
        {
            input.time = 1 + count * .04;
            input.dt = .04;
            int tx = count <= 14 ? 200 + count * 8 : count < 30 ? 312 + (int)Math.Round((count - 14) * 21.125) : 650;
            input.pointer = new Point(tx, 410);
            if (count >= 262 && count < 292)
                input.pointer.X = 570 + (int)Math.Round(70 * Math.Sin((count - 262) * 1.05));
            input.press = count == 65 ? 1 : count == 84 ? 2 : count == 105 ? 3 : 0;
            input.scroll = count == 126 ? 120 : 0;
            if (count == 157)
                coat = 1;
            if (count == 330)
                input.demo = "spinFall";
            if (count == 37 || count == 345 || count == 467)
                input.volume = 1;
            input.grab = count >= 437 && count < 463;
            input.busy = count >= 482 && count < 502;
            if (count >= 512)
            {
                int index = count - 512;
                coat = (index / 24) % Cat.CoatCount;
                input.reset = index % 24 == 0;
                if (index % 24 == 2)
                    input.demo = "sit";
            }
            return input;
        }
        ReadActions(ref input,cursor,MouseButtonsDown(),VolumeKey());
        return input;
    }
    void ReadActions(ref Input input,CursorState cursor,int buttons,int vol)
    {
        double now=input.time;
        // Only a fresh raw press or an observed release can end a held
        // game button. With polling alone, don't replay an ambiguous hold.
        gameButtons&=buttons;
        if(rawListening)gameButtons&=~rawPress;
        buttons&=~gameButtons;
        if(gameVolume==vol)vol=0;
        else gameVolume=0;
        int edge = rawListening ? rawPress : (buttons & ~priorButtons);
        rawPress=0;
        if (now < ignoreThrough) { edge=wheel=0; buttons=0; }
        priorButtons = buttons;
        if (middleShortcut && (edge & 4) != 0 && Down(0x12)) // Alt + Middle-Click opens Studio
        {
            ToggleStudio();
            wheel = 0;
            return;
        }
        if ((edge & 1) != 0)
            anchor = cursor.pos;
        if ((buttons & 1) == 0)
            dragging = false;
        else if (Math.Abs(cursor.pos.X - anchor.X) + Math.Abs(cursor.pos.Y - anchor.Y) > 9 * dpi)
            dragging = true;
        bool overStudio = studio.Visible && studio.Bounds.Contains(cursor.pos);
        if (!overStudio)
        {
            input.raw=edge;
            input.leftHeld=(buttons&1)!=0;
            input.press = edge >= 3 ? 3 : edge;
            input.grab = dragging && yarn;
            input.scroll = wheel;
        }
        wheel = 0;
        input.dragging=dragging;
        input.precision=IsPrecise(cursor.cursor,dragging);
        input.textPointer=cursor.cursor==Cursors.IBeam.Handle;
        input.menu=systemMenu;
        input.busy = cursor.cursor == Cursors.WaitCursor.Handle || cursor.cursor == Cursors.AppStarting.Handle;
        if (vol != 0 && (priorVol != vol || now - lastVolume > .28))
        {
            input.volume = vol;
            lastVolume = now;
        }
        priorVol = vol;
    }
    // Event-driven single-instance commands. Keep coalescing on the UI
    // thread even when the companion is paused, sleeping or Studio is open.
    // An active frame never has to poll three kernel handles.
    sealed class CommandWake : IDisposable
    {
        readonly DesktopCat owner;
        readonly RegisteredWaitHandle registration;
        int pending;
        internal CommandWake(DesktopCat owner,EventWaitHandle signal)
        {
            this.owner=owner;
            registration=ThreadPool.RegisterWaitForSingleObject(signal,Receive,null,Timeout.Infinite,false);
        }
        void Receive(object unused,bool timeout)
        {
            if(Interlocked.Exchange(ref pending,1)!=0)return;
            try{owner.BeginInvoke((Action)owner.DispatchCommands);}
            catch(InvalidOperationException){} // HWND retired; next Tick drains pending commands.
        }
        internal bool Take(){return Volatile.Read(ref pending)!=0 && Interlocked.Exchange(ref pending,0)!=0;}
        public void Dispose(){registration.Unregister(null);}
    }
    CommandWake quitWake,desktopWake,openWake;
    void WatchCommands()
    {
        if(quit!=null)quitWake=new CommandWake(this,quit);
        if(desktopRequested!=null)desktopWake=new CommandWake(this,desktopRequested);
        if(openRequested!=null)openWake=new CommandWake(this,openRequested);
    }
    void StopCommands()
    {
        if(quitWake!=null){quitWake.Dispose();quitWake=null;}
        if(desktopWake!=null){desktopWake.Dispose();desktopWake=null;}
        if(openWake!=null){openWake.Dispose();openWake=null;}
    }
    void DispatchCommands()
    {
        if(!shuttingDown && !IsDisposed && !drawing)CheckCommands();
    }
    bool CheckCommands()
    {
        if(quitWake!=null?quitWake.Take():quit!=null && quit.WaitOne(0)){Close();return false;}
        if(test||!started)return true;
        if((desktopWake!=null?desktopWake.Take():desktopRequested!=null && desktopRequested.WaitOne(0)) && studio.Visible && !legacy)
        {
#if PAW_CARD_LAB
            if(cards==null&&!studio.PendingAtLaunch)
#endif
            studio.HidePanel();
        }
        if(openWake!=null?openWake.Take():openRequested!=null && openRequested.WaitOne(0))
        {
#if PAW_CARD_LAB
            BeginInvoke((Action)ReopenCardLab);
#else
            if(studio.Visible)studio.Activate();else ToggleStudio();
#endif
        }
        return true;
    }
    void Tick(bool paint)
    {
        if(!CheckCommands())return;
        if (!started)
        {
            if (clock.Elapsed.TotalSeconds > 25)
                Fail(new TimeoutException(Locale.Get(lang).Timeout));
            return;
        }
        if (!test)
        {
            if(SessionAtRest)
            {
                if(!asleep){
                    asleep=true;
                    rawPress=wheel=priorVol=0;
                    Withdraw(false);
                }
                return;
            }
            if(asleep)
            {
                asleep=false;
                last=clock.Elapsed.TotalSeconds;
                priorButtons=MouseButtonsDown();
                dragging=false;
                checkScreenAt=inspectAt=0;
            }
            if (clock.Elapsed.TotalSeconds>=legacyPoll) CheckLegacy(false);
#if PAW_CARD_LAB
            TickPacks();
#endif
            if (legacy || paused || PanelOpen || menuOpen || shuttingDown)
            {
#if PAW_CARD_LAB
                if(talk.Enabled)ParkTalk(false);
#endif
                return;
            }
            if (SuspendForFullscreen())return;
            if(rawParked)ParkPointer(false);
        }
        if (drawing) return;
        drawing = true;
        try
        {
            var cursor = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
            bool known = GetCursorInfo(ref cursor);
            bool visible = known && CursorShowing(cursor);
            Partner role=DesktopRole;
            if(!test && (gameHidden || !visible) && !studio.Visible &&
                SuspendForPointer(known,cursor,role,fullscreenAt))
            {
                gameButtons=MouseButtonsDown();gameVolume=VolumeKey();
                return;
            }
            // Windows often hides the pointer while typing. Keep animating
            // at the previous location instead of withdrawing both windows.
            if (visible) { lastPointer=cursor.pos; havePointer=true; }
            else cursor.pos=havePointer?lastPointer:Cursor.Position;
            var input = Sample(cursor);
            if(!test && role.Spot==Partner.Classic)
            {
                input.obscured=visible && ReservedSurface(cursor.pos,input.time);
                input.precision|=visible && !OrdinaryCursor(cursor.cursor);
            }
            input.noPointer=!visible;
            if(!visible && !test)
            {
                input.press=input.raw=input.scroll=input.volume=0;
                input.leftHeld=input.dragging=input.grab=input.busy=input.precision=false;
            }
            if (PanelOpen) return;
            TrackPetFade(input);
            if (role.Kind!=Partner.Cat)
            {
                RenderCompanions(input,visible,paint);
                if(paint)count++;
                return;
            }
            input.reset |= RefreshWorkArea(role,input);
            ObserveBackground(input,role,input.reset);
            area=pocketArea;
            if(input.reset)CreateSurface();
            Pose pose = Render(input,paint);
            if (IsDisposed || paused || !ready)
                return;
            if(test || (guide.Audible && !studio.Visible))
#if PAW_CARD_LAB
                effects.CardStep(test?coat:role.Id,test?new PetLook():CardCloset.Display(role.Id,(Outfits.Fitting??Outfits.Saved)[role.Id]),
                    pose.state,input.time,pose.hit,pose.voice,pose.motionCue,kitten.ShoreQuiet);
#elif PAW_ANIMALS
                effects.PartnerStep(test?coat:role.Id,pose.state,input.time,pose.hit,pose.voice,pose.motionCue);
#else
                effects.Step(pose.state, input.time, Cat.UsesChirp(test?coat:role.Id), pose.hit, pose.voice, pose.motionCue);
#endif
            else effects.Stop();
            bool laserActive = !test && !studio.Visible && !input.noPointer && guide.Alpha==255 && !reducedMotion && cursorToy == CursorToys.Laser && laserTrail;
            if (!test && (paint || !laserActive))
                laserOverlay.Step(input.pointer, input.time, dpi, laserActive, hideFromCapture);
            bool calm = (pose.state == "idle" || pose.state == "sit") && input.press == 0 && input.scroll == 0 && !input.grab;
            timer.Interval = test ? 1 : laserActive ? 10 : pose.state == "sleep" ? 48 : calm ? 22 : 10;
            if(!test && role.Spot==Partner.Classic)
                timer.Interval=guide.Alpha==0?36:guide.Alpha<255?12:calm?18:timer.Interval;
            if (SkipPetPresentation(input,paint))
            {
                // Monitor discovery and companion updates also use this cadence.
                if(paint)count++;
                return;
            }
            if (!test && input.time > raise && !studio.Visible && pose.state != "roll")
            {
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                raise = input.time + 3.0;
            }
            var size = new Size(side, side);
            var src = Point.Empty;
            var blend = new Blend { opacity = test?(byte)0:FadePet(guide.Alpha), alpha = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref pose.origin, ref size, dc, ref src, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!Visible)
                Show();
#if PAW_CARD_LAB
            TickTalk(input,blend.opacity);
#endif
            if (test)
                VerifyFrame(pose);
            if (++count == TestFrames && test)
            {
                foreach (string key in actions)
                if (!seen.Contains(key))
                    throw new InvalidDataException("Missing action " + key);
                if (!seen.Contains("yarn"))
                    throw new InvalidDataException("No yarn");
                if (!seen.Contains("queued"))
                    throw new InvalidDataException("Lost a volume event during a fall");
                foreach (string name in Effects.Names)
                if (!effects.Tested.Contains(name))
                    throw new InvalidDataException("Missing cue " + name);
                foreach (int level in levels)
                    effects.SetVolume(level);
                MotionChecks.Verify();
                FusionChecks.Verify();
                Locale.VerifyAll(Cat.CoatCount, 12);
                for (int toyId = 0; toyId < CursorToys.Custom; toyId++)
                {
                    int hx, hy;
                    using (var cb = CursorToys.RenderCursorBitmap(toyId, 48, out hx, out hy))
                    {
                        int alphaCount = 0;
                        for (int px = 0; px < cb.Width; px += 2)
                            for (int py = 0; py < cb.Height; py += 2)
                                if (cb.GetPixel(px, py).A > 120) alphaCount++;
                        if (alphaCount < 16 || hx < 0 || hx >= cb.Width || hy < 0 || hy >= cb.Height)
                            throw new InvalidDataException("Cursor toy bitmap invalid: " + toyId);
                    }
                }
                float[] testDpis = { 1f, 1.25f, 1.5f, 1.75f, 2f };
                for (int id = 0; id < Locale.Count; id++)
                {
                    using (var snap = studio.Snapshot(new StudioWindow.State { Coat = id % Cat.CoatCount, Size = 1, VolumeIndex = 2, Lang = id, CursorToy = (id + 1) % CursorToys.Custom, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, Dpi = testDpis[id] }, id % 4, id % 2 == 1))
                    {
                        if (snap.Width < 700 || snap.GetPixel(snap.Width / 2, snap.Height / 2).A < 200)
                            throw new InvalidDataException("StudioWindow render failed for locale " + id);
                    }
                }
                Close();
            }
        }
        catch (Exception ex) { Fail(ex); }
        finally {
#if PAW_CARD_LAB
            if(giving!=null)timer.Interval=16;
#endif
            drawing = false;
        }
    }
    void VerifyFrame(Pose pose)
    {
        int expected = count == 69 ? 1 : count == 88 ? 2 : count == 110 ? 3 : 0;
        if (count >= 65 && count < 126 && pose.hit != expected)
            throw new InvalidDataException("Unexpected paw contact at frame " + count + ", got " + pose.hit);
        if (seen.Add(pose.state))
            Console.WriteLine(count + " " + pose.state);
        if (pose.ball.HasValue)
            seen.Add("yarn");
        if (count > 345 && count < 437 && pose.voice)
            seen.Add("queued");
        if (count >= 512 && (count - 512) % 24 == 22)
        {
            int painted = 0;
            for (int x = 0; x < side; x += 3)
            for (int y = 0; y < side; y += 3)
            if (bitmap.GetPixel(x, y).A > 200)
                painted++;
            if (painted < 90)
                throw new InvalidDataException("Empty coat " + coat);
        }
        string dir = Environment.GetEnvironmentVariable("PAWCURSOR_TEST_FRAMES");
        if (!String.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            bitmap.Save(Path.Combine(dir, count.ToString("D3") + ".png"), ImageFormat.Png);
        }
    }
    // Exit is also our single-instance marker. Only publish it once both
    // receivers are held, or a short-lived second launch can lose its signal.
    sealed class LaunchSignals : IDisposable
    {
        readonly string channel;
        bool owner;
        internal readonly EventWaitHandle Open,Desktop;
        internal EventWaitHandle Quit {get;private set;}
        internal LaunchSignals(string channel)
        {
            this.channel=channel;
            Open=new EventWaitHandle(false,EventResetMode.AutoReset,channel==null?null:channel+"Open");
            try {Desktop=new EventWaitHandle(false,EventResetMode.AutoReset,channel==null?null:channel+"Desktop");}
            catch {Open.Dispose();throw;}
        }
        internal bool Claim()
        {
            // A manual launch may follow --exit before the old tray's
            // next tick. Let it finish releasing the instance marker.
            EventWaitHandle closing;
            if(channel!=null && EventWaitHandle.TryOpenExisting(channel+"Closing",out closing))
                using(closing)closing.WaitOne(1800);
            bool created;
            Quit=new EventWaitHandle(false,EventResetMode.AutoReset,channel==null?null:channel+"Exit",out created);
            owner=created;
            return created;
        }
        internal void NotifyExisting(bool login,bool exiting,bool desktopOnly)
        {
            // A delayed Windows login must leave an existing studio alone.
            if(login)return;
            if(!exiting){
                if(desktopOnly)Desktop.Set();
                else Open.Set();
                return;
            }
            if(channel==null){Quit.Set();return;}
            // Only a caller requesting shutdown creates the temporary
            // acknowledgement. Bound the wait for unresponsive older builds.
            using(var closed=new EventWaitHandle(false,EventResetMode.ManualReset,channel+"Closing"))
            {
                Quit.Set();
                Quit.Dispose();Quit=null;
                closed.WaitOne(1800);
            }
        }
        public void Dispose()
        {
            if(Quit!=null)Quit.Dispose();
            Desktop.Dispose();
            Open.Dispose();
            EventWaitHandle closed;
            if(owner && channel!=null && EventWaitHandle.TryOpenExisting(channel+"Closing",out closed))
                using(closed)closed.Set();
            owner=false;
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
#if PAW_NATIVE_STUDIO
        return NativeMain(args);
#else
        bool test = args.Length == 1 && args[0] == "--test";
        bool login;
        if(!WindowsStartup.Parse(args,Profile,out login))return 0;
        try
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
            bool exiting=Array.IndexOf(args,"--exit")>=0;
            bool desktopOnly=WindowsStartup.DesktopMode(login,args);
            using (var signals=new LaunchSignals(test?null:Channel))
            {
                bool created=signals.Claim();
                if (exiting || !created)
                {
                    if(!created)signals.NotifyExisting(login,exiting,desktopOnly);
                    return 0;
                }
                Application.EnableVisualStyles();
#if PAW_SPLIT
                if(test)MediaStore.VerifyAll();
#endif
#if PAW_PACKS
                if(!test)InitializePackages();
#endif
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                using (var app = new DesktopCat(signals.Quit,signals.Open,test))
                {
                    app.desktopRequested=signals.Desktop;
                    app.loginStart=login;
                    app.openOnLaunch=Array.IndexOf(args,"--studio")>=0;
                    app.startOnDesktop=desktopOnly;
#if PAWCURSOR_PREVIEW || PAW_ANIMAL_LAB || PAW_CARD_LAB
                    if(!test && !app.startOnDesktop)app.openOnLaunch=true;
#endif
                    Application.Run(app);
                    if (test && app.count != TestFrames)
                        return 2;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (test)
                ReportTestError(ex);
            else
                MessageBox.Show(ex.Message, "PawCursor");
            return 1;
        }
        finally
        {
            CursorToys.Restore();
        }
#endif
    }
}
