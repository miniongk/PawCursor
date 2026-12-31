function Get-PreviewLayout {
    $names=@(
        'PawCursor.exe','PawStudio.exe','paw_scene.dll','paw_packs.dll','paw_raster.dll',
        'LICENSE','NOTICE.txt','Rust-THIRD-PARTY.txt','QuickStart.txt',
        'Content/animals.pawbase','Content/pocket.pawbase','Content/voices.pawbase',
        'Content/portraits.pawbase','Content/effects.pawbase'
    )
    for($i=0;$i -lt $names.Count;$i++){
        $name=$names[$i]
        [pscustomobject]@{
            Id="PreviewFile$i"
            Path=$name
            Name=[IO.Path]::GetFileName($name)
            Component=if($name.StartsWith('Content/')){'PreviewAssets'}else{'PreviewFiles'}
        }
    }
}
function Get-PreviewVersion([string]$Root){
    $app=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Root 'PawCursor.exe'))
    $studio=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Root 'PawStudio.exe'))
    if($app.ProductVersion -cnotmatch '^([0-9]+\.[0-9]+\.[0-9]+)-native-preview$'){
        throw 'Only the native preview executable can be packaged.'
    }
    $v=$Matches[1]
    if($app.FileVersion -ne "$v.0" -or $studio.FileVersion -ne "$v.0" -or $studio.ProductVersion -ne $v){
        throw 'Host, MSI and Studio versions must agree.'
    }
    # These two components are hash-bound by the resident host at build time.
    # Reject stale copies or a host built without the required component pins.
    $code=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $Root 'PawCursor.exe')))
    foreach($leaf in 'PawStudio.exe','paw_scene.dll'){
        $digest=(Get-FileHash -LiteralPath (Join-Path $Root $leaf) -Algorithm SHA256).Hash
        if($code.IndexOf($digest,[StringComparison]::OrdinalIgnoreCase) -lt 0){
            throw "The host does not pin this copy of $leaf. Rebuild the host first."
        }
    }
    $v
}
function Get-PreviewSource([string]$Root,[string]$Name){
    $source=if($Name -eq 'QuickStart.txt'){Join-Path $PSScriptRoot 'QuickStart.zh.txt'}else{Join-Path $Root $Name}
    $file=Get-Item -LiteralPath $source -Force
    if($file.PSIsContainer -or $file.Length -le 0 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw "Unexpected or empty package input $Name"
    }
    $file.FullName
}
