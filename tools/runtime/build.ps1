param(
    [string]$Output='',
    [switch]$Tests,
    [switch]$Offline,
    [switch]$AnimalLab,
    [switch]$CardLab,
    [switch]$ReferenceRaster,
    [switch]$BenchOnly,
    [switch]$ForceScalar
)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if(!$Output){$Output=Join-Path $repo 'bin/runtime'}
$dest=[IO.Path]::GetFullPath($Output)
$obj=Join-Path $dest 'obj'
[void][IO.Directory]::CreateDirectory($obj)
Push-Location $repo
try{
    $compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $defines='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL'
    if($CardLab){$AnimalLab=$true}
    if($AnimalLab){$defines='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_ANIMAL_LAB'}
    # CardLab keeps a separate profile for QA. Stable ships the same Studio.
    $album=$CardLab -or !$AnimalLab
    if($album){$defines+=';PAW_CARD_LAB'}
    $cargoOpts=@('--locked','--release','--target-dir',"$obj/rust")
    if($Offline){$cargoOpts+='--offline'}
    foreach($part in @('packs','raster')){
        if($part -eq 'raster' -and $ReferenceRaster){continue}
        $argsRust=$cargoOpts.Clone()
        if($part -eq 'raster'){
            $defines+=';PAW_RUST'
            if($ForceScalar){$argsRust+=@('--features','force-scalar')}
        }
        & cargo build @argsRust --manifest-path "runtime/$part/Cargo.toml"
        if($LASTEXITCODE){throw "Rust compile failed for $part"}
        Copy-Item -LiteralPath "$obj/rust/release/paw_$part.dll" -Destination "$dest/paw_$part.dll" -Force
    }
    foreach($part in @('media','runtime')){
        if($part -eq 'media'){$gen=@('tools/media/pack.py','--out',$dest,'--index',"$obj\MediaIndex.g.cs")}
        else{$gen=@('tools/runtime/base.py','--out',$dest)}
        if(Get-Command py.exe -ErrorAction SilentlyContinue){& py -3.12 @gen}else{& python @gen}
        if($LASTEXITCODE){throw "Failed to prepare $part"}
    }
    $file=Get-Item -LiteralPath "$dest/paw_packs.dll"
    $hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    $rasterHash=if($ReferenceRaster){''}else{(Get-FileHash -LiteralPath "$dest/paw_raster.dll" -Algorithm SHA256).Hash}
    $stamp='internal static class PackRuntime { internal const string Hash="'+$hash+'"; internal const int Size='+$file.Length+'; internal const string RasterHash="'+$rasterHash+'"; }'
    [IO.File]::WriteAllText("$obj\PackRuntime.g.cs",$stamp,[Text.UTF8Encoding]::new($false))
    $opts=@('/nologo','/utf8output','/unsafe','/platform:x64','/codepage:65001','/optimize+',"/define:$defines",'/win32icon:src\cat.ico')
    $sources=@('src\*.cs','src\Pocket\*.cs','tools\animals\*.cs',"$obj\AnimalBook.g.cs","$obj\MediaIndex.g.cs","$obj\PackRuntime.g.cs")
    $resources=@(Get-ChildItem -Path '.\assets\brand\pawcursor-horizontal*.png','.\src\cat.ico' -File |ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
    if($album){
        $resources+=@(Get-ChildItem -LiteralPath '.\assets\studio' -File | Where-Object {$_.Extension -in '.png','.jpg'} | ForEach-Object {"/resource:$($_.FullName),Studio.$($_.Name)"})
        $resources+=@(Get-ChildItem -LiteralPath '.\assets\cards' -Filter '*.wav' -File | ForEach-Object {"/resource:$($_.FullName),Cards.$($_.Name)"})
    }
    # Existing portable updaters require the same 12 files. Keep the signed
    # payloads intact and let the release seed the user's normal library once.
    # Test executables load loose fixtures. Only the EXE embeds them for distribution.
    $batch=if($AnimalLab -or $Tests){"$dest/Companions"}else{"$obj/Grove"}
    if(Get-Command py.exe -ErrorAction SilentlyContinue){& py -3.12 tools/animals/grove/stage.py $batch}
    else{& python tools/animals/grove/stage.py $batch}
    if($LASTEXITCODE){throw 'Failed to verify bundled companions'}
    if(!$AnimalLab){
        $packs=@(Get-ChildItem -Path "$batch/*.paw" -File | Sort-Object Name)
        if($packs.Count -ne 36){throw 'Expected 36 signed companions'}
        $resources+=@($packs | ForEach-Object {"/resource:$($_.FullName),Starter.$($_.Name)"})
    }
    & $compiler @opts /target:winexe /main:DesktopCat "/out:$dest\PawCursor.exe" @resources @sources
    if($LASTEXITCODE){throw 'Windows runtime compilation failed'}
    Copy-Item -LiteralPath "$repo/LICENSE","$repo/NOTICE.txt","$PSScriptRoot/licenses/Rust-THIRD-PARTY.txt" -Destination $dest
    if($BenchOnly){
        & $compiler @opts /target:exe /main:RuntimeBench "/out:$dest\RuntimeBench.exe" @resources @sources tools\perf\RuntimeBench.cs
        if($LASTEXITCODE){throw 'Reference benchmark compilation failed'}
    }elseif($Tests){
        $cases=[ordered]@{
            'RuntimeBench'=@('tools/perf/RuntimeBench.cs')
            'MemoryBench'=@('tools/perf/MemoryBench.cs')
            'UpdateChecks'=@('tools/runtime/checks-updates/*.cs')
            'WindowsWindowChecks'=@('tools/runtime/checks-updates/*.cs')
            'Pocket.Verify'=@('checks\*.cs')
            'StudioPackChecks'=@('tools/animals/tests/Panel.cs','tools/runtime/checks-studio/StudioPackChecks.cs')
            'SealPattern'=@('tools/runtime/patterns/SealPattern.cs')
            'AnimalAudit'=@('tools\animals\tests\*.cs')
        }
        if(Test-Path -LiteralPath "$PSScriptRoot/checks/RuntimeChecks.cs"){$cases['RuntimeChecks']=@('tools\runtime\checks\*.cs')}
        if($album){
            $cases['StudioMemory']=@('tools/perf/StudioMemory.cs','tools/runtime/checks-cards/CardStudioChecks.cs')
            # Each card check is a separate STA entry point. The harnesses
            # use isolation directories and are never included in the app.
            foreach($test in (Get-ChildItem -LiteralPath "$PSScriptRoot/checks-cards" -File -Filter 'Card*.cs' | Sort-Object Name)){
                if($test.BaseName -match '(Checks|Reel)$'){$cases[$test.BaseName]=@($test.FullName)}
            }
            $cases['CardTideCinema']=@("$PSScriptRoot\checks-cards\CardTideCinema*.cs","$PSScriptRoot\checks-cards\CardTideSwimChecks.cs")
            $cases['CardGestureRhythm']=@("$PSScriptRoot\checks-cards\CardGestureRhythm.cs")
        }
        foreach($e in $cases.GetEnumerator()){
            $extra=@($e.Value | ForEach-Object { $_.Replace('/','\') })
            if($e.Key -in @('UpdateChecks','WindowsWindowChecks')){$extra+='/define:PAW_TEST_WIRE'}
            & $compiler @opts /target:exe "/main:$($e.Key)" "/out:$dest\$($e.Key).exe" @resources @sources @extra
            if($LASTEXITCODE){throw "Compilation failed for $($e.Key)"}
        }
    }
    Get-Item -LiteralPath "$dest/PawCursor.exe","$dest/paw_packs.dll" | Select-Object Name,Length
}finally{Pop-Location}
