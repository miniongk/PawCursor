#requires -Version 7.2
# Test a real staged Windows x64 package. Keep the runtime and user's desktop
# untouched. See ../README.md for prerequisites and measurement boundaries.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Standard,
    [string]$Work=[IO.Path]::GetTempPath(),
    [switch]$Full,
    [switch]$SilentEndpoint
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use Windows x64 and 64-bit PowerShell 7.'}
$repo=(Resolve-Path -LiteralPath "$PSScriptRoot/../../..").Path
$stage=(Resolve-Path -LiteralPath $Runtime).Path
$std=(Resolve-Path -LiteralPath $Standard).Path
$parent=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)
$lab=Join-Path $parent ('check-'+[Guid]::NewGuid().ToString('N').Substring(0,12))
if($lab.StartsWith($stage.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){
    throw 'Keep test logs and profiles outside the runtime folder.'
}
Write-Host "Isolated Windows checks in $lab"
$dir=Join-Path $lab 'app'
[void][IO.Directory]::CreateDirectory("$dir/Content")
. "$PSScriptRoot/../installer/layout.ps1"
$inputs=foreach($entry in Get-PreviewLayout){
    $name=$entry.Path
    $inputFile=Get-Item -LiteralPath (Join-Path $stage $name) -Force
    if($inputFile.PSIsContainer -or ($inputFile.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw "Unexpected runtime entry $name"
    }
    Copy-Item -LiteralPath $inputFile.FullName -Destination (Join-Path $dir $name)
    [pscustomobject]@{path=$name;sha256=(Get-FileHash -LiteralPath (Join-Path $dir $name)).Hash}
}
$inputs|Export-Csv "$lab/runtime.csv"
[void](Get-PreviewVersion $dir)
if(!('Paw.IsolatedDesktop' -as [type])){Add-Type -Path "$PSScriptRoot/IsolatedDesktop.cs"}
$prior=@{}
foreach($name in 'PAWCURSOR_DISABLE_UPDATES','CARGO_NET_OFFLINE','RUSTUP_TOOLCHAIN','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE'){
    $prior[$name]=[Environment]::GetEnvironmentVariable($name,'Process')
}
function Invoke-CheckStage([string]$Name,[scriptblock]$Step){
    Write-Host "Running $Name"
    $output=Join-Path $lab "$Name.log"
    try{
        & $Step *> $output
        Get-Content -LiteralPath $output -Tail 1
    }catch{
        Get-Content -LiteralPath $output -Tail 12 -ErrorAction SilentlyContinue
        throw
    }
}
Push-Location -LiteralPath $repo
try{
    $env:PAWCURSOR_DISABLE_UPDATES='1'
    $env:CARGO_NET_OFFLINE='true'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='true'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
    if(!$env:RUSTUP_TOOLCHAIN -or $env:RUSTUP_TOOLCHAIN -like '*-gnu'){$env:RUSTUP_TOOLCHAIN='stable-x86_64-pc-windows-msvc'}
    $result=[Paw.IsolatedDesktop]::RunFixture("$dir/PawCursor.exe",$dir,'--test',180000)
    if($result -or !(Select-String -LiteralPath "$dir/checks.log" -Pattern '^PASS roles=' -Quiet)){throw "Desktop model sweep failed ($result)"}
    Get-Content "$dir/checks.log" -Tail 1
    Write-Host 'Running Rust, Studio, update, speech and reward checks'
    $cli='-NoLogo -NoProfile -NonInteractive -File "{0}" -Lab "{1}" -Standard "{2}"' -f "$PSScriptRoot/fixtures.ps1",$lab,$std.TrimEnd('\')
    $result=[Paw.IsolatedDesktop]::RunFixture("$PSHOME/pwsh.exe",$repo,$cli,600000)
    if($result -or !(Select-String -LiteralPath "$lab/fixtures.log" -Pattern '^PASS isolated' -Quiet)){
        Get-Content -LiteralPath "$lab/fixtures.log" -Tail 20 -ErrorAction SilentlyContinue
        throw "Fixture checks failed ($result)"
    }
    Invoke-CheckStage 'host' {
        & "$PSScriptRoot/accept.ps1" -Runtime $dir -Long:$Full
        Copy-Item -LiteralPath "$dir/session.log" -Destination "$lab/session.log"
    }
    if($SilentEndpoint){
        Invoke-CheckStage 'audio-driver' {
            & "$PSScriptRoot/accept.ps1" -Runtime $dir -SilentEndpoint
            Copy-Item -LiteralPath "$dir/session.log" -Destination "$lab/device.log"
        }
    }
    if($Full){
        Invoke-CheckStage 'visual' {& "$PSScriptRoot/visual/verify.ps1" -Runtime $dir -Work $lab}
        $old=(Get-ChildItem -LiteralPath $lab -Filter 'visual-*' -Directory).FullName
        $sceneTests=Join-Path $repo 'runtime/scene/tests'
        Invoke-CheckStage 'scene' {& "$sceneTests/verify.ps1" -Runtime $std -Candidate $dir -Offline -Work $lab -Benchmark}
        Invoke-CheckStage 'soak' {& "$sceneTests/soak.ps1" -Native $dir -Work $lab}
        Invoke-CheckStage 'compare' {& "$sceneTests/compare.ps1" -Legacy "$old/reference" -Native $dir -Work $lab}
    }
    foreach($item in $inputs){
        $file=Join-Path $stage $item.path
        if((Get-FileHash -LiteralPath $file).Hash -ne $item.sha256){throw "Input changed during tests: $file"}
    }
    Write-Host "PASS Windows runtime $lab"
}finally{
    Pop-Location
    foreach($name in $prior.Keys){[Environment]::SetEnvironmentVariable($name,$prior[$name],'Process')}
}
