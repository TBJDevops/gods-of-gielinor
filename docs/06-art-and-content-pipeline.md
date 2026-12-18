# Art and Content Pipeline

Everything on screen comes from Old School RuneScape: unit models and animations, spell graphics, boards, interface sprites and fonts.
They are exported from a local game cache with **Gielinor Survivors'** exporter (`E:\Gielinor Survivors\tools\cache-export`), the same way that game gets its art.
Commands are in [`tools/osrs-export/README.md`](../tools/osrs-export/README.md).

## Rules for Jagex's assets

1. **Exported files are generated files.** They live only in `client/Assets/StreamingAssets/osrs` and `client/Assets/Game/Resources/Osrs/*.ttf`. Never commit them to a repository; only `skin.ron` (a list of IDs) is source. Pictures *of the game* in `brand/` and `website/img` are in the repository; the trailer and the website's copy of the font are not.
   **The browser version and the installer contain exported files.** They go to players, as the permission allows, and never into a repository with code.
2. **The game must run without them.** A missing model becomes a capsule, a board only its ground and walls, a missing sprite a plain box. Tests never read exported files.
3. **No monetisation:** no price, donations, ads or paid cosmetics. Points are only earned by playing.
4. **Permission:** the user confirmed on 2026-12-15 that the written permission for Jagex's assets, first given for Gielinor Survivors, covers this game too. Keep it on file, and keep releases within what it covers.

## How a unit gets its look

1. Find the NPC id and its animation ids (`cache-export npcs`, `npc-anims`, or the catalogue in `E:\osrs-cache\2752\catalog`).
2. Add `"model.unit.<unit_id>": NpcAnims(id, {"attack": …, "block": …, "death": …, "cast": …})` to `tools/osrs-export/skin.ron`. Idle and walk come from the NPC. `cast` is optional (attack is used instead).
3. Run the export. No Unity work is needed: the client reads the files at run time.
4. If its ability needs a graphic, add an `Effect(id)` and map it in `UnitModels.Fx`.

**Size shows what a unit is.** Monsters keep their OSRS stature instead of being shrunk to one hex: an imp is knee-high, a dark beast dwarfs people, and the King Black Dragon covers several hexes. `UnitModels.Sizes` lists a multiple of the OSRS size per unit; anything not listed counts as a person. HP bars, the ring under a unit and its click area follow from the model's width. On the bench, wide units shrink to their slot. Size is only a look: every unit still takes one hex in the rules.

To check sizes and effects without playing a game, run `GodsOfGielinor.exe -autoplay -autoplay-showcase -autoplay-out <dir>`: it lines up every unit and stages a boss fight.

## How a board gets its look

Since 2026-12-16 every board is **our own layout**, not a piece of the OSRS map: ground, walls, houses and water are built in code, and single OSRS objects stand in them. A board always fits the camera this way, and nothing has to be cut. `data/boards.json` has the name and price; the layout is a method in `ArenaView.Boards.cs` (the Infernal Temple has its own file).

