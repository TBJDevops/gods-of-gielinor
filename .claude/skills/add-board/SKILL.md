---
name: add-board
description: Add or change a board (arena) of the game - its layout, light, objects, price. Use when a board looks wrong or a new one is wanted.
---

# Add or change a board

Boards are laid out in code, with single OSRS objects in them. Read "How a board gets its look" in `docs/06-art-and-content-pipeline.md` first: it has the measurements and the tools.

1. Decide what the place is known for, and check it on the wiki (skill `osrs-lore`). One landmark behind the enemies, calm ground under the units, something to look at on both sides.
2. Find objects: `cache-export` lists them by name; add `"piece.<name>": Object(<id>)` to `skin.ron` and run `tools/osrs-export/export.ps1`.
3. Write the layout as a method in `ArenaView.Boards.cs` and add its id to the `switch` in `Custom`. No building is cut or overlapped. Say what everything is made of (`As`, `Plain`), and give new pieces a surface in `OfPiece`.
4. `ArenaView.Life.cs`: the surroundings in `Dress`, and an entry in `Living` for every new piece that burns, glows or holds water.
5. `BoardLights.Moods` (sun, sky, haze), `Juice.Airs` (what floats in the air), `audio.json` (music).
6. `data/boards.json`: name and price. A dearer board must look grander than a cheaper one. `dotnet build sim/Pantheon.Sim` copies it to the client.
7. Build (skill `build-and-playtest`), then `-autoplay -autoplay-light -autoplay-only <id>` for a picture, and `-autoplay -autoplay-board <id> -autoplay-rounds 5` for real fights with the panels on.
8. Judge the pictures: is the landmark hidden by the timer, do dark units stand out, do edges end cleanly?
