param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [ValidateRange(2,100)][int]$Samples=8
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Runtime).Path
$bench=Join-Path $root 'menu-probes'
[void][IO.Directory]::CreateDirectory($bench)
$lab=Join-Path $bench ([Guid]::NewGuid().ToString('N'))
$exitSignal=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,"Local\PawCursor.Studio.$PID.Exit")
function Start-MenuSample([string]$exe,[string]$mode){
    $params=@('--native-ui',$mode,'--profile',('"{0}"' -f $lab),'--parent',"$PID",'--offline')
    if($mode -eq 'menu'){$params+=@('--at','-150','400')}
    Start-Process -WindowStyle Hidden -FilePath (Join-Path $root $exe) -ArgumentList $params -PassThru -RedirectStandardError "$lab.log"
}
function Complete-MenuSample($proc){
    if(!$proc.WaitForExit(10000)){throw 'Child did not exit'}
    if($proc.ExitCode -ne 0){throw "Child exit $($proc.ExitCode). $(Get-Content -LiteralPath "$lab.log" -Raw)"}
    $proc.Dispose()
}
try{
    # This creates an isolated, verified collection, not a copy of a user profile.
    Complete-MenuSample (Start-MenuSample 'PawStudio.exe' 'sync')
    Complete-MenuSample (Start-MenuSample 'PawStudio.exe' 'mute')
    if(@(Get-ChildItem -LiteralPath "$lab\Companions" -Filter '*.paw' -File).Count -ne 36){throw 'Missing reference packs'}
    $items=$null
    $rows=foreach($i in 0..$Samples){
        foreach($route in $(if($i%2){'quick','full'}else{'full','quick'})){
            $selector=Join-Path $lab 'compare-full'
            if($route -eq 'full'){[IO.File]::WriteAllText($selector,'1')}
            elseif(Test-Path -LiteralPath $selector){Remove-Item -LiteralPath $selector}
            foreach($name in 'check.ready','check.menu-ms','check.menu-items'){
                $path=Join-Path $lab $name
                if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
            }
            [void]$exitSignal.Reset()
            $proc=Start-MenuSample 'StudioChecks.exe' 'menu'
            $clock=[Diagnostics.Stopwatch]::StartNew()
            while(!(Test-Path -LiteralPath "$lab\check.ready")){
                if($proc.HasExited -or $clock.Elapsed.TotalSeconds -gt 12){throw "Menu not ready. $(Get-Content -LiteralPath "$lab.log" -Raw)"}
                Start-Sleep -Milliseconds 16
            }
            [void]$exitSignal.Set()
            Complete-MenuSample $proc
            $record=[IO.File]::ReadAllText("$lab\check.menu-ms").Split('|')
            if($record[0] -ne $route){throw "Unexpected menu path $($record[0])"}
            $snapshot=[IO.File]::ReadAllText("$lab\check.menu-items")
            if(!$items){$items=$snapshot}
            if($items -cne $snapshot){throw "Menu text, order or checkmark mismatch"}
            [PSCustomObject]@{Sample=$i;Route=$route;Milliseconds=[double]::Parse($record[1],[Globalization.CultureInfo]::InvariantCulture)}
        }
    }
    $rows | Export-Csv -LiteralPath "$lab\menu.csv" -NoTypeInformation -Encoding UTF8
    foreach($route in 'full','quick'){
        $data=@($rows|Where-Object {$_.Route -eq $route})
        $ms=@($data|Select-Object -Skip 1 -ExpandProperty Milliseconds|Sort-Object)
        $median=($ms[[math]::Floor(($ms.Count-1)/2)]+$ms[[math]::Floor($ms.Count/2)])/2
        Write-Output ("{0} first {1} ms, median {2:N2} ms, range {3}-{4} ms" -f $route,$data[0].Milliseconds,$median,$ms[0],$ms[-1])
    }
    Write-Output "PASS menu parity, process creation to visible menu. $lab\menu.csv"
}finally{
    [void]$exitSignal.Set()
    $exitSignal.Dispose()
}
