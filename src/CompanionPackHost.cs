#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// One UI-thread schedule serves both the pet and Studio. The balance lives
// independently of the disposable editor, including across monitor changes.
partial class DesktopCat
{
    [StructLayout(LayoutKind.Sequential)]
    struct PackIdle {internal uint size,time;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref PackIdle info);
    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr window,int flags);
    [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    CompanionPacks companionPacks;
    CompanionDrop packDrop;
    bool packLocked,packSleep,packRegistered;
    long packTick,offerCheck;
    PackGift giving;
    bool offerWaiting;
    PackDayClock rewardClock;
    PackPhase packPhase;
    bool greetingPending;
    int packSecond=-1;
    static long PackIdleTime(){
        var info=new PackIdle{size=(uint)Marshal.SizeOf(typeof(PackIdle))};
        return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.time):-1L;
    }
    void StartCompanionPacks(){
        if(test||companionPacks!=null)return;
        companionPacks=new CompanionPacks(Path.GetDirectoryName(config));
        rewardClock=new PackDayClock(clock,UpdatePreferences.RegionalSource()==UpdateFeed.Gitee);
        packRegistered=WTSRegisterSessionNotification(Handle,0);
        TickPacks(true);
    }
    void ParkPacks(){
        if(companionPacks==null)return;
        companionPacks.Stop();offerWaiting=false;
        HideDrop();
    }
    void EndCompanionPacks(){
        if(companionPacks==null)return;
        ParkPacks();companionPacks=null;rewardClock=null;packSecond=-1;greetingPending=false;
        if(packRegistered&&IsHandleCreated)WTSUnRegisterSessionNotification(Handle);
        packRegistered=false;
    }
    void PackWindowMessage(int msg,int action){
#if PAW_NATIVE_STUDIO
        if(companionPacks==null&&!(NativeWorker&&packRegistered))return;
#else
        if(companionPacks==null)return;
#endif
        if(msg==0x2b1){
            if(action==7||action==2||action==4)packLocked=true;
            else if(action==8||action==1||action==3)packLocked=false;
            else return;
        }else if(msg==0x218){
            if(action==4)packSleep=true;
            else if(action==7||action==18)packSleep=false;
            else return;
        }else return;
        if(packLocked||packSleep){
            bool checking=talkSample.Length>0||(talkRequest!=null&&talkRequest.Manual);
            ParkTalk(true);
            if(checking)SyncStudio();
        }
        ParkPacks();packTick=0;
    }
    void EndGesture(){
        if(giving==null)return;
        var old=giving;giving=null;
        old.Dispose();
    }
    void HideDrop(){
        EndGesture();
        var old=packDrop;packDrop=null;
        if(old!=null&&!old.IsDisposed)old.Dispose();
    }
    void AcceptDrop(bool open){
        HideDrop();offerWaiting=false;
        if(!open||shuttingDown||legacy||studio.Visible)return;
        ToggleStudio();
        if(studio.Lounge!=null)studio.Lounge.ReceiveDesktopPack();
    }
    bool CanRotate(){
        if(paused||legacy||shuttingDown||packLocked||packSleep||PanelOpen||studio.Visible||cards!=null||
           packDrop!=null||giving!=null||offerWaiting||fullscreen||gameHidden||menuOpen||systemMenu||dragging||
           roster.Current.Duo||MouseButtonsDown()!=0||priorButtons!=0||clock.Elapsed.TotalSeconds<menuUntil)return false;
        var cursor=new CursorState{size=Marshal.SizeOf(typeof(CursorState))};
        return GetCursorInfo(ref cursor)&&CursorShowing(cursor)&&!IsFullscreen(cursor.pos)&&!IsFullscreen();
    }
    bool DropBlocked(){
        return paused||legacy||shuttingDown||packLocked||packSleep||PanelOpen||studio.Visible||
            companionPacks.Error||!companionPacks.Prompts||fullscreen||gameHidden||menuOpen||systemMenu||dragging;
    }
    void TickPacks(bool startup=false){
        if(companionPacks==null||shuttingDown)return;
        long t=clock.ElapsedMilliseconds;
        bool sample=t>=packTick;
        if(!sample&&packDrop==null&&(!offerWaiting||t<offerCheck))return;
        if(sample){
            bool active=!legacy&&!paused&&!packLocked&&!packSleep;
            if(startup&&!loginStart&&active)greetingPending=true;
            if(!active)greetingPending=false;
#if PAW_NATIVE_STUDIO
            bool offline;
            var verified=NativeRewardDate(rewardClock,t,active,companionPacks.RetryClock,out offline);
#else
            var verified=rewardClock.Poll(t,active,companionPacks.RetryClock);
#endif
            companionPacks.RetryClock=false;
            // A slow/offline boot is not an unattended welcome later in the day.
            int added=companionPacks.Pulse(verified,t,PackIdleTime(),active,
                greetingPending&&t<15000,
#if PAW_NATIVE_STUDIO
                offline);
#else
                rewardClock.Offline);
#endif
            if(verified.HasValue)greetingPending=false;
            PackPhase phase=companionPacks.Phase;
            int second=companionPacks.UntilSeconds;
            packTick=t+(phase==PackPhase.Counting?1000-companionPacks.Elapsed%1000:phase==PackPhase.Checking?250:1000);
            if(added>0||packSecond!=second||phase!=packPhase){
                bool changed=phase!=packPhase;
                packSecond=second;packPhase=phase;
                if(studio.Lounge!=null)studio.Lounge.PackRefresh(added>0,changed);
            }
            if(added>0&&!companionPacks.Prompts)companionPacks.AcknowledgeOffer();
#if PAW_NATIVE_STUDIO
            offerWaiting=nativeDrop&&companionPacks.StoredOffer;
#else
            offerWaiting=companionPacks.OfferPending;
            if(!startup&&companionPacks.Rotation.Due&&CanRotate())
                companionPacks.Rotation.TrySwitch(companionPacks,CardCloset.Live,roster.Current,artReady,RotateStudioFit);
#endif
        }
        if(packDrop==null&&(!offerWaiting||t<offerCheck))return;
        if(DropBlocked()){
            HideDrop();offerCheck=t+500;return;
        }
        if(packDrop!=null&&giving==null){
            if(packDrop.Finished(t)||(sample&&IsFullscreen())){HideDrop();return;}
            packDrop.Step(t);return;
        }
        // Busy input postpones the presentation, never the credit. Only a
        // visible, landed pack (or explicit handling in Studio) consumes it.
        if(!offerWaiting){HideDrop();return;}
        offerCheck=t+180;
        var cursor=new CursorState{size=Marshal.SizeOf(typeof(CursorState))};
        if(!GetCursorInfo(ref cursor)||!CursorShowing(cursor)){
            HideDrop();return;
        }
        try{
            if(giving!=null){
                giving.Advance(t);
                if(sample&&(IsFullscreen(cursor.pos)||IsFullscreen())){
                    HideDrop();return;
                }
                if(!giving.Present(hideFromCapture)){
                    HideDrop();offerCheck=t+5000;return;
                }
                if(giving.Arrived){
                    // Never create a clickable button under a moving pointer.
                    if(MouseButtonsDown()!=0||priorButtons!=0||packDrop.Target.Contains(cursor.pos)){
                        HideDrop();offerCheck=t+2400;return;
                    }
                    LandDrop(t);
                }
                return;
            }
            long idle=PackIdleTime();
            if(idle<(caret.IsEmpty?480:1250)||idle>=30000||MouseButtonsDown()!=0||priorButtons!=0||
                !OrdinaryCursor(cursor.cursor)||cursor.cursor==Cursors.WaitCursor.Handle||
                cursor.cursor==Cursors.AppStarting.Handle||IsFullscreen(cursor.pos)||IsFullscreen()||
                ReservedSurface(cursor.pos,clock.Elapsed.TotalSeconds)||clock.Elapsed.TotalSeconds<menuUntil||
                guide.Alpha==0)return;
            var work=Screen.FromPoint(cursor.pos).WorkingArea;
            uint dx,dy;
            float factor=GetDpiForMonitor(MonitorFromPoint(cursor.pos,2),0,out dx,out dy)==0?Math.Max(1,Math.Min(4,dx/96f)):1;
#if PAW_NATIVE_STUDIO
            StartDrop(t,work,cursor.pos,NativeDropRegion(work,factor),factor);
#else
            StartDrop(t,work,cursor.pos,Rectangle.Ceiling(guide.Footprint),factor);
#endif
        }catch(System.ComponentModel.Win32Exception){HideDrop();offerCheck=t+5000;}
    }
    void LandDrop(long t){
        EndGesture();
        packDrop.Land(t,hideFromCapture);
        if(!packDrop.Visible){HideDrop();offerCheck=t+5000;return;}
#if PAW_NATIVE_STUDIO
        // Preserve the original session's "already shown" state in the
        // resident host even if the presentation receipt is locked. This
        // does not spend a pack and never acknowledges an interrupted jump.
        NativeNotify("Delivered");
#endif
        companionPacks.AcknowledgeOffer();offerWaiting=false;
    }
    void StartDrop(long t,Rectangle work,Point pointer,Rectangle reserved,float dpi){
        packDrop=CompanionDrop.TryCreate(work,pointer,reserved,"小黑",companionPacks.Today,
            t,dpi,reducedMotion,AcceptDrop);
        if(packDrop==null)return;
#if PAW_NATIVE_STUDIO
        // On an unusually constrained work area postpone instead of covering
        // the selected companion. No receipt has been consumed yet.
        if(!reserved.IsEmpty&&packDrop.Target.IntersectsWith(reserved)){
            HideDrop();offerCheck=t+600;return;
        }
#endif
        var target=packDrop.Aim(pointer);
        if(reducedMotion){LandDrop(t);return;}
        giving=new PackGift(t,work,packDrop.Target,target,dpi);
    }
}
#endif
