# Hosts online games for friends from this PC. Start it with "Host for friends.bat"; see docs/09-hosting.md.
# Needs the .NET 10 SDK, and caddy.exe and cloudflared.exe in the programs folder.
param(
    [int]$WaitSeconds = 60,   # how long the first player waits for others before bots fill the empty seats
    [switch]$NoClipboard
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$log = Join-Path $here 'logs'
$bin = Join-Path (Split-Path $here -Parent) 'bin\pantheon'
$started = @()

function Start-Part($name, $file, $arguments, $folder) {
    $p = Start-Process $file -ArgumentList $arguments -WorkingDirectory $folder -NoNewWindow -PassThru `
        -RedirectStandardOutput "$log\$name.txt" -RedirectStandardError "$log\$name-errors.txt"
    $null = $p.Handle   # keeps the exit code readable
    $script:started += $p
    return $p
}

function Read-Log($name) {
    $text = ''
    foreach ($file in "$log\$name.txt", "$log\$name-errors.txt") {
        if (Test-Path $file) {
            $s = [IO.File]::Open($file, 'Open', 'Read', 'ReadWrite')
            try { $text += (New-Object IO.StreamReader $s).ReadToEnd() } finally { $s.Dispose() }
        }
    }
    return $text
}

function Wait-Until($what, $seconds, $process, $test) {
    $end = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $end) {
        if ($process.HasExited) { throw "$what stopped. See $log" }
        $result = & $test
        if ($result) { return $result }
        Start-Sleep -Milliseconds 500
    }
    throw "$what took too long. See $log"
}

try {
    foreach ($exe in 'caddy.exe', 'cloudflared.exe') {
        if (-not (Test-Path "$here\programs\$exe")) { throw "programs\$exe is missing. docs\09-hosting.md says where it comes from." }
    }
    $busy = Get-NetTCPConnection -State Listen -LocalPort 5100, 5101, 5180 -ErrorAction SilentlyContinue
    if ($busy) { throw 'A game server is already running on this PC. Close it first.' }

    New-Item -ItemType Directory -Force $log | Out-Null
    Write-Host 'Building the server...'
    & "$here\..\publish.ps1" > "$log\build.txt"

    Write-Host 'Getting an address...'
    $caddy = Start-Part 'caddy' "$here\programs\caddy.exe" "run --config `"$here\Caddyfile`" --adapter caddyfile" $here
    $tunnel = Start-Part 'tunnel' "$here\programs\cloudflared.exe" 'tunnel --no-autoupdate --url http://127.0.0.1:5180' $here
    $address = Wait-Until 'The connection to Cloudflare' 60 $tunnel {
        $text = Read-Log 'tunnel'
        if ($text -match 'https://[a-z0-9-]+\.trycloudflare\.com' -and $text -match 'Registered tunnel connection') {
            [regex]::Match($text, 'https://[a-z0-9-]+\.trycloudflare\.com').Value
        }
    }

    $socket = $address -replace '^https', 'wss'
    $platform = Start-Part 'server' 'dotnet' ("`"$bin\Pantheon.Platform.dll`"" +
        " --Platform:StateDir=`"$here\state`" --Platform:GameDataDir=`"$bin\data`"" +
        " --Platform:MatchPublicUrl=$socket/m/{port}/ws --Platform:QueueWaitMs=$($WaitSeconds * 1000) --Platform:MaxMatches=4") $bin
    Wait-Until 'The game server' 30 $platform {
        try { (Invoke-WebRequest 'http://127.0.0.1:5180/healthz' -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { $false }
    } | Out-Null

    # Cloudflare publishes the new name a little later, sometimes many minutes later. Its web lookup is asked, because
    # Windows remembers for a while that a name didn't exist.
    Write-Host 'Waiting until the address works. This takes from a few seconds to 20 minutes...'
    $name = ([Uri]$address).Host
    Wait-Until 'The address' 1800 $tunnel {
        Start-Sleep 4
        try {
            $answer = Invoke-RestMethod "https://cloudflare-dns.com/dns-query?name=$name&type=A" -Headers @{ accept = 'application/dns-json' } -TimeoutSec 10
            [bool]$answer.Answer
        } catch { $false }
    } | Out-Null
    $reachable = $false
    for ($i = 0; $i -lt 12 -and -not $reachable; $i++) {
        try { $reachable = (Invoke-WebRequest "$address/healthz" -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200 } catch { Start-Sleep 5 }
    }

    $copied = -not $NoClipboard
    if ($copied) { try { Set-Clipboard $address } catch { $copied = $false } }
    Write-Host ''
    Write-Host '  The server is running. Send this address to your friends:' -ForegroundColor Green
    Write-Host ''
    Write-Host "      $address" -ForegroundColor Yellow
    Write-Host ''
    if ($copied) { Write-Host '  It is already copied: paste it in a message with Ctrl+V.' }
    Write-Host '  Everyone starts the game with:  GodsOfGielinor.exe -server THE-ADDRESS  and presses Play online'
    Write-Host "  within $WaitSeconds seconds. You do the same. Bots take the empty seats."
    Write-Host ''
    Write-Host '  The address is new every time you start this. Anyone who has it can join.'
    Write-Host '  Keep this window open while you play. Close it, or press Ctrl+C, to stop.'
    if (-not $reachable) {
        Write-Host ''
        Write-Host '  This PC cannot open the address yet. Wait a minute before you play; if it stays that way, start again.' -ForegroundColor Red
    }
    while ($true) {
        foreach ($p in $started) { if ($p.HasExited) { throw "Part of the server stopped ($($p.Id)). See $log" } }
        Start-Sleep 1
    }
}
catch { Write-Host ''; Write-Host "  $_" -ForegroundColor Red; $failed = $true }
finally {
    foreach ($p in $started) { if (-not $p.HasExited) { taskkill /PID $p.Id /T /F 2>$null | Out-Null } }
}
if ($failed) { exit 1 }
