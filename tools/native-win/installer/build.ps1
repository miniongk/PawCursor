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
$base="PawCursor-$version-Windows-x64-RustPreview"
$zip=Join-Path $destination "$base.zip"
$msi=Join-Path $destination "$base.msi"
$checksum=Join-Path $destination "$base.sha256"
$targets=@($zip,$checksum)
if($Wix){
    $Wix=(Resolve-Path -LiteralPath $Wix).Path
    foreach($tool in 'candle.exe','light.exe','WixUIExtension.dll'){
        $path=Join-Path $Wix $tool
        if([Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion -notlike '3.14.1.*'){
            throw "Expected WiX 3.14.1 ($tool)."
        }
    }
    $targets+=$msi
}
foreach($path in $targets){if(Test-Path -LiteralPath $path){throw "Refusing to replace existing artifact: $path"}}
$work=Join-Path $destination ('obj-preview-'+[Guid]::NewGuid().ToString('N'))
$folder=Join-Path $work 'PawCursorRustPreview'
[void][IO.Directory]::CreateDirectory((Join-Path $folder 'Content'))
$files=Get-PreviewLayout
foreach($item in $files){
    Copy-Item -LiteralPath (Get-PreviewSource $source $item.Path) -Destination (Join-Path $folder $item.Path)
}
if((Get-PreviewVersion $folder) -ne $version){throw 'Input changed during staging.'}
[IO.Compression.ZipFile]::CreateFromDirectory($folder,"$work/$base.zip",[IO.Compression.CompressionLevel]::Optimal,$true)

function ConvertTo-PreviewRtf([string]$value){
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
        $rtf+=(ConvertTo-PreviewRtf ([IO.File]::ReadAllText((Join-Path $folder $name))))+'\par\par '
    }
    [IO.File]::WriteAllText("$work/preview.rtf",$rtf+'}',[Text.Encoding]::ASCII)
    $template=[IO.File]::ReadAllText("$PSScriptRoot/Preview.wxs")
    $ico=[IO.Path]::GetFullPath("$PSScriptRoot/../../../src/cat.ico")
    $template=$template.Replace('@version@',$version).Replace('@icon@',[Security.SecurityElement]::Escape($ico))
    foreach($row in @(@('PreviewFiles','@program@'),@('PreviewAssets','@assets@'))){
        $elements=foreach($item in $files){
            if($item.Component -ne $row[0]){continue}
            $xmlPath=[Security.SecurityElement]::Escape((Join-Path $folder $item.Path))
            '<File Id="{0}" Name="{1}" Source="{2}" />' -f $item.Id,$item.Name,$xmlPath
        }
        $template=$template.Replace($row[1],($elements -join [Environment]::NewLine))
    }
    [IO.File]::WriteAllText("$work/preview.wxs",$template,[Text.UTF8Encoding]::new($false))
    Push-Location -LiteralPath $work
    try{
        & "$Wix/candle.exe" -nologo -arch x64 -out 'preview.wixobj' 'preview.wxs'
        if($LASTEXITCODE){throw 'Preview WiX compilation failed.'}
        # APPDIR is the user's chosen parent, possibly LocalAppData itself.
        # ICE64 suggests removing it. The verifier instead allows deletion
        # of just the two private, empty preview folders. ICE61 is intentional
        # because two preview builds can have the same public version number.
        & "$Wix/light.exe" -nologo -spdb -sice:ICE91 -sice:ICE64 -sice:ICE61 -ext "$Wix/WixUIExtension.dll" -cultures:zh-cn -out "$base.msi" 'preview.wixobj'
        if($LASTEXITCODE){throw 'Preview WiX linking failed.'}
    }finally{Pop-Location}
}
$verify=@{Runtime=$source;Zip="$work/$base.zip"}
if($Wix){$verify['Wix']=$Wix;$verify['Msi']="$work/$base.msi"}
& "$PSScriptRoot/check.ps1" @verify
if($Wix){[IO.File]::Copy("$work/$base.msi",$msi)}
[IO.File]::Copy("$work/$base.zip",$zip)
$hashes=foreach($path in $targets){
    if($path -ne $checksum){
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($path)
    }
}
[IO.File]::WriteAllLines($checksum,[string[]]$hashes,[Text.Encoding]::ASCII)
Get-Item -LiteralPath $targets|Select-Object FullName,Length
