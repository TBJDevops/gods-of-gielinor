# Multiplayer: online service, accounts, releases

How the game runs online for everybody: the two services on Railway, what GitHub does, accounts and the social part, how many games fit, and how new versions reach players. Running a match, the limits and the security of one machine are in [09-hosting.md](09-hosting.md).

## The parts

```
 players (Windows, browser)
   │ https + wss                         ┌────────── Railway project ───────────┐
   ├────────▶ platform.…up.railway.app ──┤ platform: accounts, friends, chat,   │  one instance, a volume with
   │                                     │ queue, ranks, SQLite in /state       │  the database at /state
   │                                     │      ▲ private network :5101         │
   │                                     │      │ hosts ask for work (long poll)│
   └────────▶ matches.…up.railway.app ───┤ matches: game host, up to 300 games  │  as many of these services
                                         └──────────────────────────────────────┘  as needed
 GitHub: code ──push───────────▶ tests + image test ──passed──▶ Railway builds and deploys both
 GitHub: tag v0.8.1 ──▶ Unity builds ──▶ dl.godsofgielinor.com (R2) ──▶ the launcher on every player's PC
                                    └──▶ godsofgielinor.com: website and browser game
```

- **platform** knows accounts and the queue and never a running game. If it restarts, games go on.
- **matches** runs many games in one process (`Pantheon.Server --host`). It only makes outgoing calls to the platform, so a second one anywhere is simply more room. The platform gives a new game to the host with the most room.
- The image and this split were run in Docker on the development PC on 2026-12-16 (`deploy/local`, [17-run-it-yourself.md](17-run-it-yourself.md)): accounts, party, match and reconnect worked. Railway itself is still untested.
- Both come from one image (`deploy/Dockerfile`). For one machine or an evening with friends nothing changed: without `Platform__HostKey` the platform starts each match as its own process, as before.

## How many games at once

Measured on 2026-12-16 on the development PC: one host with **150 games and 1,200 simulated players** for five minutes.

| Per game | Measured |
|---|---|
| Memory | 1–2 MB (a process of its own needed 60–86 MB) |
| Processor | 0.2–2 ms per second; all 150 together about 8% of one core |
| Sent | about 1 KB/s per player, 3.6 MB per player and hour |

So a host has room for 300 games (2,400 players) by default, and one small service carries the start of this game many times over. Railway's cores are slower; watch the first full evening.

What to do as it grows:

1. **More than one host:** copy the `matches` service in Railway (its own domain, the same key). Nothing else changes.
2. **Other parts of the world:** put such a copy in another region. Players go to the host with the most room, not yet to the nearest one: that is the next thing to build then.
3. **The platform** stays one process. It does a few writes per game; thousands of players at once are fine. After that: PostgreSQL instead of SQLite, and the chat over Redis.

