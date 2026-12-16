# Builds what goes on the server into deploy/bin/pantheon: the platform, the match server beside it, and /data.
# The result needs the ASP.NET Core 10 runtime and runs on Linux and Windows.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $PSScriptRoot 'bin\pantheon'
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
dotnet publish "$root\server\Pantheon.Platform" -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw 'publishing the platform failed' }
dotnet publish "$root\server\Pantheon.Server" -c Release -o "$out\match-server"
if ($LASTEXITCODE -ne 0) { throw 'publishing the match server failed' }
Copy-Item -Recurse "$root\data" "$out\data"
Write-Host "Ready: $out"
