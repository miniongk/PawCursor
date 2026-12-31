# Exercise the actual Windows scene DLL. All profiles and measurements stay
# in a new private directory, with the sampler in a different process.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Native,
    [Parameter(Mandatory)][string]$Work,
    [ValidateRange(1,128)][int]$Cycles=28,
    [string]$VcVars
)
$ErrorActionPreference='Stop'
if(!$VcVars){
    $vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $VcVars=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find VC\Auxiliary\Build\vcvars64.bat | Select-Object -First 1
}
if(!$VcVars){throw 'MSVC not found. Pass -VcVars pointing to vcvars64.bat.'}
$VcVars=(Resolve-Path -LiteralPath $VcVars).Path
$repo=(Resolve-Path -LiteralPath "$PSScriptRoot/../../..").Path
$dir=Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)) ('soak-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$dir/tests")
Write-Host "Isolated scene test $dir"
foreach($file in 'Content','paw_scene.dll','paw_packs.dll','paw_raster.dll'){
    Copy-Item -LiteralPath (Join-Path $Native $file) -Destination $dir -Recurse
}
foreach($version in 'packs','packs-v2'){
    $fixtures="$dir/fixtures/$version"
    [void][IO.Directory]::CreateDirectory($fixtures)
    Copy-Item -LiteralPath "$repo/tools/runtime/fixtures/$version/paw.fennec-dune.paw" -Destination $fixtures
}
Copy-Item -LiteralPath "$repo/tools/native-win/tests/baseline/observer.cpp","$PSScriptRoot/../paw_scene.h" -Destination $dir
Copy-Item -LiteralPath "$PSScriptRoot/scene_soak.cpp" -Destination "$dir/tests"
$csv=@{Encoding='Ascii'}
if($PSVersionTable.PSVersion.Major -lt 6){$csv.NoTypeInformation=$true}
Get-FileHash "$dir/*.dll" | Export-Csv "$dir/dlls.csv" @csv
Push-Location -LiteralPath $dir
try{
    # Link the consumer from public export names alone. No build intermediates
    # or installed copy of the application are required.
    @('LIBRARY paw_scene.dll','EXPORTS','paw_scene_create','paw_scene_set_dib','paw_scene_reload',
      'paw_scene_reload_packs','paw_scene_retry','paw_scene_park','paw_scene_step',
      'paw_scene_error','paw_scene_destroy')|Set-Content -LiteralPath scene.def -Encoding Ascii
    $cl='cl /nologo /EHsc /std:c++17 /W4 /O2 /utf-8'
    $line='call "'+$VcVars+'" > nul && lib /nologo /machine:x64 /def:scene.def /out:scene.lib && '+
          $cl+' observer.cpp && '+$cl+' tests\scene_soak.cpp scene.lib'
    & cmd.exe /d /c $line
    if($LASTEXITCODE){throw 'Soak test compile failed'}
    & "$dir\observer.exe" "$dir\scene_soak.exe" "$dir\run" $Cycles | Set-Content -LiteralPath "$dir\observer.csv" -Encoding Ascii
    if($LASTEXITCODE){
        if(Test-Path "$dir/run/child.log"){Get-Content "$dir/run/child.log" -Tail 4 | Out-Host}
        throw "Scene lifecycle failed. See $dir/run/child.log"
    }
}finally{Pop-Location}
$memory=@(Import-Csv -LiteralPath "$dir/observer.csv")
$columns='id','stage','round','frames','layers','created','live','handles','batch','median_us','p95_us','p99_us','max_us','cpu_ms'
$rows=@(Import-Csv -LiteralPath "$dir/run/child.log" -Header $columns)
if($rows.Count -ne ($Cycles*17+13) -or $rows.Count -ne $memory.Count){throw 'Incomplete checkpoint data'}
foreach($row in $rows){
    $m=$memory[[int]$row.id-1]
    if($m.cycle -ne $row.id){throw 'Observer sequence mismatch'}
    foreach($key in 'private_ws_ex2_MiB','private_ws_pages_MiB','total_ws_MiB','private_commit_MiB','gdi','user','wall_ms'){
        $row|Add-Member -NotePropertyName $key -NotePropertyValue $m.$key
    }
}
$rows | Export-Csv "$dir/run.csv" @csv
if($rows[-1].stage -ne 'destroy' -or [int]$rows[-1].frames -ne (6180+740*$Cycles) -or
   $rows[-1].created -ne $rows[-2].created -or $rows[-1].live -ne '0'){throw 'Unexpected frame or DIB count'}
$parked=@($rows|Where-Object stage -eq parked)
if([int]$parked[-1].gdi -gt ([int]$parked[0].gdi+2)){throw 'Retained GDI objects after park'}
$byStage=foreach($group in ($rows|Group-Object stage)){
    $row=[ordered]@{stage=$group.Name;observations=$group.Count}
    foreach($key in 'private_ws_ex2_MiB','total_ws_MiB','private_commit_MiB','handles','gdi','p99_us','max_us'){
        $values=@($group.Group|ForEach-Object {[double]::Parse($_.$key,[cultureinfo]::InvariantCulture)})
        $row['last_'+$key]=$values[-1]
        $row['highest_'+$key]=($values|Measure-Object -Maximum).Maximum
    }
    [pscustomobject]$row
}
$byStage|Export-Csv "$dir/summary.csv" @csv
Write-Host "PASS $($rows[-1].frames) frames, $($rows[-1].layers) layers, $($rows[-1].created) leases released. See $dir/run.csv"
