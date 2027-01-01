# Only for disposable GitHub-hosted Windows runners. Never launch either app.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$Packages
)
$ErrorActionPreference='Stop'
if($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_OS -cne 'Windows' -or
   $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or
   [Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
   ![Environment]::Is64BitProcess -or ![IO.Path]::IsPathFullyQualified($env:RUNNER_TEMP)){
    throw 'This upgrade test requires a disposable GitHub-hosted Windows x64 runner.'
}
. "$PSScriptRoot/layout.ps1"

$source=(Resolve-Path -LiteralPath $Runtime).Path
$layout=@(Get-PreviewLayout)
if((Get-PreviewVersion $source) -cne '2.7.0' -or $layout.Count -ne 14 -or
   @(Get-ChildItem -LiteralPath $source -Recurse -File -Force).Count -ne 14){
    throw 'Expected the complete 14-file PawCursor 2.7.0 runtime.'
}
$expected=@{}
foreach($entry in $layout){
    $file=Get-PreviewSource $source $entry.Path
    $expected[$entry.Path]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
}
$current=Get-PreviewSource $Packages 'PawCursor-2.7.0-Windows-x64.msi'
$family='{5960A9B2-8E75-4320-BC12-62C3599258CC}'
$installer=New-Object -ComObject WindowsInstaller.Installer
$shell=New-Object -ComObject WScript.Shell
$setup='HKCU:\Software\miniongk\PawCursor\Setup'
$local=[Environment]::GetFolderPath('LocalApplicationData')
$defaultDir=Join-Path $local 'PawCursorApp'
$dataDir=Join-Path $local 'PawCursorFusion'
$links=foreach($folder in 'DesktopDirectory','Programs'){
    Join-Path ([Environment]::GetFolderPath($folder,'DoNotVerify')) 'PawCursor.lnk'
}

function Assert-NoInstallation {
    # PowerShell returns null for an empty Windows Installer string list.
    if(@($installer.RelatedProducts($family)).Count -ne 0){ throw 'Unexpected registered PawCursor product.' }
    foreach($path in @($defaultDir)+$links){
        if(Test-Path -LiteralPath $path){ throw "Unexpected path $path" }
    }
    if((Test-Path -LiteralPath $setup) -and (Get-Item -LiteralPath $setup).ValueCount){
        throw 'Unexpected PawCursor setup values.'
    }
}
function Invoke-UpgradeMsi([string]$Action,[string]$Package,[string]$Step,[string]$Destination){
    $log=Join-Path $work "$Step.log"
    $options='/{0} "{1}" /qn /norestart /L*v "{2}"' -f $Action,$Package,$log
    if($Destination){ $options+=' APPDIR="{0}"' -f $Destination }
    $process=Start-Process -FilePath "$env:WINDIR\System32\msiexec.exe" -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    if($process.ExitCode -ne 0){
        if(Test-Path -LiteralPath $log){ Get-Content -LiteralPath $log -Tail 40 | Write-Host }
        throw "$Step failed with MSI exit code $($process.ExitCode). See $log"
    }
}
function Assert-Installation([string]$Version){
    $products=@($installer.RelatedProducts($family))
    if($products.Count -ne 1){ throw "Expected exactly one installed PawCursor product after installing $Version." }
    $product=$products[0]
    $state=Get-ItemProperty -LiteralPath $setup
    if($installer.ProductInfo($product,'VersionString') -cne $Version -or
       $installer.ProductInfo($product,'InstallLocation').TrimEnd('\') -ne $appDir -or
       $state.InstallDir.TrimEnd('\') -ne $appDir -or $state.APPDIR -ne 1 -or
       $state.CONTENT -ne 1 -or $state.Links -ne 1 -or (Test-Path -LiteralPath $defaultDir)){
        throw "Incorrect $Version registration or installation directory."
    }
    $exe=Join-Path $appDir 'PawCursor.exe'
    if([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -cne $Version){
        throw "Incorrect application version in $appDir"
    }
    foreach($path in $links){
        if(!(Test-Path -LiteralPath $path -PathType Leaf)){ throw "Missing shortcut $path" }
        $link=$shell.CreateShortcut($path)
        if($link.TargetPath -ne $exe -or $link.Arguments -cne '--studio' -or
           $link.WorkingDirectory.TrimEnd('\') -ne $appDir){ throw "Incorrect shortcut $path" }
    }
    $files=if($Version -ne '2.7.0'){
        $layout | Where-Object { $_.Name -notin 'PawStudio.exe','paw_scene.dll' }
    }else{ $layout }
    if(@(Get-ChildItem -LiteralPath $appDir -Recurse -File -Force).Count -ne $files.Count){
        throw "Unexpected installed file count for $Version."
    }
    foreach($entry in $files){
        $file=Get-PreviewSource $appDir $entry.Path
        if($Version -eq '2.7.0' -and (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -cne $expected[$entry.Path]){
            throw "Installed SHA256 mismatch for $file"
        }
    }
    Write-Host "Verified PawCursor $Version ($($files.Count) files), custom directory and both shortcuts."
}
function Assert-UserData {
    if(@(Get-ChildItem -LiteralPath $dataDir -Recurse -Force).Count -ne 2 -or
       (Get-FileHash -LiteralPath $marker -Algorithm SHA256).Hash -cne $markerHash){
        throw 'Installer changed the test user data.'
    }
}

function Test-Upgrade([string]$OldVersion,[string]$OldHash){
    Assert-NoInstallation
    if(Test-Path -LiteralPath $dataDir){ throw "Expected a fresh runner. Refusing to touch $dataDir" }
    $work=(New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP ('paw-upgrade-'+[guid]::NewGuid().ToString('N')))).FullName
    $appDir=(New-Item -ItemType Directory -Path (Join-Path $work 'Custom Paw Cursor')).FullName
    Write-Host "MSI logs in $work"
    $legacyName="PawCursor-$OldVersion-Windows-x64.msi"
    $legacy=Join-Path $work $legacyName
    Invoke-WebRequest -Uri "https://github.com/miniongk/PawCursor/releases/download/v$OldVersion/$legacyName" -OutFile $legacy -MaximumRetryCount 3 -RetryIntervalSec 3 -TimeoutSec 120
    if((Get-FileHash -LiteralPath $legacy -Algorithm SHA256).Hash -cne $OldHash){
        throw "Unexpected PawCursor $OldVersion MSI SHA256."
    }
    $installed=$null
    try {
        Invoke-UpgradeMsi i $legacy install $appDir
        $installed=$legacy
        Assert-Installation $OldVersion
        if(Test-Path -LiteralPath $dataDir){ throw 'Legacy MSI created application data.' }
        [void](New-Item -ItemType Directory -Path $dataDir)
        $companions=(New-Item -ItemType Directory -Path (Join-Path $dataDir 'Companions')).FullName
        $marker=(New-Item -ItemType File -Path (Join-Path $companions 'ci-preserve.txt') -Value ([guid]::NewGuid().ToString())).FullName
        $markerHash=(Get-FileHash -LiteralPath $marker -Algorithm SHA256).Hash

        # Match the installed updater. AppSearch must restore InstallDir without APPDIR.
        Invoke-UpgradeMsi i $current upgrade
        $installed=$current
        Assert-Installation '2.7.0'
        Assert-UserData
    } finally {
        if($installed){ Invoke-UpgradeMsi x $installed uninstall }
    }
    Assert-NoInstallation
    if(Test-Path -LiteralPath $appDir){ throw "Uninstall left the application folder $appDir" }
    Assert-UserData
    # Only remove the fixture we created, never recursively remove user data.
    [IO.File]::Delete($marker)
    [IO.Directory]::Delete($companions,$false)
    [IO.Directory]::Delete($dataDir,$false)
    Write-Host "PawCursor $OldVersion -> 2.7.0 upgrade, 14 SHA256 checks, uninstall and user data preservation passed."
}

Test-Upgrade '2.6.3' 'E42FC05E1C962CF837214829571C86836C1CD05C56B06406F75A859853B4A970'
Test-Upgrade '2.6.2' '5E45D7777FD9E737EA6EF8C1EE562EF0470A4D22BDE34D0043510DBED86840BE'
