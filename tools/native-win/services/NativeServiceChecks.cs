#if PAW_NATIVE_STUDIO_CHECKS
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using Status=CompanionTalk.Status;

partial class DesktopCat
{
    void NativeServiceChecks(){
        NativeRequire(NativeOffline&&NativeAction=="service-checks"&&companionPacks==null&&
            rewardClock==null&&updates==null&&updateDelay==null,"unexpected worker initialization");
        CheckNativeStartup();
        CheckNativeLegacy();
        CheckNativeSchedule();
        CheckNativeSpeech();
        NativeRequire(companionPacks==null&&rewardClock==null&&!packRegistered&&
            talkRequest==null&&talkBubble==null,"service still active");
        nativeResult=0;
    }
    void CheckNativeLegacy(){
        var sample=Path.Combine(NativeProfile,"previous");
        var local=Path.Combine(NativeProfile,"test-destination.txt");
        Directory.CreateDirectory(sample);
        const string row="1,1,35,0,3,1,4,1,0,2,1,1,1,1,2,2,1,0";
        foreach(string leaf in new[]{"options.txt","options-independent.txt","settings.txt"}){
            var previous=Path.Combine(sample,leaf);
            File.WriteAllText(previous,row);
            NativeRequire(NativePriorOptions(local,sample)==previous,"wrong legacy priority");
            var fields=NativeOptionFields(row,previous,local);
            NativeRequire(fields.Length==(leaf=="settings.txt"?9:4),"legacy permissions were imported");
        }
        NativeRequire(NativeOptionsSource(local)==local&&!NativeCursorExists(@"\\example.invalid\cursor",true),
            "isolated or worker profile consulted a previous installation");
        File.WriteAllText(local,row);
        NativeRequire(NativePriorOptions(local,sample)==local&&NativeOptionFields(row,local,local).Length==18,
            "current profile did not win");
    }
    void CheckNativeStartup(){
        // An isolated shell-link folder. Never touch the real Windows
        // startup directory, navigate, execute the target or launch MSI.
        var fake=Path.Combine(NativeProfile,"test startup");
        string target=Path.Combine(NativeProfile,"PawCursor.exe");
        File.WriteAllBytes(target,new byte[0]);
        var startup=new WindowsStartup(fake,target,Profile,ProductLabel,delegate{return false;},delegate{throw new Exception();});
        NativeRequire(startup.Change(startup.Read(),true)==WindowsStartup.Result.Done&&
            startup.Read().State==WindowsStartup.LinkState.Current&&startup.Read().Target==target,"invalid startup target");
        NativeRequire(startup.Change(startup.Read(),false)==WindowsStartup.Result.Done,"startup toggle");
        string cache=new UpdatePreferences(NativeProfile).CacheRoot;
        string installer=Path.Combine(cache,"PawCursor-test.msi");
        var cmd=InstallerCommand(cache,installer);
        NativeRequire(cmd.FileName==Path.Combine(Environment.SystemDirectory,"msiexec.exe")&&
            cmd.Arguments=="/i \""+installer+"\""&&!cmd.UseShellExecute,"installer path");
        bool blocked=false;
        try{InstallerCommand(cache,Path.Combine(NativeProfile,"forbidden.msi"));}catch(InvalidDataException){blocked=true;}
        NativeRequire(blocked,"installer outside cache");
        NativeRequire(NativeHostState.TrustedDate(20270101,86399000,500,1499)==new DateTime(2027,1,1,23,59,59,999)&&
            !NativeHostState.TrustedDate(20270101,86399000,500,1500).HasValue&&
            !NativeHostState.TrustedDate(20270101,86399000,500,200).HasValue&&
            !NativeHostState.TrustedDate(20270229,0,500,500).HasValue,"clock rollover guard");
    }
    void CheckNativeSchedule(){
        int attempts=0,used=0;
        var now=new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc);
        Func<int,UpdateOffer> check=delegate(int source){
            attempts++;used=source;
            return new UpdateOffer(UpdateKey,"2.7.1","sample","",1,true,source);
        };
        var prefs=new UpdatePreferences(NativeProfile){Source=UpdateFeed.GitHub};
        NativeSavePreferences(prefs);
        NativeRequire(NativeDailyUpdate(now,check)==30&&used==UpdateFeed.GitHub,"app update missing");
        prefs.Source=UpdateFeed.Gitee; // A Studio page opened before that check.
        NativeSavePreferences(prefs);
        NativeRequire(NativeDailyUpdate(now.AddHours(24).AddSeconds(-1),check)==0&&attempts==1,"double daily check");
        NativeRequire(NativeDailyUpdate(now.AddDays(1),check)==30&&attempts==2&&used==UpdateFeed.Gitee,"mirror selection");
        prefs.Automatic=false;
        NativeSavePreferences(prefs);
        NativeRequire(NativeDailyUpdate(now.AddDays(3),check)==0&&attempts==2,"automatic checks disabled");
        prefs.Automatic=true;
        NativeSavePreferences(prefs);
        NativeRequire(NativeDailyUpdate(now.AddDays(3),delegate{throw new IOException();})==0&&
            NativeDailyUpdate(now.AddDays(3),check)==0&&attempts==2,"failed daily retry");
        NativeRequire(NativeDailyUpdate(now,check)==30&&new UpdatePreferences(NativeProfile).LastAttempt==now.Ticks&&
            NativeDailyUpdate(now,check)==0&&attempts==3,"future stamp did not reset the update budget");
        NativeRequire(NativeOfferCode(false,true)==31&&NativeOfferCode(true,true)==32&&
            NativeOfferCode(false,false)==0,"release channels");
    }
    void CheckNativeSpeech(){
        NativeRequire(NativeTalkStatus()==44,"unexpected initial consent");
        talk=CompanionTalk.Config.Connection("https://example.invalid/v1","fixture","dummy-only-test");
        talk.Enabled=true;
        for(int i=0;i<CompanionTalk.Intervals.Length;i++){
            talk.Interval=CompanionTalk.Intervals[i];
            CompanionTalk.Save(talkFile,talk);
            NativeRequire(NativeTalkStatus()==40+i,"wrong speech interval");
        }
        talk.Interval=300;
        CompanionTalk.Save(talkFile,talk);
        using(var mapping=MemoryMappedFile.CreateNew(NativePrefix+"Talk",48))
        using(var view=mapping.CreateViewAccessor()){
            // Virtual work area well outside the visible monitors.
            var row=new[]{2,1,-25700,-25700,-25600,-25800,-26000,-26000,800,600,96,255};
            view.WriteArray(0,row,0,row.Length);
            NativeRequire(NativeStartTalking()&&talkRequest!=null,"speech startup");
            view.Write(4,2);
            FinishTalk(talkRequest,new CompanionTalk.Reply{Result=Status.Connected,Line="hello"});
            NativeRequire(NativeTalkFrame()&&hideTalkAt==0,"bubble cannot interrupt selection");
            view.Write(4,1);
            NativeRequire(NativeTalkFrame()&&hideTalkAt>0&&nativeResult==41,"bubble not shown");
            view.Write(8,-25500);view.Write(40,144);
            TalkPosition p;
            NativeRequire(NativePosition(out p)==1&&p.Head.X==-25500&&p.Dpi==1.5f&&
                NativeTalkFrame(),"moving bubble on second display");
            view.Write(4,2);
            NativeRequire(!NativeTalkFrame()&&talkBubble==null,"bubble remained visible while typing");
            NativeStopTalking();
            view.Write(4,1);
            NativeRequire(NativeStartTalking(),"cannot restart");
            view.Write(4,0);
            NativeRequire(!NativeTalkFrame()&&talkRequest==null&&nativeResult==46,"did not cancel request");
            NativeStopTalking();
            view.Write(4,1);
            view.Write(0,3);
            NativeRequire(!NativeStartTalking(),"torn motion frame");
            NativeStopTalking();
            view.Write(0,4);
            for(int i=0;i<3;i++){
                nativeFailures=i;
                NativeRequire(NativeStartTalking(),"expected retry");
                FinishTalk(talkRequest,new CompanionTalk.Reply{Result=Status.Timeout});
                NativeRequire(nativeResult==(i==2?44:45),"bad retry limit");
                NativeStopTalking();
            }
            NativeRequire(NativeTalkStatus()==44,"retries did not stop");
            foreach(var error in new[]{Status.Auth,Status.Quota}){
                talk.Enabled=true;
                CompanionTalk.Save(talkFile,talk);
                nativeFailures=0;
                NativeRequire(NativeStartTalking(),"expected request");
                FinishTalk(talkRequest,new CompanionTalk.Reply{Result=error});
                NativeRequire(NativeTalkStatus()==44,"auth or quota did not stop");
                NativeStopTalking();
            }
            talk.Enabled=true;
            CompanionTalk.Save(talkFile,talk);
            NativeRequire(NativeStartTalking(),"expected request before profile edit");
            var changed=talk.Copy();
            changed.Hold=8;
            CompanionTalk.Save(talkFile,changed);
            FinishTalk(talkRequest,new CompanionTalk.Reply{Result=Status.Quota});
            NativeRequire(NativeTalkStatus()==41&&CompanionTalk.Load(talkFile).Hold==8,"stale consent overwrite");
            NativeStopTalking();
            CheckNativeRevocation();
        }
    }
    void CheckNativeRevocation(){
        // service-checks is an offline-only build in a new profile. Its
        // requests are inert objects, never sent even on assertion failure.
        var saved=CompanionTalk.Load(talkFile);
        using(var gate=NativeEvent("AiOff",true)){
            NativeRequire(!gate.WaitOne(0)&&!NativeTalkRevoked(),"unexpected prior veto");
            talk=saved.Copy();
            NativeRequire(NativeStartTalking(),"expected pending request before revocation");
            gate.Set();
            NativeRequire(!NativeTalkFrame()&&talkRequest==null&&nativeResult==44,"pending request not cancelled");
            NativeStopTalking();
            NativeRequire(!NativeStartTalking()&&!NativeStillEnabled(saved)&&NativeTalkStatus()==44,
                "session veto ignored");
            packRegistered=privacyReady=true;
            try{
                talk=NativeLoadTalk(talkFile);
                NativeRequire(talk.Ready&&!talk.Enabled,"stale UI consent");
                ChangeTalk("talkOn",0);
                NativeRequire(talk.Enabled&&!gate.WaitOne(0)&&NativeTalkStatus()==41,"explicit enable");
                foreach(string command in new[]{"talkOn","talkForget"}){
                    using(File.Open(talkFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
                        ChangeTalk(command,0);
                        NativeRequire(!talk.Enabled&&talkStatus==Status.Storage&&gate.WaitOne(0)&&
                            new FileInfo(NativeTalkMarker).Length==0&&CompanionTalk.Load(talkFile).Enabled&&
                            NativeTalkStatus()==44&&!NativeStillEnabled(saved),"locked revoke "+command);
                        talk=NativeLoadTalk(talkFile);
                        NativeRequire(!talk.Enabled,"locked consent visible on reopen");
                        ChangeTalk("talkOn",0);
                        NativeRequire(!talk.Enabled&&gate.WaitOne(0)&&NativeTalkStatus()==44,
                            "failed enable lifted veto");
                    }
                    using(File.Open(NativeTalkMarker,FileMode.Open,FileAccess.Read,FileShare.Read)){
                        ChangeTalk("talkOn",0);
                        NativeRequire(!talk.Enabled&&gate.WaitOne(0)&&!CompanionTalk.Load(talkFile).Enabled&&
                            NativeTalkStatus()==44,"failed marker cleanup left active consent");
                    }
                    ChangeTalk("talkOn",0);
                    NativeRequire(talk.Enabled&&!gate.WaitOne(0)&&!File.Exists(NativeTalkMarker)&&
                        NativeTalkStatus()==41,"failed to restore after "+command);
                }
                ChangeTalk("talkOn",0);
                NativeRequire(!CompanionTalk.Load(talkFile).Enabled&&gate.WaitOne(0),"ordinary disable");
                ChangeTalk("talkHold",1);
                NativeRequire(gate.WaitOne(0)&&NativeTalkStatus()==44,"duration re-enabled schedule");
                ChangeTalk("talkOn",0);
                ChangeTalk("talkForget",0);
                NativeRequire(!talk.Ready&&!File.Exists(talkFile)&&gate.WaitOne(0),"ordinary forget");
                saved.Enabled=false;
                SaveTalk(saved,Status.Connected);
                NativeRequire(gate.WaitOne(0)&&NativeTalkStatus()==44,"manual probe lifted veto");
                ChangeTalk("talkOn",0);
                NativeRequire(talk.Enabled&&!gate.WaitOne(0)&&NativeTalkStatus()==41,"explicit final restore");
            }finally{packRegistered=privacyReady=false;}
        }
    }
}
#endif
