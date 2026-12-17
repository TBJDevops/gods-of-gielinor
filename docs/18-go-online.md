# Going online, step by step

From "only on my PC" to "anyone can play". Do the parts in order; after part 3 you can already play online with friends. The background to each choice is in [15-multiplayer.md](15-multiplayer.md).

| Part | You end up with | Cost |
|---|---|---|
| 1. GitHub | The code is safe and tested at every change | free |
| 2. Railway | The server is online | $5 a month and up |
| 3. Try it | You and a friend in one match | |
| 4. Website | A page with the browser game: **people can play** | free |
| 5. Installer | A Windows download that updates itself | free, or the price of a certificate |
| 6. Finish | You are admin, backups run | |

Type the commands in PowerShell in `E:\auto-chess-god-game`, one line at a time. Railway renames buttons now and then: if a label is a little different, look for the nearest one.

## 1. GitHub

You need a GitHub account. Turn on two-factor sign-in for it: whoever has the account can change your server.

1. Install Git (the one on this PC is from 2020) and the GitHub program. Then **close PowerShell and open it again**.

   ```powershell
   winget install --id Git.Git --exact
   ```
   ```powershell
   winget install --id GitHub.cli --exact
   ```
2. Sign in. Choose **GitHub.com**, **HTTPS**, **Yes**, **Login with a web browser**.

   ```powershell
   gh auth login
   ```
3. Make this folder a repository, and sign your commits with your GitHub name and GitHub's private address instead of your real e-mail.

   ```powershell
   git init -b main
   ```
   ```powershell
   $u = gh api user | ConvertFrom-Json; git config user.name $u.login; git config user.email "$($u.id)+$($u.login)@users.noreply.github.com"
   ```
4. Make the first commit. Lines saying "CRLF will be replaced by LF" are normal.

   ```powershell
   git add -A
   ```
   ```powershell
   git status --short | Measure-Object -Line
   ```

   This must say about **1,100** lines. If it says many thousands, stop: something is being added that shouldn't be.

   ```powershell
   git commit -m "First version"
   ```
5. Make the **private** repository and upload (about 95 MB).

   ```powershell
   gh repo create gods-of-gielinor --private --source . --remote origin --push
   ```
6. Open the private repository on github.com, tab **Actions**. The run called **Server** must turn green; allow ten minutes. If it turns red, open it and send Claude the red part.

**From now on**, after a change: `git add -A`, then `git commit -m "what changed"`, then `git push`.

## 2. Railway

1. Sign up at railway.com **with your GitHub account** and take the **Hobby** plan. In the workspace's **Usage** page, **Set Usage Limits**: an e-mail alert at $5 and a hard limit of $10. At the hard limit everything stops, so raise it when many people play.
2. **New project** → deploy from GitHub repo → `gods-of-gielinor`. Allow Railway to see that one repository only. The first deployment **fails or looks wrong. That is expected**: it has no settings yet.
3. In the project press **New** → GitHub repo → the same repository again. You now have two boxes. Rename them in their settings to exactly `platform` and `matches`.
4. Make the key both services share. This puts it on the clipboard without showing it. Paste it only into Railway, not into a file or a chat.

   ```powershell
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); ($b | % { $_.ToString('x2') }) -join '' | Set-Clipboard
   ```
5. **platform** → **Variables** → **Raw Editor**. Paste this and put the key in the last line:

   ```
   PORT=5100
   RAILWAY_DOCKERFILE_PATH=deploy/Dockerfile
   RAILWAY_RUN_UID=0
   RAILWAY_DEPLOYMENT_DRAINING_SECONDS=30
   Platform__InternalBind=::
   Platform__AddressHeader=X-Real-IP
   Platform__HostKey=PASTE-THE-KEY-HERE
   ```
6. **matches** → **Variables** → **Raw Editor**. Paste this as it is; the last line takes the key from `platform` by itself:

   ```
   PORT=5200
   RAILWAY_DOCKERFILE_PATH=deploy/Dockerfile
   RAILWAY_DEPLOYMENT_DRAINING_SECONDS=2700
   Host__PlatformUrl=http://platform.railway.internal:5101
   Host__AddressHeader=X-Real-IP
   Host__Key=${{platform.Platform__HostKey}}
   ```
