# Old x64 Windows renderer and Studio, measured externally on a non-interactive desktop.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [string]$Work=[IO.Path]::GetTempPath(),
    [ValidateRange(1,15)][int]$Runs=3,
    [switch]$CheckBuffer,
    [string]$VcVars
)
$ErrorActionPreference='Stop'
$commit='1448eba2976e9514f5f4cf5077ce7b7132e5af19'
$obj=Join-Path (Resolve-Path -LiteralPath $Runtime).Path 'obj'
$dir=Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)) ('legacy-'+[guid]::NewGuid().ToString('N'))
$ref="$dir\source"
[void][IO.Directory]::CreateDirectory($ref)
[void][IO.Directory]::CreateDirectory("$dir\Companions")
Write-Host "Isolated baseline $dir"
if(!$VcVars){
    $vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $VcVars=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find VC\Auxiliary\Build\vcvars64.bat | Select-Object -First 1
}
if(!$VcVars){throw 'Missing vcvars64.bat. Install MSVC or supply -VcVars.'}
$envPath=(Resolve-Path -LiteralPath $VcVars).Path
foreach($file in 'paw_packs.dll','paw_raster.dll','Content'){
    Copy-Item -LiteralPath (Join-Path $Runtime $file) -Destination $dir -Recurse
}
$repo=(Resolve-Path "$PSScriptRoot/../../../..").Path
& git -C $repo archive --format=tar -o "$dir\reference.tar" $commit -- src 'tools/animals/*.cs' 'tools/animals/grove/packs/*.paw' assets/brand assets/studio 'assets/cards/*.wav' tools/perf/StudioMemory.cs tools/runtime/checks-cards/CardStudioChecks.cs
if($LASTEXITCODE){throw "Baseline $commit unavailable. Use a full checkout."}
& tar -xf "$dir\reference.tar" -C $ref
if($LASTEXITCODE){throw 'Reference extraction failed'}
$packs=@(Get-ChildItem -LiteralPath "$ref/tools/animals/grove/packs" -Filter '*.paw' -File)
if($packs.Count -ne 36){throw 'Expected 36 installed reference packs'}
$packs | Copy-Item -Destination "$dir/Companions"
$flags='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL;PAW_CARD_LAB;PAW_RUST'
$sources=@("$ref\src\*.cs","$ref\src\Pocket\*.cs","$ref\tools\animals\*.cs",
    "$obj\AnimalBook.g.cs","$obj\MediaIndex.g.cs","$obj\PackRuntime.g.cs",
    "$ref\tools\runtime\checks-cards\CardStudioChecks.cs","$ref\tools\perf\StudioMemory.cs","$PSScriptRoot\LegacyProbe.cs")
$resources=@(Get-ChildItem -Path "$ref/assets/brand/pawcursor-horizontal*.png","$ref/src/cat.ico" -File |
    ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
$resources+=@(Get-ChildItem -LiteralPath "$ref/assets/studio" -File | Where-Object {$_.Extension -in '.png','.jpg'} |
    ForEach-Object {"/resource:$($_.FullName),Studio.$($_.Name)"})
$resources+=@(Get-ChildItem -LiteralPath "$ref/assets/cards" -File -Filter '*.wav' |
    ForEach-Object {"/resource:$($_.FullName),Cards.$($_.Name)"})
$resources+=@($packs | ForEach-Object {"/resource:$($_.FullName),Starter.$($_.Name)"})
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /utf8output /unsafe /platform:x64 /codepage:65001 /optimize+ "/define:$flags" "/win32icon:$ref\src\cat.ico" /target:exe /main:LegacyProbe "/out:$dir\legacy.exe" @resources @sources
if($LASTEXITCODE){throw 'Legacy probe compile failed'}
Push-Location -LiteralPath $dir
try {
    Copy-Item -LiteralPath "$PSScriptRoot/observer.cpp" -Destination .
    & cmd.exe /d /c ('call "'+$envPath+'" > nul && cl /nologo /EHsc /std:c++17 /W4 /O2 /utf-8 observer.cpp')
    if($LASTEXITCODE){throw 'Observer compile failed'}
} finally {Pop-Location}

function Invoke-LegacyRun([string]$name,[string]$mode) {
    & "$dir\observer.exe" "$dir\legacy.exe" "$dir\$name" $mode | Set-Content -LiteralPath "$dir\$name.csv" -Encoding Ascii
    if($LASTEXITCODE){throw "Probe failed ($LASTEXITCODE). See $dir\$name\child.log"}
    $rows=Import-Csv -LiteralPath "$dir\$name.csv"
    if(!$rows -or ($mode -eq 'normal' -and ($rows[-1].phase -ne 'expired' -or $rows[-1].cycle -ne 10))){
        throw "Incomplete capture $name"
    }
    $rows | Select-Object @{n='run';e={$name}},*
}
# Prime the verified copies outside measured runs. Each child still gets a new profile.
$null=Invoke-LegacyRun warmup warmup
if($CheckBuffer){
    $test=Invoke-LegacyRun buffer probe
    $test|Where-Object {$_.phase -in 'before_query','desktop'} | Format-Table phase,private_ws_pages_MiB,buffer_private_pages
}
$rows=foreach($i in 1..$Runs){Invoke-LegacyRun "run$i" normal}
$csv=@{Encoding='Ascii'}
if($PSVersionTable.PSVersion.Major -lt 6){$csv.NoTypeInformation=$true}
$rows|Export-Csv -LiteralPath "$dir\all.csv" @csv
$medians=foreach($group in ($rows|Group-Object phase,cycle)){
    $row=[ordered]@{phase=$group.Group[0].phase;cycle=$group.Group[0].cycle;runs=$group.Count}
    foreach($key in 'private_ws_ex2_MiB','private_ws_pages_MiB','total_ws_MiB','private_commit_MiB','action_ms','wall_ms'){
        $v=@($group.Group|ForEach-Object {[double]$_.$key}|Sort-Object)
        $row[$key]=($v[[math]::Floor(($v.Count-1)/2)]+$v[[math]::Floor($v.Count/2)])/2
    }
    [pscustomobject]$row
}
$medians|Export-Csv -LiteralPath "$dir\median.csv" @csv
Write-Host "PASS $Runs isolated runs, reports in $dir"
