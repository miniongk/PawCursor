# Read-only verification. No OpenPackage, MSI session, registry calls, installation,
# temporary extraction, shortcut resolution, network access or program launch.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$Zip,
    [string]$Msi,
    [string]$Wix
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/layout.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source=(Resolve-Path -LiteralPath $Runtime).Path
$version=Get-PreviewVersion $source
$files=Get-PreviewLayout
function Assert-Preview([bool]$ok,[string]$what){
    if(!$ok){throw "Preview verification failed: $what"}
}
function Read-PreviewHash([IO.Stream]$stream){
    try{(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
}
$hashes=@{}
$sizes=@{}
foreach($item in $files){
    $file=Get-PreviewSource $source $item.Path
    $hashes[$item.Id]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    $sizes[$item.Id]=(Get-Item -LiteralPath $file).Length
}
$archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Zip).Path)
try{
    Assert-Preview ($archive.Entries.Count -eq 14) 'ZIP allowlist'
    foreach($item in $files){
        $entry=$archive.GetEntry('PawCursorRustPreview/'+$item.Path)
        Assert-Preview ($null -ne $entry -and $entry.Length -eq $sizes[$item.Id]) "ZIP $($item.Path)"
        Assert-Preview ((Read-PreviewHash $entry.Open()) -ceq $hashes[$item.Id]) "ZIP digest $($item.Path)"
    }
}finally{$archive.Dispose()}
Write-Output "PASS preview $version, pinned Studio and renderer, all 14 ZIP payload hashes"
if(!$Msi){return}
if(!$Wix){throw 'Pass the local WiX 3.14.1 directory for MSI inspection.'}
foreach($part in 'Compression','Compression.Cab','WindowsInstaller'){
    $dll=Join-Path $Wix "Microsoft.Deployment.$part.dll"
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $dll).Path)
}
$db=[Microsoft.Deployment.WindowsInstaller.Database]::new(
    (Resolve-Path -LiteralPath $Msi).Path,[Microsoft.Deployment.WindowsInstaller.DatabaseOpenMode]::ReadOnly)
