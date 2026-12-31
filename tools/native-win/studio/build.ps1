param(
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$Output,
    [switch]$Checks,
    [switch]$LedgerChecks
)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtimeRoot=(Resolve-Path -LiteralPath $Runtime).Path
$obj=Join-Path $runtimeRoot 'obj'
$dest=[IO.Path]::GetFullPath($Output)
[void][IO.Directory]::CreateDirectory($dest)
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$defines='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL;PAW_CARD_LAB;PAW_RUST;PAW_NATIVE_STUDIO'
$exe='PawStudio.exe'
if($Checks){$defines+=';PAW_NATIVE_STUDIO_CHECKS';$exe='StudioChecks.exe'}
if($LedgerChecks){
    if(!$Checks){throw 'Ledger verification is available only for isolated checks.'}
    $defines+=';PAW_NATIVE_LEDGER_CHECKS'
    $exe='LedgerStudioChecks.exe'
}
Push-Location $source
try{
    $sources=@('src\*.cs','src\Pocket\*.cs','tools\animals\*.cs',"$obj\AnimalBook.g.cs","$obj\MediaIndex.g.cs","$obj\PackRuntime.g.cs","$PSScriptRoot\NativeStudio.cs")
    $sources+="$PSScriptRoot\NativeMenu.cs"
    $sources+="$PSScriptRoot\NativeState.cs"
    if($Checks){$sources+="$PSScriptRoot\NativeStudioChecks.cs"}
    if($LedgerChecks){$sources+="$PSScriptRoot\..\tests\ledger\LedgerStudio.cs"}
    if(Test-Path -LiteralPath "$PSScriptRoot\..\services"){
        $sources+=@(Get-ChildItem -LiteralPath "$PSScriptRoot\..\services" -File -Filter '*.cs' | ForEach-Object {$_.FullName})
    }
    $resources=@(Get-ChildItem -Path '.\assets\brand\pawcursor-horizontal*.png','.\src\cat.ico' -File | ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
    $resources+=@(Get-ChildItem -LiteralPath '.\assets\studio' -File | Where-Object {$_.Extension -in '.png','.jpg'} | ForEach-Object {"/resource:$($_.FullName),Studio.$($_.Name)"})
    $resources+=@(Get-ChildItem -LiteralPath '.\assets\cards' -Filter '*.wav' -File | ForEach-Object {"/resource:$($_.FullName),Cards.$($_.Name)"})
    $grove=Join-Path $obj 'Grove'
    if(!(Test-Path -LiteralPath $grove)){$grove=Join-Path $runtimeRoot 'Companions'}
    $packs=@(Get-ChildItem -LiteralPath $grove -Filter '*.paw' -File | Sort-Object Name)
    if($packs.Count -ne 36){throw 'Expected 36 signed companion packages'}
    $resources+=@($packs | ForEach-Object {"/resource:$($_.FullName),Starter.$($_.Name)"})
    & $compiler /nologo /utf8output /unsafe /platform:x64 /codepage:65001 /optimize+ "/define:$defines" /win32icon:src\cat.ico /target:winexe /main:DesktopCat "/out:$dest\$exe" @resources @sources
    if($LASTEXITCODE){throw "Native Studio compilation failed ($LASTEXITCODE)"}
    Get-Item -LiteralPath "$dest\$exe"
}finally{Pop-Location}
