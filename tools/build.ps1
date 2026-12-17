# Builds the game on this PC: tools\build.ps1 game | web | zip | all      (docs/17-run-it-yourself.md)
#   game  the Windows game, in client\Builds\Windows
#   web   the browser game and the website, in release\site
#   zip   the last Windows build as a zip for friends, in a new folder in release
# Close the Unity editor first: it locks the project.
param([ValidateSet('game', 'web', 'zip', 'all')][string]$What = 'game')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe'
$logs = Join-Path $root 'client\Logs'

function Build-Client($name, $arguments) {
    if (-not (Test-Path $unity)) { throw "Unity 6000.3.8f1 is not in $unity" }
    if (Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -match 'auto-chess-god-game|projectPath "?client' }) { throw 'Close the Unity editor first.' }
    New-Item -ItemType Directory -Force $logs | Out-Null
    $log = Join-Path $logs "build-$name.log"
    # Online play needs the newest release, so a build made here counts as the last one released.
    $tag = git -C $root describe --tags --abbrev=0 --match 'v*'
    if ($tag -match '^v(\d+\.\d+\.\d+)$' -and [version]$Matches[1] -gt [version](Get-Content "$root\VERSION" -Raw).Trim()) { Set-Content "$root\VERSION" $Matches[1] -Encoding ascii }
    # The rules and /data go into the client first.
    dotnet build "$root\sim\Pantheon.Sim" -v q
    if ($LASTEXITCODE -ne 0) { throw 'The rules did not compile.' }
    Write-Host "Building $name. This takes from one to twenty minutes..."
    $p = Start-Process $unity -PassThru -ArgumentList "-batchmode -quit -projectPath `"$root\client`" -logFile `"$log`" $arguments"
    $null = $p.Handle
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) {
        Select-String $log -Pattern 'error CS|Build Failed|Error building' | Select-Object -First 10 | ForEach-Object { Write-Host $_.Line -ForegroundColor Red }
        throw "The build failed. The whole log: $log"
    }
}

if ($What -in 'game', 'all') {
    Build-Client 'windows' '-executeMethod Pantheon.Client.EditorTools.ProjectSetup.BuildWindows'
    Write-Host "Ready: $root\client\Builds\Windows\GodsOfGielinor.exe" -ForegroundColor Green
}
if ($What -in 'web', 'all') {
    Build-Client 'web' '-buildTarget WebGL -executeMethod Pantheon.Client.EditorTools.WebBuild.Build'
    python "$root\tools\site\build.py"
    if ($LASTEXITCODE -ne 0) { throw 'Putting the website together failed.' }
    Write-Host "Ready: $root\release\site" -ForegroundColor Green
}
if ($What -in 'zip', 'all') {
    & "$root\deploy\friends\pack.ps1" -Out (Join-Path $root ('release\build ' + (Get-Date -Format 'yyyy-MM-dd HHmm')))
}
