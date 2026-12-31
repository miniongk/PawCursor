#requires -Version 7.2
# Internal worker launched by check.ps1 on an isolated Win32 desktop.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Standard
)
$ErrorActionPreference='Stop'
$dir=Join-Path $Lab 'app'
$log=Join-Path $Lab 'fixtures.log'
try{
    & {
        $env:CARGO_TARGET_DIR=Join-Path $Lab 'target'
        $env:CARGO_NET_OFFLINE='true'
        $env:PAWCURSOR_DISABLE_UPDATES='1'
        $env:CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_RUSTFLAGS='-Ctarget-feature=+crt-static'
        $env:CARGO_INCREMENTAL='0'
        foreach($name in 'windows','packs','raster'){
            $manifest="runtime/$name/Cargo.toml"
            cargo test --offline --locked --manifest-path $manifest
            if($LASTEXITCODE){throw "Rust tests failed for $name"}
        }
        cargo test --locked --offline --manifest-path runtime/raster/Cargo.toml --features force-scalar
        if($LASTEXITCODE){throw 'Scalar raster tests failed'}
        cargo clippy --locked --offline --all-targets --manifest-path runtime/windows/Cargo.toml -- -D warnings
        if($LASTEXITCODE){throw 'Clippy failed for the Windows host'}
        & "$PSScriptRoot/../studio/build.ps1" -Runtime $Standard -Output $dir -Checks
        & "$PSScriptRoot/../studio/check.ps1" -Runtime $dir -Work "$Lab/studio"
        & "$PSScriptRoot/ledger/verify.ps1" -Runtime $Standard -Work "$Lab"
        Write-Output 'PASS isolated Studio and Rust fixtures'
    } *> $log
}catch{
    $_.Exception.ToString() | Add-Content -LiteralPath $log
    $_.ScriptStackTrace | Add-Content -LiteralPath $log
    exit 1
}
exit 0
