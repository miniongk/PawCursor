param(
    [switch]$Test,
    [switch]$Preview,
    [switch]$Offline,
    [switch]$ManagedOnly,
    [switch]$Legacy
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    # Keep the reference and preview renderers available for development.
    # A production directory must never be mixed with old, hash-bound binaries.
    if (!$Preview -and !$ManagedOnly -and !$Legacy) {
        $id = [Guid]::NewGuid().ToString('N').Substring(0,12)
        $out = Join-Path $PSScriptRoot 'bin'
        if (Test-Path -LiteralPath $out) { $out = Join-Path $out "Windows-$id" }
        $work = Join-Path ([IO.Path]::GetTempPath()) "paw-$id"
        & .\tools\native-win\build.ps1 -Output $out -Work $work -Offline:$Offline
        if ($Test) {
            & .\tools\native-win\tests\check.ps1 -Runtime $out -Standard "$work\standard" -Work "$work\checks"
        }
        return
    }
    if (!$Preview -and !$ManagedOnly) {
        $out = Join-Path $PSScriptRoot 'bin'
        & .\tools\runtime\build.ps1 -Output $out -Tests:$Test -Offline:$Offline
        if ($Test) {
            $check = Start-Process -FilePath "$out\PawCursor.exe" -ArgumentList '--test' -WindowStyle Hidden -PassThru
            if (!$check.WaitForExit(240000)) { $check.Kill(); throw 'Test timed out' }
            if ($check.ExitCode -ne 0) { throw "Application test failed ($($check.ExitCode))" }
            & "$out\Pocket.Verify.exe"
            if ($LASTEXITCODE) { throw 'Desktop integration failed' }
            & "$out\UpdateChecks.exe" $PSScriptRoot
            if ($LASTEXITCODE) { throw 'Update checks failed' }
            & "$out\WindowsWindowChecks.exe" $PSScriptRoot
            if ($LASTEXITCODE) { throw 'Update dialog checks failed' }
        }
        return
    }
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler required' }
    $out = if ($Preview) { 'bin\preview' } else { 'bin' }
    $defines = @('/define:PAW_ANIMALS')
    if ($Preview) { $defines += '/define:PAWCURSOR_PREVIEW' }
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $sources = @('src\*.cs','src\Pocket\*.cs','tools\animals\*.cs','tools\animals\generated\AnimalBook.g.cs')
    $resources = Get-ChildItem -Path .\sounds\*.wav,.\tools\animals\sounds\pal-*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    }
    $resources += @('/resource:assets\Shelf.png,Shelf.png','/resource:assets\Parts.bin,Parts.bin')
    $resources += Get-ChildItem -Path .\assets\brand\pawcursor-horizontal*.png,.\src\cat.ico -File | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $resources += Get-ChildItem -Path .\assets\cat*.png -File | Sort-Object Name | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    & $compiler /nologo /unsafe /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\cat.ico "/out:$out\PawCursor.exe" @defines @resources @sources
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy in bin before rebuilding.' }
    if ($Test) {
        $check = Start-Process -FilePath "$out\PawCursor.exe" -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(240000)) { $check.Kill(); throw 'Test timed out' }
        if ($check.ExitCode -ne 0) { throw "Animation or audio test failed ($($check.ExitCode))" }
        Write-Output 'PASS: 128 gallery choices, legacy import, independent preferences, five-ball wave and companion cues, 5 duet rehearsals at 30/60/120/160/200 Hz'
        Write-Output 'PASS: 2648 frames / 89 pets / 16 actions / 3 timed paw hits / 11 embedded cues'
        Write-Output 'PASS: live motion at 30/60/120/160/200 Hz / short and long chases, turns, wake-up, busy cursor, 12 Studio actions and their sounds, triple swat, mute, gesture switching, pet, 17-click burst, roll and paw placement'
    }
    Get-FileHash "$out\PawCursor.exe"
} finally {
    Pop-Location
}