**Costs** (Railway's prices of 2026-12-16: Hobby $5 a month including $5 of use; memory $10 per GB and month, processor $20 per core and month, traffic $0.05 per GB, volume $0.15 per GB and month). Two quiet services with about 150 MB each are roughly $3–4 of memory, so a start fits in the $5 to $10 range. 1,000 hours played cost about $0.18 of traffic. Set a spending limit in Railway's usage settings.

## Addresses

The domain `godsofgielinor.com` is at Cloudflare (bought 2026-12-16).

| Address | What | In Cloudflare |
|---|---|---|
| `godsofgielinor.com` | website, browser game in `/play/` (Cloudflare Worker) | custom domain of the Worker |
| `www.godsofgielinor.com` | sends people to the one above | redirect rule; its DNS record must be proxied (orange) |
| `api.godsofgielinor.com` | `platform` on Railway, port 5100; built into the game from `deploy/release.json` | **DNS only (grey)**: through the proxy the server would count all players as Cloudflare's addresses |
| `dl.godsofgielinor.com` | launcher and updates, public bucket `godsofgielinor-dl` | custom domain of the bucket |

`matches` keeps Railway's own address; players get it anew for every match. `platform` keeps its Railway address too, for older builds. Both website addresses are in `Platform__WebOrigins__0` and `__1`.

## Setting up Railway

**Doing it for the first time? Follow [18-go-online.md](18-go-online.md)**, which goes from GitHub to the website click by click. This is the reference.

1. **Code on GitHub**, in a **private** repository. Push to `main`; the workflow `Server` must be green once.
2. **Railway:** new project → *Deploy from GitHub repo* → that repository. Make two services from it, named `platform` and `matches`. In both: Settings → Source → branch `main`, **Wait for CI** on; Watch Paths `/sim/**`, `/server/**`, `/data/**`, `/deploy/Dockerfile`; Healthcheck Path `/healthz`.
3. **platform:** add a volume, mount path `/state`. Generate a public domain for port 5100. Variables:

   | Variable | Value |
   |---|---|
   | `PORT` | `5100` (it listens on two ports, so Railway can't guess the public one) |
   | `RAILWAY_DOCKERFILE_PATH` | `deploy/Dockerfile` |
   | `RAILWAY_RUN_UID` | `0` (the volume belongs to root) |
   | `RAILWAY_DEPLOYMENT_DRAINING_SECONDS` | `30` |
   | `Platform__InternalBind` | `::` |
   | `Platform__AddressHeader` | `X-Real-IP` |
   | `Platform__HostKey` | a long random text, see below |
   | `Platform__Admins__0` | your account's id: create your account in the game and type `/me` into the chat. It is the id and not the name, because names can change hands |
   | `Platform__DownloadUrl` | the page with the download, shown by a game that is too old and has no launcher |
   | `Platform__ReleaseUrl` | `https://dl.godsofgielinor.com/latest.json`: only the newest release may play, see "Updates" |
   | `Platform__WebOrigins__0` | the address of the browser version, e.g. `https://play.example.com` |

4. **matches:** generate a public domain for port 5200. Start command `dotnet match-server/Pantheon.Server.dll --host`. Variables:

   | Variable | Value |
   |---|---|
   | `PORT` | `5200` |
   | `RAILWAY_DOCKERFILE_PATH` | `deploy/Dockerfile` |
   | `RAILWAY_DEPLOYMENT_DRAINING_SECONDS` | `3600` (running games end in peace) |
   | `Host__PlatformUrl` | `http://platform.railway.internal:5101` |
   | `Host__Key` | the same text as `Platform__HostKey`: `${{platform.Platform__HostKey}}` |
   | `Host__AddressHeader` | `X-Real-IP` |

   The public address comes from Railway by itself.
5. **The key:** this puts a new one on the clipboard. Paste it into Railway only.

   ```powershell
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); ($b | % { $_.ToString('x2') }) -join '' | Set-Clipboard
   ```
6. **Try it:** `https://<platform's domain>/v1/info` answers with `"maintenance": false`. Then put the domain into `deploy/release.json` and make the first release (below).
7. **Backups:** platform → Backups → daily and weekly. A copy by hand: `dotnet Pantheon.Platform.dll --backup /state/copy.db` in the service's shell. `platform.key` lies beside the database.

Everything on this list was prepared from Railway's documentation but **has not run there yet** (the image has, in Docker on the development PC). Use the service settings, not `railway.toml`: Railway stops reading those files on 2027-01-01.

### Deploying changes

A push to `main` → tests → Railway builds and replaces both services. What players notice:

- **platform:** away for some seconds, because the volume can only be on one instance. The game reconnects; games go on.
- **matches:** the old instance plays its games to the end while the new one takes new games. But a player who loses the connection during that time reaches the new instance and can't get back into the old game. So push server changes when few people play, or announce the update (below).
- **Announcing an update:** an admin types `/update 60` into the chat (minutes; again = another time, `/update off` = called off). Everybody sees a countdown in the menu and in games, with reminders at 10, 5 and 1 minute, and whoever connects later sees it too; games older than 0.8.4 get only the line in the chat. A game takes up to 45 minutes (`Platform__GameMinutes`), so matchmaking closes 45 minutes before the update and running games end in time: announce at least an hour ahead. **At zero: push, and set the release tag.** Nothing starts by itself. The plan is only in the platform's memory, so the update ends it, but so does any other restart of the platform: `/status` shows whether it still stands. If the update doesn't happen, type `/update off`, or nobody can play online.
- **A new protocol version** (`Protocol.Version`): release the game first, then the server. Older games are told to update and can't connect.
- **Only the newest release plays** (`Platform__ReleaseUrl`, `ReleaseWatch`): the platform reads the launchers' list every minute. Ten minutes after a new version appears there (the website follows a little later) it refuses older games in the queue and in parties; a match that runs goes on to its end. The game compares itself when it starts and every five minutes, and then shows only "Update now", also for games against bots. Without internet the offline game still starts. If the list can't be read, nothing changes. Remove the variable to let every release play. **Set it only once 0.8.2 is out:** 0.8.1 and older don't say which release they are, so they are always refused.

## Accounts

Nothing works before signing in, except the offline game (campaign, bots) when there is no server. An account is a **name and a password**; no e-mail address is asked for, so there is none to leak or to protect. The price: a forgotten password needs the **recovery code** shown when the account is made. An admin can't reset one yet.

Passwords are kept as PBKDF2-SHA256 (600,000 rounds). 15 wrong tries an hour for one name from one address (300 from everywhere together) and 20 sign-ins in ten minutes per address, then the door is closed for a while. So nobody can lock a player out from one computer. A new password, a sign-out and a token used twice end the live connections of the account. Up to 10 devices. The name can change every 7 days. An account can be deleted in the game.

## Social

One WebSocket (`/v1/social`, `SocialHub.cs`, `SocialClient.cs` in the client) carries presence, friends, parties, private messages, the global chat and what the queue does. Private messages are kept for 30 days; the global chat only in memory. 200 characters per message.

- **Parties:** up to 8 friends. The leader starts: ranked with others, or a private game of their own, where bots fill the seats and the rank doesn't change.
- **Rank:** everyone starts at 1000. After a game with two or more people each pair of them is compared (Elo), bots don't count. The first 15 games move it faster. Bronze, iron 900, steel 1000, mithril 1100, adamant 1225, rune 1375, dragon 1550.
- **Leaderboard:** by rank or by wins, everybody or friends. Only ranked matches with other people count. Friends who search together aren't rated against each other, and a party that gets a match to itself plays unranked, so nobody can lift a friend.
- **Limits:** a report counts once, at most 20 a day per player, kept for 60 days. The last 100 private messages each way are kept, for 30 days.
- **Moderation:** players can block and report. The accounts whose ids are in `Platform__Admins` can type into the chat: `/reports`, `/close N` or `/close all`, `/mute MINUTES NAME`, `/ban HOURS NAME`, `/announce TEXT`, `/status`, `/update MINUTES` or `/update off`, `/drain`, `/resume`, `/help`. More blocked words: `Platform__BlockedWords`, separated by commas.

## Releases for players

Players download **one small setup program** once. It installs itself and the game for that Windows user, without administrator rights, and is also the launcher: at every start it looks for a new version, fetches only the files that changed, and starts the game. Without internet it starts what is there. If the game is still open when there is a new version, it says so instead of starting the old one; a closed game that hangs without a window is ended after five seconds (the game also ends itself: `CleanExit`). Code: `launcher/` (.NET Framework 4.8, which is part of Windows), tests: `UpdaterTests`.

- **A release** is `latest.json` (every file with its size and SHA-256), its signature, `game.pack` (all files, each compressed by itself, fetched in pieces) and the setup program.
- **The signature** is what protects players: the launcher has the public key built in and takes nothing that the private key didn't sign, nor an older version than it has. The key is made at the first release and kept encrypted for this Windows user in `%USERPROFILE%\.gielinor\release-key.dat`. **Export it once and keep it somewhere else** (`release.ps1 -ExportKey E:\`): without it, installed games can never be updated again.
- **Where:** Cloudflare R2, `https://dl.godsofgielinor.com/`: `latest.json`, its signature, `GodsOfGielinorSetup.exe`, and for each build a folder `0.8.1-<time>/game.pack` that is never changed. The address is built into every launcher, so it has to stay.
- **How:** push a tag `v0.8.1`. `.github/workflows/release.yml` builds the Windows and the browser game one after the other with Unity in Docker (`tools/release/unity-ci.sh`), signs and sends the Windows game (`release.ps1 -SkipBuild -Publish`), and deploys the website (`deploy/site/wrangler.jsonc`). Started by hand it only builds. Setting it up: doc 18, part 5.
- **OSRS files** may not be in the repository. `tools/release/assets.ps1` sends them to the **private** bucket `gods-build`, and `deploy/assets.txt` names the set a build uses. Run it after every export and commit that file.
- **Secrets** are only in GitHub. The repository must stay private, and whoever can push to it can make a release.

```powershell
git tag v0.8.1; git push origin v0.8.1              # the usual way
tools\release\release.ps1 -Version 0.8.1 -Publish   # from this PC, if GitHub can't; the website then by hand
```

Windows shows a blue "unknown publisher" warning for the setup program, because it has no code-signing certificate. Those cost money every year; it can be added later without changing anything else.
