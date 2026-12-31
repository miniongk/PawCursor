param([Parameter(Mandatory=$true)][string]$Runtime,[string]$Work,[switch]$LegacyState)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Runtime).Path
if(!$Work){$Work=Join-Path $root 'native-studio-checks'}
$lab=[IO.Path]::GetFullPath((Join-Path $Work ([Guid]::NewGuid().ToString('N'))))
[void][IO.Directory]::CreateDirectory($lab)
$signals=@{}
$status=$null
$view=$null
function Start-StudioFixture([string]$command,[string]$folder,[switch]$Production,[switch]$Paused){
    $filename=if($Production){'PawStudio.exe'}else{'StudioChecks.exe'}
    $params=@('--native-ui',$command,'--parent',"$PID",'--profile',('"{0}"' -f $folder),'--offline')
    if($Paused){$params+='--paused'}
    $log=Join-Path $lab ($command+'-'+[Guid]::NewGuid().ToString('N')+'.log')
    $proc=Start-Process -WindowStyle Hidden -FilePath (Join-Path $root $filename) -ArgumentList $params -RedirectStandardError $log -PassThru
    [PSCustomObject]@{Process=$proc;Log=$log;Profile=$folder;Command=$command}
}
function Wait-StudioFixture($child,[int]$expected){
    if(!$child.Process.WaitForExit(15000)){throw "Timeout on $($child.Command)"}
    if($child.Process.ExitCode -ne $expected){
        throw "$($child.Command) returned $($child.Process.ExitCode), expected $expected. $(Get-Content -LiteralPath $child.Log -Raw)"
    }
    $child.Process.Dispose()
}
function Wait-StudioMarker($child,[string]$marker){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(!(Test-Path -LiteralPath (Join-Path $child.Profile "check.$marker"))){
        if($child.Process.HasExited -or $watch.Elapsed.TotalSeconds -gt 12){
            throw "$($child.Command) failed at $marker. $(Get-Content -LiteralPath $child.Log -Raw)"
        }
        Start-Sleep -Milliseconds 30
    }
}
function Wait-StudioPause($child,[bool]$expected){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while($signals.Paused.WaitOne(0) -ne $expected){
        if($child.Process.HasExited -or $watch.Elapsed.TotalSeconds -gt 4){
            throw "$($child.Command) did not publish paused=$expected"
        }
        Start-Sleep -Milliseconds 20
    }
    if($signals.Paused.WaitOne(0) -ne $expected){throw 'Paused must be a manual-reset event'}
}
try{
    foreach($id in 'Toggle','Menu','Pause','Exit','Visible','Settings','RetryClock','Delivered','Paused'){
        $kind=if($id -in 'Visible','Delivered','Paused'){[Threading.EventResetMode]::ManualReset}else{[Threading.EventResetMode]::AutoReset}
        $signals[$id]=[Threading.EventWaitHandle]::new($false,$kind,"Local\PawCursor.Studio.$PID.$id")
    }
    $initial=@(2,0,1,0,34,1250,1,1,20270101,0,0,0)
    if(!$LegacyState){$initial+=@(1,-22150,-21450,230,110)}
    $status=[IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew("Local\PawCursor.Studio.$PID.State",4*$initial.Count)
    $view=$status.CreateViewAccessor()
    for($i=0;$i -lt $initial.Count;$i++){$view.Write([long]($i*4),[int]$initial[$i])}
    foreach($mode in 'studio','menu','album','gift','drop','updates','pack-updates'){
        foreach($sig in $signals.Values){[void]$sig.Reset()}
        $folder=Join-Path $lab ("check "+$mode)
        if($mode -eq 'studio'){[void]$signals.Paused.Set()}
        $child=Start-StudioFixture $mode $folder -Paused:($mode -eq 'menu')
        Wait-StudioMarker $child 'ready'
        if($mode -eq 'drop' -and !$LegacyState){Wait-StudioMarker $child 'avoided'}
        $code=0
        if($mode -eq 'studio'){
            Wait-StudioPause $child $false
            if(!$signals.Visible.WaitOne(0)){throw 'No Visible signal'}
            if(!$signals.Settings.WaitOne(1000)){throw 'No Settings signal'}
            $view.Write([long]0,[int]3)
            $next=@(4,1,0,1,45,2200,0,0)
            for($i=1;$i -lt $next.Count;$i++){$view.Write([long]($i*4),[int]$next[$i])}
            $view.Write([long]0,[int]4)
            Wait-StudioMarker $child 'runtime'
            Wait-StudioFixture (Start-StudioFixture 'mute' $folder -Production) 66
            [void]$signals.Pause.Set()
            Wait-StudioMarker $child 'paused'
            Wait-StudioPause $child $true
            [void]$signals.Pause.Set()
            Wait-StudioPause $child $false
            [void]$signals.Pause.Set()
            Wait-StudioPause $child $true
            [void]$signals.Toggle.Set()
            $code=10
        }elseif($mode -eq 'menu'){
            if($signals.Visible.WaitOne(0)){throw 'Menu should retain the desktop image'}
            Wait-StudioPause $child $true
            [void]$signals.Pause.Set()
            Wait-StudioPause $child $false
            [void]$signals.Toggle.Set()
            Wait-StudioMarker $child 'panel'
            [void]$signals.Menu.Set()
            Wait-StudioMarker $child 'menu'
            [void]$signals.Exit.Set()
        }else{[void]$signals.Exit.Set()}
        Wait-StudioFixture $child $code
        if($signals.Visible.WaitOne(0)){throw "Visible left set after $mode"}
        if($signals.Paused.WaitOne(0) -ne ($code -eq 10)){throw "Pause state changed on $mode shutdown"}
        if($signals.Delivered.WaitOne(0) -ne ($mode -eq 'drop')){throw "Incorrect delivery signal after $mode"}
        if($mode -eq 'studio'){
            for($i=0;$i -lt $initial.Count;$i++){$view.Write([long]($i*4),[int]$initial[$i])}
            $values=(Get-Content -LiteralPath "$folder\settings.txt" -First 1).Split(',')
            if($values[9] -ne '2' -or $values[21] -ne '30'){throw 'Settings were not committed'}
        }
        if($mode -eq 'drop' -and !(Test-Path -LiteralPath "$folder\companion-offer.v1")){throw 'Missing drop receipt'}
        Write-Output "PASS $mode"
    }
    [void]$signals.Delivered.Reset()
    $locked=Join-Path $lab 'locked receipt'
    Wait-StudioFixture (Start-StudioFixture 'drop' $locked) 0
    if(!$signals.Delivered.WaitOne(0) -or [IO.File]::ReadAllText("$locked\companion-offer.v1") -ne '0'){
        throw 'Missing delivery acknowledgement when the old receipt could not be replaced'
    }
    [void]$signals.Delivered.Reset()
    Write-Output 'PASS delivery acknowledged only on landing, even with an unwritable receipt'
    $picker=Start-StudioFixture 'menu' (Join-Path $lab 'import modal')
    Wait-StudioMarker $picker 'picker'
    [void]$signals.Exit.Set()
    Wait-StudioFixture $picker 0
    Write-Output 'PASS exit during a private import dialog before the UI heartbeat'
    [void]$signals.Exit.Set()
    $early=Join-Path $lab 'early close'
    Wait-StudioFixture (Start-StudioFixture 'studio' $early) 0
    if($signals.Visible.WaitOne(0) -or (Test-Path -LiteralPath "$early\check.ready")){throw 'Early close opened a window'}
    foreach($failure in 'broken','blocked'){
        $probe=Join-Path $root ('studio-probes\'+[Guid]::NewGuid().ToString('N'))
        [void][IO.Directory]::CreateDirectory($probe)
        if($failure -eq 'broken'){
            [void][IO.Directory]::CreateDirectory("$probe\cache")
            [IO.File]::WriteAllText("$probe\cache\studio.jit",'invalid')
        }else{[IO.File]::WriteAllText("$probe\cache",'unavailable')}
        $child=Start-StudioFixture 'studio' $probe
        Wait-StudioMarker $child 'ready'
        [void]$signals.Exit.Set()
        Wait-StudioFixture $child 0
    }
    Write-Output 'PASS invalid or unavailable CLR cache fallback'
    Write-Output 'PASS early close, runtime status, five scales of pixel-identical background'
    $rotation=Join-Path $lab 'check rotate'
    Wait-StudioFixture (Start-StudioFixture 'rotate' $rotation) 0
    if((Get-Content -LiteralPath "$rotation\rotation.v1" -Raw) -notmatch '\|0$'){throw 'Due rotation was not consumed'}
    if(!(Test-Path -LiteralPath "$rotation\partners.txt")){throw 'No partner selected on due rotation'}
    Write-Output 'PASS due rotation'
    $pausedRotation=Join-Path $lab 'paused rotation'
    [void]$signals.Pause.Set()
    Wait-StudioFixture (Start-StudioFixture 'rotate' $pausedRotation) 10
    if((Test-Path -LiteralPath "$pausedRotation\partners.txt") -or $signals.Pause.WaitOne(0)){
        throw 'Scheduled rotation ignored queued pause'
    }
    $folder=Join-Path $lab 'private profile'
    Wait-StudioFixture (Start-StudioFixture 'sync' $folder -Production -Paused) 10
    if(!$signals.Paused.WaitOne(0)){throw 'Sync did not initialize the pause state'}
    [void]$signals.Pause.Set()
    Wait-StudioFixture (Start-StudioFixture 'sync' $folder -Production -Paused) 0
    if($signals.Pause.WaitOne(0) -or $signals.Paused.WaitOne(0)){throw 'Sync did not consume queued resume'}
    Write-Output 'PASS pending pause and resume before dispatch'
    Wait-StudioFixture (Start-StudioFixture 'mute' $folder -Production) 0
    $muted=Get-Content -LiteralPath "$folder\partners.txt" -Raw
    Wait-StudioFixture (Start-StudioFixture 'mute' $folder -Production) 0
    if($muted -eq (Get-Content -LiteralPath "$folder\partners.txt" -Raw)){throw 'Mute not persisted'}
    foreach($cmd in 'previous','rotate'){Wait-StudioFixture (Start-StudioFixture $cmd $folder -Production) 0}
    Wait-StudioFixture (Start-StudioFixture 'unknown' $folder -Production) 64
    $services=Join-Path $lab 'services'
    Wait-StudioFixture (Start-StudioFixture 'service-checks' $services) 0
    $state=Get-Content -LiteralPath "$services\updates-v1.txt" -Raw
    Wait-StudioFixture (Start-StudioFixture 'auto-update' $services -Production) 0
    Wait-StudioFixture (Start-StudioFixture 'ai-status' $services -Production) 41
    Wait-StudioFixture (Start-StudioFixture 'local-ai' $services -Production) 46
    if($state -ne (Get-Content -LiteralPath "$services\updates-v1.txt" -Raw)){throw 'Offline service consumed an update slot'}
    if(Test-Path -LiteralPath "$services\Companions"){throw 'Service worker initialized companion storage'}
    foreach($file in 'settings.txt','partners.txt','companion-offer.v1','rotation.v1'){
        if(Test-Path -LiteralPath (Join-Path $services $file)){throw "Worker wrote $file"}
    }
    # No AiOff event on this original test host. A stale enabled record
    # still needs to stay disabled on a fresh launch with a disk veto.
    $veto=Join-Path $services 'talk-v1.off'
    [IO.File]::WriteAllBytes($veto,[byte[]]@())
    Wait-StudioFixture (Start-StudioFixture 'ai-status' $services -Production) 44
    [IO.File]::Delete($veto)
    $signals.AiOff=[Threading.EventWaitHandle]::new($true,[Threading.EventResetMode]::ManualReset,"Local\PawCursor.Studio.$PID.AiOff")
    Wait-StudioFixture (Start-StudioFixture 'sync' $folder -Production) 0
    Wait-StudioFixture (Start-StudioFixture 'ai-status' $services -Production) 44
    if(!$signals.AiOff.WaitOne(0)){throw 'New UI or service cleared the sticky AI veto'}
    Write-Output 'PASS AI revocation, locked credentials, explicit re-enable, persistent and session vetoes'
    if(@(Get-ChildItem -LiteralPath "$folder\Companions" -Filter '*.paw' -File).Count -ne 36){throw 'Missing starter companions'}
    Write-Output 'PASS starter roster, daily gates, AI schedule, failure limits, private moving bubble and cancellation'
    Write-Output "PASS IPC, profile roundtrip, pause, single editor, short actions, invalid command. Fixtures in $lab"
}finally{
    if($signals.ContainsKey('Exit')){[void]$signals.Exit.Set()}
    if($view){$view.Dispose()}
    if($status){$status.Dispose()}
    foreach($sig in $signals.Values){$sig.Dispose()}
}
