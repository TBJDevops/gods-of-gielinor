# Hosting: platform, match servers and deployment

How online play is put together, how to run all of it on one PC, and how to put it on a server.
The game protocol and the lobby rules are in [05-architecture.md](05-architecture.md).

## How it fits together

```
 Unity client                        one machine
 ┌────────────────┐        ┌───────────────────────────────────────────────────────────┐
 │ PlatformClient ├─https─▶│ Caddy :443 ──/v1/*───────────▶ Pantheon.Platform :5100    │
 │                │        │   │                             accounts, queue, SQLite   │
 │ WebSocket-     │        │   │                              │ starts       ▲         │
 │ Connection     ├──wss──▶│   └──/m/5207/ws──┐               ▼ (stdin)      │ result  │
 └────────────────┘        │                  ├─▶ Pantheon.Server --match :5207  :5101 │
                           │                  └─▶ Pantheon.Server --match :52xx        │
                           └───────────────────────────────────────────────────────────┘
```

1. The client gets a **guest account** (a random refresh token, kept on the player's computer) and a short-lived access token.
2. It **queues**. With 8 players, or 30 s after the first one came, the platform starts a match; bots take the empty seats.
3. The platform starts **one process per match** (`Pantheon.Server --match`) on a free port from 5200–5299 and waits until it answers.
4. Each player gets the match's address and a **join token** that is good for one seat in that one match.
5. The match plays, **reports its result** to the platform's internal port, signed, and exits. The platform gives out the points, once.

Decisions worth knowing:

- **The port is in the path** (`/m/5207/ws`), and one fixed Caddy rule forwards it. So players need only port 443, nothing has to be reconfigured when a match starts, and the platform isn't in the way of the game: it can restart while matches run.
- **Match servers outlive the platform** with `KeepMatchesOnExit` (the systemd setup). After a restart the platform finds them in its database, checks process and port, and watches them again. Matches that have just ended keep trying to report for 20 minutes.
- **Secrets stay off the command line and out of the environment.** A match gets its config, with its own key, on standard input. The key is derived from the platform's one master key (`platform.key` in the state folder, made on the first start), so one match can't sign for another and nothing has to be stored.
- **SQLite**, because one process writes a few rows per match. Every change is one transaction. The schema has a version, and new versions are added to `Store.Migrations`.

### Who decides what

| What | Decided by |
|---|---|
| Name, look and board in a match | The account, through the match's config. `set_look`, `set_arena` and the name in `join` are ignored or refused |
| Points | Only a signed match result creates them, and only `unlock` spends them. For every account: points = sum of its match points − sum of its unlock prices |
| What can be bought | `data/boards.json` and `data/cosmetics.json`: items with a price. An item with a `source` (`"campaign"`) is neither free nor for sale |
| Leaving | A player who is gone (2 minutes or more) when knocked out gets the game in their history, but no points. A player who never joined gets nothing at all |

### Campaign rewards

The campaign runs on the player's computer, so the platform can only believe what it's told. That never puts points at risk:

- After signing in and after every chapter the game sends its stars to `POST /v1/profile/campaign`. The platform keeps the best of all devices (`campaign_progress`, one row per account), works out the rewards from the stars itself and answers with the profile and the combined progress. A list of rewards in the request is ignored.
- A reward is a row in `unlocks` with `source = 'campaign'`, price 0. The database refuses a price on anything that isn't `points`, and only items whose `source` is `campaign` are given. `accounts.points` is never touched.
- On the computer `campaign.json` belongs to the account that signed in last. Another account on the same server gets its own; the first one's is kept as `campaign-<id>.json`. Chapters left halfway stay on that computer.

## The API

`https://…/v1`, JSON, snake_case. `Authorization: Bearer <access token>` on everything except the two `auth` calls. The client side of it is `PlatformClient` (`client/Assets/Game/Net/PlatformClient.cs`); its comments show how to use it.

| Call | Body → answer |
|---|---|
| `POST /v1/auth/guest` | `{name}` → `{account_id, refresh_token, access_token, expires_in}` |
| `POST /v1/auth/refresh` | `{refresh_token}` → a new pair. The old one stops working as soon as the new pair is used for the first time (before that, a lost answer can be asked for again) |
| `GET /v1/profile` | → `{account_id, name, points, games, wins, top4, board, look, unlocked: {boards, icon, frame, backdrop, title}, history: [{placement, patron, champion, points, ended_at}]}`; `ended_at` is in Unix seconds |
| `PATCH /v1/profile` | any of `{name, board, look}` → the profile |
| `POST /v1/profile/unlock` | `{slot, id}` → the profile |
| `POST /v1/profile/campaign` | `{progress}` (the stars, JSON as text) → `{profile, progress}` |
| `POST /v1/matchmaking` | `{mode: "normal"}` → `{ticket_id}`. Asking again while waiting gives the same ticket |
| `GET /v1/matchmaking/{id}` | → `{status: "searching" \| "ready" \| "failed", players, waited_ms, starts_in_ms, url, join_token}`. `starts_in_ms`: until the match starts with bots in the empty seats (0: it is starting). Ask about once a second; after 20 s of silence the ticket is dropped |
| `DELETE /v1/matchmaking/{id}` | leaves the queue |
| `GET /v1/matchmaking/current` | → the same shape: `ready` with the way back into a running match, or `none` |

Errors are `{"error": code}`: `bad_request` `bad_name` `unknown_mode` (400), `unauthorized` `invalid_token` (401), `not_owned` `not_for_sale` (403), `not_found` `unknown_item` `unknown_ticket` (404), `already_unlocked` `not_enough_points` `too_many_matches` (409), `too_large` (413), `rate_limited` (429, with `Retry-After`), `internal` (500), `maintenance` (503).

The **internal port** (5101, loopback only) has `POST /internal/matches/{id}/result`, `GET /metrics` (Prometheus text), `POST /admin/drain` and `POST /admin/resume`.

## Run everything on this PC

The easy way is Docker: `deploy/local/Start server.bat` ([17-run-it-yourself.md](17-run-it-yourself.md)). Without it:

```powershell
dotnet build Pantheon.sln
dotnet run --project server/Pantheon.Platform          # API on http://127.0.0.1:5100, matches on 5200-5299; Ctrl+C ends it and its matches
```

In a second window, try it by hand:

```powershell
$api = 'http://127.0.0.1:5100/v1'
$me = Invoke-RestMethod "$api/auth/guest" -Method Post -ContentType 'application/json' -Body '{"name":"Zezima"}'
$auth = @{ Authorization = "Bearer $($me.access_token)" }
Invoke-RestMethod "$api/profile" -Headers $auth
$ticket = Invoke-RestMethod "$api/matchmaking" -Method Post -Headers $auth -ContentType 'application/json' -Body '{"mode":"normal"}'
Invoke-RestMethod "$api/matchmaking/$($ticket.ticket_id)" -Headers $auth      # repeat every few seconds: "ready" after 30 s
Invoke-RestMethod http://127.0.0.1:5101/metrics
```

Simulated players that play whole matches through the client's own network code:

```powershell
dotnet run --project server/Pantheon.LoadTest -- --matches 1 --seconds 1500 --hurry
```

- Any setting can be changed on the command line (`-- --Platform:QueueWaitMs=3000`) or in the environment (`Platform__QueueWaitMs`). All of them, with their defaults: `server/Pantheon.Platform/PlatformOptions.cs`.
- The state (database and key) is in `%LOCALAPPDATA%\PantheonPlatform`. Delete the folder to start afresh.
- `PlatformClient` accepts `http://` only for this computer. Everything else needs `https://`.
- The server without a platform still works for quick tests (`dotnet run --project server/Pantheon.Server`, port 5080). It has no accounts and lets anyone in: don't put it on the internet.

## Play with friends from this PC

For a test with people you know, without a server, a domain or router settings.

1. Double-click `deploy\friends\Host for friends.bat` and wait for the address (`https://….trycloudflare.com`). It's copied to the clipboard.
2. The game normally plays on the server in `deploy/release.json`. For this one, everybody (the host too) starts it from the game's folder in PowerShell with `.\GodsOfGielinor.exe -server https://….trycloudflare.com`.
3. Everyone presses **Play online** within 60 s. Bots take the empty seats. `host.ps1 -WaitSeconds 120` waits longer.
4. Close the window to stop. That ends running matches too.

- **How:** `host.ps1` publishes the server and starts Caddy on `127.0.0.1:5180` (the same routes as `deploy/Caddyfile`), a Cloudflare quick tunnel to it, and the platform with `MatchPublicUrl` set to the tunnel's address. Nothing listens on the network, and players don't see this PC's address.
- **The address changes** with every start, and **anyone who has it can join**: there are no private lobbies yet. Cloudflare gives no guarantee for quick tunnels. New names sometimes work only after many minutes (seen on 2026-12-15), so the script waits until the name exists.
- Accounts and points of these games are in `deploy/friends/state`; logs are in `deploy/friends/logs`.
- **Everyone needs the same version** of the game as the server. Send a new zip after changes.
- **Programs** (`deploy/friends/programs`, not in the repo), from the official GitHub releases, checked against their SHA-256: `caddy.exe` 2.11.9 (github.com/caddyserver/caddy) and `cloudflared.exe` 2026.12.0 (github.com/cloudflare/cloudflared).

## Host it on one Linux server

Needs a small VPS (Ubuntu 24.04, 2 cores, 2 GB or more) and a domain name that points at it.

The server runs on **.NET 10**, which gets security updates until November 2028 (moved from .NET 8 on 2026-12-16). `Pantheon.Sim` and `Pantheon.ClientNet` stay on `netstandard2.1`, because that is what Unity loads.

**1. Prepare the server** (as root, once):

```sh
apt update && apt install -y aspnetcore-runtime-10.0 caddy ufw
ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443 && ufw enable
useradd --system --home-dir /var/lib/pantheon --shell /usr/sbin/nologin pantheon
mkdir -p /opt/pantheon/releases /etc/pantheon
```

**2. Build and copy** (on this PC; `server` is the machine's SSH name):

```powershell
deploy\publish.ps1
$v = Get-Date -Format 'yyyyMMdd-HHmm'
scp -r deploy\bin\pantheon "root@server:/opt/pantheon/releases/$v"
scp deploy\pantheon-platform.service deploy\pantheon-backup.service deploy\pantheon-backup.timer root@server:/etc/systemd/system/
scp deploy\Caddyfile root@server:/etc/caddy/Caddyfile
scp deploy\platform.env.example root@server:/etc/pantheon/platform.env
ssh root@server "ln -sfn /opt/pantheon/releases/$v /opt/pantheon/current"
```

**3. Configure and start** (as root on the server):

```sh
nano /etc/pantheon/platform.env          # your domain, twice; MaxMatches
mkdir -p /etc/systemd/system/caddy.service.d
printf '[Service]\nEnvironmentFile=/etc/pantheon/platform.env\n' > /etc/systemd/system/caddy.service.d/domain.conf
systemctl daemon-reload
systemctl enable --now pantheon-platform pantheon-backup.timer
systemctl restart caddy
curl https://play.example.com/healthz    # {"status":"ok"}
```

### Day to day

```sh
journalctl -u pantheon-platform -f -o cat          # logs: one JSON object per line, matches included
curl -s http://127.0.0.1:5101/metrics               # on the server only
```

- **Update:** repeat the copying in step 2 (not the settings), then `systemctl restart pantheon-platform`. Running matches go on with their old version, which is why every release has its own folder. Delete old folders later. If the new version changes the protocol, drain first.
- **Drain** before the machine itself restarts: `curl -X POST http://127.0.0.1:5101/admin/drain`, then wait until `pantheon_matches_running` is 0. It's undone by `/admin/resume` or a restart.
- **Stop everything, matches too:** `systemctl stop pantheon-platform; systemctl kill --kill-whom=all pantheon-platform`.

### Backup and restore

A timer copies the database every night to `/var/lib/pantheon/backup-1.db` … `backup-7.db` (one per weekday). By hand, also while it runs:

```sh
systemctl start pantheon-backup
scp root@server:/var/lib/pantheon/backup-*.db .     # keep copies somewhere else as well
```

To restore one (here Wednesday's):

```sh
systemctl stop pantheon-platform
sudo -u pantheon Platform__StateDir=/var/lib/pantheon dotnet /opt/pantheon/current/Pantheon.Platform.dll --restore /var/lib/pantheon/backup-3.db
systemctl start pantheon-platform
```

- The replaced database stays beside it as `platform.db.before-restore`.
- Everything after the copy is lost: points, unlocks, matches, and accounts made since.
- Players get a new token almost every time they play, so a backup doesn't know the ones they have now. The platform therefore accepts tokens from the time between backup and restore by their signature. The newest one wins: it ends every other sign-in of the account, and older ones are refused. That needs the same `platform.key`. **Copy `/var/lib/pantheon/platform.key` to a safe place once** (it's a secret); without it, a restore on a new machine signs out everyone who has played since.

### With Docker instead

`deploy/docker-compose.yml` runs the platform (with the match servers in the same container) and Caddy:

```sh
cp deploy/platform.env.example deploy/.env && nano deploy/.env
docker compose -f deploy/docker-compose.yml up -d --build
docker compose -f deploy/docker-compose.yml exec platform dotnet Pantheon.Platform.dll --backup /state/backup.db
docker compose -f deploy/docker-compose.yml stop platform      # to restore: stop, then run this and start again
docker compose -f deploy/docker-compose.yml run --rm platform dotnet Pantheon.Platform.dll --restore /state/backup.db
```

The difference: replacing the container ends running matches. Drain before an update. The image has no `curl`, so go through the container's network:
`docker run --rm --network container:$(docker compose -f deploy/docker-compose.yml ps -q platform) curlimages/curl -X POST http://127.0.0.1:5101/admin/drain`.

## Capacity

Measured on 2026-12-15 on the development PC (Windows 11, 16 threads, Release build): 10 matches at once at the real pace, each with 8 simulated players who press "ready" every round. All 80 played to the end.

| Per match | Measured |
|---|---|
| Length | 11–14 minutes (longer with people, who use the planning time) |
| Memory | 60 MB at the start, 77–81 MB later, 86 MB at most |
| Processor time | 3.1–3.9 s for the whole match, about 0.5% of one core |
| Sent | 0.95 MB per player (about 1.4 KB/s), uncompressed |

On Linux (WSL) a match with nobody in it used 65 MB, so memory is much the same there. Nothing was measured on a real VPS.

So **memory is the limit**. Reckon with 100 MB per match, plus 400 MB for the system, Caddy and the platform:

| Machine | `MaxMatches` | Players at once |
|---|---|---|
| 2 GB | 12 | 96 |
| 4 GB | 30 | 240 |
| 8 GB | 70 | 560 |

A VPS core is slower than a desktop's, and all fights of a round are computed in one moment, so watch the processor the first time the machine is full. Measure again after big changes to the sim:

```powershell
dotnet build -c Release Pantheon.sln
dotnet run -c Release --no-build --project server/Pantheon.Platform -- --Platform:MaxMatches=30 --Platform:MaxMatchesPerAddress=1000 --Platform:MaxQueuedPerAddress=1000 --Platform:GuestsPerHourPerAddress=10000 --Platform:RequestsPerMinutePerAddress=100000
dotnet run -c Release --no-build --project server/Pantheon.LoadTest -- --matches 10 --seconds 1500 --hurry      # in a second window
```

The raised limits are needed because all simulated players share one address. Each match also logs its own total when it ends (`cpu_ms`, `peak_mb`).

## Growing

In the order it would be needed:

1. **A bigger machine.** Memory decides; see above.
2. **Matches on other machines.** The matchmaker only knows `IMatchAllocator`. A second implementation would send the same `MatchConfig` to a small agent on each match machine, which is `ProcessMatchAllocator` behind a private, authenticated endpoint. Each machine has its own Caddy and name (`wss://m2.play.example.com/m/{port}/ws`), and results come back over a private network (WireGuard) to the internal port. They are signed already.
3. **A second platform process**, for safety more than for load: PostgreSQL instead of SQLite, the queue in the database, and shared rate limits. Not worth it before there are thousands of players at once.

## Limits and safety

| What | Limit |
|---|---|
| Requests | 600 a minute per address, 120 per account, 20 new accounts an hour per address. An IPv6 /64 counts as one address |
| Queue | 16 players and 4 running matches per address, 3 running matches per account |
| Request size | 16 KB; headers within 10 s |
| Game socket | 8 KB per message, 30 messages a second with bursts of 120; a join within 10 s; closed after 90 s of silence (clients ping every 20 s) |
| Connections to a match | 16 per address, 256 in all. New ones: 40 at once per address, then 5 a second. Joins: 10 at once per player, then one every 2 seconds |
| Slow clients | Closed when 512 messages or 8 MB wait for them, or one message takes 15 s. Reconnecting gives them a fresh snapshot |
| A match | Ends itself after 75 minutes. The platform ends it after 100, or when it misses 3 health checks in a row |

## Security

Last reviewed on 2026-12-16, with accounts, chat and the launcher. The nine things found then are fixed and have tests where a test can show them: admins by account id, limits on what waits for slow chat clients, on reports and on messages, connections that end with a new password, sign-in limits that lock out the guesser and not the player, ratings that friends can't lift, and a launcher that doesn't go back. Repeat with the `security-check` skill after changes to the backend or the protocol.

**Threat model.** Anyone on the internet, with a modified client and this source code. They may want to win unfairly, get points or someone else's account, or stop others from playing. There is no money and no e-mail address here; the worst losses are a password that somebody also uses elsewhere (kept only as a slow hash), an account's cosmetics and a machine that is down. Not covered: attacks that need a login on the server, and floods that fill the network line.

| What | How it is protected |
|---|---|
| The game | Clients only send intents; the server checks seat, phase and price. A player gets their own shop and everyone's public board, never the seed, others' shops, others' patrons before all have picked, or the next opponent |
| Accounts | Random 256-bit refresh tokens, stored as hashes and replaced at every use. Access tokens last 15 minutes. Refresh, access and join tokens have separate keys and purposes; a join token fits one seat of one match |
| Passwords | PBKDF2-SHA256 with 600,000 rounds and a salt each; unknown names take as long as wrong passwords. Few tries per name and address. Recovery only with the code given at registration |
| Chat | Only registered players speak, 1 message in 2 s. At most 512 KB wait for one client. Private messages only between friends, 100 each way. The server adds the sender's name, and remembers what was said for reports |
| Updates | Everything the launcher installs is signed with a key that is on no server (doc 15) |
| Points | Only a signed result of a match that the platform started creates them, once. Spending is one transaction |
| Availability | The limits above. One process per match, so a crash costs one match |
| Match servers | Get only their own match's key, on standard input |
| The machine | Only Caddy is reachable. It passes on `/v1`, `/healthz` and the match sockets, and its admin port is off. The client's address is read from `X-Forwarded-For` only if a trusted proxy sent it, and only the entry that proxy added. systemd lets the platform talk to this machine only |
| Privacy | Stored: the player's chosen name, matches and times. Addresses are used for limits in memory, not stored or logged |

**Accepted risks:**

- A guest account *is* its refresh token: lost with the file, usable by whoever copies it. Registering with a password fixes both. If a copied token is used first, the thief has the account. An old token that is used again is refused and logged but doesn't end the current session, because the player couldn't sign in again either.
- Points can be farmed with scripts, idling or several accounts. They only buy cosmetics and can't be given to another account.
- A few addresses together can fill the machine: 4 matches each, against `MaxMatches`. Watch `pantheon_matches_running`; block them in the firewall.
- Players behind one address (a school, a mobile network) share its limits. Raise them in the settings if that happens.
- New accounts are limited per address only and never deleted. Watch `pantheon_accounts` and the disk.
- The game's random numbers (PCG32) aren't made for secrecy. Working out the state from one's own shops and fights should be very hard, but nobody has proved it.
- A match runs as the platform's user, so code execution in a match server would reach the database and the key.
- The internal port trusts everyone on the machine for metrics and draining (results are signed). Don't give others a login there.
- When the platform is down for over 20 minutes, results of matches that ended meanwhile are lost. They are in the log, but nothing reads them back in.
- `Pantheon.Server` without `--match` has no accounts and listens on every network of the PC. It is for testing only.

**Before going public:**

1. Turn on automatic security updates (`unattended-upgrades`).
2. `dotnet list package --vulnerable --include-transitive` shows nothing.
3. SSH with keys only. From outside, only ports 22, 80 and 443 answer; 5100, 5101 and 52xx don't.
4. `https://<domain>/metrics`, `/admin/drain` and `/internal/x` answer 404.
5. `systemctl show pantheon-platform -p IPAddressDeny` lists the rule, and a match can be played with it on. These settings have only been checked for syntax.
6. `/var/lib/pantheon` is `drwx------ pantheon`. `platform.key` is copied to a safe place, and one restore has been tried.
7. Change `MaxMatches` to what the machine carries.
