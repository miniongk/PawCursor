# Run in a full checkout on Windows x64. Requires the Windows runtime build
# tree (including its obj/*.g.cs), SDK 10, MSVC, Rust, .NET Framework, Git.
# All DLLs, profiles, CSVs and comparisons live in a fresh work directory.
param(
    [Parameter(Mandatory=$true)][Alias('RuntimeRoot')][string]$Runtime,
    [string]$Work = [IO.Path]::GetTempPath(),
    [ValidateSet('All','Pixels','Sound')][string]$Mode = 'All',
    [switch]$Benchmark,
    [string]$Candidate,
    [switch]$Offline,
    [string]$VcVars
)
$ErrorActionPreference='Stop'
$rt=(Resolve-Path -LiteralPath $Runtime).Path
$dir=[IO.Path]::GetFullPath((Join-Path $Work ('scene-'+[Guid]::NewGuid().ToString('N'))))
$baseline='1448eba2976e9514f5f4cf5077ce7b7132e5af19'
$ref=Join-Path $dir 'reference'
[void][IO.Directory]::CreateDirectory($ref)
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$disable=$env:PAWCURSOR_DISABLE_UPDATES
$env:PAWCURSOR_DISABLE_UPDATES='1'
Write-Host "Isolated test root $dir"

function Publish-SceneCheck([string]$folder,[string]$audioTest) {
    $dest="$dir\$folder"
    $opts=@('runtime/scene/paw_scene.csproj','-r','win-x64','-c','Release',
        "-p:RuntimeRoot=$rt","-p:SceneAudioTest=$audioTest",
        "-p:BaseIntermediateOutputPath=$dir/$folder-obj/",
        "-p:BaseOutputPath=$dir/$folder-bin/",'-o',$dest)
    if($Offline){
        $config="$dir/offline.config"
        [IO.File]::WriteAllText($config,'<configuration><packageSources><clear /></packageSources></configuration>')
        $opts+=@('-p:NuGetAudit=false',"-p:RestoreConfigFile=$config")
    }
    & dotnet publish @opts
    if($LASTEXITCODE){throw 'NativeAOT build failed'}
    foreach($f in 'paw_packs.dll','paw_raster.dll','Content'){
        Copy-Item -LiteralPath "$rt\$f" -Destination $dest -Recurse
    }
}

function Build-ReferenceCheck([string]$folder,[string]$entry) {
    $defines='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL;PAW_CARD_LAB;PAW_RUST'
    $opts=@('/nologo','/utf8output','/unsafe','/platform:x64','/codepage:65001','/optimize+',"/define:$defines")
    $sources=@("$ref\src\*.cs","$ref\src\Pocket\*.cs","$ref\tools\animals\*.cs",
        "$rt\obj\AnimalBook.g.cs","$rt\obj\MediaIndex.g.cs","$rt\obj\PackRuntime.g.cs",
        "$ref\tools\runtime\checks-cards\CardStudioChecks.cs","runtime\scene\tests\$entry.cs")
    $resources=@(Get-ChildItem -LiteralPath "$ref\assets\cards" -Filter '*.wav' -File | ForEach-Object {
        "/resource:$($_.FullName),Cards.$($_.Name)"
    })
    $resources+=@(Get-ChildItem -LiteralPath "$ref\tools\animals\grove\packs" -Filter '*.paw' -File | ForEach-Object {
        "/resource:$($_.FullName),Starter.$($_.Name)"
    })
    & $compiler @opts /target:exe "/main:$entry" "/out:$dir\$folder\$entry.exe" @resources @sources
    if($LASTEXITCODE){throw "Reference compile failed for $entry"}
}

function Build-SceneConsumer([string]$name) {
    $lib="$dir\production-bin\Release\net10.0-windows\win-x64\native\paw_scene.lib"
    $flags='/nologo /EHsc /std:c++17 /W4 /O2 /utf-8'
    $cmd='call "'+$VcVars+'" > nul && cl '+$flags+' /Fe:"'+$dir+'\production\'+$name+'.exe" /Fo:"'+$dir+'\'+$name+'.obj" "runtime\scene\tests\'+$name+'.cpp" "'+$lib+'"'
    & cmd.exe /d /c $cmd
    if($LASTEXITCODE){throw "Native consumer compile failed for $name"}
}

