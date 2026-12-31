#requires -Version 7.2
# Stages a new folder only. This script never opens PawCursor or reads a user profile.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Output,
    [string]$Work='',
    [switch]$Offline,
    [switch]$ForceScalar
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use 64-bit PowerShell 7 on Windows.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$dest=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $dest){throw 'Choose a new output directory. Existing folders are never replaced.'}
if(!$Work){$Work=Join-Path ([IO.Path]::GetTempPath()) ('paw-build-'+[Guid]::NewGuid().ToString('N'))}
$workRoot=[IO.Path]::GetFullPath($Work)
if($workRoot.StartsWith($dest.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $workRoot -eq $dest){
    throw 'Keep intermediate files outside the output directory.'
}
$std=Join-Path $workRoot 'standard'
$scene=Join-Path $workRoot 'native'
$stage=Join-Path $workRoot ('stage-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$utf8=[Text.UTF8Encoding]::new($false)
. "$PSScriptRoot/installer/layout.ps1"

function Add-NativeNotices([string]$Folder,[string]$Assets){
    $doc=Get-Content -LiteralPath $Assets -Raw | ConvertFrom-Json -AsHashtable
    $names=@($doc.libraries.Keys|Where-Object {$_ -like 'System.Drawing.Common/*'})
    foreach($item in $doc.project.frameworks.Values.downloadDependencies){
        if($item.name -eq 'Microsoft.NETCore.App.Runtime.NativeAOT.win-x64' -and $item.version -match '\[([^,\]]+)'){
            $names+=$item.name+'/'+$Matches[1]
        }
    }
    if($names.Length -ne 2){throw 'Cannot determine .NET runtime licenses from build assets.'}
    $notices=Join-Path $Folder 'NOTICE.txt'
    [IO.File]::AppendAllText($notices,"`n`nWindows preview - additional .NET components linked into paw_scene.dll`n",$utf8)
    foreach($name in $names){
        $dir=$doc.packageFolders.Keys | ForEach-Object {Join-Path $_ $name.ToLowerInvariant()} |
            Where-Object {Test-Path -LiteralPath $_ -PathType Container} |Select-Object -First 1
        if(!$dir){throw "Cannot find package $name"}
        [IO.File]::AppendAllText($notices,"`n$name`n",$utf8)
        foreach($part in 'LICENSE.TXT','THIRD-PARTY-NOTICES.TXT'){
            $body=[IO.File]::ReadAllText((Join-Path $dir $part))
            [IO.File]::AppendAllText($notices,"`n$body`n",$utf8)
        }
    }
    [IO.File]::AppendAllText((Join-Path $Folder 'Rust-THIRD-PARTY.txt'),
        "`nThe Windows preview host PawCursor.exe also includes the Rust standard library covered above. The host has no third-party Cargo dependencies.`n",$utf8)
}
$saved=@{}
foreach($name in 'CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS','CARGO_ENCODED_RUSTFLAGS','RUSTFLAGS','RUSTUP_TOOLCHAIN','PAW_SCENE_SHA256','PAW_STUDIO_SHA256','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE'){
    $saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process')
}
Push-Location $repo
try{
    if(!$env:RUSTUP_TOOLCHAIN -or $env:RUSTUP_TOOLCHAIN -like '*-gnu'){$env:RUSTUP_TOOLCHAIN='stable-x86_64-pc-windows-msvc'}
    if(!(rustc -vV|Select-String -SimpleMatch 'host: x86_64-pc-windows-msvc')){throw 'Install the Rust Windows x64 MSVC toolchain.'}
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='true'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
    $env:CARGO_ENCODED_RUSTFLAGS=$null
    $env:RUSTFLAGS=$null
    $env:CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS='-Ctarget-feature=+crt-static'
    Write-Host "Building Windows preview intermediates in $workRoot"
    & "$repo/tools/runtime/build.ps1" -Output $std -Offline:$Offline -ForceScalar:$ForceScalar
    if($LASTEXITCODE){throw 'Content and native library build failed.'}
    foreach($f in 'paw_packs.dll','paw_raster.dll','NOTICE.txt','LICENSE','Rust-THIRD-PARTY.txt'){
        Copy-Item -LiteralPath (Join-Path $std $f) -Destination $stage
    }
    [void][IO.Directory]::CreateDirectory("$stage/Content")
    foreach($f in Get-PreviewLayout|Where-Object {$_.Path -like 'Content/*'}){
        Copy-Item -LiteralPath (Join-Path $std $f.Path) -Destination "$stage/Content"
    }
    Copy-Item -LiteralPath "$PSScriptRoot/installer/QuickStart.zh.txt" -Destination "$stage/QuickStart.txt"
    & "$PSScriptRoot/studio/build.ps1" -Runtime $std -Output $stage
    if($LASTEXITCODE){throw 'Studio build failed.'}
    $opts=@('-p:NuGetAudit=false')
    if($Offline){
        $config=Join-Path $workRoot 'offline.config'
        [IO.File]::WriteAllText($config,'<configuration><packageSources><clear /></packageSources></configuration>',$utf8)
        $opts+="-p:RestoreConfigFile=$config"
    }
    dotnet publish runtime/scene/paw_scene.csproj -c Release -r win-x64 "-p:RuntimeRoot=$std" `
        "-p:BaseIntermediateOutputPath=$scene/obj/" "-p:BaseOutputPath=$scene/bin/" @opts -o "$scene/out"
    if($LASTEXITCODE){throw 'NativeAOT model build failed.'}
    Copy-Item -LiteralPath "$scene/out/paw_scene.dll" -Destination $stage
    Add-NativeNotices $stage "$scene/obj/project.assets.json"
    $env:PAW_SCENE_SHA256=(Get-FileHash -LiteralPath "$stage/paw_scene.dll" -Algorithm SHA256).Hash
    $env:PAW_STUDIO_SHA256=(Get-FileHash -LiteralPath "$stage/PawStudio.exe" -Algorithm SHA256).Hash
    $flags=@('--locked','--release','--target-dir',"$workRoot/host")
    if($Offline){$flags+='--offline'}
    cargo build --manifest-path runtime/windows/Cargo.toml @flags
    if($LASTEXITCODE){throw 'Rust Windows host build failed.'}
    Copy-Item -LiteralPath "$workRoot/host/release/PawCursor.exe" -Destination $stage
    $version=Get-PreviewVersion $stage
    foreach($f in Get-PreviewLayout){[void](Get-PreviewSource $stage $f.Path)}
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    Copy-Item -LiteralPath $stage -Destination $dest -Recurse
    if((Get-PreviewVersion $dest) -ne $version){throw 'The output was changed while staging.'}
    Write-Host "Windows x64 $version (Rust preview) ready in $dest"
}finally{
    Pop-Location
    foreach($name in $saved.Keys){[Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')}
}
