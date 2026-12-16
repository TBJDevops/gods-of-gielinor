# OSRS export

Turns a local Old School RuneScape cache into the files the client shows. The output is Jagex's content: read the rules in
[docs/06](../../docs/06-art-and-content-pipeline.md) first. Never commit it.

```powershell
tools/osrs-export/export.ps1
```

- `skin.ron` lists which cache id each unit, graphic, board and sprite uses. It is the only thing to edit.
- `build_icons.py` writes the inventory pictures of items and favors (`"item.<id>"` and `"favor.<id>"` in `skin.ron`) as `osrs/icons/item.<id>.png` and `osrs/icons/favor.<id>.png`, 36 x 32 with a transparent background.
- `build_fonts.py` turns the exported bitmap fonts into TrueType files for Unity.
- The exporter is Gielinor Survivors' `cache-export` with three changes. `upper-floors.patch`: boards keep every storey, so buildings have their upper walls and roofs. `worn.patch`: the source `Worn(npc, [items], {clips})`, an NPC's animations on a person wearing those items, for NPCs whose own model is a ghost (the Barrows brothers). `objects.patch`: the source `Object(id)`, one object of the map by itself, for the boards. To rebuild it: copy that repository's `Cargo.toml`, `Cargo.lock`, `content`, `crates/{content,sim,meta,music,rig}` and `tools/cache-export` to a new folder, list only those crates under `members` in `Cargo.toml`, run `patch -p1` with `upper-floors.patch`, `worn.patch` and `objects.patch`, in that order, then `cargo build --release -p cache-export`, and put the exe at the path below. Never change the Gielinor Survivors repository itself. Its own exe can't read `Worn`.

| Needs | Default |
|---|---|
| Exporter | `E:\osrs-cache\exporter-autochess\cache-export.exe` |
| Cache | `E:\osrs-cache\2752\cache` |

Texture numbers in the models match the `textures.gtex` of the same run, so always export everything together.

Check models after editing `skin.ron`: `check_clips.py` lists animations made for another skeleton (they tear a model apart), and `check_models.py client/Assets/StreamingAssets/osrs/npc <out folder>` draws every exported unit front and back. Avoid God Wars' "Spiritual" NPCs: they are ghosts without a body or head.

## Music and sounds

`build_audio.py EXPORTER CACHE OUT` (run by `export.ps1`) renders what `audio.json` lists. Needs ffmpeg and numpy, and an exporter that renders whole tracks instead of 60 seconds: built like the one above, but with `full-tracks.patch`, at `E:\osrs-cache\exporter-audio\cache-export.exe`. Find sounds by name in the OSRS Wiki's "List of sound IDs".