7. **The database's disk:** right-click the empty canvas (or Ctrl+K) → **Volume** → `platform` → mount path `/state`. Without it all accounts are gone at every update.
8. **Settings of both services:**
   - Source: your branch (`main` or `master`, as GitHub shows it), and **Wait for CI** on.
   - Networking → Public Networking → **Generate Domain**. If it asks for a port: **5100** for `platform`, **5200** for `matches`. Never make 5101 public.
   - Healthcheck path: `/healthz`
   - Watch paths, one per line: `/sim/**`, `/server/**`, `/data/**`, `/deploy/Dockerfile`
9. **Only `matches`:** custom start command

   ```
   dotnet match-server/Pantheon.Server.dll --host
   ```
10. Railway collects changes first. Press **Deploy** in the banner. Both boxes must turn green; the first build takes some minutes.
11. Open `https://YOUR-PLATFORM-DOMAIN/v1/info` in a browser. It must show `"maintenance":false`. Then look at the log of `platform`: a line with `host … is here` means that the two have found each other.

## 3. Try it

1. Put the platform's address with `https://` into `deploy/release.json` as `server`. It is built into the game; players can't see or change it. Then build the game and the zip:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\build.ps1 game
   ```

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\build.ps1 zip
   ```
2. Start the game, create an account and press **Play online**. Then send a friend the zip and play one match together.
3. **Check the players' addresses once.** Limits against abuse count per internet address, and that address comes from Railway's header `X-Real-IP`. Railway's documentation doesn't say whether a player can fake it. Ask Claude to test this against your server before you tell the public about the game.

| Problem | Look here |
|---|---|
| Build: "no Dockerfile" or "Railpack" | `RAILWAY_DOCKERFILE_PATH` is missing or misspelt |
| `platform` starts and stops | Its log. "HostKey must be at least": the key isn't pasted |
| `matches` says "the platform doesn't answer" | The service isn't called exactly `platform`, or `Platform__InternalBind=::` is missing |
| The site answers 502 | The domain points at the wrong port (5100 and 5200) |
| You can sign in but a match never starts | `matches` has no public domain. Generate it and deploy again |
| Nothing deploys after a push | The GitHub run isn't green, or only files outside the watch paths changed |

## 4. The website with the browser game

1. Fill in `deploy/release.json`. `discord` is the invite to your Discord server, so set that up first ([brand/discord-setup.md](../brand/discord-setup.md)), or leave it empty.

   ```json
   {
     "server": "https://YOUR-PLATFORM-DOMAIN",
     "downloads": "https://dl.godsofgielinor.com/",
     "installer": false,
     "cloudflare_account": "YOUR-ACCOUNT-ID",
     "discord": ""
   }
   ```

   Set `installer` to `true` when players shall see the Windows download (part 5).
2. Build it with the new address inside:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\build.ps1 web
   ```
3. At cloudflare.com make a free account: **Workers & Pages** → **Create** → **Upload assets**, choose a name, drop in the folder `release\site`. Depending on what Cloudflare offers, the address ends in `.pages.dev` or `.workers.dev`; both work. Build (step 2) always comes before the upload: a site built earlier doesn't know the server.
4. In Railway, `platform` → Variables, add the website's address, without a slash at the end, and deploy. Without this the browser game can't reach the server.

   ```
   Platform__WebOrigins__0=https://YOUR-SITE-ADDRESS
   ```
5. Try it on a real phone. This has never been done yet.

## 5. Releases by GitHub: the installer and the website

**Antivirus programs may block it.** On 2026-12-16 Malwarebytes put the freshly built installer in quarantine as `MachineLearning/Anomalous.100%`: a guess about a new, unsigned program that nobody has seen before, not a known virus. Don't tell players to switch their antivirus off. Before sharing the link:

- Report the file as a false positive in the Malwarebytes forum (File Detections), and look at its result on virustotal.com.
- Better: sign it with a code signing certificate, which costs money and needs proof of who you are. Windows' own warning goes away only after many people have installed signed versions.
- Until then players use the browser.

Pushing a tag like `v0.8.1` makes GitHub build everything, about an hour or more: the Windows game goes to `dl.godsofgielinor.com`, where the launchers look, and the website with the browser game to `godsofgielinor.com`. This is set up once:

1. **Cloudflare account ID:** Cloudflare → **R2**, at the right under "Account details". Put it into `deploy/release.json` as `cloudflare_account`. It isn't a secret.
2. **Buckets:** `godsofgielinor-dl` with the domain `dl.godsofgielinor.com`, and `gods-build` **without** any public address: it holds the exported OSRS files.
3. **R2 key:** R2 → **Manage API tokens** → **Create API token** → **Object Read & Write**, only for these two buckets. Keep the page with the two keys open. Give them to this PC (region: `auto`, format: just Enter):

   ```powershell
   aws configure --profile gods
   ```
4. **Send the OSRS files** (about 230 MB). Again after every new export.

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\release\assets.ps1
   ```
