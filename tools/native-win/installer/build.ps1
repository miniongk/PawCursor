# Build only. Never invoke the application, MSI engine, shortcut or update service.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$OutDir,
    [string]$Wix
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/layout.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source=(Resolve-Path -LiteralPath $Runtime).Path
$destination=[IO.Path]::GetFullPath($OutDir)
$version=Get-PreviewVersion $source
$base="PawCursor-$version-Windows-x64"
$zip='PawCursor-win-x64.zip'
$msi="$base.msi"
$artifacts=@($zip)
$records=@("$base.sha256",'SHA256SUMS-Windows.txt')
if($Wix){
    $Wix=(Resolve-Path -LiteralPath $Wix).Path
    foreach($tool in 'candle.exe','light.exe','WixUIExtension.dll'){
        $path=Join-Path $Wix $tool
        if([Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion -notlike '3.14.1.*'){
            throw "Expected WiX 3.14.1 ($tool)."
        }
    }
    $artifacts=@($msi,$zip)
}
if($destination -eq $source -or $destination.StartsWith($source.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){
    throw 'Keep the output directory outside the finished runtime.'
}
$targets=$artifacts+$records
foreach($name in $targets){
    if(Test-Path -LiteralPath (Join-Path $destination $name)){throw "Refusing to replace existing artifact: $name"}
}
$work=Join-Path $destination ('obj-setup-'+[Guid]::NewGuid().ToString('N'))
$folder=Join-Path $work 'PawCursor'
[void][IO.Directory]::CreateDirectory((Join-Path $folder 'Content'))
$files=Get-PreviewLayout
foreach($item in $files){
    Copy-Item -LiteralPath (Get-PreviewSource $source $item.Path) -Destination (Join-Path $folder $item.Path)
}
if((Get-PreviewVersion $folder) -ne $version){throw 'Input changed during staging.'}
[IO.Compression.ZipFile]::CreateFromDirectory($folder,"$work/$zip",[IO.Compression.CompressionLevel]::Optimal,$true)

function ConvertTo-SetupRtf([string]$value){
    $s=[Text.StringBuilder]::new()
    foreach($ch in $value.ToCharArray()){
        if([int]$ch -eq 10){[void]$s.Append('\par ')}
        elseif([int]$ch -eq 13){continue}
        elseif($ch -in @([char]92,[char]123,[char]125)){[void]$s.Append('\').Append($ch)}
        elseif([int]$ch -gt 126){
            $n=[int]$ch
            if($n -ge 32768){$n-=65536}
            [void]$s.Append('\u').Append($n).Append('?')
        }else{[void]$s.Append($ch)}
    }
    $s.ToString()
}
if($Wix){
    $rtf='{\rtf1\ansi\deff0{\fonttbl{\f0\fswiss Segoe UI;}{\f1\fnil\fcharset134 Microsoft YaHei;}}\viewkind4\uc1\pard\f1\fs19 '
    foreach($name in 'QuickStart.txt','LICENSE','NOTICE.txt'){
        $rtf+=(ConvertTo-SetupRtf ([IO.File]::ReadAllText((Join-Path $folder $name))))+'\par\par '
    }
    [IO.File]::WriteAllText("$work/license.rtf",$rtf+'}',[Text.Encoding]::ASCII)
    $template=[IO.File]::ReadAllText("$PSScriptRoot/PawCursor.wxs")
    $ico=[IO.Path]::GetFullPath("$PSScriptRoot/../../../src/cat.ico")
    $template=$template.Replace('@version@',$version).Replace('@icon@',[Security.SecurityElement]::Escape($ico))
    foreach($row in @(@('CAPPDIR','@program@'),@('CCONTENT','@assets@'))){
        $elements=foreach($item in $files){
            if($item.Component -ne $row[0]){continue}
            $xmlPath=[Security.SecurityElement]::Escape((Join-Path $folder $item.Path))
            '<File Id="{0}" Name="{1}" Source="{2}" />' -f $item.Id,$item.Name,$xmlPath
        }
        $template=$template.Replace($row[1],($elements -join [Environment]::NewLine))
    }
    [IO.File]::WriteAllText("$work/paw.wxs",$template,[Text.UTF8Encoding]::new($false))
    Push-Location -LiteralPath $work
    try{
        & "$Wix/candle.exe" -nologo -arch x64 -out 'paw.wixobj' 'paw.wxs'
        if($LASTEXITCODE){throw 'WiX compilation failed.'}
        # This per-user package deliberately allows same-version rebuilds.
        & "$Wix/light.exe" -nologo -spdb -sice:ICE91 -sice:ICE61 -ext "$Wix/WixUIExtension.dll" -cultures:zh-cn -out $msi 'paw.wixobj'
        if($LASTEXITCODE){throw 'WiX linking failed.'}
    }finally{Pop-Location}
}
$hashes=foreach($name in $artifacts){
    (Get-FileHash -LiteralPath "$work/$name" -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$name
}
foreach($name in $records){
    [IO.File]::WriteAllText("$work/$name",($hashes -join "`n")+"`n",[Text.Encoding]::ASCII)
}
$verify=@{Runtime=$source;Zip="$work/$zip"}
if($Wix){$verify['Wix']=$Wix;$verify['Msi']="$work/$msi"}
& "$PSScriptRoot/check.ps1" @verify
foreach($name in $targets){
    [IO.File]::Copy("$work/$name","$destination/$name")
    Get-Item -LiteralPath "$destination/$name" | Select-Object FullName,Length
}