function Assert-Column([string]$sql,[string]$value){
    $v=@($db.ExecuteQuery($sql))
    Assert-Preview ($v.Count -eq 1 -and $v[0] -ceq $value) "$sql expected $value"
}
function Get-PreviewOrder([string]$table,[string]$action){
    $order=$db.ExecuteScalar("SELECT Sequence FROM $table WHERE Action='$action'")
    Assert-Preview ($null -ne $order) "$table / $action"
    [int]$order
}
try{
    $key='Software\miniongk\PawCursorRustPreview\Setup'
    $family='{100AD579-CA58-49A9-A188-802F7BDA0418}'
    Assert-Preview ($db.SummaryInfo.Template -ceq 'x64;2052' -and ($db.SummaryInfo.WordCount -band 8)) 'per-user x64 package'
    Assert-Preview (!$db.ExecutePropertyQuery('ALLUSERS')) 'machine-wide installation'
    Assert-Preview ($db.ExecutePropertyQuery('ProductName') -ceq 'PawCursor Rust Preview') 'product name'
    Assert-Preview ($db.ExecutePropertyQuery('ProductVersion') -ceq $version) 'version'
    Assert-Preview ($db.ExecutePropertyQuery('UpgradeCode') -ceq $family) 'preview product family'
    foreach($code in $db.ExecuteStringQuery('SELECT UpgradeCode FROM Upgrade')){
        Assert-Preview ($code -ceq $family) 'attempted upgrade of another edition'
    }
    $components=@{
        PreviewFiles=@('{696FD2DC-0237-47A2-81DF-B3B1D243DC43}','PreviewApp')
        PreviewLinks=@('{47C87767-0727-4B49-879E-20060FF4AF93}','PreviewApp')
        PreviewAssets=@('{60F0C06B-37D5-4B9D-AE4B-62E46B88115A}','PreviewContent')
    }
    Assert-Preview ($db.ExecuteQuery('SELECT Component FROM Component').Count -eq 3) 'component count'
    foreach($id in $components.Keys){
        Assert-Column "SELECT ComponentId FROM Component WHERE Component='$id'" $components[$id][0]
        Assert-Column "SELECT Directory_ FROM Component WHERE Component='$id'" $components[$id][1]
    }
    Assert-Column "SELECT Value FROM Property WHERE Property='WIXUI_INSTALLDIR'" 'APPDIR'
    Assert-Column "SELECT Argument FROM ControlEvent WHERE Dialog_='InstallDirDlg' AND Control_='ChangeFolder' AND Event='SpawnDialog'" 'BrowseDlg'
    Assert-Column "SELECT Directory_Parent FROM Directory WHERE Directory='APPDIR'" 'LocalAppDataFolder'
    Assert-Column "SELECT Directory_Parent FROM Directory WHERE Directory='PreviewApp'" 'APPDIR'
    Assert-Column "SELECT Directory_Parent FROM Directory WHERE Directory='PreviewContent'" 'PreviewApp'
    Assert-Column "SELECT DefaultDir FROM Directory WHERE Directory='PreviewContent'" 'Content'
    Assert-Preview ($db.ExecuteScalar("SELECT DefaultDir FROM Directory WHERE Directory='PreviewApp'").Split('|')[-1] -ceq 'PawCursorRustPreview') 'dedicated leaf'
    Assert-Column "SELECT Signature_ FROM AppSearch WHERE Property='PREVIOUS_PREVIEW_ROOT'" 'PreviousPreviewRoot'
    Assert-Column "SELECT Signature_ FROM AppSearch WHERE Property='STABLE_LOCATION'" 'StableLocationGuard'
    Assert-Column "SELECT Target FROM CustomAction WHERE Action='SetARPINSTALLLOCATION'" '[PreviewApp]'
    Assert-Column "SELECT Target FROM CustomAction WHERE Action='SetAPPDIR'" '[PREVIOUS_PREVIEW_ROOT]'
    foreach($table in 'InstallUISequence','InstallExecuteSequence'){
        $a=Get-PreviewOrder $table 'AppSearch'
        $b=Get-PreviewOrder $table 'SetAPPDIR'
        $c=Get-PreviewOrder $table 'CostInitialize'
        Assert-Preview ($a -lt $b -and $b -lt $c) "$table folder order"
        Assert-Column "SELECT Condition FROM $table WHERE Action='SetAPPDIR'" 'NOT APPDIR AND PREVIOUS_PREVIEW_ROOT'
    }
    $order=0
    foreach($action in 'CostFinalize','BlockStableFolder','InstallValidate','InstallInitialize','RemoveExistingProducts','InstallFinalize'){
        $next=Get-PreviewOrder 'InstallExecuteSequence' $action
        Assert-Preview ($order -lt $next) "upgrade and rollback sequence at $action"
        $order=$next
    }
    Assert-Column "SELECT Condition FROM InstallExecuteSequence WHERE Action='BlockStableFolder'" 'NOT Installed AND STABLE_LOCATION AND (PreviewApp ~= STABLE_LOCATION)'
    Assert-Column "SELECT Type FROM CustomAction WHERE Action='BlockStableFolder'" '19'
    foreach($action in $db.ExecuteStringQuery('SELECT Action FROM CustomAction')){
        Assert-Preview ($action -cin 'SetROOTDRIVE','SetAPPDIR','SetARPINSTALLLOCATION','BlockStableFolder','WixUIValidatePath','WixUIPrintEula') "unexpected custom action $action"
    }
    $registry=@($db.ExecuteQuery('SELECT Root,`Key`,Name,Value FROM Registry'))
    Assert-Preview ($registry.Count -eq 16) 'unexpected registry volume'
    for($n=0;$n -lt $registry.Count;$n+=4){
        Assert-Preview ($registry[$n] -eq 1 -and $registry[$n+1] -ceq $key) 'foreign registry write'
    }
    Assert-Column "SELECT Value FROM Registry WHERE Name='ParentDir'" '[APPDIR]'
    Assert-Column "SELECT Value FROM Registry WHERE Name='InstallDir'" '[PreviewApp]'
    $remove=@($db.ExecuteQuery('SELECT DirProperty,FileName,InstallMode FROM RemoveFile'))
    Assert-Preview ($remove.Count -eq 6) 'uninstall count'
    for($n=0;$n -lt $remove.Count;$n+=3){
        Assert-Preview ($remove[$n] -cin 'PreviewApp','PreviewContent' -and !$remove[$n+1] -and $remove[$n+2] -eq 2) 'uninstall removes a user file'
    }
    Assert-Preview ($db.ExecuteQuery('SELECT Shortcut FROM Shortcut').Count -eq 2) 'shortcut count'
    foreach($location in 'DesktopFolder','ProgramMenuFolder'){
        $link=@($db.ExecuteQuery("SELECT Name,Target,Arguments,WkDir FROM Shortcut WHERE Directory_='$location'"))
        Assert-Preview ($link.Count -eq 4 -and $link[0].Split('|')[-1] -ceq 'PawCursor Rust Preview' -and
            $link[1] -ceq '[PreviewApp]PawCursor.exe' -and $link[2] -ceq '--studio' -and $link[3] -ceq 'PreviewApp') "shortcut $location"
    }
    Write-Output 'PASS independent upgrade identity, custom location, rollback sequence, HKCU ownership and two preview shortcuts'
    Assert-Preview ($db.ExecuteQuery('SELECT File FROM File').Count -eq 14) 'MSI allowlist'
    $cabinet=$db.ExecuteScalar('SELECT Cabinet FROM Media')
    Assert-Preview ($cabinet -cmatch '^#[a-zA-Z0-9]+\.cab$') 'embedded cabinet'
    $view=$db.OpenView("SELECT Data FROM _Streams WHERE Name='$($cabinet.Substring(1))'")
    $bytes=[IO.MemoryStream]::new()
    $cab=[Microsoft.Deployment.Compression.Cab.CabEngine]::new()
    $cab.UseTempFiles=$false
    try{
        $view.Execute()
        $record=$view.Fetch()
        try{
            $stream=$record.GetStream(1)
            try{$stream.CopyTo($bytes)}finally{$stream.Dispose()}
        }finally{$record.Dispose()}
        $bytes.Position=0
        $members=$cab.GetFileInfo($bytes)
        Assert-Preview ($members.Count -eq 14) 'CAB allowlist'
        foreach($item in $files){
            $row=@($db.ExecuteQuery("SELECT FileName,Component_,FileSize FROM File WHERE File='$($item.Id)'"))
            Assert-Preview ($row.Count -eq 3 -and $row[0].Split('|')[-1] -ceq $item.Name -and
                $row[1] -ceq $item.Component -and $row[2] -eq $sizes[$item.Id]) "MSI layout $($item.Name)"
            $bytes.Position=0
            $digest=Read-PreviewHash $cab.Unpack($bytes,$item.Id)
            Assert-Preview ($digest -ceq $hashes[$item.Id]) "CAB digest $($item.Name)"
        }
    }finally{$cab.Dispose();$bytes.Dispose();$view.Dispose()}
    Write-Output 'PASS all 14 MSI cabinet files match the ZIP and expected runtime, verified entirely in memory'
}finally{$db.Dispose()}
