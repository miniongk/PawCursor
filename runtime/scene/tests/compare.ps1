# Compare identical frames on private Win32 desktops. Supply the matching
# original runtime with -Legacy and the current Rust build with -Native.
[CmdletBinding()]param(
    [Parameter(Mandatory)][string]$Legacy,
    [Parameter(Mandatory)][string]$Native,
    [Parameter(Mandatory)][string]$Work,
    [ValidateRange(1,15)][int]$Runs=3,
    [ValidateSet('1448eba','v2.6.2','v2.6.3')][string]$Reference='1448eba',
    [int[]]$Cases=@(150,100,200,2125,3125,1125),
    [string]$VcVars
)
$ErrorActionPreference='Stop'
$csv=@{}
if($PSVersionTable.PSVersion.Major -lt 6){$csv.NoTypeInformation=$true}
$repo=(Resolve-Path "$PSScriptRoot/../../..").Path
$commit=switch($Reference){
    'v2.6.2' {'a9ccb8d2099b8dc3d1d3e3dd9a6433253ec42d0e'}
    'v2.6.3' {'52940b34369193fc4e8c5a019bca787b23735249'}
    default {'1448eba2976e9514f5f4cf5077ce7b7132e5af19'}
}
$dir=Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)) ('ab-'+[Guid]::NewGuid().ToString('N'))
Write-Host "Isolated comparison $dir"
$ref="$dir\source"
$obj="$dir\old\obj"
foreach($path in $ref,$obj,"$dir\old\p0\Companions","$dir\rust"){[void][IO.Directory]::CreateDirectory($path)}
[IO.File]::WriteAllText("$dir\reference.txt",$commit)
[IO.File]::WriteAllText("$dir\old\p0\.replay",'installed')
foreach($file in 'paw_packs.dll','paw_raster.dll','Content'){
    Copy-Item -LiteralPath (Join-Path $Legacy $file) -Destination "$dir\old" -Recurse
    Copy-Item -LiteralPath (Join-Path $Native $file) -Destination "$dir\rust" -Recurse
}
foreach($name in 'AnimalBook','MediaIndex','PackRuntime'){
    Copy-Item -LiteralPath "$Legacy\obj\$name.g.cs" -Destination $obj
}
Copy-Item -LiteralPath "$Native\paw_scene.dll" -Destination "$dir\rust"
Get-FileHash "$dir\old\*.dll","$dir\rust\*.dll" | Export-Csv "$dir\dlls.csv" @csv
if(!$VcVars){
    $vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $VcVars=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find VC\Auxiliary\Build\vcvars64.bat | Select-Object -First 1
}
if(!$VcVars){throw 'Missing vcvars64.bat. Install MSVC or supply -VcVars.'}
$envPath=(Resolve-Path -LiteralPath $VcVars).Path
& git -C $repo archive --format=tar -o "$dir\reference.tar" $commit -- src 'tools/animals/*.cs' 'tools/animals/grove/packs/*.paw' assets/brand assets/studio 'assets/cards/*.wav' tools/runtime/checks-cards/CardStudioChecks.cs
if($LASTEXITCODE){throw "Baseline $commit unavailable. Use a full checkout."}
& tar -xf "$dir\reference.tar" -C $ref
if($LASTEXITCODE){throw 'Reference extraction failed'}
$packs=@(Get-ChildItem -LiteralPath "$ref/tools/animals/grove/packs" -Filter '*.paw' -File)
if($packs.Count -ne 36){throw 'Expected 36 installed reference packs'}
$packs | Copy-Item -Destination "$dir/old/p0/Companions"
$flags='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL;PAW_CARD_LAB;PAW_RUST'
$sources=@("$ref\src\*.cs","$ref\src\Pocket\*.cs","$ref\tools\animals\*.cs",
    "$obj\AnimalBook.g.cs","$obj\MediaIndex.g.cs","$obj\PackRuntime.g.cs",
    "$ref\tools\runtime\checks-cards\CardStudioChecks.cs","$PSScriptRoot\LegacyReplay.cs")
