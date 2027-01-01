using System;
using System.Drawing;

internal sealed unsafe partial class NativeStudio
{
    CompanionDrop drop;
    PackGift gift;
    Bitmap toast;
    long nextPulse,tryAfter;
    int lastSecond=-1,monitor,workWidth,workHeight;
    PackPhase lastPhase;
    bool greeting=true;
    internal void Pulse(ref StudioIO io,long t)
    {
        bool active=!io.Has(Paused|Locked);
        if(!active||io.Has(Login))greeting=false;
        if(t<nextPulse&&!Packs.RetryClock)return;
        DateTime? verified=testing?new DateTime(2026,12,30,9,0,0):offline?null:day.Poll(t,active,Packs.RetryClock);
        Packs.RetryClock=false;
        int added=Packs.Pulse(verified,t,io.Idle,active,greeting&&t<15000,offline||day.Offline);
        if(verified.HasValue)greeting=false;
        var phase=Packs.Phase;
        nextPulse=t+(phase==PackPhase.Counting?1000-Packs.Elapsed%1000:phase==PackPhase.Checking?250:1000);
        if(added>0||phase!=lastPhase||lastSecond!=Packs.UntilSeconds){
            Page?.PackRefresh(added>0,phase!=lastPhase);
            lastPhase=phase;lastSecond=Packs.UntilSeconds;
        }
        if(added>0&&!Packs.Prompts)Packs.AcknowledgeOffer();
    }
    void HideDrop(){
        gift?.Dispose();gift=null;
        drop?.Dispose();drop=null;
        toast?.Dispose();toast=null;
        if(Page==null)Font.ReleaseFaces();
    }
    void Receive(bool open){
        HideDrop();
        if(!open)return;
        openGift=true;host.Commands|=HostCommand.ShowStudio;
    }
    internal void Delivery(ref StudioIO io,long t)
    {
        if(drop==null&&(!Packs.OfferPending||t<tryAfter))return;
        if(Page!=null||io.Has(Blocked|Paused|Locked|FullScreen|Hidden)||Packs.Error||!Packs.Prompts||
            io.Width<268||io.Height<110||
            drop!=null&&(io.Screen!=monitor||io.Width!=workWidth||io.Height!=workHeight)){
            HideDrop();tryAfter=t+500;return;
        }
        var p=new Point(io.X,io.Y);
        if(drop==null){
            tryAfter=t+180;
            if(io.Has(Busy)||io.Idle<480||io.Idle>=30000)return;
            var work=new Rectangle(0,0,io.Width,io.Height);
            if(!work.Contains(p))return;
            var pet=new Rectangle(io.PetX,io.PetY,io.PetWidth,io.PetHeight);
            drop=CompanionDrop.TryCreate(work,p,pet,"小黑",Packs.Today,t,1,io.Has(Reduced),Receive);
            if(drop==null)return;
            monitor=io.Screen;workWidth=io.Width;workHeight=io.Height;
            var target=drop.Aim(p);
            if(io.Has(Reduced))drop.PrepareLanding(t);
            else gift=new PackGift(t,work,drop.Target,target,1);
        }
        if(gift!=null){
            if(!Packs.OfferPending){HideDrop();return;}
            gift.Advance(t);
            if(gift.Arrived){
                if(io.Has(Busy)||drop.Target.Contains(p)){HideDrop();tryAfter=t+2400;return;}
                gift.Dispose();gift=null;drop.PrepareLanding(t);
            }
        }
        if(gift==null){
            if(drop.Finished(t)){HideDrop();return;}
            drop.Step(t);
            io.AcceptsInput=1;
            io.Cursor=(int)drop.Cursor;
            io.Alpha=drop.Opacity;
        }
        int scale=io.Density;
        var b=gift?.Bounds??drop.Target;
        if(Buffer(ref toast,b.Width*scale,b.Height*scale)||gift!=null||drop.Dirty){
            using var g=Graphics.FromImage(toast);
            g.Clear(Color.Transparent);
            g.ScaleTransform(scale,scale);
            if(gift!=null){
                g.TranslateTransform(-b.X,-b.Y);
                gift.Draw(g);
            }else{
                using var path=CompanionDrop.Rounded(0,0,b.Width,b.Height,18);
                using var fill=new SolidBrush(drop.BackColor);
                g.FillPath(fill,path);
                drop.PaintPanel(g);
                drop.Dirty=false;
            }
            io.Dirty=1;
        }
        io.DrawX=b.Left;io.DrawY=b.Top;io.Image(toast);
        io.NextMs=gift==null?33:16;
    }
}
