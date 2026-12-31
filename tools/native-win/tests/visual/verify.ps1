[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [string]$Work=[IO.Path]::GetTempPath()
)
$ErrorActionPreference='Stop'
$commit='1448eba2976e9514f5f4cf5077ce7b7132e5af19'
$repo=(Resolve-Path "$PSScriptRoot/../../../..").Path
$runtimeRoot=(Resolve-Path -LiteralPath $Runtime).Path
$root=Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)) ('visual-'+[Guid]::NewGuid().ToString('N'))
$source=Join-Path $root 'source'
$old=Join-Path $root 'reference'
$new=Join-Path $root 'candidate'
Write-Host "Isolated visual comparison $root"
foreach($dir in $source,$old,$new){
    [void][IO.Directory]::CreateDirectory($dir)
}
& git -C $repo archive --format=zip -o "$root\reference.zip" $commit -- LICENSE NOTICE.txt assets src native tools runtime sounds
if($LASTEXITCODE){throw 'The reference commit is not available in this checkout'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory("$root\reference.zip",$source,[Text.Encoding]::UTF8)
$flags=$env:CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS
try{
    $env:CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS='-Ctarget-feature=+crt-static'
    & "$source\tools\runtime\build.ps1" -Output $old -Offline
    if($LASTEXITCODE){throw 'Offline reference build failed'}
}finally{$env:CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS=$flags}
foreach($file in 'PawStudio.exe','paw_raster.dll','paw_packs.dll','Content'){
    Copy-Item -LiteralPath (Join-Path $runtimeRoot $file) -Destination $new -Recurse
}
$packs=@(Get-ChildItem -Path "$source\tools\animals\grove\packs\*.paw" -File)
if($packs.Count -ne 36){throw 'Expected 36 reference companions'}
foreach($dir in $old,$new){
    [void][IO.Directory]::CreateDirectory("$dir\Companions")
    $packs|Copy-Item -Destination "$dir\Companions"
}
if(!('Paw.IsolatedDesktop' -as [type])){
    Add-Type -Path "$PSScriptRoot\..\IsolatedDesktop.cs"
}
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler /nologo /optimize+ /unsafe /platform:x64 /codepage:65001 "/out:$root\Visual.exe" "$PSScriptRoot\Visual.cs"
if($LASTEXITCODE){throw 'Could not compile Visual.exe'}
foreach($dir in $old,$new){
    Copy-Item -LiteralPath "$root\Visual.exe" -Destination $dir
    $code=[Paw.IsolatedDesktop]::Run("$dir\Visual.exe",$dir,$false,$false)
    if(Test-Path -LiteralPath "$dir\render.log"){Get-Content -LiteralPath "$dir\render.log"}
    if($code){throw "Isolated render failed with $code in $dir"}
}
& "$root\Visual.exe" --compare
if($LASTEXITCODE){throw "Studio pixels differ. See $root\comparison.csv"}
Write-Host "PNG frames in $new\frames"
