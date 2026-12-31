#if PAW_NATIVE_STUDIO
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// The resident executable owns the tray icon, global shortcuts, system
// cursor, desktop rendering and instance lock. This executable only owns
// an editor session, a transient action or an explicitly requested service.
partial class DesktopCat
{
    internal static string NativeProfile {get;private set;}
    internal static string NativeAction {get;private set;}
    internal static int NativeParentId {get;private set;}
    internal static bool NativeOffline {get;private set;}
    static bool NativeWorker,NativePaused;
    static int nativeSpeaker=-1,nativeFailures=-1;
    static Point? nativeMenuPoint;
    static string NativePrefix {get{return @"Local\PawCursor.Studio."+NativeParentId.ToString(CultureInfo.InvariantCulture)+".";}}
    static ParentWatch nativeParent;
    static Task<PawCatalog.Snapshot> nativePackages;
    RegisteredWaitHandle nativeExitWait;
    static bool nativeJit;
    int nativeResult=-1;
    bool nativeDrop,nativeBusy,nativeReady,nativePicking,nativeCancelPick;
    int nativeModalDepth;
    long nativeDismiss,nativeDropLimit;
    EventWaitHandle nativeToggle,nativeMenu,nativePause,nativeExit,nativeVisible;

    static string FullDirectory(string path){
        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    }
    static bool NativeArguments(string[] args){
        if(args.Length<6||args[0]!="--native-ui"||args[1].Length==0)return false;
        NativeAction=args[1];
        switch(NativeAction){
            case "studio":case "menu":case "album":case "gift":
            case "drop":case "rotate":case "previous":case "mute":
            case "updates":case "pack-updates":case "sync":break;
#if PAW_NATIVE_STUDIO_CHECKS
            case "service-checks":
#endif
            case "ai-status":case "local-ai":case "auto-update":NativeWorker=true;break;
            default:return false;
        }
        for(int i=2;i<args.Length;i++){
            string option=args[i];
            if(option=="--paused"&&!NativePaused)NativePaused=true;
            else if(option=="--offline"&&!NativeOffline)NativeOffline=true;
            else if(option=="--speaker"&&NativeAction=="local-ai"&&nativeSpeaker<0&&i+1<args.Length){
                if(!Int32.TryParse(args[++i],NumberStyles.None,CultureInfo.InvariantCulture,out nativeSpeaker)||nativeSpeaker>1)return false;
            }
            else if(option=="--failures"&&NativeAction=="local-ai"&&nativeFailures<0&&i+1<args.Length){
                if(!Int32.TryParse(args[++i],NumberStyles.None,CultureInfo.InvariantCulture,out nativeFailures)||nativeFailures>2)return false;
            }
            else if(option=="--at"&&!nativeMenuPoint.HasValue&&NativeAction=="menu"&&i+2<args.Length){
                int x,y;
                if(!Int32.TryParse(args[++i],NumberStyles.Integer,CultureInfo.InvariantCulture,out x)||
                   !Int32.TryParse(args[++i],NumberStyles.Integer,CultureInfo.InvariantCulture,out y))return false;
                nativeMenuPoint=new Point(x,y);
            }
            else if(option=="--parent"&&NativeParentId==0&&i+1<args.Length){
                int pid;
                if(!Int32.TryParse(args[++i],NumberStyles.None,CultureInfo.InvariantCulture,out pid)||pid<=0)return false;
                NativeParentId=pid;
            }else if(option=="--profile"&&NativeProfile==null&&i+1<args.Length){
                var path=args[++i];
                if(path.Length<4||path[1]!=':'||(path[2]!='\\'&&path[2]!='/')||path.IndexOf(':',2)>=0)return false;
                NativeProfile=FullDirectory(path);
            }else return false;
        }
        if(NativeParentId==0||String.IsNullOrEmpty(NativeProfile)||NativeProfile.Length<4)return false;
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var deployed=FullDirectory(Path.Combine(local,Profile));
        if(!NativeOffline)return String.Equals(NativeProfile,deployed,StringComparison.OrdinalIgnoreCase);
        // In offline runs, reject deployed and old profiles even if the path
        // was supplied via a local junction. No fallback to a user's data.
        for(DirectoryInfo d=new DirectoryInfo(NativeProfile);d!=null;d=d.Parent){
            if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            if(d.Parent!=null&&String.Equals(d.Parent.FullName,local,StringComparison.OrdinalIgnoreCase)&&
               (d.Name.StartsWith("PawCursorFusion",StringComparison.OrdinalIgnoreCase)||
                String.Equals(d.Name,"PawCursor",StringComparison.OrdinalIgnoreCase)||
                String.Equals(d.Name,"PawCursor-CardLab",StringComparison.OrdinalIgnoreCase)||
                String.Equals(d.Name,"PawCursor-AnimalLab",StringComparison.OrdinalIgnoreCase)||
                String.Equals(d.Name,"PawCursor-GrovePreview",StringComparison.OrdinalIgnoreCase)))return false;
        }
        return true;
    }
    // Process.SessionId on .NET Framework takes an entire machine process
    // snapshot. Hold just the parent's waitable handle, including over PID reuse.
    sealed class ParentWatch : WaitHandle {
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern Microsoft.Win32.SafeHandles.SafeWaitHandle OpenProcess(uint rights,bool inherit,int pid);
        [DllImport("kernel32.dll")]static extern int GetCurrentProcessId();
        [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(int pid,out int session);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(Microsoft.Win32.SafeHandles.SafeWaitHandle handle,int flags,StringBuilder path,ref int size);
        internal ParentWatch(){SafeWaitHandle=OpenProcess(0x100000|0x1000,false,NativeParentId);}
        internal bool HasExited {get{return WaitOne(0);}}
        internal bool Matches(){
            int own=GetCurrentProcessId(),here,there;
            if(SafeWaitHandle.IsInvalid||own==NativeParentId||!ProcessIdToSessionId(NativeParentId,out there)||
                !ProcessIdToSessionId(own,out here)||there!=here||HasExited)return false;
            if(NativeOffline)return true;
            var installed=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PawCursor.exe");
            int capacity=32768;
            var path=new StringBuilder(capacity);
            return QueryFullProcessImageName(SafeWaitHandle,0,path,ref capacity)&&
                String.Equals(path.ToString(),installed,StringComparison.OrdinalIgnoreCase);
        }
    }
    static int NativeMain(string[] args){
        try{
            if(!NativeArguments(args))return 64;
#if PAW_NATIVE_STUDIO_CHECKS
            if(!NativeOffline||(NativeWorker&&NativeAction!="service-checks")||
                (Directory.Exists(NativeProfile)&&!NativeMenuFixture()))return 64;
            if(NativeAction=="menu"&&Path.GetFileName(NativeProfile)=="import modal")NativeAction="pick-pack";
#endif
            using(nativeParent=new ParentWatch()){
                if(!nativeParent.Matches())return 65;
                bool owner;
                using(var instance=new Mutex(true,NativePrefix+(NativeWorker?NativeAction:"UI"),out owner)){
                    if(!owner)return 66;
                    try{
                        if(NativeWorker){
                            int status=NativeServiceStart();
                            if(status>=0)return status;
                        }
                        if(!NativeWorker){
                            NativePublishPause(NativePaused);
                            Directory.CreateDirectory(NativeProfile);
                        }
                        bool opening=NativeOpening();
                        if(opening){
                            if(NativeExitRequested())return NativePaused?10:0;
                            NativeBeginOpening();
                        }
                        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}
                        catch(EntryPointNotFoundException){SetProcessDPIAware();}
                        Application.EnableVisualStyles();
                        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                        if(NativeAction=="menu"
#if PAW_NATIVE_STUDIO_CHECKS
                            &&!File.Exists(Path.Combine(NativeProfile,"compare-full"))
#endif
                        ){
                            int code=NativeQuickMenu.Open();
                            if(code>=0)return code;
                        }
                        if(!opening&&NativeOpening()){
                            opening=true;
                            NativeBeginOpening();
                        }
                        var backdrop=opening?NativePrepareBackground():null;
#if PAW_NATIVE_STUDIO_CHECKS
                        NativeStamp("constructor");
#endif
                        using(var app=new DesktopCat(null,null,false)){
#if PAW_NATIVE_STUDIO_CHECKS
                            NativeStamp("dispatch");
#endif
                            app.paused=NativePaused;
                            if(backdrop!=null){
                                var artwork=backdrop.Result;
                                if(artwork!=null&&!app.studio.KeepWarmArtwork(artwork))artwork.Dispose();
                            }
                            try{
                                app.NativeListen();
                                Application.Run(app);
                            }finally{
                                app.NativeShutdown();
                            }
                            return app.NativeCode();
                        }
                    }finally{
                        NativeEndJit();
                        if(nativeState!=null)nativeState.Dispose();
                        instance.ReleaseMutex();
                    }
                }
            }
        }catch(Exception ex){
            // Command arguments, saved endpoint strings and credentials must
            // never be reflected in a diagnostic.
#if PAW_NATIVE_STUDIO_CHECKS
            Console.Error.WriteLine(ex);
#else
            Console.Error.WriteLine("PawStudio: "+ex.GetType().Name);
#endif
            return 67;
        }
    }
    int NativeCode(){return nativeResult>=0?nativeResult:paused?10:0;}
    static bool NativeBenchmarkBaseline(){
#if PAW_NATIVE_STUDIO_CHECKS
        return NativeAction=="studio"&&NativeMenuFixture()&&File.Exists(Path.Combine(NativeProfile,"compare-full"));
#else
        return false;
#endif
    }
    static bool NativeOpening(){
        return (NativeAction=="studio"||NativeAction=="album")&&Environment.ProcessorCount>1&&!NativeBenchmarkBaseline();
    }
    static void NativeBeginOpening(){
        NativePrepareJit();
        nativePackages=Task.Run((Func<PawCatalog.Snapshot>)NativeReadPackages);
        // CLR profile replay takes a single worker and is not available on a
        // fresh install. Spend at most two more cores on first-frame code.
        // The tray, background tasks and low-core machines skip this entirely.
        if(Environment.ProcessorCount>=6){
            Task.Run((Action)NativePrepareControls);
            Task.Run((Action)NativePreparePaint);
        }
    }
    static void NativePublishPackages(){
        var task=nativePackages;
        nativePackages=null;
        var snapshot=task==null?NativeReadPackages():task.GetAwaiter().GetResult();
        if(snapshot!=null)PawCatalog.Publish(snapshot);
#if PAW_NATIVE_STUDIO_CHECKS
        NativeStamp("catalog");
#endif
    }
    // Only ask the CLR to compile methods of this executable. Do not invoke
    // them, allocate controls, inspect user data, or start a render off-STA.
    // Names are optional hints. Normal JIT handles renamed or missing methods.
    static void NativePrepare(Type type,string methods){
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|
            BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
        try{
            foreach(var ctor in type.GetConstructors(flags))
                if(!ctor.IsStatic)RuntimeHelpers.PrepareMethod(ctor.MethodHandle);
            if(methods==null)return;
            foreach(string name in methods.Split(' '))
                foreach(MethodInfo method in type.GetMember(name,MemberTypes.Method,flags))
                    if(!method.ContainsGenericParameters)RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }catch(Exception){/* Optional startup hint. */}
    }
    static void NativePrepareControls(){
        NativePrepare(typeof(DesktopCat),"NativeDispatch NativeListen LoadOptions LoadPartners ConnectPartners ConnectTalk "+
            "ConnectPackages ConnectUpdates StartWatching ToggleStudio BuildStudioState PrepareHomePage CreateAlbum "+
            "StartCompanionPacks TickPacks StudioRecipes");
        NativePrepare(typeof(StudioWindow),"InstallHome OpenNear BeginDraft SelectFamily ResetStage");
        NativePrepare(typeof(CompanionPacks),"Pulse");
        NativePrepare(typeof(CardBook.Recipes),null);
        NativePrepare(typeof(CardSeries),"Catalog Extras Add Reward");
        NativePrepare(typeof(CardBook),"Read SuggestTheme");
        NativePrepare(typeof(StudioIndex),null);
        NativePrepare(typeof(StudioSession),null);
    }
    static void NativePreparePaint(){
        NativePrepare(typeof(CardRoom),"PaintHome JoinHome Unpark Scene PetOnStage PlinthShadow StageScale "+
            "Afternoon DockHome HeaderHome ClockRepaint Reindex LoadTarget OnPaint");
        NativePrepare(typeof(Cat),"SolveFrame Solve Palette BuildNative Build Clear PaintFrame Paint Shadow "+
            "Accents ShadeSurface ShadeNative PaintRows Span Oval Round Ball");
        NativePrepare(typeof(Moves),"Sit");
    }
    static bool NativeExitRequested(){
        if(nativeParent.HasExited)return true;
        EventWaitHandle exit;
        if(!EventWaitHandle.TryOpenExisting(NativePrefix+"Exit",out exit))return false;
        using(exit)return exit.WaitOne(0);
    }
    static void NativePrepareJit(){
        // Framework multicore JIT records module/method IDs, never arguments,
        // object contents, credentials or an application event log.
        try{
            string root=Path.Combine(NativeProfile,"cache");
            Directory.CreateDirectory(root);
            if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return;
            string file=Path.Combine(root,"studio.jit");
            if(File.Exists(file)&&((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||
                new FileInfo(file).Length>1024*1024))return;
            System.Runtime.ProfileOptimization.SetProfileRoot(root);
            System.Runtime.ProfileOptimization.StartProfile("studio.jit");
            nativeJit=true;
        }catch(Exception){} // A missing, read-only or invalid cache is optional.
    }
    internal static void NativeEndJit(){
        if(!nativeJit)return;
        nativeJit=false;
        // Stop recording at the first complete frame, before normal use.
        try{System.Runtime.ProfileOptimization.StartProfile(null);}catch(Exception){}
    }
    static Task<CardRoom.RoomArt> NativePrepareBackground(){
        try{
            Point cursor=Cursor.Position;
            var area=Screen.FromPoint(cursor).WorkingArea;
            uint x,y;
            float dpi=GetDpiForMonitor(MonitorFromPoint(cursor,2),0,out x,out y)==0?x/96f:1f;
            float scale=Math.Min(Math.Max(1f,dpi),Math.Min((area.Width-32)/1080f,(area.Height-32)/720f));
            Size target=new Size((int)Math.Round(1080*scale),(int)Math.Round(720*scale));
            return Task.Run(delegate{
                try{return new CardRoom.RoomArt(target);}
                catch(Exception){return null;} // Use the original paint path.
            });
        }catch(Exception){return null;}
    }
    static EventWaitHandle NativeEvent(string label,bool manual=false){
        return new EventWaitHandle(false,manual?EventResetMode.ManualReset:EventResetMode.AutoReset,NativePrefix+label);
    }
    // Pause is a one-shot request. Paused is the resulting live state, so
    // the host can resume date synchronization without waiting for UI exit.
    static void NativePublishPause(bool value){
        EventWaitHandle signal;
        try{
            if(EventWaitHandle.TryOpenExisting(NativePrefix+"Paused",out signal))
                using(signal){if(value)signal.Set();else signal.Reset();}
        }catch(UnauthorizedAccessException){}
    }
    void NativePendingPause(){
        if(!legacy&&nativePause!=null&&nativePause.WaitOne(0)){
            paused=!paused;
            NativePublishPause(paused);
        }
    }
    void NativeListen(){
        if(NativeWorker)return;
        nativeToggle=NativeEvent("Toggle");nativeMenu=NativeEvent("Menu");
        nativePause=NativeEvent("Pause");nativeExit=NativeEvent("Exit");
        nativeVisible=NativeEvent("Visible",true);nativeVisible.Reset();
        studio.VisibleChanged+=NativeVisibility;
        Application.EnterThreadModal+=NativeModalBegin;
        Application.LeaveThreadModal+=NativeModalEnd;
        trayMenu.Closed+=delegate{nativeDismiss=clock.ElapsedMilliseconds+160;};
        // Only the explicit Quit actions call Close directly. Session
        // completion and the parent's Exit signal set a result first.
        FormClosing+=delegate{if(nativeResult<0)nativeResult=20;};
    }
    void NativeModalBegin(object sender,EventArgs e){nativeModalDepth++;}
    void NativeModalEnd(object sender,EventArgs e){nativeModalDepth=Math.Max(0,nativeModalDepth-1);}
    void NativeVisibility(object sender,EventArgs e){
        if(studio.Visible){
#if PAW_NATIVE_STUDIO_CHECKS
            NativeStamp("visible");
#endif
            nativeVisible.Set();
            nativeDrop=false;
            HideDrop();
        }else{
            nativeVisible.Reset();
            // Let the current edit/close handler finish first, then end an
            // empty editor promptly instead of waiting for the next heartbeat.
            if(nativeReady&&!shuttingDown&&IsHandleCreated)
                BeginInvoke((Action)delegate{NativeTick(this,EventArgs.Empty);});
        }
    }
    void NativeShutdown(){
        timer.Stop();
        if(NativeWorker)NativeStopTalking();
        else {
            if(nativeExitWait!=null)nativeExitWait.Unregister(null);
            studio.VisibleChanged-=NativeVisibility;
            Application.EnterThreadModal-=NativeModalBegin;
            Application.LeaveThreadModal-=NativeModalEnd;
            if(nativeVisible!=null)nativeVisible.Reset();
            foreach(var handle in new[]{nativeVisible,nativeToggle,nativeMenu,nativePause,nativeExit})
                if(handle!=null)handle.Dispose();
        }
        EndCompanionPacks();
    }
    void NativeFinish(){
        if(shuttingDown||IsDisposed)return;
        if(nativePicking){nativeCancelPick=true;return;}
        if(nativeResult<0&&!NativeWorker)NativePendingPause();
        nativeResult=NativeCode();
        Close();
    }
    void NativeStart(object sender,EventArgs args){
        // Shown also connects the package watcher. Complete those handlers
        // before the first command can open settings or an update window.
        Hide();
        BeginInvoke((Action)NativeDispatch);
    }
    void NativeDispatch(){
        if(nativeParent.HasExited||!NativeWorker&&nativeExit.WaitOne(0)){NativeFinish();return;}
#if PAW_NATIVE_STUDIO_CHECKS
        NativeCheckStart();
#endif
        if(NativeWorker){
#if PAW_NATIVE_STUDIO_CHECKS
            NativeServiceChecks();
            NativeFinish();return;
#else
            if(!NativeStartTalking()){NativeFinish();return;}
#endif
        }else{
            started=true;
            CheckLegacy(true);RegisterShortcut();
            // The host can signal before Shown. Short commands never reach
            // NativeTick, and a due rotation must not run after a pause.
            NativePendingPause();
            if(NativeAction=="rotate"){
                NativeRotate();
                NativeFinish();return;
            }
            if(NativeAction=="sync"||NativeAction=="mute"||NativeAction=="previous"){
                if(NativeAction=="mute")ToggleMute();
                else if(NativeAction=="previous")ReturnToPrevious();
                if(!saved)nativeResult=68;
                NativeFinish();return;
            }
            nativeDrop=NativeAction=="drop";
#if PAW_NATIVE_STUDIO_CHECKS
            // The fixture starts this animation on a virtual work area.
            nativeDrop=false;
#endif
            nativeDropLimit=clock.ElapsedMilliseconds+4500;
            // The resident host flushes and stops its clock before launch.
            // EndCompanionPacks returns the journal on every exit path.
            loginStart=true;
            StartCompanionPacks();
            if(firstRun&&!nativeDrop)SaveOptions();
#if PAW_NATIVE_STUDIO_CHECKS
            NativeStamp("editor");
#endif
            switch(NativeAction){
                case "menu":NativeShowMenu();break;
                case "album":OpenCardBook();break;
                case "gift":ToggleStudio();if(studio.Lounge!=null)studio.Lounge.ReceiveDesktopPack();break;
                case "updates":if(updates==null)ToggleStudio();else ShowUpdate(false);break;
                case "pack-updates":if(updates==null)ToggleStudio();else ShowUpdate(true);break;
                case "pick-pack":
#if PAW_NATIVE_STUDIO_CHECKS
                    NativeCheckPicker();
                    NativeFinish();return;
#else
                    NativeImport(new Words(lang));break;
#endif
                case "open-packs":NativePacksFolder();break;
                case "studio":ToggleStudio();break;
            }
        }
        nativeReady=true;
        if(!NativeWorker&&!NativeBenchmarkBaseline())nativeExitWait=ThreadPool.RegisterWaitForSingleObject(nativeExit,delegate{
            try{BeginInvoke((Action)NativeFinish);}catch(InvalidOperationException){}
        },null,Timeout.Infinite,true);
#if PAW_NATIVE_STUDIO_CHECKS
        NativeStamp("paint");
        NativeCheckReady();
#endif
        timer.Interval=nativeDrop?16:100;
        timer.Start();
    }
    void NativeRotate(){
        if(legacy||paused||roster.Current.Duo)return;
        var pace=new CompanionPacks(NativeProfile);
        try{
            if(!pace.Ready)return;
            // Daily switches can only consume a day the host has already
            // verified and persisted. This operation cannot generate packs.
            DateTime? day=pace.Today>0?(DateTime?)pace.Day:null;
            long idle=PackIdleTime();
#if PAW_NATIVE_STUDIO_CHECKS
            idle=1000;
#endif
            pace.Rotation.Observe(day,clock.ElapsedMilliseconds,idle,true);
            if(pace.Rotation.Due)
                pace.Rotation.TrySwitch(pace,CardCloset.Live,roster.Current,artReady,RotateStudioFit);
        }finally{pace.Stop();}
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint relation);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,IntPtr pid);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
    bool NativePick(Func<Form,DialogResult> show){
        // The tray can enter this nested modal loop before NativeTick starts.
        // Only dismiss our explicitly owned picker on our own UI thread.
        var owner=studio.Visible?(Form)studio:this;
        nativePicking=true;
        try{
            using(var watch=new System.Windows.Forms.Timer{Interval=120}){
                watch.Tick+=delegate{
                    if(!nativeCancelPick&&!nativeParent.HasExited&&!nativeExit.WaitOne(0))return;
                    nativeCancelPick=true;
                    var popup=GetWindow(owner.Handle,6); // GW_ENABLEDPOPUP
                    if(popup!=IntPtr.Zero&&popup!=owner.Handle&&GetWindow(popup,4)==owner.Handle&&
                        GetWindowThreadProcessId(popup,IntPtr.Zero)==GetCurrentThreadId())
                        PostMessageW(popup,0x10,IntPtr.Zero,IntPtr.Zero); // WM_CLOSE
                };
                watch.Start();
                return show(owner)==DialogResult.OK&&!nativeCancelPick&&!nativeParent.HasExited;
            }
        }finally{
            nativePicking=false;
            if(nativeCancelPick&&!shuttingDown&&IsHandleCreated)BeginInvoke((Action)NativeFinish);
        }
    }
    void NativeShowMenu(){
        if(trayMenu.Visible){trayMenu.Close();return;}
        Point p=nativeMenuPoint??Cursor.Position;
        nativeMenuPoint=null;
        trayMenu.Show(Screen.FromPoint(p).Bounds.Contains(p)?p:Cursor.Position);
#if PAW_NATIVE_STUDIO_CHECKS
        if(trayMenu.Visible)NativeMenuTiming(trayMenu,"full");
#else
        if(trayMenu.Visible)SetForegroundWindow(trayMenu.Handle);
#endif
    }
    void NativeTick(object sender,EventArgs e){
        if(nativeBusy||!nativeReady||shuttingDown||IsDisposed)return;
        nativeBusy=true;
        try{
            if(nativeParent.HasExited||(!NativeWorker&&nativeExit.WaitOne(0))){NativeFinish();return;}
            if(nativeModalDepth!=0)return;
            bool busy=false;
            if(NativeWorker)busy=NativeTalkFrame();
            else{
                if(nativePause.WaitOne(0)&&!legacy)TogglePause();
                if(nativeToggle.WaitOne(0)){
                    if(trayMenu.Visible)trayMenu.Close();
                    ToggleStudio();
                }
                if(nativeMenu.WaitOne(0))NativeShowMenu();
                if(clock.Elapsed.TotalSeconds>=legacyPoll)CheckLegacy(false);
                if(studio.Visible&&clock.ElapsedMilliseconds>=nativeNextStatus){
                    nativeNextStatus=clock.ElapsedMilliseconds+200;
                    NativeRefreshStatus(true);
                }
                if(studio.Visible&&studio.Trying)Tick(true);
                else TickPacks();
                busy=studio.Visible||trayMenu.Visible||menuOpen||cards!=null||
                    importing||previewKey!=null&&(packReading||packDelay.Enabled)||clock.ElapsedMilliseconds<nativeDismiss||
                    (nativeDrop&&(packDrop!=null||offerWaiting&&clock.ElapsedMilliseconds<nativeDropLimit));
            }
#if PAW_NATIVE_STUDIO_CHECKS
            NativeCheckTick();
#endif
            if(!busy&&appUpdate==null&&packUpdate==null&&!NativeDialogOpen()){NativeFinish();return;}
            timer.Interval=studio.Trying||packDrop!=null||talkBubble!=null?16:100;
        }finally{nativeBusy=false;}
    }
    bool NativeDialogOpen(){
        foreach(Form form in Application.OpenForms)if(form!=this&&form.Visible)return true;
        return false;
    }
}
#endif
