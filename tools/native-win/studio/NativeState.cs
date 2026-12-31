#if PAW_NATIVE_STUDIO
using System;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

partial class DesktopCat
{
    // The resident host owns the true registration, capture and probe state.
    // It also owns the network clock even when the editor owns the journal.
    sealed class NativeHostState:IDisposable
    {
        MemoryMappedFile map;
        MemoryMappedViewAccessor view;
        readonly int[] row=new int[17];
        int count;
        internal bool Present {get{return view!=null;}}
        internal bool Ready,Key,Pause,Privacy,Failed,Cooling;
        internal int Count,Micros,Day,DayMs;
        internal ulong Stamp;
        internal Rectangle Footprint;
        internal NativeHostState(){
            try{
                map=MemoryMappedFile.OpenExisting(NativePrefix+"State",MemoryMappedFileRights.Read);
                // Windows may round a 48-byte legacy mapping to a whole
                // zero-filled page. Only an explicit visible flag opts in.
                view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read);
                count=view.Capacity>=68?17:12;
                Refresh();
            }catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        public void Dispose(){
            if(view!=null)view.Dispose();
            if(map!=null)map.Dispose();
        }
        internal void Refresh(){
            if(view==null)return;
            for(int i=0;i<5;i++){
                int seq=view.ReadInt32(0);
                if((seq&1)!=0){Thread.Yield();continue;}
                Thread.MemoryBarrier();
                for(int n=1;n<count;n++)row[n]=view.ReadInt32(n*4);
                Thread.MemoryBarrier();
                if(seq!=view.ReadInt32(0))continue;
                Key=row[1]==1;Pause=row[2]==1;Privacy=row[3]==1;
                Count=Math.Max(0,row[4]);Micros=Math.Max(0,row[5]);
                Failed=row[6]==1;Cooling=row[7]==1;
                Day=row[8];DayMs=row[9];Stamp=((ulong)(uint)row[11]<<32)|(uint)row[10];
                Footprint=row[12]==1&&NativeCoordinate(row[13])&&NativeCoordinate(row[14])&&
                    row[15]>0&&row[15]<=1000000&&row[16]>0&&row[16]<=1000000?
                    new Rectangle(row[13],row[14],row[15],row[16]):Rectangle.Empty;
                Ready=true;
                break;
            }
        }
        internal static DateTime? TrustedDate(int ymd,int ms,ulong stamp,ulong now){
            if(ymd<20260101||ymd>99991231||ms<0||ms>=86400000||stamp>now||now-stamp>=(ulong)(86400000-ms))
                return null;
            int year=ymd/10000,month=ymd/100%100,day=ymd%100;
            if(month<1||month>12||day<1||day>DateTime.DaysInMonth(year,month))return null;
            return new DateTime(year,month,day).AddMilliseconds(ms+(int)(now-stamp));
        }
    }
    static NativeHostState nativeState;
    static NativeHostState NativeState {
        get{return nativeState??(nativeState=new NativeHostState());}
    }
    // The real legacy directory is reachable only from a deployed, interactive
    // Fusion session. The profile check deliberately precedes any old-path IO.
    static string NativeOptionsSource(string current){
        if(NativeOffline||NativeWorker||NativeAction=="sync"||NativeAction=="rotate"||
            !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PAWCURSOR_PACK_TEST_DIR"))||
            !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"))||File.Exists(current))return current;
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(String.IsNullOrEmpty(local)||!String.Equals(FullDirectory(Path.Combine(local,Profile)),
            NativeProfile,StringComparison.OrdinalIgnoreCase))return current;
        return NativePriorOptions(current,Path.Combine(local,"PawCursor"));
    }
    static string NativePriorOptions(string current,string oldDirectory){
        try{
            if(File.Exists(current)||!Directory.Exists(oldDirectory)||
                (File.GetAttributes(oldDirectory)&FileAttributes.ReparsePoint)!=0)return current;
            foreach(string file in new[]{"settings.txt","options-independent.txt","options.txt"}){
                var previous=new FileInfo(Path.Combine(oldDirectory,file));
                if(previous.Exists&&previous.Length<=65536&&(previous.Attributes&FileAttributes.ReparsePoint)==0)
                    return previous.FullName;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return current;
    }
    static string[] NativeOptionFields(string text,string source,string current){
        var fields=text.Split(',');
        if(source!=current){
            // Classic settings had nine portable fields. The older options
            // files had four. Never migrate sampling permission or hotkeys.
            int permitted=Path.GetFileName(source)=="settings.txt"?9:4;
            if(fields.Length>permitted)Array.Resize(ref fields,permitted);
        }
        return fields;
    }
    static bool NativeCursorExists(string path,bool inherited){
        if(!NativeOffline&&!inherited)return File.Exists(path);
        try{
            if(path.Length<4||path[1]!=':'||(path[2]!='\\'&&path[2]!='/'))return false;
            string resolved=Path.GetFullPath(path);
            if(NativeOffline&&!resolved.StartsWith(NativeProfile+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                return false;
            var drive=new DriveInfo(Path.GetPathRoot(resolved));
            return drive.DriveType!=DriveType.Network&&File.Exists(resolved);
        }catch(ArgumentException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
        return false;
    }
    Rectangle NativeDropRegion(Rectangle work,float scale){
        var host=NativeState;
        host.Refresh();
        var pet=host.Footprint;
        if(pet.IsEmpty||!work.IntersectsWith(pet))return Rectangle.Empty;
        if(reducedMotion)return pet;
        // Invert the courier layer's overhangs relative to the landed panel.
        // The existing placement algorithm can then avoid the entire jump.
        int side=(int)Math.Ceiling(11*scale);
        return Rectangle.FromLTRB(pet.Left-side,pet.Top-(int)Math.Ceiling(14*scale),
            pet.Right+side,pet.Bottom+(int)Math.Ceiling(53*scale));
    }
    [DllImport("kernel32.dll")]static extern ulong GetTickCount64();
    static void NativeNotify(string channel){
        EventWaitHandle signal;
        try{
            if(EventWaitHandle.TryOpenExisting(NativePrefix+channel,out signal))
                using(signal)signal.Set();
        }catch(UnauthorizedAccessException){}
    }
    static DateTime? NativeRewardDate(PackDayClock fallback,long tick,bool active,bool retry,out bool offline){
        offline=NativeOffline;
        if(NativeOffline)return null;
        var host=NativeState;
        if(!host.Present){
            var result=fallback.Poll(tick,active,retry);
            offline=fallback.Offline;
            return result;
        }
        host.Refresh();
        offline=host.Day<0;
        if(active&&retry)NativeNotify("RetryClock");
        if(!host.Ready||host.Day<=0)return null;
        return NativeHostState.TrustedDate(host.Day,host.DayMs,host.Stamp,GetTickCount64());
    }
    long nativeNextStatus;
    void NativeRefreshStatus(bool updateWindow){
        var host=NativeState;
        host.Refresh();
        if(!host.Ready){
            hotkeyRegistered=!legacy&&studioShortcut;
            pauseRegistered=!legacy&&pauseKey!=0;
            return;
        }
        hotkeyRegistered=!legacy&&studioShortcut&&host.Key;
        pauseRegistered=!legacy&&pauseKey!=0&&host.Pause;
        privacyReady=!hideFromCapture||host.Privacy;
        if(updateWindow)studio.NativeStatus(hotkeyRegistered,pauseRegistered,privacyReady,
            host.Count,host.Micros/1000.0,host.Failed,host.Cooling);
    }
}

sealed partial class StudioWindow
{
    // A status change must not reset an in-progress settings edit or draft.
    internal void NativeStatus(bool key,bool pause,bool privacy,int count,double ms,bool failed,bool cooling){
        if(IsDisposed||Disposing||current==null||
            current.HasKey==key&&current.HasPause==pause&&current.PrivacyReady==privacy&&
            current.SampleCount==count&&current.SampleMs==ms&&current.SampleFailed==failed&&current.Cooling==cooling)return;
        current.HasKey=key;current.HasPause=pause;current.PrivacyReady=privacy;
        current.SampleCount=count;current.SampleMs=ms;current.SampleFailed=failed;current.Cooling=cooling;
        if(Visible&&!homeShowing)Invalidate();
    }
}
#endif
