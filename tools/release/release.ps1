# Makes a release that players' launchers update to, and the setup program for new players (docs/15-multiplayer.md).
#   tools\release\release.ps1 -Version 0.8.0              builds the game and everything else into release\updates\0.8.0
#   tools\release\release.ps1 -Version 0.8.0 -SkipBuild   uses the last build of the game
#   tools\release\release.ps1 -Version 0.8.0 -Publish     also sends it to Cloudflare R2 (r2.ps1), where the launchers look
#   tools\release\release.ps1 -CopyKey                   puts the release key on the clipboard, for GitHub's secret RELEASE_SIGNING_KEY
#   tools\release\release.ps1 -ExportKey E:\backup        writes the release key there, to keep somewhere safe
#   tools\release\release.ps1 -ImportKey FILE             takes it over on another computer
# Usually GitHub runs this: push a tag like v0.8.0 (.github/workflows/release.yml).
# deploy\release.json says which server the game talks to and where the downloads are.
param([string]$Version, [switch]$SkipBuild, [switch]$Publish, [switch]$CopyKey, [string]$ExportKey, [string]$ImportKey, [string]$Url, [string]$KeyFile = "$HOME\.gielinor\release-key.dat")
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$tool = Join-Path $root 'tools\Pantheon.Release'
function Invoke-Checked([string]$what, [scriptblock]$do) { & $do; if ($LASTEXITCODE -ne 0) { throw "$what failed" } }

# The key signs releases: whoever has it can put programs on every player's computer. It is kept encrypted for this Windows user.
function Read-Key {
    if ($env:RELEASE_SIGNING_KEY) { return $env:RELEASE_SIGNING_KEY }
    if (-not (Test-Path $KeyFile)) { return $null }
    $secure = (Get-Content $KeyFile -Raw).Trim() | ConvertTo-SecureString
    [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
function Save-Key([string]$pem) {
    New-Item -ItemType Directory -Force (Split-Path $KeyFile) | Out-Null
    ConvertTo-SecureString $pem -AsPlainText -Force | ConvertFrom-SecureString | Set-Content $KeyFile -Encoding ascii
}
function New-Key {
    if ($env:CI) { throw 'The secret RELEASE_SIGNING_KEY is missing' } # a new key would cut off every installed launcher
    $pem = (dotnet run --project $tool -v q -- new-key) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Making a key failed' }
    Save-Key $pem
    Write-Warning "A new release key was made in $KeyFile. Back it up now (release.ps1 -ExportKey): without it installed games can never be updated again."
    $pem
}
if ($ImportKey) {
    if (Test-Path $KeyFile) { throw "There is a key already: $KeyFile" }
    Save-Key (Get-Content $ImportKey -Raw)
    "The key is in place. Delete $ImportKey from this computer."
    return
}
if ($ExportKey) {
    $pem = Read-Key
    if (-not $pem) { $pem = New-Key }
    $to = Join-Path $ExportKey 'gielinor-release-key.pem'
    Set-Content $to $pem -Encoding ascii
    "Written to $to. Keep it on a stick or in a password manager, and not on this computer."
    return
}

if ($CopyKey) {
    $pem = Read-Key
    if (-not $pem) { $pem = New-Key }
    Set-Clipboard $pem
    'The release key is on the clipboard. Paste it only into the GitHub secret RELEASE_SIGNING_KEY, then copy something else.'
    return
}

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Give a version like 0.8.0' }
$config = Get-Content (Join-Path $root 'deploy\release.json') -Raw | ConvertFrom-Json
$from = if ($Url) { $Url } else { $config.downloads }
if ($from -notmatch '^https?://.+/$') { throw 'deploy\release.json: "downloads" must be an address that ends with /' }
$build = [long](Get-Date).ToUniversalTime().ToString('yyyyMMddHHmm')
$folder = "$Version-$build" # of its own for every build, because browsers and Cloudflare keep the pack for good
$pack = if ($Url) { 'game.pack' } else { "$folder/game.pack" }
if ($Publish) { . (Join-Path $PSScriptRoot 'r2.ps1'); $null = Get-R2Options }
$out = Join-Path $root "release\updates\$Version"
if (Test-Path $out) { throw "$out exists already: a version is released once. Choose the next number." }

Set-Content (Join-Path $root 'VERSION') $Version -Encoding ascii
if (-not $SkipBuild) {
    if ($config.server -notmatch '^https://') { Write-Warning "The game will look for its server at $($config.server)" }
    Invoke-Checked 'Building the rules' { dotnet build (Join-Path $root 'sim\Pantheon.Sim') -v q -nologo }
    'Building the game, a few minutes...'
    $unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe'
    $p = Start-Process $unity -ArgumentList "-batchmode -quit -projectPath `"$root\client`" -executeMethod Pantheon.Client.EditorTools.ProjectSetup.BuildWindows -logFile `"$root\client\Logs\release.log`"" -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw 'The build failed: see client\Logs\release.log. Is the project open in Unity?' }
}

$pem = Read-Key
if (-not $pem) { $pem = New-Key }
$env:RELEASE_KEY = $pem
try {
    $public = dotnet run --project $tool -v q -- public-key
    if ($LASTEXITCODE -ne 0) { throw 'The key can not be read' }
    New-Item -ItemType Directory -Force $out | Out-Null
    Invoke-Checked 'Building the launcher' { dotnet build (Join-Path $root 'launcher\Launcher.csproj') -c Release -v q -nologo "-p:Version=$Version" "-p:UpdateUrl=$from" "-p:ReleaseKey=$public" }
    Copy-Item (Join-Path $root 'launcher\bin\Release\Gods of Gielinor Setup.exe') (Join-Path $out 'GodsOfGielinorSetup.exe')
    $game = Join-Path $root 'client\Builds\Windows'
    Copy-Item (Join-Path $root 'deploy\friends\THIRD-PARTY-NOTICES.txt') $game
    Invoke-Checked 'Packing' { dotnet run -c Release --project $tool -v q -- pack --game $game --launcher (Join-Path $out 'GodsOfGielinorSetup.exe') --out $out --version $Version --build $build --pack-url $pack }
}
finally { Remove-Item Env:RELEASE_KEY; $pem = $null }

if ($Publish) {
    # The list comes last: launchers see the new version only when everything else is there.
    Send-R2 (Join-Path $out 'game.pack') $DownloadBucket "$folder/game.pack" 'public, max-age=31536000, immutable'
    Send-R2 (Join-Path $out 'GodsOfGielinorSetup.exe') $DownloadBucket 'GodsOfGielinorSetup.exe' 'no-cache' 'application/vnd.microsoft.portable-executable'
    Send-R2 (Join-Path $out 'latest.json.sig') $DownloadBucket 'latest.json.sig' 'no-cache' 'text/plain'
    Send-R2 (Join-Path $out 'latest.json') $DownloadBucket 'latest.json' 'no-cache' 'application/json'
    "Version $Version is out."
}
else { "Ready in $out. Not sent anywhere: that needs -Publish." }
