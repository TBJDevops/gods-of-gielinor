# Build it and run it yourself

Everything here runs on your own PC. Nothing goes online. Type the commands in PowerShell, in `E:\auto-chess-god-game`.

## Play against your own server

1. **Start the server:** double-click `deploy\local\Start server.bat`. The first time takes a few minutes, later a few seconds. It is ready when it says "The server is running".
2. **Start the game with your own server.** Without `-server` it plays on the real one, whose address is in `deploy/release.json`.

   ```powershell
   client\Builds\Windows\GodsOfGielinor.exe -server http://127.0.0.1:5100
   ```
3. Create an account and press **Play online**. After 10 seconds bots take the empty seats.
4. **Stop the server:** `deploy\local\Stop server.bat`. Accounts are kept for next time.

**A second player on the same PC:** open `http://localhost:8090/play/` in a browser and create a second account. Add each other as friends, or press Play online in both within 10 seconds.

This server answers on this PC only. For friends use `deploy\friends\Host for friends.bat` ([09-hosting.md](09-hosting.md)); stop the Docker server first, because both use port 5100. A phone can't reach the Docker server either.

## What runs in Docker

`deploy/local/compose.yml` starts three containers. The first two are the same image and the same split as on Railway.

| Container | What it does | Address |
|---|---|---|
| `platform` | Accounts, friends, chat, ranks, queue, database | `http://127.0.0.1:5100` |
| `matches` | Runs the matches | `ws://127.0.0.1:5200` |
| `site` | Website and browser game from `release\site` | `http://localhost:8090` |

Docker itself runs inside Ubuntu (WSL) on this PC; the script finds it. The game is not in Docker: Unity builds it on Windows.

```powershell
deploy\local\server.ps1 status                    # what is running
deploy\local\server.ps1 logs                      # what the server writes; Ctrl+C to leave
deploy\local\server.ps1 start -WaitSeconds 60     # more time to join before bots fill up
deploy\local\server.ps1 reset                     # stop and delete all test accounts
```

If PowerShell says scripts are disabled, put `powershell -ExecutionPolicy Bypass -File` in front of the line.

## After a change

| You changed | Do this |
|---|---|
| Server code, or numbers in `/data` | Start the server again (it rebuilds itself), **and** `tools\build.ps1 game`, so both have the same rules |
| The game (`client/`) | `tools\build.ps1 game` |
| The website only | `python tools\site\build.py` |
| The browser game | `tools\build.ps1 web` |
| Something for friends | `tools\build.ps1 game`, then `tools\build.ps1 zip` |

Close the Unity editor before building. To work in Unity itself: open the folder `client` in Unity Hub (6000.3.8f1), open `Assets/Scenes/Boot.unity` and press Play.

**Tests:** `dotnet test` (about two minutes).

## If something is wrong

- **"Can't reach the server" in the game:** `server.ps1 status` must show three containers that are "Up", and the game must be started with `-server http://127.0.0.1:5100`.
- **"Docker is not running":** open Ubuntu-24.04 from the Start menu once and try again.
- **A port is in use:** the friends server is still open, or another program uses 5100, 5200 or 8090.
- **The game stays grey or shows no models:** look in `%USERPROFILE%\AppData\LocalLow\Pantheon\Gods of Gielinor\Player.log`.
- **A build fails:** the script shows the errors; the whole log is in `client\Logs`.

## What you need on a new PC

Unity 6000.3.8f1 with Windows and Web Build Support, the .NET 10 SDK, Docker, Python, and ffmpeg for the browser game. The exported game files aren't in git; `tools/osrs-export/README.md` says how to make them again.
