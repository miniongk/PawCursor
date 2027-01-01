# Read-only verification. No installer session, registry calls, installation,
# disk extraction, shortcut resolution, network access or program launch.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$Zip,
    [string]$Msi,
    [string]$Wix,
    [string]$PreviousPackages
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/layout.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source=(Resolve-Path -LiteralPath $Runtime).Path
$version=Get-PreviewVersion $source
$files=@(Get-PreviewLayout)
function Assert-Setup([bool]$ok,[string]$what){
    if(!$ok){throw "Windows package verification failed: $what"}
}
function Read-PayloadHash([IO.Stream]$stream){
    try{(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
}
function Test-PayloadMachine([string]$path){
    $pe=[IO.BinaryReader]::new([IO.File]::OpenRead($path))
    try{
        $pe.BaseStream.Position=60
        $pe.BaseStream.Position=$pe.ReadInt32()
        Assert-Setup ($pe.ReadUInt32() -eq 0x4550 -and $pe.ReadUInt16() -eq 0x8664) "x64 binary $path"
    }finally{$pe.Dispose()}
}
function Test-ManagedContract([byte[]]$bytes,[string]$name){
    # In 2.6.3 these strings belonged to the desktop executable. In 2.7.0
    # Studio owns the update client while the new host shares the session.
    # CLR user strings can start on either byte.
    $even=[Text.Encoding]::Unicode.GetString($bytes)
    $odd=[Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1)
    foreach($literal in 'PawCursorFusion','Local\PawCursor.Fusion.','updates-v1.txt','stable',
                         'PawCursor-Update-1','win-x64-msi','-Windows-x64.msi','PawCursor-win-x64.zip'){
        Assert-Setup ($even.Contains($literal) -or $odd.Contains($literal)) "$name compatibility $literal"
    }
    foreach($literal in 'PawCursor-Lab-Update-1','PawCursor-Offline-Simulation-1'){
        Assert-Setup (!$even.Contains($literal) -and !$odd.Contains($literal)) "$name test protocol $literal"
    }
}
function Test-ReleaseContract {
    # Check the shared 2.x profile and single-instance channel in both binaries.
    $program=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$source/PawCursor.exe"))
    foreach($literal in 'PawCursorFusion','Local\PawCursor.Fusion.'){
        Assert-Setup ($program.Contains($literal)) "host identity $literal"
    }
    # WindowsUpdate compares the managed assembly version, not the Win32 resources.
    $assembly=[Reflection.AssemblyName]::GetAssemblyName("$source/PawStudio.exe")
    Assert-Setup ($assembly.Name -ceq 'PawStudio' -and $assembly.Version.ToString(3) -ceq $version) 'version advertised to the updater'
    Test-ManagedContract ([IO.File]::ReadAllBytes("$source/PawStudio.exe")) 'Studio'
    foreach($name in 'QuickStart.txt','NOTICE.txt','Rust-THIRD-PARTY.txt'){
        $text=[IO.File]::ReadAllText("$source/$name")
        Assert-Setup ($text -notmatch 'PawCursorRustPreview|Rust Preview|Windows preview|预览版|体验版') "release text $name"
        if($name -eq 'QuickStart.txt'){
            Assert-Setup ($text.Contains("PawCursor-$version-Windows-x64.msi") -and $text.Contains('PawCursor-win-x64.zip')) 'release instructions'
        }
    }
}
$hashes=@{}
$sizes=@{}
foreach($item in $files){
    $file=Get-PreviewSource $source $item.Path
    if($item.Name -match '\.(exe|dll)$'){Test-PayloadMachine $file}
    $hashes[$item.Id]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    $sizes[$item.Id]=(Get-Item -LiteralPath $file).Length
}
Test-ReleaseContract
$zipPath=(Resolve-Path -LiteralPath $Zip).Path
$base="PawCursor-$version-Windows-x64"
Assert-Setup ([IO.Path]::GetFileName($zipPath) -ceq 'PawCursor-win-x64.zip') 'portable update filename'
$archive=[IO.Compression.ZipFile]::OpenRead($zipPath)
try{
    Assert-Setup ($files.Count -eq 14 -and $archive.Entries.Count -eq 14) 'ZIP allowlist'
    foreach($item in $files){
        $entry=$archive.GetEntry('PawCursor/'+$item.Path)
        Assert-Setup ($null -ne $entry -and $entry.Length -eq $sizes[$item.Id]) "ZIP $($item.Path)"
        Assert-Setup ((Read-PayloadHash $entry.Open()) -ceq $hashes[$item.Id]) "ZIP digest $($item.Path)"
    }
}finally{$archive.Dispose()}
$expected=''
if($Msi){
    $msiPath=(Resolve-Path -LiteralPath $Msi).Path
    Assert-Setup ([IO.Path]::GetFileName($msiPath) -ceq "$base.msi") 'stable update filename'
    Assert-Setup ((Get-Item -LiteralPath $msiPath).Length -le 256MB) 'update package size'
    $expected=(Get-FileHash -LiteralPath $msiPath).Hash.ToLowerInvariant()+"  $base.msi`n"
}
$expected+=(Get-FileHash -LiteralPath $zipPath).Hash.ToLowerInvariant()+"  PawCursor-win-x64.zip`n"
foreach($name in "$base.sha256",'SHA256SUMS-Windows.txt'){
    $path=Join-Path ([IO.Path]::GetDirectoryName($zipPath)) $name
    $record=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($path))
    if(!$Msi){
        # A ZIP-only check also accepts a full release manifest.
        $record=$record -creplace ('^[0-9a-f]{64}  '+[regex]::Escape("$base.msi")+'\n'),''
    }
    Assert-Setup ($record -ceq $expected) "SHA-256 record $name"
}
Write-Output "PASS PawCursor $version x64, stable update channel, profile, pinned Studio and scene, 14 ZIP payload hashes and SHA-256 records"
if(!$Msi){
    if($PreviousPackages){throw 'The compatibility comparison requires -Msi and -Wix.'}
    return
}
if(!$Wix){throw 'Pass the local WiX 3.14.1 directory for MSI inspection.'}
foreach($part in 'Compression','Compression.Cab','WindowsInstaller'){
    $dll=Join-Path $Wix "Microsoft.Deployment.$part.dll"
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $dll).Path)
}
function Assert-Column([string]$sql,[string]$value){
    $v=@($db.ExecuteQuery($sql))
    Assert-Setup ($v.Count -eq 1 -and $v[0] -ceq $value) "$sql expected $value"
}
function Get-SetupOrder([string]$table,[string]$action){
    $order=$db.ExecuteScalar("SELECT Sequence FROM $table WHERE Action='$action'")
    Assert-Setup ($null -ne $order) "$table / $action"
    [int]$order
}
function Test-InstallationContract($db,[string]$release,[bool]$previous){
    $key='Software\miniongk\PawCursor\Setup'
    $family='{5960A9B2-8E75-4320-BC12-62C3599258CC}'
    Assert-Setup ($db.SummaryInfo.Template -ceq 'x64;2052' -and ($db.SummaryInfo.WordCount -band 8)) 'per-user x64 package'
    Assert-Setup (!$db.ExecutePropertyQuery('ALLUSERS')) 'machine-wide installation'
    $properties=@{ProductName='PawCursor';ProductVersion=$release;Manufacturer='miniongk';UpgradeCode=$family;ARPPRODUCTICON='PawStudio.ico';WIXUI_INSTALLDIR='APPDIR'}
    foreach($name in $properties.Keys){
        Assert-Setup ($db.ExecutePropertyQuery($name) -ceq $properties[$name]) "property $name"
    }
    $upgrades=@($db.ExecuteStringQuery('SELECT UpgradeCode FROM Upgrade'))
    Assert-Setup ($upgrades.Count -eq 2 -and $upgrades[0] -ceq $family -and $upgrades[1] -ceq $family) 'same product family only'
    # 513 migrates features and includes equal versions. 2 detects newer
    # products without ever selecting them for removal.
    Assert-Column "SELECT VersionMax FROM Upgrade WHERE ActionProperty='WIX_UPGRADE_DETECTED' AND Attributes=513 AND VersionMin IS NULL" $release
    Assert-Column "SELECT VersionMin FROM Upgrade WHERE ActionProperty='WIX_DOWNGRADE_DETECTED' AND Attributes=2 AND VersionMax IS NULL" $release
    Assert-Column "SELECT Condition FROM LaunchCondition WHERE Condition='NOT WIX_DOWNGRADE_DETECTED'" 'NOT WIX_DOWNGRADE_DETECTED'
    Assert-Column "SELECT Feature FROM Feature WHERE Level=1" 'MainApp'
    $components=@{
        CAPPDIR=@('{B4528310-3943-4BE0-8EB8-64AD9BCE0001}','APPDIR','APPDIR')
        CCONTENT=@('{B4528310-3943-4BE0-8EB8-64AD9BCE0002}','CONTENT','CONTENT')
        AppShortcuts=@('{120B2C1D-4C5A-4359-AC29-775908C77B5F}','APPDIR','Links')
    }
    Assert-Setup ($db.ExecuteQuery('SELECT Component FROM Component').Count -eq 3) 'component count'
    foreach($id in $components.Keys){
        Assert-Column "SELECT ComponentId FROM Component WHERE Component='$id' AND Attributes=260" $components[$id][0]
        Assert-Column "SELECT Directory_ FROM Component WHERE Component='$id'" $components[$id][1]
        Assert-Column "SELECT Feature_ FROM FeatureComponents WHERE Component_='$id'" 'MainApp'
        $marker=$db.ExecuteScalar("SELECT KeyPath FROM Component WHERE Component='$id'")
        Assert-Column "SELECT Name FROM Registry WHERE Registry='$marker' AND Component_='$id' AND Value='#1'" $components[$id][2]
    }
    Assert-Column "SELECT Argument FROM ControlEvent WHERE Dialog_='InstallDirDlg' AND Control_='ChangeFolder' AND Event='SpawnDialog'" 'BrowseDlg'
    Assert-Column "SELECT Directory_Parent FROM Directory WHERE Directory='APPDIR'" 'LocalAppDataFolder'
    Assert-Column "SELECT Directory_Parent FROM Directory WHERE Directory='CONTENT'" 'APPDIR'
    Assert-Column "SELECT DefaultDir FROM Directory WHERE Directory='CONTENT'" 'Content'
    Assert-Setup ($db.ExecuteScalar("SELECT DefaultDir FROM Directory WHERE Directory='APPDIR'").Split('|')[-1] -ceq 'PawCursorApp') 'default folder'
    Assert-Column "SELECT Signature_ FROM AppSearch WHERE Property='PAW_SAVED_APPDIR'" 'PreviousInstallFolder'
    Assert-Column "SELECT Type FROM RegLocator WHERE Signature_='PreviousInstallFolder' AND Root=1 AND ``Key``='$key' AND Name='InstallDir'" '18'
    Assert-Column "SELECT Target FROM CustomAction WHERE Action='SetARPINSTALLLOCATION' AND Source='ARPINSTALLLOCATION' AND Type=51" '[APPDIR]'
    Assert-Column "SELECT Target FROM CustomAction WHERE Action='SetAPPDIR' AND Source='APPDIR' AND Type=51" '[PAW_SAVED_APPDIR]'
    $secure=$db.ExecutePropertyQuery('SecureCustomProperties').Split(';')
    Assert-Setup ('APPDIR' -cin $secure -and 'PAW_SAVED_APPDIR' -cin $secure) 'secure location override'
    foreach($table in 'InstallUISequence','InstallExecuteSequence'){
        $a=Get-SetupOrder $table 'AppSearch'
        $b=Get-SetupOrder $table 'SetAPPDIR'
        $c=Get-SetupOrder $table 'CostInitialize'
        Assert-Setup ($a -lt $b -and $b -lt $c) "$table folder order"
        Assert-Column "SELECT Condition FROM $table WHERE Action='SetAPPDIR'" 'NOT APPDIR AND PAW_SAVED_APPDIR'
    }
    $actions=@('SetROOTDRIVE','SetAPPDIR','SetARPINSTALLLOCATION','WixUIValidatePath','WixUIPrintEula')
    $sequence=@('CostFinalize','SetARPINSTALLLOCATION')
    if(!$previous){
        $actions+='BlockOtherFolder'
        $sequence+='BlockOtherFolder'
        Assert-Column "SELECT Signature_ FROM AppSearch WHERE Property='OTHER_APPDIR'" 'OtherInstallFolder'
        Assert-Column "SELECT Type FROM RegLocator WHERE Signature_='OtherInstallFolder' AND Root=1 AND ``Key``='Software\miniongk\PawCursorRustPreview\Setup' AND Name='InstallDir'" '18'
        Assert-Column "SELECT Condition FROM InstallExecuteSequence WHERE Action='BlockOtherFolder'" 'NOT Installed AND OTHER_APPDIR AND (APPDIR ~= OTHER_APPDIR)'
        Assert-Column "SELECT Type FROM CustomAction WHERE Action='BlockOtherFolder'" '19'
    }
    $order=0
    foreach($action in $sequence+@('InstallValidate','InstallInitialize','RemoveExistingProducts','InstallFiles','InstallFinalize')){
        $next=Get-SetupOrder 'InstallExecuteSequence' $action
        Assert-Setup ($order -lt $next) "upgrade and rollback sequence at $action"
        $order=$next
    }
    foreach($action in $db.ExecuteStringQuery('SELECT Action FROM CustomAction')){
        Assert-Setup ($action -cin $actions) "unexpected custom action $action"
    }
    $registry=@($db.ExecuteQuery('SELECT Root,`Key`,Name,Value FROM Registry'))
    Assert-Setup ($registry.Count -eq 16) 'unexpected registry volume'
    for($n=0;$n -lt $registry.Count;$n+=4){
        Assert-Setup ($registry[$n] -eq 1 -and $registry[$n+1] -ceq $key) 'foreign registry write'
    }
    Assert-Column "SELECT Value FROM Registry WHERE Name='InstallDir' AND Component_='AppShortcuts'" '[APPDIR]'
    Assert-Setup ($db.ExecuteQuery('SELECT FileKey FROM RemoveFile').Count -eq 2) 'uninstall count'
    foreach($directory in 'APPDIR','CONTENT'){
        Assert-Column "SELECT Component_ FROM RemoveFile WHERE DirProperty='$directory' AND FileName IS NULL AND InstallMode=2" "C$directory"
    }
    Assert-Setup ($db.ExecuteQuery('SELECT Shortcut FROM Shortcut').Count -eq 2) 'shortcut count'
    foreach($location in 'DesktopFolder','ProgramMenuFolder'){
        $link=@($db.ExecuteQuery("SELECT Name,Target,Arguments,WkDir,Icon_ FROM Shortcut WHERE Directory_='$location' AND Component_='AppShortcuts'"))
        Assert-Setup ($link.Count -eq 5 -and $link[0].Split('|')[-1] -ceq 'PawCursor' -and
            $link[1] -ceq '[APPDIR]PawCursor.exe' -and $link[2] -ceq '--studio' -and
            $link[3] -ceq 'APPDIR' -and $link[4] -ceq 'PawStudio.ico') "shortcut $location"
    }
    Assert-Column "SELECT Version FROM File WHERE File='APPDIR_PawCursor_exe'" "$release.0"
}
$readOnly=[Microsoft.Deployment.WindowsInstaller.DatabaseOpenMode]::ReadOnly
$db=[Microsoft.Deployment.WindowsInstaller.Database]::new($msiPath,$readOnly)
try{
    Test-InstallationContract $db $version $false
    Assert-Column "SELECT Version FROM File WHERE File='APPDIR_PawStudio_exe'" "$version.0"
    Write-Output 'PASS 2.x upgrade family, custom location, rollback sequence, HKCU ownership and two Studio shortcuts'
    if($PreviousPackages){
        $old=(Resolve-Path -LiteralPath $PreviousPackages).Path
        $prior=[Microsoft.Deployment.WindowsInstaller.Database]::new("$old/PawCursor-2.6.3-Windows-x64.msi",$readOnly)
        try{
            Test-InstallationContract $prior '2.6.3' $true
            Assert-Setup ($prior.ExecutePropertyQuery('ProductCode') -ne $db.ExecutePropertyQuery('ProductCode')) 'major upgrade product code'
            $archive=[IO.Compression.ZipFile]::OpenRead("$old/PawCursor-win-x64.zip")
            try{
                $existing=@($files | Where-Object {$_.Name -notin 'PawStudio.exe','paw_scene.dll'})
                Assert-Setup ($archive.Entries.Count -eq 12 -and $prior.ExecuteQuery('SELECT File FROM File').Count -eq 12) '2.6.3 payload count'
                foreach($item in $existing){
                    $entry=$archive.GetEntry('PawCursor/'+$item.Path)
                    $row=@($prior.ExecuteQuery("SELECT FileName,Component_,FileSize FROM File WHERE File='$($item.Id)'"))
                    Assert-Setup ($entry -and $row.Count -eq 3 -and $row[0].Split('|')[-1] -ceq $item.Name -and
                        $row[1] -ceq $item.Component -and $row[2] -eq $entry.Length) "retained 2.6.3 file $($item.Path)"
                }
                $legacy=$archive.GetEntry('PawCursor/PawCursor.exe')
                Assert-Setup ($legacy.Length -gt 0 -and $legacy.Length -le 256MB) '2.6.3 host size'
                $stream=$legacy.Open()
                $reader=[IO.BinaryReader]::new($stream)
                try{
                    Test-ManagedContract ($reader.ReadBytes([int]$legacy.Length)) '2.6.3 executable'
                }finally{$reader.Dispose()}
            }finally{$archive.Dispose()}
        }finally{$prior.Dispose()}
        Write-Output 'PASS 2.6.3 profile, IPC and update markers, retained all 12 original paths and MSI file identifiers'
    }
    Assert-Setup ($db.ExecuteQuery('SELECT File FROM File').Count -eq 14) 'MSI allowlist'
    $cabinet=$db.ExecuteScalar('SELECT Cabinet FROM Media')
    Assert-Setup ($cabinet -cmatch '^#[a-zA-Z0-9]+\.cab$') 'embedded cabinet'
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
        Assert-Setup ($members.Count -eq 14) 'CAB allowlist'
        foreach($item in $files){
            $row=@($db.ExecuteQuery("SELECT FileName,Component_,FileSize FROM File WHERE File='$($item.Id)'"))
            Assert-Setup ($row.Count -eq 3 -and $row[0].Split('|')[-1] -ceq $item.Name -and
                $row[1] -ceq $item.Component -and $row[2] -eq $sizes[$item.Id]) "MSI layout $($item.Name)"
            $bytes.Position=0
            $digest=Read-PayloadHash $cab.Unpack($bytes,$item.Id)
            Assert-Setup ($digest -ceq $hashes[$item.Id]) "CAB digest $($item.Name)"
        }
    }finally{$cab.Dispose();$bytes.Dispose();$view.Dispose()}
    Write-Output 'PASS all 14 MSI cabinet files match the ZIP and expected runtime, verified entirely in memory'
}finally{$db.Dispose()}
