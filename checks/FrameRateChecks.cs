using System;
using System.Diagnostics;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    void CheckFrameLimits()
    {
        Verify.Check(DesktopCat.MonitorRate(0)==60 && DesktopCat.MonitorRate(1)==60 &&
            DesktopCat.MonitorRate(24)==24 && DesktopCat.MonitorRate(60)==60 &&
            DesktopCat.MonitorRate(120)==120 && DesktopCat.MonitorRate(144)==144 &&
            DesktopCat.MonitorRate(240)==120 && DesktopCat.MonitorRate(360)==120,
            "automatic per-monitor cadence and fallback");
        int actual=DesktopCat.DisplayRate(Screen.PrimaryScreen.DeviceName);
        Verify.Check(actual>=24 && actual<=144,"read current display rate");
        Console.WriteLine("PASS  automatic cadence on primary display: "+actual+" Hz");
        DesktopCat.CheckFrameWake();
        var old=new int[21];
        Verify.Check(!FrameLimit.Read(new int[20]).Enabled,"default frame rate");
        old[20]=1;
        Verify.Check(FrameLimit.Read(old).Enabled && FrameLimit.Read(old).Hz==160,"160 Hz migration");
        var saved=new int[22];
        saved[20]=1;
        saved[21]=201;
        Verify.Check(!FrameLimit.Read(saved).Enabled,"invalid frame rate");
        for(int hz=1;hz<=200;hz++)
        {
            saved[21]=hz;
            var limit=FrameLimit.Read(saved);
            Verify.Check(limit.Enabled && limit.Hz==hz,"saved frame rate");
            long next=0, start=Stopwatch.Frequency, step=start/hz;
            Verify.Check(DesktopCat.PaintDue(start,hz,ref next) && next==start+step,"first frame");
            Verify.Check(!DesktopCat.PaintDue(next-1,hz,ref next),"early frame");
            Verify.Check(DesktopCat.PaintDue(next,hz,ref next),"due frame");
            long delayed=next+step*5+step/2;
            Verify.Check(DesktopCat.PaintDue(delayed,hz,ref next) && next==start+8*step,"skip missed frames");
            Verify.Check(!DesktopCat.PaintDue(delayed,hz,ref next),"no burst after stall");
        }

        BeginDraft(new State{Book=new Roster(),Dpi=1f});
        Dispatch("tab",3);
        Dispatch("preferences",1);
        int writes=0;
        Action<string,int> save=delegate(string tag,int hz){
            Verify.Check(tag=="frameRate","frame rate event");
            current.Limit=new FrameLimit(hz==0?current.Limit.Hz:hz,hz!=0);
            writes++;
        };
        ComfortChanged+=save;
        try
        {
            using(var bmp=Frame(1,false))
            {
                focus=zones.FindIndex(z=>z.Tag=="frameRate");
                Verify.Check(CanFocusZone(focus),"slider keyboard focus");
                var item=AccessibilityObject.GetChild(ChildIndex(focus));
                Verify.Check(item.Role==AccessibleRole.Slider,"slider accessibility");
                foreach(float scale in new[]{.8f,1f,1.25f,1.5f,1.75f,2f})
                {
                    dpi=scale;
                    for(int hz=1;hz<=200;hz++)
                    {
                        PreviewRate((int)Math.Round(RateX(hz)*dpi));
                        Verify.Check(dragHz==hz,"slider position "+hz);
                    }
                }
                dpi=1;
                PreviewRate(-100);
                Verify.Check(dragHz==1,"drag below minimum");
                PreviewRate(2000);
                Verify.Check(dragHz==200 && writes==0,"drag above maximum");
                EndRateDrag(true);
                Verify.Check(writes==1 && item.Value=="200","commit drag once");
                PreviewRate(0);
                EndRateDrag(false);
                Verify.Check(writes==1 && item.Value=="200","cancel drag");
                var message=new Message();
                foreach(var k in new[]{Keys.Home,Keys.Left,Keys.Right,Keys.PageUp})
                    Verify.Check(ProcessCmdKey(ref message,k),"slider key "+k);
                Verify.Check(item.Value=="12","keyboard increments");
                item.Value="144";
                Dispatch("rateStep",-1);
                Verify.Check(item.Value=="143","step button");
                Dispatch("frameAuto",0);
                Verify.Check(!current.Limit.Enabled && current.Limit.Hz==143,"auto remembers cap");
                Dispatch("frameAuto",0);
                Verify.Check(current.Limit.Enabled && current.Limit.Hz==143,"restore cap");
            }
        }
        finally {ComfortChanged-=save;dpi=1;dragHz=0;}
        Console.WriteLine("PASS  1-200 Hz deadlines, config migration, drag at six scales, keyboard and auto");
    }
}

