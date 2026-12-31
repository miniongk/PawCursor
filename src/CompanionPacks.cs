#if PAW_CARD_LAB
using System;
using System.IO;
using System.Globalization;

// The ledger only records earned packs. A pack is spent by the existing
// atomic five-card write, never by showing a prompt or opening Studio.
// A pending fan already has its five rows and can always be resumed.
internal enum PackPhase { Checking, Offline, Behind, Waiting, Counting, Paused, Full, Error }

internal sealed class CompanionPacks
{
    internal const int DailyLimit=4;
    internal const int FullDays=60;
    internal const int Goal=DailyLimit*FullDays;
    internal const int Minute=60000;
    internal const int IdleLimit=10*Minute;
    internal const int MaxStep=15000;
    internal static readonly int[] Minutes={0,20,60,120};
    static readonly int[] OldMinutes={0,60,180,360};

    readonly string folder;
    readonly PackJournal journal;
    DateTime day;
    int duration,earned,issued;
    long last=-1,checkpoint,attempt;
    bool running,loaded,dirty,prompts=true,fault,checking=true,offline,behind,waiting,oldCurve;
    internal bool RetryClock;
    internal PackPhase Phase {
        get{
            if(fault)return PackPhase.Error;
            if(checking&&waiting)return PackPhase.Waiting;
            if(checking)return offline?PackPhase.Offline:PackPhase.Checking;
            if(behind)return PackPhase.Behind;
            if(waiting||earned==0)return PackPhase.Waiting;
            if(earned>=DailyLimit)return PackPhase.Full;
            return running?PackPhase.Counting:PackPhase.Paused;
        }
    }
    internal bool Prompts {get{return prompts;}}
    internal bool Ready {get{return loaded&&!fault;}}
    internal bool Error {get{return fault;}}
    internal int Today {get{return earned;}}
    internal int Elapsed {get{return duration;}}
    internal int Issued {get{return issued;}}
    internal DateTime Day {get{return day;}}
    internal int UntilSeconds {get{return earned==0||earned>=DailyLimit?0:Math.Max(1,(Minutes[earned]*Minute-duration+999)/1000);}}
    internal int UntilMinutes {get{return (UntilSeconds+59)/60;}}
    internal string Countdown {get{
        int seconds=UntilSeconds;
        return (seconds/60).ToString("00",CultureInfo.InvariantCulture)+":"+(seconds%60).ToString("00",CultureInfo.InvariantCulture);
    }}
    internal bool HasToday {get{return !checking&&!behind&&!waiting&&earned>0;}}
    internal int Balance(int opened){return loaded?Math.Max(0,issued-opened):0;}
    internal static string TimeText(int minutes){
        if(minutes<60)return minutes+" 分钟";
        return minutes/60+" 小时"+(minutes%60==0?"":" "+minutes%60+" 分钟");
    }
    internal string Status {
        get{
            switch(Phase){
                case PackPhase.Error:return "卡包进度暂时无法保存，稍后自动重试";
                case PackPhase.Checking:return "正在校准奖励时间…";
                case PackPhase.Offline:return "等待联网校时，卡包和进度已保留";
                case PackPhase.Behind:return "奖励日期尚未追上存档，进度已保留";
                case PackPhase.Waiting:return "恢复陪伴后领取见面包";
                case PackPhase.Full:return "今天的 4 包已领满，明天见";
                case PackPhase.Paused:return "计时已暂停，距下一包还有 "+Countdown;
                default:return "距离下一包   "+Countdown;
            }
        }
    }
    internal readonly CompanionRotation Rotation;
    internal CompanionPacks(string dir){
        Rotation=new CompanionRotation(dir);
        folder=dir;journal=new PackJournal(dir);Read();
    }
    int LegacyPacks(){
        // A pre-schedule album must not start with a negative balance.
        foreach(string name in new[]{"album.v2","album.v2.bak","album.v1","album.v1.bak"}){
            string file=Path.Combine(folder,name);
            if(!File.Exists(file))continue;
            using(var s=new StreamReader(file)){
                var h=(s.ReadLine()??"").Split('|');int count;
                if(h.Length>=4&&(h[0]=="PC01"||h[0]=="PC02")&&int.TryParse(h[3],out count)&&count>=0&&count%5==0)
                    return count/5;
            }
        }
        return 0;
    }
    static bool StorageIssue(Exception ex){
        return ex is IOException||ex is UnauthorizedAccessException||ex is InvalidDataException||ex is System.Security.Cryptography.CryptographicException;
    }
    static bool Fits(int ms,int count,int[] steps){
        return ms>=steps[count-1]*Minute&&ms<=steps[DailyLimit-1]*Minute
            &&(count==DailyLimit||ms<steps[count]*Minute);
    }
    void Read(){
        try{
            string row=journal.Read();
            if(row==null)issued=LegacyPacks();
            else{
                var h=row.Split('|');DateTime stamp;int ms,n,total;
                if(h.Length!=6||(h[0]!="PCD1"&&h[0]!="PCD2")||!DateTime.TryParseExact(h[1],"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp)
                    ||!int.TryParse(h[2],out ms)||ms<0||ms>OldMinutes[DailyLimit-1]*Minute||!int.TryParse(h[3],out n)||n<1||n>DailyLimit
                    ||!int.TryParse(h[4],out total)||total<n||total>int.MaxValue-DailyLimit
                    ||(h[5]!="0"&&h[5]!="1")||!Fits(ms,n,h[0]=="PCD1"?OldMinutes:Minutes))
                    throw new InvalidDataException("卡包进度文件不完整");
                day=stamp;duration=ms;earned=n;issued=total;prompts=h[5]=="1";
                oldCurve=h[0]=="PCD1";
            }
            loaded=true;fault=false;
        }catch(Exception ex){if(!StorageIssue(ex))throw;fault=true;}
    }
    bool Write(DateTime stamp,int ms,int today,int total,bool enabled,bool old=false){
        try{
            string row=string.Join("|",old?"PCD1":"PCD2",stamp.ToString("yyyyMMdd",CultureInfo.InvariantCulture),
                ms.ToString(CultureInfo.InvariantCulture),today.ToString(CultureInfo.InvariantCulture),
                total.ToString(CultureInfo.InvariantCulture),enabled?"1":"0");
            journal.Write(row,old,total!=issued||oldCurve||enabled!=prompts);
            oldCurve=old;dirty=false;fault=false;checkpoint=last;return true;
        }catch(Exception ex){if(!StorageIssue(ex))throw;fault=true;return false;}
    }
    // Presentation has a separate receipt. Neither a missing receipt nor an
    // interrupted hand-off can affect the card ledger or generate a credit.
    int shownThrough=-1;
    string NoticeFile {get{return Path.Combine(folder,"companion-offer.v1");}}
    internal bool OfferPending {
        get{
            if(!HasToday||!Ready||!prompts)return false;
#if PAW_NATIVE_STUDIO
            return UnseenOffer;
        }
    }
    // The resident host already confirmed the pending offer before handing
    // us the journal. Showing it never creates credit or advances the day.
    internal bool StoredOffer {get{return Ready&&earned>0&&prompts&&UnseenOffer;}}
    bool UnseenOffer {
        get{
#endif
            if(shownThrough<0){
                try{
                    int seen;
                    shownThrough=File.Exists(NoticeFile)&&int.TryParse(File.ReadAllText(NoticeFile),
                        NumberStyles.None,CultureInfo.InvariantCulture,out seen)?Math.Min(issued,seen):0;
                    // Also covers an upgrade from a version with no receipt.
                    if(issued<=LegacyPacks())shownThrough=issued;
                }catch(Exception ex){if(!StorageIssue(ex))throw;shownThrough=-1;return false;}
            }
            return issued>shownThrough;
        }
    }
    internal void AcknowledgeOffer(){
        if(!loaded||issued<=0||shownThrough==issued)return;
        shownThrough=issued;
        try{Roster.AtomicWrite(NoticeFile,issued.ToString(CultureInfo.InvariantCulture));}
        catch(Exception ex){if(!StorageIssue(ex))throw;}
    }
    internal bool SetPrompts(bool on){
        if(!loaded)return false;
        if(earned>0&&!Write(day,duration,earned,issued,on,oldCurve))return false;
        prompts=on;if(!on)AcknowledgeOffer();return true;
    }
    internal void Flush(){Rotation.Flush();FlushLedger();}
    void FlushLedger(){
        if(dirty&&earned>0&&loaded)Write(day,duration,earned,issued,prompts,oldCurve);
    }
    internal void Stop(){running=false;last=-1;Rotation.Stop();FlushLedger();}
    // A verified reward date gates the ledger. Only consecutive active
    // monotonic samples advance a threshold. Never subtract calendar dates
    // to infer play time, even on reconnect, at midnight or after a restart.
    internal int Pulse(DateTime? verified,long tick,long idle,bool enabled,bool greeting=false,bool noNetwork=false){
        int added=Credit(verified,tick,idle,enabled,greeting,noNetwork);
        Rotation.Observe(Ready&&HasToday&&verified.HasValue&&verified.Value.Date==day?(DateTime?)day:null,tick,idle,enabled);
        return added;
    }
    int Credit(DateTime? verified,long tick,long idle,bool enabled,bool greeting,bool noNetwork){
        long delta=last<0?0:tick-last;last=tick;
        if(fault&&tick<attempt){running=false;return 0;}
        if(!loaded){Read();if(!loaded){running=false;attempt=tick+5000;return 0;}}
        checking=!verified.HasValue;offline=noNetwork;
        if(checking){waiting=!enabled;running=false;FlushLedger();return 0;}
        DateTime now=verified.Value;
        behind=now.Date<day;waiting=now.Date>day;
        bool today=!behind&&!waiting;
        bool can=enabled&&idle>=0&&idle<IdleLimit;
        if(!today){
            running=false;
            if(now.Date<day||!enabled||(!greeting&&(!can||idle>(long)now.TimeOfDay.TotalMilliseconds)))return 0;
            if(!Write(now.Date,0,1,issued+1,prompts)){attempt=tick+5000;return 0;}
            day=now.Date;duration=0;earned=1;issued++;running=can;waiting=false;
            return 1;
        }
        if(oldCurve){
            // Local 12 used 0/60/180/360. Convert only once and only for
            // the confirmed current day, in the same atomic write as credit.
            int ms=Math.Min(duration,Minutes[DailyLimit-1]*Minute),n=earned;
            while(n<DailyLimit&&ms>=Minutes[n]*Minute)n++;
            int owed=n-earned;
            if(!Write(day,ms,n,issued+owed,prompts)){running=false;attempt=tick+5000;return 0;}
            duration=ms;earned=n;issued+=owed;running=can;
            return owed;
        }
        bool wasRunning=running;running=can;
        if(earned==DailyLimit){if(fault)Write(day,duration,earned,issued,prompts);return 0;}
        int add=wasRunning&&enabled&&delta>0&&delta<=MaxStep?(int)delta:0;
        if(idle<0)add=0;
        else if(idle>=IdleLimit)add=(int)Math.Max(0,add-(idle-IdleLimit));
        int next=Math.Min(Minutes[DailyLimit-1]*Minute,duration+add);
        if(next>=Minutes[earned]*Minute){
            if(!Write(day,next,earned+1,issued+1,prompts)){
                // Keep the pre-grant state internally consistent for shutdown.
                duration=Minutes[earned]*Minute-1;dirty=true;attempt=tick+5000;return 0;
            }
            duration=next;earned++;issued++;return 1;
        }
        dirty|=duration!=next;duration=next;
        if((dirty&&(tick-checkpoint>=30000||!can))||fault){
            if(!Write(day,duration,earned,issued,prompts))attempt=tick+5000;
        }
        return 0;
    }
}
#endif
