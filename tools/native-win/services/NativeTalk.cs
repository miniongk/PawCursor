#if PAW_NATIVE_STUDIO
using System;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using Status=CompanionTalk.Status;

partial class DesktopCat
{
    // The host owns a manual-reset veto across UI lifetimes. Older hosts do
    // not provide one, so a local, empty marker independently vetoes stale
    // consent when the encrypted record is locked or could not be replaced.
    static string NativeTalkMarker{get{return Path.Combine(NativeProfile,"talk-v1.off");}}
    static bool NativeTalkRevoked(){
        try{
            EventWaitHandle gate;
            if(EventWaitHandle.TryOpenExisting(NativePrefix+"AiOff",out gate))
                using(gate)if(gate.WaitOne(0))return true;
            File.GetAttributes(NativeTalkMarker);
            return true;
        }catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        catch(Exception){return true;}
    }
    static CompanionTalk.Config NativeLoadTalk(string file){
        var cfg=CompanionTalk.Load(file);
        if(cfg.Enabled&&NativeTalkRevoked())cfg.Enabled=false;
        return cfg;
    }
    static void NativeRevokeTalk(){
        try{NativeNotify("AiOff");}catch(Exception){}
        // CreateNew never overwrites or follows an existing marker. A failed
        // marker write must not prevent disabling/deleting the record itself.
        try{using(File.Open(NativeTalkMarker,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){}}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void NativeConfirmTalk(){
        // Only an explicit off -> on click with a successful DPAPI save can
        // reach this point. Opening a window or editing a delay never does.
        try{
            File.Delete(NativeTalkMarker);
            EventWaitHandle gate;
            if(EventWaitHandle.TryOpenExisting(NativePrefix+"AiOff",out gate))
                using(gate)gate.Reset();
            if(!NativeTalkRevoked())return;
        }catch(Exception){}
        NativeRevokeTalk();
        var disabled=talk.Copy();
        disabled.Enabled=false;
        SaveTalk(disabled,Status.Storage);
    }
    static int NativeTalkCode(CompanionTalk.Config c){
        int index=Array.IndexOf(CompanionTalk.Intervals,c.Interval);
        return c.Enabled&&c.Ready&&index>=0?40+index:44;
    }
    static int NativeTalkStatus(){
        if(NativeTalkRevoked())return 44;
        try{return NativeTalkCode(CompanionTalk.Load(Path.Combine(NativeProfile,"talk-v1.dat")));}
        catch(Exception){return 44;}
    }

    // The mapping contains only coordinates and presentation state. In
    // particular, no request, response, identity or endpoint crosses IPC.
    MemoryMappedFile nativeTalkMap;
    MemoryMappedViewAccessor nativeTalkView;
    struct TalkPosition{
        internal Point Head,Mouse;
        internal Rectangle Work;
        internal float Dpi;
        internal byte Alpha;
    }
    static bool NativeCoordinate(int v){return v>=-1000000&&v<=1000000;}
    int NativePosition(out TalkPosition pos){
        pos=default(TalkPosition);
        var view=nativeTalkView;
        if(view==null||nativeParent.HasExited||paused||packLocked||packSleep||shuttingDown)return 0;
        for(int attempt=0;attempt<5;attempt++){
            int seq=view.ReadInt32(0);
            if((seq&1)!=0){Thread.Yield();continue;}
            Thread.MemoryBarrier();
            int state=view.ReadInt32(4);
            pos.Head=new Point(view.ReadInt32(8),view.ReadInt32(12));
            pos.Mouse=new Point(view.ReadInt32(16),view.ReadInt32(20));
            pos.Work=new Rectangle(view.ReadInt32(24),view.ReadInt32(28),view.ReadInt32(32),view.ReadInt32(36));
            int dpi96=view.ReadInt32(40),alpha=view.ReadInt32(44);
            Thread.MemoryBarrier();
            if(view.ReadInt32(0)!=seq)continue;
            if(state==2)return 2;
            if(state!=1||alpha<1||alpha>255||dpi96<48||dpi96>768||
                !NativeCoordinate(pos.Head.X)||!NativeCoordinate(pos.Head.Y)||
                !NativeCoordinate(pos.Mouse.X)||!NativeCoordinate(pos.Mouse.Y)||
                !NativeCoordinate(pos.Work.X)||!NativeCoordinate(pos.Work.Y)||
                pos.Work.Width<1||pos.Work.Width>1000000||pos.Work.Height<1||pos.Work.Height>1000000)return 0;
            pos.Dpi=dpi96/96f;pos.Alpha=(byte)alpha;
            return 1;
        }
        return 0;
    }
    bool NativeStillEnabled(CompanionTalk.Config expected=null){
        if(expected==null)expected=talk;
        try{
            var active=NativeLoadTalk(talkFile);
            return active.Enabled&&active.Key==expected.Key&&active.Model==expected.Model&&active.Url==expected.Url&&
                active.Hold==expected.Hold&&active.Interval==expected.Interval;
        }catch(Exception){return false;}
    }
    bool NativeStartTalking(){
        nativeResult=46;
        if(NativeTalkCode(talk)==44||NativeTalkRevoked()){nativeResult=44;return false;}
        try{
            nativeTalkMap=MemoryMappedFile.OpenExisting(NativePrefix+"Talk",MemoryMappedFileRights.Read);
            nativeTalkView=nativeTalkMap.CreateViewAccessor(0,48,MemoryMappedFileAccess.Read);
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        TalkPosition pos;
        if(NativePosition(out pos)!=1)return false;
#if !PAW_NATIVE_STUDIO_CHECKS
        long idle=PackIdleTime();
        if(idle<0||idle>300000||IsFullscreen(pos.Mouse))return false;
#endif
        // Session notifications protect pending requests without starting a
        // second reward clock. The actual bubble enforces exclusion again.
        packRegistered=WTSRegisterSessionNotification(Handle,0);
        privacyReady=!hideFromCapture||Pocket.Native.CaptureExclusion(Handle,true);
        if(!TalkAvailable()||!NativeStillEnabled()||NativePosition(out pos)!=1)return false;
        talkSpeaker=DesktopRole.Duo?Math.Max(0,nativeSpeaker):0;
        var job=new CompanionTalk.Request(talk,CompanionTalk.RequestKind.Automatic,DesktopRole,talkSpeaker,lang);
#if PAW_NATIVE_STUDIO_CHECKS
        talkRequest=job;
#else
        if(NativeOffline)return false;
        SendTalk(job);
#endif
        return talkRequest==job;
    }
    void NativeDisableTalk(Status error){
        nativeResult=44;
        if(!NativeStillEnabled())return;
        var next=talk.Copy();
        next.Enabled=false;
        SaveTalk(next,error);
    }
    void NativeFinishTalk(CompanionTalk.Request job,CompanionTalk.Reply reply){
        TalkPosition pos;
        if(job.Manual||!job.Role.Equals(DesktopRole)||job.Lang!=lang||NativePosition(out pos)==0||!NativeStillEnabled())return;
        if(reply.Result!=Status.Connected){
            if(reply.Result==Status.Auth||reply.Result==Status.Quota)NativeDisableTalk(reply.Result);
            else if(nativeFailures>=2)NativeDisableTalk(Status.Stopped);
            else nativeResult=45;
            return;
        }
        QueueTalkBubble(reply.Line,clock.Elapsed.TotalSeconds);
        timer.Interval=16;
    }
    bool NativeTalkFrame(){
        TalkPosition pos;
        int state=NativePosition(out pos);
        if(state==0){ParkTalk(true);return false;}
        if(talkRequest!=null&&NativeTalkRevoked()){nativeResult=44;ParkTalk(true);return false;}
        if(talkRequest!=null)return true;
        if(talkBubble==null)return false;
        double now=clock.Elapsed.TotalSeconds;
        if(now>=(hideTalkAt>0?hideTalkAt:showTalkBy)||(state!=1&&hideTalkAt>0)){
            DismissTalk();return false;
        }
        if(state==2)return true;
        if(hideTalkAt==0)hideTalkAt=now+talk.Hold;
        try{
            if(talkBubble.ShowAt(pos.Head,pos.Mouse,pos.Work,pos.Dpi,pos.Alpha,hideFromCapture)){
                nativeResult=NativeTalkCode(talk);
                return true;
            }
        }catch(System.ComponentModel.Win32Exception){}
        catch(System.Runtime.InteropServices.ExternalException){}
        catch(ArgumentException){}
        NativeDisableTalk(Status.Unavailable);
        return false;
    }
    void NativeStopTalking(){
        ParkTalk(true);
        if(packRegistered&&IsHandleCreated)WTSUnRegisterSessionNotification(Handle);
        packRegistered=false;
        if(nativeTalkView!=null){nativeTalkView.Dispose();nativeTalkView=null;}
        if(nativeTalkMap!=null){nativeTalkMap.Dispose();nativeTalkMap=null;}
    }
}
#endif
