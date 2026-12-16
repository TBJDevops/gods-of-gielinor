# Sends the exported OSRS files to the private bucket gods-build, where GitHub's release builds take them from (docs/15-multiplayer.md).
# They may never be in the repository. Run this after every export, then commit deploy\assets.txt: it says which set a build uses.
#   tools\release\assets.ps1             packs and sends them, if they changed
#   tools\release\assets.ps1 -PackOnly   only packs, in release\assets
param([switch]$PackOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $PSScriptRoot 'r2.ps1')
Push-Location $root
try {
    $files = @(Get-ChildItem 'client\Assets\StreamingAssets\osrs' -Recurse -File) +
             @(Get-ChildItem 'client\Assets\Game\Resources\Osrs\*.ttf*') + @(Get-Item 'client\Assets\StreamingAssets\osrs.meta', 'brand\trailer.mp4')
    if ($files.Count -lt 500) { throw "Only $($files.Count) files: export them first (tools\osrs-export\export.ps1)" }
    $names = [string[]]@($files | ForEach-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') })
    [Array]::Sort($names, [StringComparer]::Ordinal)
    'Looking at {0} files...' -f $names.Count
    $sums = $names | ForEach-Object { $_ + ' ' + (Get-FileHash $_ -Algorithm SHA256).Hash }
    $sha = [Security.Cryptography.SHA256]::Create()
    $id = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($sums -join "`n"))) -replace '-').Substring(0, 16).ToLowerInvariant()
    $mark = 'deploy\assets.txt'
    if (-not $PackOnly -and (Test-Path $mark) -and (Get-Content $mark -Raw).Trim() -eq $id) { "Nothing changed: GitHub has this set already ($id)."; return }

    New-Item -ItemType Directory -Force 'release\assets' | Out-Null
    $pack = "release\assets\$id.tar.gz"
    [IO.File]::WriteAllLines((Join-Path $root 'release\assets\list.txt'), $names)
    & "$env:SystemRoot\System32\tar.exe" -czf $pack -T 'release\assets\list.txt'
    if ($LASTEXITCODE -ne 0) { throw 'Packing failed' }
    '{0}: {1} MB' -f $pack, ((Get-Item $pack).Length -shr 20)
    if ($PackOnly) { return }
    'Sending it, this takes some minutes...'
    Send-R2 $pack $BuildBucket "assets/$id.tar.gz"
    [IO.File]::WriteAllText((Join-Path $root $mark), "$id`n")
    Remove-Item $pack
    "Done. Commit deploy\assets.txt so that the next release uses it."
}
finally { Pop-Location }