$resources=@(Get-ChildItem -Path "$ref/assets/brand/pawcursor-horizontal*.png","$ref/src/cat.ico" -File |
    ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
$resources+=@(Get-ChildItem -LiteralPath "$ref/assets/studio" -File | Where-Object {$_.Extension -in '.png','.jpg'} |
    ForEach-Object {"/resource:$($_.FullName),Studio.$($_.Name)"})
$resources+=@(Get-ChildItem -LiteralPath "$ref/assets/cards" -File -Filter '*.wav' |
    ForEach-Object {"/resource:$($_.FullName),Cards.$($_.Name)"})
$resources+=@($packs | ForEach-Object {"/resource:$($_.FullName),Starter.$($_.Name)"})
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /utf8output /unsafe /platform:x64 /codepage:65001 /optimize+ "/define:$flags" "/win32icon:$ref\src\cat.ico" /target:exe /main:LegacyReplay "/out:$dir\old\replay.exe" @resources @sources

if($LASTEXITCODE){throw 'Legacy compile failed'}
$hash=$env:PAW_SCENE_SHA256
Push-Location -LiteralPath $dir
try{
    $env:PAW_SCENE_SHA256=(Get-FileHash "$dir\rust\paw_scene.dll").Hash
    & rustc --edition=2021 -C opt-level=s -C codegen-units=1 -C lto=true -C panic=abort -C strip=symbols -o rust/replay.exe "$PSScriptRoot/replay.rs"
    if($LASTEXITCODE){throw 'Rust compile failed'}
    Copy-Item -LiteralPath "$repo/tools/native-win/tests/baseline/observer.cpp" -Destination .
    & cmd.exe /d /c ('call "'+$envPath+'" > nul && cl /nologo /EHsc /std:c++17 /W4 /O2 /utf-8 observer.cpp')
    if($LASTEXITCODE){throw 'Observer compile failed'}
}finally{$env:PAW_SCENE_SHA256=$hash;Pop-Location}
& "$dir\observer.exe" "$dir\old\replay.exe" "$dir\prime" 0 | Out-Null
if($LASTEXITCODE){throw "Priming failed, see $dir\prime\child.log"}
if((Get-ChildItem "$dir\old\p0\Companions\.verified\*.verified").Count -ne 36){throw 'Unauthenticated starter library'}
$writer=[IO.BinaryWriter]::new([IO.File]::OpenWrite("$dir\old\frames.bin"))
try{
    for($i=-270;$i -lt 1200;$i++){
        $t=12.0+($i+241)/60.0
        $x=1700;$y=1100;$press=0;$scroll=0
        if($i -ge 0){
            $x=[Math]::Truncate(1700+720*[Math]::Sin($t*2.6))
            $y=[Math]::Truncate(1100+360*[Math]::Cos($t*3.1))
            if($i%73 -eq 0){$press=1}elseif($i%97 -eq 0){$press=2}
            if($i%180 -eq 0){$scroll=120}
        }
        $writer.Write([double]$t)
        foreach($v in $x,$y,$press,$scroll){$writer.Write([int]$v)}
    }
}finally{$writer.Dispose()}
Copy-Item "$dir\old\frames.bin" "$dir\rust"
foreach($spec in $Cases){
    $kind=[Math]::Floor($spec/1000)
    if($kind -lt 0 -or $kind -gt 3 -or $spec%1000 -notin (100,125,150,175,200)){throw 'Unsupported kind/DPI'}
    foreach($hostType in 'old','rust'){
        $folder="$dir\$hostType\p$spec"
        Copy-Item -LiteralPath "$dir\old\p0" -Destination $folder -Recurse
        [IO.File]::WriteAllText("$folder\settings.txt",'0,1,0,1,0,1,0,1,1,1,0,0,0,1,2,0,0,1,4,1')
        [IO.File]::WriteAllLines("$folder\partners.txt",@("2,$kind,1,2,2,2,2",'0,0,1,-1,0,0','1,0,1,-1,0,0','2,40,1,-1,0,0','3,0,1,-1,0,0'))
    }
}
$ci=[cultureinfo]::InvariantCulture
function Invoke-Replay($hostType,$spec,$run){
    $out="$dir\$hostType-$spec-$run"
    $events=& "$dir\observer.exe" "$dir\$hostType\replay.exe" $out $spec
    if($LASTEXITCODE){Get-Content "$out\child.log" -Tail 10|Out-Host;throw "Failed $out"}
    $events | Set-Content "$out\observer.csv" -Encoding ASCII
    $capture=@($events|ConvertFrom-Csv|Where-Object {$_.phase -in @('stable','active1200')})
    $values=@(Get-Content "$out\child.log"|Where-Object {$_ -match '^[0-9a-f]{16},'})
    if($values.Count -ne 2 -or $capture.Count -ne 2){throw "Partial capture $out"}
    for($i=0;$i -le 1;$i++){
        $r=$capture[$i]
        $f=$values[$i].Split(',')
        [pscustomobject]@{case=$spec;host=$hostType;run=$run;phase=$r.phase;frames=$r.cycle;footprint=$f[0]
            median_us=[double]::Parse($f[1],$ci);p95_us=[double]::Parse($f[2],$ci);cpu_us=[double]::Parse($f[3],$ci)
            mean_us=[math]::Round(1000*[double]::Parse($r.action_ms,$ci)/[double]$r.cycle,3)
            private_ws_MiB=[double]::Parse($r.private_ws_ex2_MiB,$ci);total_ws_MiB=[double]::Parse($r.total_ws_MiB,$ci)
            commit_MiB=[double]::Parse($r.private_commit_MiB,$ci);gdi=[int]$r.gdi}
    }
}
foreach($spec in $Cases){
    for($run=1;$run -le $Runs;$run++){
        $order=if($run%2){'old','rust'}else{'rust','old'}
        $pair=foreach($h in $order){Invoke-Replay $h $spec $run}
        $pair|Export-Csv "$dir\all.csv" @csv -Append -Encoding ASCII
        foreach($k in 0,1){if($pair[$k].footprint -ne $pair[$k+2].footprint){throw "Pose mismatch $spec run $run"}}
        Write-Host "Verified $spec run $run"
    }
}
$rows=Import-Csv "$dir\all.csv"
$medians=foreach($g in ($rows|Group-Object case,host,phase)){
    $first=$g.Group[0]
    $m=[ordered]@{case=$first.case;host=$first.host;phase=$first.phase;runs=$g.Count;frames=$first.frames}
    foreach($k in 'median_us','p95_us','mean_us','cpu_us','private_ws_MiB','total_ws_MiB','commit_MiB','gdi'){
        $v=@($g.Group|ForEach-Object {[double]$_.$k}|Sort-Object)
        $m[$k]=[math]::Round(($v[[math]::Floor(($g.Count-1)/2)]+$v[[math]::Floor($g.Count/2)])/2,3)
    }
    [pscustomobject]$m
}
$medians|Export-Csv "$dir\median.csv" @csv -Encoding ASCII
Write-Host "PASS $dir\median.csv"
