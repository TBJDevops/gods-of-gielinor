# Runs the server side in Docker on this PC: server.ps1 start | stop | status | logs | reset
# Uses Docker for Windows if there is one, otherwise Docker inside WSL. See docs/17-run-it-yourself.md.
param(
    [ValidateSet('start', 'stop', 'status', 'logs', 'reset')][string]$Do = 'start',
    [int]$WaitSeconds = 10   # how long the first player waits for others before bots fill the empty seats
)
$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot 'compose.yml'

$distro = $null
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    # wsl.exe writes UTF-16, which arrives here with zero characters in it.
    $names = @(wsl -l -q --running) + @(wsl -l -q) | ForEach-Object { ($_ -replace "`0", '').Trim() } | Where-Object { $_ } | Select-Object -Unique
    foreach ($n in $names) {
        wsl -d $n -- sh -c 'docker info >/dev/null 2>&1'
        if ($LASTEXITCODE -eq 0) { $distro = $n; break }
    }
    if (-not $distro) { throw 'Docker is not running. Start Docker (or the WSL system it is in) and try again.' }
    $file = (wsl -d $distro -- wslpath -a ($file -replace '\\', '/')).Trim()
}

function Compose {
    if ($distro) { wsl -d $distro -- docker compose -f $file @args } else { docker compose -f $file @args }
    if ($LASTEXITCODE -ne 0) { throw "docker compose $($args[0]) failed" }
}

switch ($Do) {
    'start' {
        # The key the match server and the platform share. Only in the environment, never in a file or an argument.
        $bytes = New-Object byte[] 32
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $env:HOST_KEY = -join ($bytes | ForEach-Object { $_.ToString('x2') })
        $env:QUEUE_WAIT_MS = $WaitSeconds * 1000
        $env:WSLENV = (@($env:WSLENV, 'HOST_KEY', 'QUEUE_WAIT_MS') | Where-Object { $_ }) -join ':'
        Compose up -d --build
        $ok = $false
        for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
            try {
                $ok = (Invoke-WebRequest 'http://127.0.0.1:5100/healthz' -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200 -and
                      (Invoke-WebRequest 'http://127.0.0.1:5200/healthz' -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200
            } catch { Start-Sleep 1 }
        }
        if (-not $ok) { Compose logs --tail 30; throw 'The server did not answer. Its last log lines are above.' }
        Write-Host ''
        Write-Host '  The server is running.' -ForegroundColor Green
        Write-Host '    Start the game with:   GodsOfGielinor.exe -server http://127.0.0.1:5100'
        Write-Host '    Website:               http://localhost:8090'
        Write-Host '    Browser game:          http://localhost:8090/play/'
        Write-Host '  It keeps running when this window closes. "Stop server.bat" stops it; accounts are kept.'
    }
    'stop' { Compose down }
    'status' { Compose ps }
    'logs' { Compose logs --tail 200 -f platform matches }
    'reset' { Compose down --volumes; Write-Host 'Stopped, and all test accounts are gone.' }
}