5. **Website key:** Cloudflare → **My Profile** → **API Tokens** → **Create Token** → template **Edit Cloudflare Workers**, for your account and the zone `godsofgielinor.com`.
6. **GitHub:** the private repository → **Settings** → **Secrets and variables** → **Actions** → **New repository secret**, seven times. Never paste these into a chat or a file.

   | Name | Value |
   |---|---|
   | `R2_ACCESS_KEY_ID` | the first key of step 3 |
   | `R2_SECRET_ACCESS_KEY` | the second one |
   | `CLOUDFLARE_API_TOKEN` | the key of step 5 |
   | `UNITY_EMAIL` | your Unity account's e-mail |
   | `UNITY_PASSWORD` | its password. An account that signs in with Google needs one set at id.unity.com |
   | `UNITY_LICENSE` | the licence file; the first command below puts it on the clipboard |
   | `RELEASE_SIGNING_KEY` | the key that signs updates; the second command makes it the first time |

   ```powershell
   Get-Content C:\ProgramData\Unity\Unity_lic.ulf -Raw | Set-Clipboard
   ```

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\release\release.ps1 -CopyKey
   ```
7. **Back up the release key now**, to a USB stick or your password manager, and not into this folder (change `D:\` to the stick's letter). Without it, installed games can never be updated again.

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\release\release.ps1 -ExportKey D:\
   ```
8. Commit and push, `deploy/assets.txt` too. Then **try it without publishing:** GitHub → **Actions** → **Release** → **Run workflow**. Both builds must turn green.

**A release:** push your changes, wait until **Server** is green, then push the tag. Each number works once.

```powershell
git tag v0.8.0
```

```powershell
git push origin v0.8.0
```

**The first time,** install it yourself from `https://dl.godsofgielinor.com/GodsOfGielinorSetup.exe`. Windows warns about an unknown publisher: **More info** → **Run anyway**. When antivirus programs accept it (above), set `installer` to `true`; the next release shows the Windows download on the website.

## 6. Finish

1. Make yourself admin: type `/me` into the game's chat, and put the id into `Platform__Admins__0` in Railway. Then `/help` in the chat lists what you can do.
2. Add `Platform__DownloadUrl` with the download link from part 5: old games show it when they need an update. Add `Platform__ReleaseUrl` = `https://dl.godsofgielinor.com/latest.json`: then only the newest release can play.
3. `platform` → **Backups** → daily and weekly.

**Later updates.** Server or numbers: push, and Railway does the rest; push when few people play. The game and the website: push a tag (part 5). If the protocol between game and server changed, old games can't play online until they are updated, so do both when few people play.

## What was tested

On 2026-12-16 the three checks of the workflow passed on the development PC from a copy with exactly the files of the first commit: all 774 tests there were then, on Linux, the image with two matches in it, the installer. The releases by GitHub (part 5) were tested in pieces only: signing, the order of the uploads and the packing of the OSRS files. **The Unity build on GitHub and the first real release have not been tried.**
