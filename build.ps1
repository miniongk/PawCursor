param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) {throw "64-bit .NET Framework compiler required"}
    New-Item -ItemType Directory -Path bin -Force | Out-Null
    $resources = Get-ChildItem -Path .\sounds\*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    }
    & $compiler /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\cat.ico /out:bin\PawCursor.exe @resources src\*.cs
    if ($LASTEXITCODE) {throw 'Build failed. Close any running copy in bin before rebuilding.'}
    if ($Test) {
        $check = Start-Process -FilePath .\bin\PawCursor.exe -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(60000)) { $check.Kill(); throw 'Test timed out' }
        if ($check.ExitCode -ne 0) { throw "Animation or audio test failed ($($check.ExitCode))" }
        Write-Output 'PASS: 656 frames / 6 coats / 16 actions / 11 cues'
    }
    Get-FileHash .\bin\PawCursor.exe
} finally {
    Pop-Location
}
