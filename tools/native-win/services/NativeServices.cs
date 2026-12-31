#if PAW_NATIVE_STUDIO
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

partial class DesktopCat
{
    // These paths run before WinForms, catalog startup or construction of a
    // DesktopCat. Neither an update check nor a schedule query needs a window.
    static int NativeServiceStart(){
        switch(NativeAction){
            case "auto-update":
                if(NativeOffline||!NativeUpdatesAllowed())return 0;
                return NativeDailyUpdate(DateTime.UtcNow,NativeQueryUpdates);
            case "ai-status":
                return NativeTalkStatus();
            case "local-ai":
                if(NativeOffline||NativePaused)return 46;
                return NativeTalkStatus()==44?44:-1;
#if PAW_NATIVE_STUDIO_CHECKS
            case "service-checks":
                Directory.CreateDirectory(NativeProfile);
                return -1;
#endif
            default:return 64;
        }
    }
    static bool NativeUpdatesAllowed(){
        return Environment.GetEnvironmentVariable("PAWCURSOR_DISABLE_UPDATES")!="1"&&
            String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PAW_DISABLE_UPDATES"))&&
            String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PAWCURSOR_PACK_TEST_DIR"))&&
            String.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
    }
    // Editor preferences are sometimes minutes older than a scheduled check.
    // Serialize just the read/modify/write, never a network operation.
    static bool NativeUpdateSettings(Func<UpdatePreferences,bool> change){
        using(var gate=new Mutex(false,NativePrefix+"UpdateSettings")){
            try{if(!gate.WaitOne(1000))return false;}
            catch(AbandonedMutexException){}
            try{
                var current=new UpdatePreferences(NativeProfile);
                if(!change(current))return false;
                current.Save();
                return current.Saved;
            }finally{gate.ReleaseMutex();}
        }
    }
    static void NativeSavePreferences(UpdatePreferences editor){
        editor.Saved=NativeUpdateSettings(delegate(UpdatePreferences current){
            current.Automatic=editor.Automatic;
            current.Source=editor.Source;
            editor.LastAttempt=current.LastAttempt;
            return true;
        });
    }
    static int NativeDailyUpdate(DateTime now,Func<int,UpdateOffer> check){
        try{
            int source=0;
            if(nativeParent.HasExited||!NativeUpdateSettings(delegate(UpdatePreferences p){
                // A future stamp means the clock was corrected. Recover on
                // this attempt, then resume the usual rolling 24-hour limit.
                if(!p.Due(now))return false;
                source=p.Preferred;
                p.LastAttempt=now.Ticks;
                return true;
            }))return 0;
            // Persist the slot before starting the request. Failure, cancellation
            // and restarts must not cause another attempt in the same 24 hours.
            var offer=check(source);
            if(offer==null||nativeParent.HasExited)return 0;
            var current=new UpdatePreferences(NativeProfile);
            if(!current.Automatic||current.Preferred!=source)return 0;
            bool companions=offer.IsCompanion&&offer.Available;
            bool app=offer.AppAvailable||(!offer.IsCompanion&&offer.Available);
            return NativeOfferCode(app,companions);
        }catch(Exception){return 0;} // Background checks never interrupt the user.
    }
    static int NativeOfferCode(bool app,bool companions){
        return companions?(app?32:31):(app?30:0);
    }
    static UpdateOffer NativeQueryUpdates(int source){
        if(NativeOffline||!NativeUpdatesAllowed()||nativeParent.HasExited)return null;
        var catalog=new CompanionLibrary(Path.Combine(NativeProfile,"Companions")){ReadOnlyScan=true};
        using(var cancel=new CancellationTokenSource()){
            var token=cancel.Token;
            var read=Task.Run(()=>new UpdateService(catalog).Check(1,UpdateKey,AppVersion,source,token));
            while(!read.Wait(200)){
                if(nativeParent.HasExited){cancel.Cancel();return null;}
            }
            return read.Result;
        }
    }
}
#endif
