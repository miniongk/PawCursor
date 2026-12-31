using System;
using System.Diagnostics;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    void CheckFrameLimits()
    {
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
