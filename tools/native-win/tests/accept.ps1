[CmdletBinding(DefaultParameterSetName='Stress')]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(ParameterSetName='Stress')][switch]$Long,
    [Parameter(ParameterSetName='Driver')][switch]$SilentEndpoint
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Runtime).Path
$exe=Join-Path $root 'PawCursor.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw "Missing Windows runtime"}
if(-not ('Paw.IsolatedDesktop' -as [type])){
    Add-Type -Path (Join-Path $PSScriptRoot 'IsolatedDesktop.cs')
}
$rc=[Paw.IsolatedDesktop]::Run($exe,$root,$Long.IsPresent,$SilentEndpoint.IsPresent)
$log=Join-Path $root 'session.log'
if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log -Tail 8}
if($rc -ne 0){throw "Desktop checks failed, exit $rc"}
if(!(Select-String -Path $log -Pattern '^PASS session' -Quiet)){throw 'Session summary missing'}