**Space.** Units stand on x -6 to 6 and z -8.6 (bench) to 6.2 (the enemy's back row); the near edge of a platform is at z -9.2 or less. Dress z 7 to 11 and the sides from x 8.5 to 14. The round timer hides the middle of the top, the shop the bottom. The ground must be calm under the units.

**The kit** (`ArenaView.Kit.cs`):

| Tool | What it does |
|---|---|
| `Edge` | A function: how far inside the platform a place is. `Cut` (box with cut corners), `Disc`, `Wild` (rough coast); `Mathf.Max` joins shapes |
| `Ground` | Ground with a height and a colour per point. Painters: `Slabs`, `Wheel` (rings of stone), `Cobbles`, `Cells` (cracks), `Soil`, `Star`, `Circle`; `Shine(colour)` glows by itself |
| `Around` | What lies round it: lava, water of any colour, a sea of clouds, a starry void |
| `Put`, `Pair`, `Watcher` | An OSRS object, one on each side, or a breathing monster that watches |
| `Block`, `Column`, `Roof`, `House`, `Dome`, `Obelisk`, `Lantern` | Our own building blocks |
| `Lamp`, `Lamp2` | Light; 32 at most, the first ones count on low graphics |

**Life** (`ArenaView.Life.cs`, `BoardLife.cs`). Pieces in the table `Living` (braziers, lanterns, fountains, crystals…) get their effect by themselves when they are put down; add a new piece there, with the height its flame sits at. `Dress` holds the surroundings of each board: crowd, flags, animals, ruins, floating stones. Nothing of it stands on the playing field or hides a unit. Won fights make the fires flare and the crowd cheer (`BoardLife.Cheer`), and a click on a fire, pool or spectator answers (`BoardLife.Poke`). Spectators are humans on the player's skeleton with the emotes `cheer`, `clap`, `wave` and `jump` in skin.ron (they clap and wave now and then); a guest without them only flinches when clicked. `Life.Fly` uses OSRS animals, made bigger than true size so they read from the camera (crows 2.2×, gulls 1.65×, butterflies 0.9×, bats 1.25×) (`model.unit.life_*`: crows, gulls, bats, butterflies, chosen by the wing colour and beat), flying in their walk animation; without the export it draws simple birds. Each flyer wanders its own way inside its space (centre, half width, half depth): birds sweep wide and lean into turns, bats dart and jink, butterflies drift slowly and stop now and then. Keep birds in front of the far edge (z about 4.5) and bats over the two sides, or the camera loses them; at most two butterflies per flower bed, and lanterns have no moths. `-autoplay-life` shows each board for 12 s and writes where every flyer is on screen (`life_BOARD.txt`; draw the paths with a script), and logs `clash` lines for any flyer, walker or spectator inside the box of a piece of scenery (`Put` and `Block` record them). Flyers steer round those boxes by themselves; butterflies may go among anything lower than 1.2 m (flowers, ferns). Varrock Square is grey dressed stone (`House(..., dressed: true)`) round its great fountain, with Baraek at his fur stall, Benny with the Varrock Herald, Romeo, Aubury and Varrock guards (`life_*` people in skin.ron), never gnomes or strangers. People are placed by hand: after moving one, check its line is gone, or that the picture shows it is only beside the piece. On Low quality there are fewer particles. All effects share seven particle systems, so one more torch costs next to nothing.

**Surfaces** (`ArenaView.Stuff.cs`). A painter says what a place is made of: `As(Stuff.Grass, colour)`. The shader then lays a photographed pattern and its relief over the painted colour, so the colours of a board stay ours. There are grass, dirt, rock, castle blocks, sandstone, cobbles, sand, cliff, clay and slate roofs, planks, bark, plaster, snow and polished marble. `Plain(stuff, …)` is for walls whose stones come from the photo: don't paint stones there as well. `Slabs` and `Wheel` paint their own stones, with gaps that catch the light. OSRS pieces get a surface by name in `OfPiece`; units never do. `Blades` grows 3D grass where the ground is grass (short and thin where units stand; off in low graphics), `Tree` makes a tree of single leaves; both move in the wind. `Steps` is for round steps: in the ground's own squares they come out ragged.

The photos are 14 surfaces from [Poly Haven](https://polyhaven.com) (CC0), downloaded with the user's OK on 2026-12-16 and packed into `Resources/Stuff/colour.png` and `relief.png` by `tools/board-stuff/pack.py`. They are free to keep in the repository.

An object comes from `"piece.<name>": Object(<object id>)` in `skin.ron`. The sun, sky and haze of a board are its `Mood` in `BoardLights`, what floats in the air is in `Juice.Airs`.

**The boards that cost points get grander with the price:** a sand pit, a meadow with a river, a lit town square, a temple in a lake of blood, a dragon's hoard, a disc in a sea of lava, a marble temple above the clouds, and the Infernal Temple. Those of the campaign fit the place of their story.

## In the client (`client/Assets/Game/Osrs`)

| File | What it does |
|---|---|
| `OsrsFiles` | Reads the exported formats (models, textures, sprites); shared materials |
| `OsrsBody` | Plays a model by swapping one mesh per keyframe, as the original client does |
| `OsrsFx` | Spell graphics and projectiles |
| `Juice` | Our own effects: sparks, smoke, rings, trails, shields, and the air of each board (embers, snow, ash) |
| `CameraRig` | The view: wheel zoom, shake on heavy hits, closer during fights, glow and contrast |
| `ArenaView` | Shows a board. `.Boards` and `.Temple` have the layouts, `.Kit` the tools, `.Life` the surroundings |
| `BoardLife` | Everything that moves on a board: fire, candles, smoke, lava, water, mist, magic, birds, the crowd |
| `CloudMap` | The heaps of cloud that the shader draws below the Temple of Saradomin |
| `Portraits` | Photographs units for the shop and menus |
| `Resources/Osrs/Osrs.shader` | Vertex colours, texture layers, one sun with shadows |

Interface styling is in `UI/Skin.cs`.

## Music and sounds

`tools/osrs-export/audio.json` lists which tracks belong to a board and which OSRS sound is used for what; `build_audio.py` makes `.ogg` files of them in `StreamingAssets/osrs` (`music`, `sound`, `audio.txt`). Tracks are those the OSRS Wiki gives for the place; the Wilderness temple and the desert have the area's. How they are used: `docs/10-ui.md`, "Sound".

## The Greek version

The old theme, with its Tripo models, Mixamo animations, style sheet and concept-art tools, is kept whole in `E:\auto-chess-god-game-greek-backup-2026-12-15`.
`client/Assets/Art`, `docs/art`, `tools/art` and `tools/concept-art` are leftovers from it that nothing uses any more.
