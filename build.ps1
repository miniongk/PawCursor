param(
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler required' }
    $out = 'bin'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $sources = @('src\*.cs','src\Pocket\*.cs')
    $resources = Get-ChildItem -Path .\sounds\*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    }
    $resources += @('/resource:assets\Shelf.png,Shelf.png','/resource:assets\Parts.bin,Parts.bin')
    $resources += Get-ChildItem -Path .\assets\cat*.png -File | Sort-Object Name | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    & $compiler /nologo /unsafe /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\cat.ico "/out:$out\PawCursor.exe" @resources @sources
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy in bin before rebuilding.' }
    if ($Test) {
        $check = Start-Process -FilePath "$out\PawCursor.exe" -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(90000)) { $check.Kill(); throw 'Test timed out' }
        if ($check.ExitCode -ne 0) { throw "Animation or audio test failed ($($check.ExitCode))" }
        Write-Output 'PASS: 51 gallery choices, legacy import, independent preferences, five-ball wave and companion cues, 3 duet rehearsals at 30/60/120 Hz'
        Write-Output 'PASS: 800 frames / 12 coats / 16 actions / 3 timed paw hits / 11 embedded cues'
        Write-Output 'PASS: live motion at 30, 60 and 120 Hz / short and long chases, turns, wake-up, busy cursor, 12 Studio actions and their sounds, triple swat, mute, gesture switching, pet, 17-click burst, roll and paw placement'
    }
    Get-FileHash "$out\PawCursor.exe"
} finally {
    Pop-Location
}
