#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using Pocket;
#if !PAW_NATIVE_SCENE
using Status=CompanionTalk.Status;
using TalkKind=CompanionTalk.RequestKind;

partial class DesktopCat
{
    CompanionTalk.Config talk=new CompanionTalk.Config();
    string talkFile;
    Status talkStatus;
    string talkSample="";
    CompanionTalk.Request talkRequest;
    TalkBubble talkBubble;
    double nextTalk,showTalkBy,hideTalkAt;
    int talkFailures,talkSpeaker;

    void ConnectTalk(){
        studio.TalkChange+=ChangeTalk;
        studio.CheckTalk+=ProbeTalk;
        studio.VisibleChanged+=delegate{ParkTalk(!studio.Visible);};
        if(test)return;
        talkFile=Path.Combine(Path.GetDirectoryName(config),"talk-v1.dat");
#if PAW_NATIVE_STUDIO
        try{talk=NativeLoadTalk(talkFile);}
#else
        try{talk=CompanionTalk.Load(talkFile);}
#endif
        catch(Exception){talkStatus=Status.Storage;}
    }

    void DismissTalk(){
        showTalkBy=hideTalkAt=0;
        if(talkBubble!=null){talkBubble.Dispose();talkBubble=null;}
    }
    void ClearTalkSample(){
        if(talkSample.Length==0)return;
        talkSample="";
        talkStatus=Status.None;
    }
    void ParkTalk(bool cancelManual){
        DismissTalk();
        nextTalk=0;
        if(cancelManual)ClearTalkSample();
        var previous=talkRequest;
        if(previous==null||(!cancelManual&&previous.Manual))return;
        // Invalidate first. An already queued UI callback must have no effect.
        talkRequest=null;
        previous.Cancel();
        if(previous.Manual)talkStatus=Status.None;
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
#if PAW_NATIVE_STUDIO
            if(talk.Enabled)NativeRevokeTalk();
#endif
            if(talk.Enabled)try{File.Delete(talkFile);}catch(IOException){}catch(UnauthorizedAccessException){}
            talk.Enabled=false;
            talkStatus=Status.Storage;
        }
    }
    void ChangeTalk(string key,int index){
        if(shuttingDown||talkFile==null)return;
        if(key=="talkClear"){
            ClearTalkSample();
            return;
        }else if(key=="talkTry"){
            if(!talk.Ready||!CanTestTalk())return;
            ClearTalkSample();
            talkStatus=Status.Checking;
            SendTalk(new CompanionTalk.Request(talk,TalkKind.Preview,DesktopRole,talkSpeaker,lang));
        }else if(key=="talkCancel"){
            if(talkRequest==null||!talkRequest.Manual)return;
            ParkTalk(true);
        }else if(key=="talkForget"){
#if PAW_NATIVE_STUDIO
            NativeRevokeTalk();
#endif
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
#if PAW_NATIVE_STUDIO
            if(key=="talkOn"&&!next.Enabled)NativeRevokeTalk();
#endif
            SaveTalk(next,Status.None);
#if PAW_NATIVE_STUDIO
            if(key=="talkOn"&&next.Enabled&&talk.Enabled&&talkStatus==Status.None)NativeConfirmTalk();
#endif
        }
        SyncStudio();
    }

    bool CanTestTalk(){
        return !test&&!shuttingDown&&talkRequest==null&&studio.Visible&&!packLocked&&!packSleep;
    }
    void ProbeTalk(string address,string model,string key){
        if(talk.Ready||!CanTestTalk())return;
        // Only a newly entered key can be tested. Existing credentials never go
        // back to an editor, even when the model or host looks identical.
        var candidate=CompanionTalk.Config.Connection(address,model,key);
        if(candidate==null){talkStatus=Status.Invalid;SyncStudio();return;}
        talkStatus=Status.Checking;
        SendTalk(new CompanionTalk.Request(candidate,TalkKind.Connect,default(Partner),0,lang));
        SyncStudio();
    }
    void SendTalk(CompanionTalk.Request job){
#if PAW_NATIVE_STUDIO
        if(NativeOffline){talkStatus=Status.Unavailable;SyncStudio();return;}
#endif
        if(talkRequest!=null)return;
        talkRequest=job;
        ThreadPool.QueueUserWorkItem(delegate{
#if PAW_NATIVE_STUDIO
            // The executor may have waited in the queue while consent was
            // revoked. Explicit previews and connection tests remain manual.
            var reply=!job.Manual&&!NativeStillEnabled(job.Settings)
                ?new CompanionTalk.Reply{Result=Status.Unavailable}:job.Send();
#else
            var reply=job.Send();
#endif
            try{BeginInvoke((Action)delegate{FinishTalk(job,reply);});}
            catch(InvalidOperationException){} // The owner has already exited.
        });
    }
    void FinishTalk(CompanionTalk.Request job,CompanionTalk.Reply reply){
        if(talkRequest!=job||shuttingDown||IsDisposed||Disposing)return;
        talkRequest=null;
#if PAW_NATIVE_STUDIO
        if(NativeWorker){NativeFinishTalk(job,reply);return;}
#endif
        if(job.Manual){
            if(!studio.Visible||packSleep||packLocked){talkStatus=Status.None;return;}
            talkStatus=reply.Result;
            if(job.Kind==TalkKind.Preview){
                // An explicit trial cannot rewrite credentials or consent, affect
                // scheduled failures, or leave a pending bubble on the desktop.
                talkSample=reply.Result==Status.Connected?reply.Line:"";
            }else if(reply.Result==Status.Connected)SaveTalk(job.Settings,Status.Connected);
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
        QueueTalkBubble(reply.Line,now);
    }

    bool TalkAvailable(){return packRegistered&&(!hideFromCapture||privacyReady);}
    bool TalkBlocked(){
        return paused||legacy||shuttingDown||!started||!ready||!TalkAvailable()||packSleep||packLocked||
            studio.Visible||PanelOpen||fullscreen||gameHidden||menuOpen||systemMenu||
            giving!=null||packDrop!=null;
    }
#else
partial class DesktopCat
{
    int talkSpeaker;
    internal bool TalkAnchor(int speaker,out Point p) {
        p=Point.Empty;
        if(DesktopRole.Kind!=Partner.Cat && companions.Actors.Count==0)return false;
        talkSpeaker=speaker;
        p=TalkHead();
        return true;
    }
#endif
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
#if !PAW_NATIVE_SCENE
    void StopUnavailableTalk(){
        var off=talk.Copy();off.Enabled=false;
        SaveTalk(off,Status.Unavailable);
        SyncStudio();
    }
    void QueueTalkBubble(string line,double now){
        DismissTalk();
        talkBubble=new TalkBubble(line);
        showTalkBy=now+15;
    }
    // A reply can arrive in the middle of a click or selection. Wait briefly
    // for the first clear frame, but never replay a line already shown.
    bool PrepareTalkFrame(Input input,byte alpha){
        double now=input.time;
        if(nextTalk<=0)nextTalk=now+talk.Interval;
        if(talkBubble==null&&(talkRequest!=null||now<nextTalk))return false;
        if(talkBubble!=null&&now>=(hideTalkAt>0?hideTalkAt:showTalkBy)){
            DismissTalk();
            return false;
        }
        if(alpha==0||input.obscured||input.noPointer||input.textPointer||input.dragging||
            input.menu||input.grab||input.precision||input.leftHeld||guide.Alpha<255||
            (DesktopRole.Kind!=Partner.Cat&&companions.Actors.Count==0)){
            if(hideTalkAt>0)DismissTalk();
            return false;
        }
        if(talkBubble!=null&&hideTalkAt==0)hideTalkAt=now+talk.Hold;
        return true;
    }
    void TickTalk(Input input,byte alpha){
        if(test||!talk.Enabled)return;
        if(!TalkAvailable()){StopUnavailableTalk();return;}
        if(TalkBlocked()){ParkTalk(false);return;}
        if(!PrepareTalkFrame(input,alpha))return;
        if(talkBubble!=null){
            try{
                if(!talkBubble.ShowAt(TalkHead(),input.pointer,pocketArea,dpi,alpha,hideFromCapture))
                    StopUnavailableTalk();
            }catch(System.ComponentModel.Win32Exception){StopUnavailableTalk();}
            catch(System.Runtime.InteropServices.ExternalException){StopUnavailableTalk();}
            catch(ArgumentException){StopUnavailableTalk();}
            return;
        }
        // No timer or polling while disabled. Do not accumulate missed slots.
        double now=input.time;
        if(now>=nextTalk&&talkRequest==null){
            nextTalk=now+talk.Interval;
            long idle=PackIdleTime();
            if(idle<0||idle>300000||IsFullscreen())return;
            if(DesktopRole.Duo)talkSpeaker=1-talkSpeaker;
            SendTalk(new CompanionTalk.Request(talk,TalkKind.Automatic,DesktopRole,talkSpeaker,lang));
        }
    }
#endif
}
#endif
