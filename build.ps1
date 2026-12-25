param(
    [switch]$Test,
    [switch]$Independent,
    [string]$SdkPackage
)
$ErrorActionPreference = 'Stop'
if ($SdkPackage) { $SdkPackage = (Resolve-Path -LiteralPath $SdkPackage).Path }
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler required' }
    $out = if ($Independent) { 'bin\independent' } else { 'bin' }
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $common = @('src\Desktop.cs', 'src\Effects.cs')
    $resources = Get-ChildItem -Path .\sounds\*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    }
    if ($Independent) {
        $backend = @('src\independent\*.cs')
    } else {
        $version = '1.0.4402.50'
        $sha = 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
        $cache = "obj\webview2-$version.zip"
        $sdk = "obj\webview2-$version"
        New-Item -ItemType Directory -Path obj -Force | Out-Null
        if (!$SdkPackage) {
            if (!(Test-Path -LiteralPath $cache)) {
                throw "Supply -SdkPackage with Microsoft.Web.WebView2 $version from NuGet. See README.md."
            }
            $SdkPackage = $cache
        }
        if ((Get-FileHash -LiteralPath $SdkPackage).Hash -ne $sha) { throw 'WebView2 package hash mismatch' }
        if ((Resolve-Path -LiteralPath $SdkPackage).Path -ne [IO.Path]::GetFullPath((Join-Path $PWD $cache))) {
            Copy-Item -LiteralPath $SdkPackage -Destination $cache -Force
        }
        Expand-Archive -LiteralPath $cache -DestinationPath $sdk -Force
        Copy-Item "$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll","$sdk\runtimes\win-x64\native\WebView2Loader.dll" -Destination $out -Force
        Copy-Item "$sdk\LICENSE.txt" "$out\WebView2-LICENSE.txt" -Force
        Copy-Item "$sdk\NOTICE.txt" "$out\WebView2-NOTICE.txt" -Force
        $backend = @('src\original\Renderer.cs', "/reference:$out\Microsoft.Web.WebView2.Core.dll",
            '/resource:src\original\Animation.js,Animation.js', '/resource:src\original\Bridge.js,Bridge.js')
    }
    & $compiler /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\cat.ico "/out:$out\PawCursor.exe" @resources @common @backend
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy in bin before rebuilding.' }
    if ($Test) {
        $check = Start-Process -FilePath "$out\PawCursor.exe" -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(60000)) { $check.Kill(); throw 'Test timed out' }
        if ($check.ExitCode -ne 0) { throw "Animation or audio test failed ($($check.ExitCode))" }
        Write-Output 'PASS: 656 frames / 6 coats / 16 actions / 3 timed paw hits / 11 cues'
    }
    Get-FileHash "$out\PawCursor.exe"
} finally {
    Pop-Location
}
