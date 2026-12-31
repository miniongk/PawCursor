[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [string]$Work=[IO.Path]::GetTempPath()
)
$ErrorActionPreference='Stop'
$runtimeRoot=(Resolve-Path -LiteralPath $Runtime).Path
$stage=Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Work)) ('ledger-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
Write-Host "Isolated fixtures $stage"
foreach($file in 'paw_packs.dll','paw_raster.dll','Content'){
    Copy-Item -LiteralPath (Join-Path $runtimeRoot $file) -Destination $stage -Recurse
}
# Only the isolated check build has the mock clock. No mounted user profile,
# credentials, internet, package manager or installed runtime is needed.
& "$PSScriptRoot\..\..\studio\build.ps1" -Checks -LedgerChecks -Runtime $runtimeRoot -Output $stage
$hostExe=Join-Path $stage 'LedgerHost.exe'
& rustc.exe --edition=2021 --crate-name paw_ledger_checks "$PSScriptRoot\handoff.rs" -o $hostExe
if($LASTEXITCODE){throw 'Ledger driver compilation failed'}
& $hostExe
if($LASTEXITCODE){throw "Ledger handoff failed, see $stage"}
