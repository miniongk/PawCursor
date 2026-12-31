param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [ValidateRange(1,100)][int]$Samples=6,
    [ValidateRange(100,60000)][int]$Hold=1200,
    [switch]$CurrentOnly,
    [switch]$MeasureReopen
)
$ErrorActionPreference='Stop'
if(!('PawStudioProbe' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
public class PawStudioProbe {
    [StructLayout(LayoutKind.Sequential)]
    struct Memory {
        public uint cb, faults;
        public UIntPtr peak, ws, peakPaged, paged, peakNonpaged, nonpaged, commit, peakCommit;
        public UIntPtr privateUsage, privateWorkingSet, sharedCommit;
    }
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool GetProcessMemoryInfo(IntPtr h,out Memory counters,uint bytes);
    public long PeakPrivateWS,CurrentPrivateWS,PeakWS,PeakCommit;
    public int Samples;
    public void Read(Process process){
        Memory m;
        if(!GetProcessMemoryInfo(process.Handle,out m,(uint)Marshal.SizeOf(typeof(Memory)))){
            if(process.HasExited)return;
            throw new System.ComponentModel.Win32Exception();
        }
        ++Samples;
        CurrentPrivateWS=(long)m.privateWorkingSet.ToUInt64();
        PeakPrivateWS=Math.Max(PeakPrivateWS,CurrentPrivateWS);
        PeakWS=Math.Max(PeakWS,(long)m.peak.ToUInt64());
        PeakCommit=Math.Max(PeakCommit,(long)m.peakCommit.ToUInt64());
    }
}
'@
}
$root=(Resolve-Path -LiteralPath $Runtime).Path
$lab=Join-Path $root ('studio-probes\'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $lab))
$exitSignal=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,"Local\PawCursor.Studio.$PID.Exit")
function Start-StudioSample([string]$exe,[string]$mode){
    $params=@('--native-ui',$mode,'--profile',('"{0}"' -f $lab),'--parent',"$PID",'--offline')
    Start-Process -WindowStyle Hidden -FilePath (Join-Path $root $exe) -ArgumentList $params -PassThru -RedirectStandardError "$lab.log"
}
function Complete-StudioSample($proc){
    if(!$proc.WaitForExit(10000)){throw 'Child did not exit'}
    if($proc.ExitCode -ne 0){throw "Child exit $($proc.ExitCode). $(Get-Content -LiteralPath "$lab.log" -Raw)"}
    $proc.Dispose()
}
try{
    Complete-StudioSample (Start-StudioSample 'PawStudio.exe' 'sync')
    Complete-StudioSample (Start-StudioSample 'PawStudio.exe' 'mute')
    if($MeasureReopen){[IO.File]::WriteAllText((Join-Path $lab 'measure-reopen'),'1')}
    if(@(Get-ChildItem -LiteralPath "$lab\Companions" -Filter '*.paw' -File).Count -ne 36){throw 'Missing reference packs'}
    $rows=foreach($i in 0..$Samples){
      foreach($route in $(if($CurrentOnly){'optimized'}elseif($i%2){'optimized','baseline'}else{'baseline','optimized'})){
        $selector=Join-Path $lab 'compare-full'
        if($route -eq 'baseline'){[IO.File]::WriteAllText($selector,'1')}
        elseif(Test-Path -LiteralPath $selector){Remove-Item -LiteralPath $selector}
        $ready=Join-Path $lab 'check.ready'
        if([IO.File]::Exists($ready)){Remove-Item -LiteralPath $ready}
        [void]$exitSignal.Reset()
        $probe=[PawStudioProbe]::new()
        $proc=Start-StudioSample 'StudioChecks.exe' 'studio'
        $start=$proc.StartTime.ToUniversalTime().Ticks
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while(![IO.File]::Exists($ready)){
            if($proc.HasExited -or $clock.Elapsed.TotalSeconds -gt 12){throw "Studio not ready. $(Get-Content -LiteralPath "$lab.log" -Raw)"}
            $probe.Read($proc)
            Start-Sleep -Milliseconds 10
        }
        $until=$clock.ElapsedMilliseconds+$Hold
        while($clock.ElapsedMilliseconds -lt $until){
            if($proc.HasExited){throw 'Studio exited early'}
            $probe.Read($proc)
            Start-Sleep -Milliseconds 10
        }
        $clock.Restart()
        [void]$exitSignal.Set()
        Complete-StudioSample $proc
        $close=[Math]::Round($clock.Elapsed.TotalMilliseconds,2)
        if(!$probe.PeakPrivateWS){throw 'PROCESS_MEMORY_COUNTERS_EX2 requires a recent Windows version'}
        $record=[ordered]@{Sample=$i;Route=$route}
        foreach($line in [IO.File]::ReadAllLines($ready)){
            $key,$stamp=$line.Split('|')
            $offset=if($key -eq 'reopen'){0}else{$start}
            $record[$key+'Ms']=[Math]::Round(([long]$stamp-$offset)/10000,2)
        }
        $record.CloseMs=$close
        $record.PrivatePeakMiB=[Math]::Round($probe.PeakPrivateWS/1MB,3)
        $record.PrivateAtRestMiB=[Math]::Round($probe.CurrentPrivateWS/1MB,3)
        $record.TotalPeakMiB=[Math]::Round($probe.PeakWS/1MB,3)
        $record.CommitPeakMiB=[Math]::Round($probe.PeakCommit/1MB,3)
        $record.Reads=$probe.Samples
        [PSCustomObject]$record
      }
    }
    $rows|Export-Csv -LiteralPath "$lab\studio.csv" -NoTypeInformation -Encoding UTF8
    $rows|Format-Table Sample,Route,visibleMs,readyMs,reopenMs,CloseMs,PrivatePeakMiB,PrivateAtRestMiB,CommitPeakMiB
    Write-Output "First run + $Samples repeated openings. $lab\studio.csv"
} finally {
    [void]$exitSignal.Set()
    $exitSignal.Dispose()
}
