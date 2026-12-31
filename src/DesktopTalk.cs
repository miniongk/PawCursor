#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using Pocket;
using Status=CompanionTalk.Status;

partial class DesktopCat
{
    CompanionTalk.Config talk=new CompanionTalk.Config();
    string talkFile;
    Status talkStatus;
    CompanionTalk.Request talkRequest;
    TalkBubble talkBubble;
    double nextTalk,hideTalkAt;
    int talkFailures,talkSpeaker;

    void ConnectTalk(){
        studio.TalkChange+=ChangeTalk;
        studio.CheckTalk+=ProbeTalk;
        studio.VisibleChanged+=delegate{if(studio.Visible)ParkTalk(false);};
        if(test)return;
        talkFile=Path.Combine(Path.GetDirectoryName(config),"talk-v1.dat");
        try{talk=CompanionTalk.Load(talkFile);}
        catch(Exception){talkStatus=Status.Storage;}
    }

    void DismissTalk(){
        if(talkBubble!=null){talkBubble.Dispose();talkBubble=null;}
    }
    void ParkTalk(bool cancelProbe){
        DismissTalk();
        nextTalk=0;
        var previous=talkRequest;
        if(previous==null||(!cancelProbe&&previous.Probe))return;
        // Invalidate first. An already queued UI callback must have no effect.
        talkRequest=null;
        previous.Cancel();
        if(previous.Probe)talkStatus=Status.None;
    }
    void SaveTalk(CompanionTalk.Config next,Status status){
        ParkTalk(true);
        talkFailures=0;
        try{
            CompanionTalk.Save(talkFile,next);
            talk=next;
            talkStatus=status;
        }catch(Exception){
            // Failed saves must never activate a new connection. Prefer removing
            // old consent to silently restarting automatic calls on next launch.
            if(talk.Enabled)try{File.Delete(talkFile);}catch(IOException){}catch(UnauthorizedAccessException){}
            talk.Enabled=false;
            talkStatus=Status.Storage;
        }
    }
    void ChangeTalk(string key,int index){
        if(shuttingDown||talkFile==null)return;
        if(key=="talkCancel"){
            if(talkRequest==null||!talkRequest.Probe)return;
            ParkTalk(true);
        }else if(key=="talkForget"){
            ParkTalk(true);
            talk=new CompanionTalk.Config();
            talkStatus=Status.None;
            try{File.Delete(talkFile);}catch(Exception){talkStatus=Status.Storage;}
        }else{
            if(!talk.Ready)return;
            var next=talk.Copy();
            if(key=="talkOn")next.Enabled=!talk.Enabled;
            else if(key=="talkInterval"&&index>=0&&index<CompanionTalk.Intervals.Length)
                next.Interval=CompanionTalk.Intervals[index];
            else if(key=="talkHold"&&index>=0&&index<CompanionTalk.Durations.Length)
                next.Hold=CompanionTalk.Durations[index];
            else return;
            if(next.Enabled&&!TalkAvailable()){talkStatus=Status.Unavailable;SyncStudio();return;}
            SaveTalk(next,Status.None);
        }
        SyncStudio();
    }

    void ProbeTalk(string address,string model,string key){
        if(test||shuttingDown||talkRequest!=null||talk.Ready||!studio.Visible||packLocked||packSleep)return;
        // Only a newly entered key can be tested. Existing credentials never go
        // back to an editor, even when the model or host looks identical.
        var candidate=CompanionTalk.Config.Connection(address,model,key);
        if(candidate==null){talkStatus=Status.Invalid;SyncStudio();return;}
        talkStatus=Status.Checking;
        SendTalk(new CompanionTalk.Request(candidate,true,default(Partner),0,lang));
        SyncStudio();
    }
    void SendTalk(CompanionTalk.Request job){
        if(talkRequest!=null)return;
        talkRequest=job;
        ThreadPool.QueueUserWorkItem(delegate{
            var reply=job.Send();
            try{BeginInvoke((Action)delegate{FinishTalk(job,reply);});}
            catch(InvalidOperationException){} // The owner has already exited.
        });
    }
    void FinishTalk(CompanionTalk.Request job,CompanionTalk.Reply reply){
        if(talkRequest!=job||shuttingDown||IsDisposed||Disposing)return;
        talkRequest=null;
        if(job.Probe){
            if(!studio.Visible||packSleep||packLocked){talkStatus=Status.None;return;}
            if(reply.Result==Status.Connected)SaveTalk(job.Settings,Status.Connected);
            else talkStatus=reply.Result;
            SyncStudio();
            return;
        }
        if(!talk.Enabled||!job.Role.Equals(DesktopRole)||job.Lang!=lang||TalkBlocked())return;
        double now=clock.Elapsed.TotalSeconds;
        nextTalk=now+talk.Interval;
        if(reply.Result!=Status.Connected){
            talkStatus=reply.Result;
            if(reply.Result==Status.Auth||reply.Result==Status.Quota||++talkFailures>=3){
                var next=talk.Copy();
                next.Enabled=false;
                SaveTalk(next,reply.Result==Status.Auth||reply.Result==Status.Quota?reply.Result:Status.Stopped);
                SyncStudio();
            }else nextTalk=now+Math.Max(talk.Interval,300*talkFailures);
            return;
        }
        talkFailures=0;talkStatus=Status.None;
        talkSpeaker=job.Speaker;
        hideTalkAt=now+talk.Hold;
        DismissTalk();
        talkBubble=new TalkBubble(reply.Line);
    }