partial class DesktopCat
{
    // Deliberately leave Tick detached. Exercise real raw-event accumulation
    // without reading the system cursor or displaying a window.
    sealed class FrameWakeProbe {}
    DesktopCat(FrameWakeProbe probe,LaunchSignals signals=null)
    {
        if(signals!=null){quit=signals.Quit;openRequested=signals.Open;desktopRequested=signals.Desktop;}
        config="";
        icon=(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        effects=new Effects(true);
        started=true;
    }
    internal static void CheckFrameWake()
    {
        using(var signals=new LaunchSignals(null)){
            Verify.Check(signals.Claim(),"isolated command owner");
            using(var receiver=new DesktopCat(new FrameWakeProbe(),signals)){
                var handle=receiver.Handle;
                receiver.WatchCommands();
                receiver.paused=true;
                Verify.Check(receiver.ParkInterval()==500,"paused heartbeat");
                signals.Desktop.Set();signals.Open.Set();
                Verify.Check(System.Threading.SpinWait.SpinUntil(()=>receiver.desktopWake.Take(),2000) &&
                    System.Threading.SpinWait.SpinUntil(()=>receiver.openWake.Take(),2000),
                    "commands while parked");
                Verify.Check(!receiver.openWake.Take() && !receiver.desktopWake.Take(),"command replayed");
                signals.Quit.Set();
                Verify.Check(System.Threading.SpinWait.SpinUntil(()=>receiver.quitWake.Take(),2000),"quit while parked");
                Application.DoEvents();
                Verify.Check(receiver.CanParkPointer,"pause kept raw packets");
                receiver.middleShortcut=true;
                Verify.Check(!receiver.CanParkPointer,"pause disabled Alt+middle");
                receiver.paused=receiver.middleShortcut=false;
                receiver.gameHidden=true;
                Verify.Check(!receiver.CanParkPointer,"game edge tracking disabled");
                receiver.gameHidden=false;
                receiver.menuOpen=true;
                Verify.Check(receiver.ParkInterval()==64,"menu wait");
                receiver.menuOpen=false;
#if PAW_CARD_LAB
                receiver.packLocked=true;
                Verify.Check(receiver.SuspendedFrame&&receiver.ParkInterval()==1000,"session locked");
                receiver.packLocked=false;receiver.packSleep=true;
                Verify.Check(receiver.SuspendedFrame&&receiver.ParkInterval()==1000,"power suspend");
                receiver.packSleep=false;
#endif
                receiver.rawListening=true;
                receiver.lastHiddenMove=10;
                Verify.Check(receiver.HiddenInterval(10)==36 &&
                    receiver.HiddenInterval(10+Stopwatch.Frequency)==112,"hidden polling did not settle");
                receiver.rawListening=false;
                Verify.Check(receiver.HiddenInterval(10+Stopwatch.Frequency)==36,"no raw input fallback");
            }
        }
        using(var host=new DesktopCat(new FrameWakeProbe()))
        {
            var handle=host.Handle;
            host.timer.Interval=120;
            host.timer.Start();
            host.fullscreen=true;
            for(int i=0;i<1000;i++)host.QueuePointer(0,0,true);
            Verify.Check(host.timer.Interval==120 && !host.wakePending,"fullscreen did not stay suspended");
            host.fullscreen=false;
            host.reducedMotion=true;
            host.QueuePointer(0,0,true);
            Verify.Check(host.timer.Interval==10 && !host.wakePending,"reduced-motion wake storm");
            host.reducedMotion=false;
            host.timer.Interval=48;
            host.useFormsTimer=true;
            host.QueuePointer(0,0,true);
            Verify.Check(host.timer.Interval==10 && !host.wakePending,"fallback timer wake storm");
            host.useFormsTimer=false;
            host.timer.Interval=48;
            for(int i=0;i<1000;i++)host.QueuePointer(0,0,true);
            host.QueuePointer(1,120,true);
            host.QueuePointer(2,120,true);
            Verify.Check(host.wakePending && host.rawPress==3 && host.wheel==-240,"coalesced wake lost input");
            host.timer.Stop();
            Application.DoEvents();
            Verify.Check(!host.wakePending && !host.timer.Enabled,"stale input wake");
        }
    }
}
