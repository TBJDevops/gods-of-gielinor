---
name: build-and-playtest
description: Build the Unity client, let it play itself, and review the screenshots. Use to verify any client, UI, art, board or protocol change in the real game.
---

# Build and playtest

```powershell
dotnet test
dotnet build sim/Pantheon.Sim      # copies the DLL and /data into the client
& "C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe" -batchmode -quit -projectPath client -executeMethod Pantheon.Client.EditorTools.ProjectSetup.BuildWindows -logFile client/Logs/build.log
client/Builds/Windows/GodsOfGielinor.exe -autoplay -autoplay-rounds 4 -autoplay-showcase -autoplay-boards -autoplay-out <folder> -logFile <folder>/player.log
```

- Success is `Build Succeeded` in the log and no `error CS`, not the exit code.
- Only one Unity process may use `client/` at a time.
- A `GodsOfGielinor.exe` without `-autoplay` belongs to the user. Never stop it; stop only what you started.
- **Look at the screenshots.** Check for overlapping or clipped text, buildings cut by the board, units facing the wrong way, empty panels, and placeholders where a model should be. Search the player log for `Exception`.
- Check 1280×720 as well as 1920×1080 after UI changes.
- Autoplay must not change the player's saved profile.
- "It compiles" is not a result. Say what you saw, and what you didn't check.
