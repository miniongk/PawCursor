# The public function names are retained for the existing host build and tests.
function Get-PreviewLayout {
    $names=@(
        'PawCursor.exe','PawStudio.exe','paw_scene.dll','paw_packs.dll','paw_raster.dll',
        'LICENSE','NOTICE.txt','Rust-THIRD-PARTY.txt','QuickStart.txt',
        'Content/animals.pawbase','Content/pocket.pawbase','Content/voices.pawbase',
        'Content/portraits.pawbase','Content/effects.pawbase'
    )
    foreach($path in $names){
        $directory=if($path.StartsWith('Content/')){'CONTENT'}else{'APPDIR'}
        $name=[IO.Path]::GetFileName($path)
        [pscustomobject]@{
            Id=$directory+'_'+($name -replace '[-.]','_')
            Path=$path
            Name=$name
            Component='C'+$directory
        }
    }
}
function Get-PreviewVersion([string]$Root){
    $app=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Root 'PawCursor.exe'))
    $studio=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Root 'PawStudio.exe'))
    $v=$app.ProductVersion
    if($v -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or ([version]$v).ToString(3) -cne $v -or
       [version]$v -lt [version]'2.7.0' -or $app.IsPreRelease -or $studio.IsPreRelease){
        throw 'Only a Windows release build of PawCursor 2.7.0 or later can be packaged.'
    }
    if($app.FileVersion -cne "$v.0" -or $studio.FileVersion -cne "$v.0" -or $studio.ProductVersion -cne $v -or
       $app.ProductName -cne 'PawCursor' -or $studio.ProductName -cne 'PawCursor' -or
       $app.OriginalFilename -cne 'PawCursor.exe' -or $studio.OriginalFilename -cne 'PawStudio.exe'){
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
    $source=Join-Path $Root $Name
    $file=Get-Item -LiteralPath $source -Force
    if($file.PSIsContainer -or $file.Length -le 0 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw "Unexpected or empty package input $Name"
    }
    $file.FullName
}
