# Makes the zip for friends from the last client build. Holds the game and "How to join.txt", no profile or settings.
param([string]$Out, [string]$Build)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $Out) { $Out = Join-Path $root 'release' }
if (-not $Build) { $Build = Join-Path $root 'client\Builds\Windows' }
if (-not (Test-Path "$build\GodsOfGielinor.exe")) { throw "There is no build in $build" }
$folder = Join-Path $Out 'Gods of Gielinor'
if (Test-Path $folder) { throw "$folder exists already. Remove it first." }
New-Item -ItemType Directory -Force $folder | Out-Null
Get-ChildItem $build | Where-Object { $_.Name -notmatch 'DoNotShip|BackUpThisFolder' } | Copy-Item -Destination $folder -Recurse
Copy-Item "$PSScriptRoot\How to join.txt" $folder
Copy-Item "$PSScriptRoot\THIRD-PARTY-NOTICES.txt" $folder
$zip = "$folder.zip"
if (Test-Path $zip) { throw "$zip exists already. Remove it first." }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($folder, $zip, 'Optimal', $true)
'{0}  {1:n0} MB' -f $zip, ((Get-Item $zip).Length / 1MB)