Push-Location -LiteralPath (Resolve-Path "$PSScriptRoot/../../..")
try{
    & git archive --format=tar -o "$dir\reference.tar" $baseline -- src 'tools/animals/*.cs' 'tools/animals/grove/packs/*.paw' 'assets/cards/*.wav' 'tools/runtime/checks-cards/CardStudioChecks.cs'
    if($LASTEXITCODE){throw "Missing reference $baseline. Use a full checkout."}
    & tar -xf "$dir\reference.tar" -C $ref
    if($LASTEXITCODE){throw 'Failed extracting reference sources'}
    if($Mode -ne 'Sound'){
        if(!$VcVars){
            $vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
            $VcVars=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find VC\Auxiliary\Build\vcvars64.bat | Select-Object -First 1
        }
        if(!$VcVars){throw 'Could not locate vcvars64.bat. Pass -VcVars with its path.'}
        Publish-SceneCheck production false
        if($Candidate){
            # Keep the import library but execute the DLL from the actual
            # delivered package, in a scratch tree. Audio adds test exports
            # and always uses a separate binary.
            $bin=(Resolve-Path -LiteralPath $Candidate).Path
            foreach($file in 'paw_packs.dll','paw_raster.dll','Content/animals.pawbase','Content/pocket.pawbase','Content/voices.pawbase','Content/effects.pawbase','Content/portraits.pawbase'){
                if((Get-FileHash -LiteralPath "$bin/$file").Hash -ne (Get-FileHash -LiteralPath "$dir/production/$file").Hash){throw "Mismatched candidate $file"}
            }
            Copy-Item -LiteralPath "$bin/paw_scene.dll" -Destination "$dir/production/paw_scene.dll" -Force
            Get-FileHash "$dir/production/*.dll" | Export-Csv -Path "$dir/candidate.csv"
        }
        Build-SceneConsumer scene_smoke
        & "$dir\production\scene_smoke.exe" "$dir\smoke" "tools\runtime\fixtures" | Tee-Object "$dir\smoke.log"
        if($LASTEXITCODE){throw 'Scene smoke test failed'}
        Build-SceneConsumer scene_recovery
        & "$dir\production\scene_recovery.exe" "$dir\recovery" | Tee-Object "$dir\recovery.log"
        if($LASTEXITCODE){throw 'Scene recovery failed'}
        Build-ReferenceCheck production ReferencePixels
        & "$dir\production\ReferencePixels.exe" "$dir\pixels" | Tee-Object "$dir\pixels.log"
        if($LASTEXITCODE){throw 'Pixel, position or cue mismatch'}
        if($Benchmark){
            Build-SceneConsumer scene_bench
            & "$dir\production\scene_bench.exe" "$dir\perf" | Tee-Object "$dir\cold.csv"
            if($LASTEXITCODE){throw 'Cold benchmark failed'}
            & "$dir\production\scene_bench.exe" "$dir\perf" --warm | Tee-Object "$dir\warm.csv"
            if($LASTEXITCODE){throw 'Warm benchmark failed'}
            Build-SceneConsumer scene_switch
            & "$dir\production\scene_switch.exe" "$dir\switch" | Tee-Object "$dir\switch.csv"
            if($LASTEXITCODE){throw 'Role-switch benchmark failed'}
            Build-SceneConsumer scene_packs
            & "$dir\production\scene_packs.exe" "$dir\packs" | Tee-Object "$dir\packs-cold.csv"
            if($LASTEXITCODE){throw 'Cold catalogue benchmark failed'}
            & "$dir\production\scene_packs.exe" "$dir\packs" --warm | Tee-Object "$dir\packs-warm.csv"
            if($LASTEXITCODE){throw 'Warm catalogue benchmark failed'}
        }
    }
    if($Mode -ne 'Pixels'){
        # Dedicated intermediates: a test export must never enter the production DLL.
        Publish-SceneCheck audio true
        Build-ReferenceCheck audio VoiceProof
        & rustc --edition=2021 --crate-type cdylib --crate-name proof_mixer -C opt-level=s -C codegen-units=1 -C lto=true -C panic=abort -o "$dir\audio\proof_mixer.dll" runtime/scene/tests/proof_mixer.rs
        if($LASTEXITCODE){throw 'Failed compiling Rust test callbacks'}
        foreach($pass in 'rust','paired'){
            # "rust" vs unmodified Framework code, "paired" vs the scene's managed mixer.
            & "$dir\audio\VoiceProof.exe" "$dir\voice-$pass" $pass | Tee-Object "$dir\voice-$pass.log"
            if($LASTEXITCODE){throw "Sound mismatch ($pass)"}
        }
    }
    Write-Host "PASS $Mode, reports in $dir"
}finally{
    $env:PAWCURSOR_DISABLE_UPDATES=$disable
    Pop-Location
}
