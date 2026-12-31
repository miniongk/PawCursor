#if PAW_NATIVE_STUDIO_CHECKS
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Globalization;
using System.Text;

// Compiled into StudioChecks.exe only. It accepts fresh offline profiles
// exclusively. All markers are local to that single test directory.
partial class DesktopCat
{
    static bool NativeMenuFixture(){
        Guid id;
        var fixtureRoot=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,NativeAction=="studio"?"studio-probes":"menu-probes");
        return (NativeAction=="menu"||NativeAction=="studio")&&Guid.TryParseExact(Path.GetFileName(NativeProfile),"N",out id)&&
            String.Equals(Path.GetDirectoryName(NativeProfile),fixtureRoot,StringComparison.OrdinalIgnoreCase);
    }
    static readonly StringBuilder nativeTimings=new StringBuilder();
    internal static void NativeStamp(string label){
        nativeTimings.AppendLine(label+"|"+DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
    }
    static void CollectMenu(ToolStripItemCollection items,StringBuilder output){
        foreach(ToolStripItem item in items){
            var command=item as ToolStripMenuItem;
            output.AppendLine(item.GetType().Name+"|"+item.Text+"|"+item.Enabled+"|"+(command!=null&&command.Checked));
            if(command!=null&&command.HasDropDownItems)CollectMenu(command.DropDownItems,output);
        }
    }
    static void NativeMenuTiming(ContextMenuStrip menu,string route){
        // End the sample before process inspection, serialization and I/O.
        var ready=DateTime.UtcNow;
        using(var process=Process.GetCurrentProcess()){
            var delta=(ready-process.StartTime.ToUniversalTime()).TotalMilliseconds;
            var text=new StringBuilder();
            CollectMenu(menu.Items,text);
            File.WriteAllText(Path.Combine(NativeProfile,"check.menu-items"),text.ToString());
            File.WriteAllText(Path.Combine(NativeProfile,"check.menu-ms"),route+"|"+delta.ToString("F2",CultureInfo.InvariantCulture));
        }
    }
    void NativeRequire(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
    }
    void NativeMark(string marker){
        File.WriteAllText(Path.Combine(NativeProfile,"check."+marker),"1");
    }
    void NativeCheckPicker(){
        // Substitute a private, invisible form. Never open the Windows file
        // picker or read the user's Documents or recent files in a fixture.
        bool timeout=false;
        using(var mock=new Form{ShowInTaskbar=false,Opacity=0,StartPosition=FormStartPosition.Manual,
            Location=new Point(-22300,-22300)})
        using(var guard=new Timer{Interval=4500}){
            guard.Tick+=delegate{timeout=true;mock.Close();};
            mock.Shown+=delegate{NativeMark("picker");guard.Start();};
            bool accept=NativePick(owner=>mock.ShowDialog(owner));
            NativeRequire(!timeout&&!accept&&nativeCancelPick,"picker remained open after exit");
        }
    }
    void NativeCheckStart(){
        NativeRequire(NativeOffline&&!tray.Visible&&!rawListening&&!Visible,"unexpected desktop host");
        NativeRequire(StartupSettings().Read().State==WindowsStartup.LinkState.Unavailable,"real startup folder in fixture");
        trayMenu.Opacity=0;
        studio.Opacity=0;studio.ShowInTaskbar=false;
        studio.Load+=delegate{studio.Location=new Point(-22000,-22500);};
        if(NativeAction=="gift"||NativeAction=="drop"||NativeAction=="rotate")
            new PackJournal(NativeProfile).Write("PCD2|20270101|0|1|1|1",false,true);
        if(NativeAction=="gift"||NativeAction=="rotate"){
            var pace=new CompanionPacks(NativeProfile);
            var saved=new CardBook(NativeProfile,new Random(61),pace,true);
            NativeRequire(saved.Tear(0)&&saved.Flip(1),"cannot seed pending fan");
            if(NativeAction=="rotate")saved.FileFan();
            pace.Stop();
        }
        if(NativeAction=="rotate")
            File.WriteAllText(Path.Combine(NativeProfile,"rotation.v1"),"PCR1|2|0|00010101|7200000");
    }
    void NativeCheckReady(){
        NativeRequire(!tray.Visible&&!rawListening&&companionPacks!=null&&rewardClock.Offline==false,"unexpected device owner");
        NativeRequire(companionPacks.Phase==PackPhase.Offline||paused,"unexpected network time");
#if PAW_NATIVE_LEDGER_CHECKS
        if(NativeAction=="studio"&&NativeMenuFixture()){
            NativeLedgerCheck();
            BeginInvoke((Action)NativeFinish);
            return;
        }
#endif
        if(NativeAction=="studio"&&NativeMenuFixture()){
            var page=studio.Lounge;
            bool painted=false;
            page.Paint+=delegate{painted=true;};
            page.Refresh();
            NativeRequire(painted&&page.Visible&&studio.Visible,"missing rendered first frame");
            NativeStamp("ready");
            var result=nativeTimings.ToString();
            // Measure a direct reopen separately from the cost of creating
            // a new process. Both routes must recreate and paint a real room.
            if(File.Exists(Path.Combine(NativeProfile,"measure-reopen"))){
                studio.HidePanel();
                NativeRequire(studio.Lounge==null&&!studio.Visible,"old room still active");
                var elapsed=Stopwatch.StartNew();
                ToggleStudio();
                painted=false;
                studio.Lounge.Paint+=delegate{painted=true;};
                studio.Lounge.Refresh();
                elapsed.Stop();
                NativeRequire(painted&&studio.Visible&&studio.Lounge.Visible,"reopen did not render");
                result+="reopen|"+elapsed.Elapsed.Ticks.ToString(CultureInfo.InvariantCulture)+Environment.NewLine;
            }
            File.WriteAllText(Path.Combine(NativeProfile,"check.ready"),result);
            return;
        }
        if(NativeAction=="menu"){
            NativeRequire(trayMenu.Visible&&menuOpen&&trayMenu.Items.Count>=7,"menu not ready");
        }else if(NativeAction=="updates"||NativeAction=="pack-updates"){
            var active=NativeAction=="updates"?appUpdate:packUpdate;
            NativeRequire((updates==null?studio.Visible:active!=null&&active.Visible)&&updateDelay==null,
                "manual update window or disabled-update fallback missing");
        }else if(NativeAction=="drop"){
            NativeRequire(companionPacks.StoredOffer,"expected stored offer");
            long t=clock.ElapsedMilliseconds;
            var work=new Rectangle(-23000,-22000,1600,1200);
            var point=new Point(-22200,-21400);
            StartDrop(t,work,point,NativeDropRegion(work,1f),1f);
            NativeRequire(packDrop!=null&&giving!=null,"missing drop animation");
            if(!NativeState.Footprint.IsEmpty){
                var pet=NativeState.Footprint;
                NativeRequire(CompanionDrop.Place(work,point,Rectangle.Empty,1f).IntersectsWith(pet)&&
                    !giving.Bounds.IntersectsWith(pet)&&!packDrop.Target.IntersectsWith(pet),"courier covers actor");
                NativeMark("avoided");
            }
            using(var frame=new Bitmap(giving.Bounds.Width,giving.Bounds.Height))
            using(var g=Graphics.FromImage(frame)){
                for(int dt=0;dt<=3000;dt+=200){giving.Advance(t+dt);giving.Draw(g);}
            }
            NativeRequire(giving.Arrived,"gift did not arrive");
            bool locked=Path.GetFileName(NativeProfile)=="locked receipt";
            string receipt=Path.Combine(NativeProfile,"companion-offer.v1");
            if(locked)File.WriteAllText(receipt,"0");
            using(var signal=NativeEvent("Delivered",true))
            using(var held=locked?File.Open(receipt,FileMode.Open,FileAccess.Read,FileShare.Read):null){
                NativeRequire(!signal.WaitOne(0),"premature delivery signal");
                LandDrop(t+3000);
                NativeRequire(signal.WaitOne(0)&&signal.WaitOne(0),"missing sticky delivery signal");
                if(locked)NativeRequire(File.ReadAllText(receipt)=="0","expected locked receipt");
            }
            NativeRequire(!companionPacks.StoredOffer&&packDrop!=null,"offer not marked");
            if(locked){
                AcceptDrop(false);
                NativeRequire(!studio.Visible&&!companionPacks.StoredOffer,"stored delivery opened Studio");
                NativeMark("ready");
                return;
            }
            AcceptDrop(true);
        }
        if(NativeAction=="album"||NativeAction=="studio"||NativeAction=="gift"||NativeAction=="drop"){
            NativeRequire(studio.Visible&&nativeVisible.WaitOne(0)&&studio.Lounge!=null,"Studio not visible");
            NativeRequire(studio.Lounge.NativePageReady(NativeAction),"wrong initial drawer");
            if(NativeAction=="studio"){
                NativeRequire(studio.NativeStateCheck(false,true,false,34,1.25,true),"initial runtime state mismatch");
                if(!File.Exists(Path.Combine(NativeProfile,"check.menu-items")))CardRoom.CheckNativeArt();
                NativeRequire(studio.NativeStageCheck(),"settings preview did not initialize");
                SetComfort("pauseKey",2);
                SetComfort("frameRate",30);
                NativeRequire(saved&&frameLimit.Hz==30&&pauseKey==2,"settings not saved");
            }
        }
        NativeMark("ready");
    }
    bool markedPause,markedMenu,markedPanel,markedRuntime;
    void NativeCheckTick(){
        if(NativeAction=="studio"&&!markedRuntime&&studio.NativeStateCheck(true,false,true,45,2.2,false)){
            markedRuntime=true;NativeMark("runtime");
        }
        if(paused&&!markedPause){markedPause=true;NativeMark("paused");}
        if(menuOpen&&!markedMenu){markedMenu=true;NativeMark("menu");}
        if(studio.Visible&&!markedPanel){markedPanel=true;NativeMark("panel");}
        if(!studio.Visible&&studio.Lounge!=null)throw new Exception("detached Studio not released");
    }
}
sealed partial class StudioWindow
{
    internal bool NativeStageCheck(){
        HomeOption("settings");
        if(!IsPreferences)return false;
        PreferencePage(PrefMoves);
        Refresh();
        bool painted=!stageReset;
        ResumeHome(false);
        return painted&&Lounge!=null&&Lounge.Visible&&homeShowing;
    }
    internal bool NativeStateCheck(bool key,bool pause,bool privacy,int count,double ms,bool cooling){
        return current.HasKey==key&&current.HasPause==pause&&current.PrivacyReady==privacy&&
            current.SampleCount==count&&current.SampleMs==ms&&current.SampleFailed==cooling&&current.Cooling==cooling;
    }
}
internal sealed partial class CardRoom
{
    internal static unsafe void CheckNativeArt(){
        var mode=System.Drawing.Imaging.PixelFormat.Format32bppPArgb;
        var access=System.Drawing.Imaging.ImageLockMode.ReadOnly;
        foreach(var width in new[]{1080,1350,1620,2160,965}){
            var size=new Size(width,(int)Math.Round(width*2.0/3));
            using(var staged=System.Threading.Tasks.Task.Run(()=>new RoomArt(size)).Result)
            using(var direct=new Bitmap(size.Width,size.Height,mode)){
                using(var g=Graphics.FromImage(direct))
                using(var data=typeof(CardRoom).Assembly.GetManifestResourceStream("Studio.Afternoon.jpg"))
                using(var image=Image.FromStream(data)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(image,0,0,size.Width,size.Height);
                }
                var rect=new Rectangle(Point.Empty,size);
                var a=direct.LockBits(rect,access,mode);
                var b=staged.Wall.LockBits(rect,access,mode);
                try{
                    for(int y=0;y<size.Height;y++){
                        int* row=(int*)((byte*)a.Scan0+y*a.Stride);
                        int* other=(int*)((byte*)b.Scan0+y*b.Stride);
                        for(int x=0;x<size.Width;x++)if(row[x]!=other[x])throw new Exception("wall mismatch");
                    }
                }finally{direct.UnlockBits(a);staged.Wall.UnlockBits(b);}
            }
        }
    }
    internal bool NativePageReady(string name){
        if(name=="gift")return modal==2&&book.Pending&&book.Shown==1&&book.IsOpen(1)&&book.Banked==0;
        if(name=="drop")return modal==1&&book.Banked==1;
        if(name=="album")return drawer==StudioIndex.Album;
        return session!=null&&drawer==0&&modal==0;
    }
}
#endif
