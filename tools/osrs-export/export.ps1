# Exports the OSRS assets in skin.ron into the Unity client. See README.md.
param(
    [string]$Exporter = 'E:\osrs-cache\exporter-autochess\cache-export.exe', # with upper-floors.patch, worn.patch and objects.patch, see README.md
    [string]$AudioExporter = 'E:\osrs-cache\exporter-audio\cache-export.exe', # with full-tracks.patch
    [string]$Cache = 'E:\osrs-cache\2752\cache'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$out = Join-Path $root 'client\Assets\StreamingAssets\osrs'
& $Exporter export --cache $Cache --skin (Join-Path $PSScriptRoot 'skin.ron') --out $out
if ($LASTEXITCODE -ne 0) { throw "cache-export failed ($LASTEXITCODE)" }
python -I (Join-Path $PSScriptRoot 'build_fonts.py') (Join-Path $out 'ui.gui') (Join-Path $root 'client\Assets\Game\Resources\Osrs')
if ($LASTEXITCODE -ne 0) { throw "build_fonts failed ($LASTEXITCODE)" }
python -I (Join-Path $PSScriptRoot 'build_icons.py') (Join-Path $out 'icons.gatlas') (Join-Path $out 'icons')
if ($LASTEXITCODE -ne 0) { throw "build_icons failed ($LASTEXITCODE)" }
python -I (Join-Path $PSScriptRoot 'build_audio.py') $AudioExporter $Cache $out
if ($LASTEXITCODE -ne 0) { throw "build_audio failed ($LASTEXITCODE)" }