    bool TalkAvailable(){return packRegistered&&(!hideFromCapture||privacyReady);}
    bool TalkBlocked(){
        return paused||legacy||shuttingDown||!started||!ready||!TalkAvailable()||packSleep||packLocked||
            studio.Visible||PanelOpen||fullscreen||gameHidden||menuOpen||systemMenu||
            giving!=null||packDrop!=null||offerWaiting;
    }
    Point TalkHead(){
        Partner role=DesktopRole;
        if(role.Kind==Partner.Cat)
            return new Point(area.Left+(int)Math.Round(kitten.x),area.Top+(int)Math.Round(kitten.y-78*scale*dpi));
        // The companion engine, including both halves of a duo, already uses
        // virtual-screen coordinates. Only the solo cat is monitor-relative.
        if(role.Duo&&talkSpeaker==0){
            Vec foot=companions.Duet.CatFoot;
            return new Point((int)Math.Round(foot.X),(int)Math.Round(foot.Y-78*companions.Unit));
        }
        int index=role.Group?companions.Actors.Count/2:0;
        var actor=companions.Actors.Actor(index);
        Vec at=actor.Foot;
        double rise=(actor.EyeHeight+18)*companions.Unit+actor.Read().Height;
        return new Point((int)Math.Round(at.X),(int)Math.Round(at.Y-rise));
    }
    void StopUnavailableTalk(){
        var off=talk.Copy();off.Enabled=false;
        SaveTalk(off,Status.Unavailable);
        SyncStudio();
    }
    void TickTalk(Input input,byte alpha){
        if(test||!talk.Enabled)return;
        if(!TalkAvailable()){StopUnavailableTalk();return;}
        if(TalkBlocked()){ParkTalk(false);return;}
        double now=input.time;
        if(nextTalk<=0)nextTalk=now+talk.Interval;
        if(talkBubble==null&&(talkRequest!=null||now<nextTalk))return;
        if(alpha==0||input.obscured||input.noPointer||input.textPointer||input.dragging||
            input.menu||input.grab||input.precision||input.leftHeld||guide.Alpha<255||
            (DesktopRole.Kind!=Partner.Cat&&companions.Actors.Count==0)){
            DismissTalk();
            return;
        }
        if(talkBubble!=null){
            try{
                if(now>=hideTalkAt)DismissTalk();
                else if(!talkBubble.ShowAt(TalkHead(),input.pointer,pocketArea,dpi,alpha,hideFromCapture))
                    StopUnavailableTalk();
            }catch(System.ComponentModel.Win32Exception){StopUnavailableTalk();}
            catch(System.Runtime.InteropServices.ExternalException){StopUnavailableTalk();}
            catch(ArgumentException){StopUnavailableTalk();}
            return;
        }
        // No timer or polling while disabled. Do not accumulate missed slots.
        if(now>=nextTalk&&talkRequest==null){
            nextTalk=now+talk.Interval;
            long idle=PackIdleTime();
            if(idle<0||idle>300000||IsFullscreen())return;
            if(DesktopRole.Duo)talkSpeaker=1-talkSpeaker;
            SendTalk(new CompanionTalk.Request(talk,false,DesktopRole,talkSpeaker,lang));
        }
    }
}
#endif
