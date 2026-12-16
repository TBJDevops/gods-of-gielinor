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
6. Make the second, **public** one. It only ever holds the game download, never code.

   ```powershell
   gh repo create gods-of-gielinor-releases --public --add-readme
   ```
7. Open the private repository on github.com, tab **Actions**. The run called **Server** must turn green; allow ten minutes. If it turns red, open it and send Claude the red part.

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

1. Start the game → **Settings** → **Online server** → the platform's address with `https://` → create an account → **Play online**.
2. Send a friend the zip and the same address, and play one match together.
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
     "releases": "",
     "discord": ""
   }
   ```

   `releases` stays empty until the installer is out (part 5): then it is `YOUR-GITHUB-NAME/gods-of-gielinor-releases`, and the website shows a Windows download.
2. Build it with the new address inside:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\build.ps1 web
   ```
3. At cloudflare.com make a free account: **Workers & Pages** → **Create** → **Pages** → **Upload assets**, choose a name, drop in the folder `release\site`.
4. In Railway, `platform` → Variables, add the website's address, without a slash at the end, and deploy. Without this the browser game can't reach the server.

   ```
   Platform__WebOrigins__0=https://YOUR-SITE.pages.dev
   ```
5. Try it on a real phone. This has never been done yet.

## 5. The installer

**Antivirus programs may block it.** On 2026-12-16 Malwarebytes put the freshly built installer in quarantine as `MachineLearning/Anomalous.100%`: a guess about a new, unsigned program that nobody has seen before, not a known virus. Don't tell players to switch their antivirus off. Before sharing the link:

- Report the file as a false positive in the Malwarebytes forum (File Detections), and look at its result on virustotal.com.
- Better: sign it with a code signing certificate, which costs money and needs proof of who you are. Windows' own warning goes away only after many people have installed signed versions.
- Until then players use the browser.

1. Fill in `releases` in `deploy/release.json` with `YOUR-GITHUB-NAME/gods-of-gielinor-releases`. Close the Unity editor and the game, and make the release. It builds the game with that address inside and puts it on GitHub. Each version number works once.

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\release\release.ps1 -Version 0.8.0 -Publish
   ```
2. **Back up the release key now**, to a USB stick or your password manager, and not into this folder (change `D:\` to the stick's letter). Without it, installed games can never be updated again.

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\release\release.ps1 -ExportKey D:\
   ```
3. Get the file accepted first: see above.
4. Players download `https://github.com/YOUR-GITHUB-NAME/gods-of-gielinor-releases/releases/latest/download/GodsOfGielinorSetup.exe`. Install it yourself once. Windows warns about an unknown publisher: **More info** → **Run anyway**.
5. Commit and push `deploy/release.json` and `VERSION`.

## 6. Finish

1. Make yourself admin: type `/me` into the game's chat, and put the id into `Platform__Admins__0` in Railway. Then `/help` in the chat lists what you can do.
2. Add `Platform__DownloadUrl` with the download link from part 5: old games show it when they need an update.
3. `platform` → **Backups** → daily and weekly.

**Later updates.** Server or numbers: push, and Railway does the rest; push when few people play. The game: `release.ps1 -Version 0.8.1 -Publish`, then part 4 steps 2 and 3 again. If both changed: the game first, then the server.

## What was tested

On 2026-12-16 the three checks of the workflow passed on the development PC from a copy with exactly the files of the first commit: all 774 tests there were then, on Linux, the image with two matches in it, the installer. **Railway, the upload to GitHub and Cloudflare have not been tried.**
