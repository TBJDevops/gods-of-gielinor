# HD graphics: research and plan (2026-12-16)

Goal: make the game look much better, the way the RuneLite plugin **117 HD** does for Old School RuneScape, with what Unity offers.
**Stage 1 (light) and the surfaces of stage 2 are built** (2026-12-16); the rest is still a plan, and sections 1 to 3 describe the game before stage 1.

What was built, where it differs from the plan below:

- `Osrs/BoardLights.cs` holds each board's mood (sun, sky and ground light, a colour for the map, how dark it gets far from the board) and up to 32 lamps: placed by hand with each board. `Osrs.shader` adds them per pixel, so there are no Unity lights and no Forward+.
- Lava and magic are brighter than white, so bloom picks them up; less so under the units. Units get a little extra light and a bright edge.
- Soft shadows, SSAO on the ambient light only, neutral tone mapping.
- HD is the only look: the Classic choice was removed on 2026-12-16 at the user's wish. Low graphics uses 8 lamps and no grass. Portraits are taken in one plain white light.
- `-autoplay-light` takes a picture of every board and logs the time per frame; `-autoplay-only id,id` limits it to some boards. On the development PC HD costs at most 0.4 ms a frame (Fight Cave). Not tried on a weak PC.
- **Lava, water, clouds and the void** are drawn by `Osrs.shader`: lava cracks and flows, water has depth, ripples, foam and reflections, clouds are a layer of air with depth and shade (18 steps per pixel, about 0.1 ms on the development PC).
- **Surfaces, 3D grass and leafy trees** (stage 2 below, in a simpler form) are built: see "Surfaces" in doc 06. About 1 ms a frame for a whole board on the development PC.
- The menu and the edge of open-air boards have a clear sky (`Sky.shader`). HDRP, Unity's pipeline with built-in volume clouds, was considered and left: every shader here would have to be rewritten, and it asks for a stronger graphics card.
- Boards are our own layouts since 2026-12-16 (doc 06); what follows about `.garena` files describes the maps used before.

**In short**

- The biggest gap is **light**, not models. Every board has the same sun and the same grey ambient light, and no torch, lava or spell lights anything.
- The data for better light is **already in our exported files, and the client throws it away**: 117 HD's lights for each board, baked ground shading, and flags for textures that glow.
- **Build first:** one lighting pass over `Osrs.shader`, with a light setup per board, torches and lava that light their surroundings, softer shadows and tone mapping. It needs no new art and no new export.
- Textured ground and walls come second. They are the other half of the 117 HD look, but need texture files with clean licences.

How sure each statement is: **[V]** = checked in code, files, screenshots or documentation. **[A]** = expected, not tried. All costs are [A]: nothing was run or profiled.

## 1. The look today

### How a picture is made [V]

| Part | Today | Where |
|---|---|---|
| Surface | Vertex colour, or vertex colour × an OSRS texture. No normal maps, no shine | `Resources/Osrs/Osrs.shader:33-43` |
| Light | One sun at a fixed angle, intensity 1.2, plus a hard-coded grey-blue ambient that only depends on up or down | `Boot/GameClient.cs:125-132`, `Osrs.shader:87-91` |
| Other lights | None. The shader has no loop for them | `Osrs.shader:63-64`, `87` |
| Ground | Noise patches and a pixel grain, the same on grass, sand, stone and snow | `Osrs.shader:79-86` |
| Mood of a board | The whole picture is mixed towards one flat colour, up to 50% | `Osrs/ArenaView.cs:23-32`, `Osrs.shader:92-94` |
| Edge of a board | Fades to black, or the map just ends | `ArenaView.cs:76-78`, `Osrs.shader:95-100` |
| Shadows | 4096 map, one cascade, 60 units | `Editor/ProjectSetup.cs:80-81`, `Settings/PantheonURP.asset:58` |
| Contact shadows (SSAO) | On, but laid over the finished picture, so it also darkens sunlit and glowing parts | `ProjectSetup.cs:86-107` |
| Finish | Bloom, contrast, saturation, vignette. **No tone mapping** | `Board/CameraRig.cs:36-49` |
| Edges | 4× MSAA, HDR on, plain Forward path | `ProjectSetup.cs:78-79`, `Settings/PantheonRenderer.asset:77` |
| Animation | One mesh per keyframe, swapped without blending | `Osrs/OsrsBody.cs:80-91` |
| Effects | Unlit particles, rings and trails that glow but light nothing | `Effects/Juice.cs`, `Osrs/OsrsFx.cs` |

**A small bug to fix:** the sun asks for soft shadows (`GameClient.cs:130`), but the URP asset has them switched off (`m_SoftShadowsSupported: 0`, `PantheonURP.asset:66`), so shadows stay hard. `ProjectSetup.Quality` never sets it.

### Main weaknesses, from screenshots [V]

Looked at: `E:\osrs-cache\scratch\autochess\ui\v4`, `ui\b2`, `ui\d1`.

1. **Everything is evenly lit.** The Fight Cave's lava is a flat orange patch and the rock beside it is no brighter. Torches and fires light nothing.
2. **The ground is one large smooth field.** It fills most of the screen, and grass, sand and stone all have the same blurry surface.
3. **Boards look alike in mood.** They differ in colour, not in light. The flat tint also lowers contrast on the snow and cave boards.
4. **Units don't stand out from the ground.** They get the same light as the floor, and dark units sink into dark boards (Chaos Temple).
5. **Boards end abruptly.** The Ruins of Senntisten have ragged black gaps at the right.
6. **Spells don't touch the world.** A fire blast casts no light on the units beside it.

### What data reaches the client [V]

| Data | State |
|---|---|
| Vertex colours | Yes, on everything |
| Normals | Yes, per corner. Smooth where OSRS shades smoothly, flat elsewhere (`export.rs`, `corner_normals`). About 95% of unit faces are smooth, so smoothing them is not a missing step |
| UVs and texture numbers | Yes, but rarely used: 96–100% of the board scenery and practically all unit faces have **no texture** |
| Textures | 31 layers of 128 × 128 |
| Texture flags | In `textures.gtex` (bit 1 = water, bit 2 = glows). **Skipped** at `OsrsFiles.cs:108` |
| Ground shading (baked AO) | In every `.garena`. **Skipped** at `ArenaView.cs:151` |
| 117 HD's lights on boards | In every `.garena`, after the parts we read. **Never read**; `ArenaView.Build` stops at line 228 |
| 117 HD's lights on units and spells | In `manifest.ron`, under `lights`: 30 spell graphics and 15 units. **Never read** |
| Distance to the shore, for water | In the `.garena` of three boards. **Never read** |
| What a surface is made of | **Not exported.** The exporter knows the floor and object numbers, but doesn't write them |

`export.ps1` needs no `--hd` option: the exporter finds `E:\osrs-cache\rlhd-ref` beside the cache by itself (`main.rs:363-383`).

Lights found in the current files:

| Board | Lights | Colour |
|---|---|---|
| Lumbridge Castle | 81 | orange, flickering; many are outside the view |
| Chamber of the Stone | 61 | orange, flickering |
| Chaos Temple | 43 | yellow, flickering (the lava) |
| Fight Cave | 42 | deep orange, steady |
| Ruins of Senntisten | 34 | purple and blue |
| Varrock Square | 20 | orange, flickering |
| King Black Dragon Lair | 16 | orange, flickering |
| Crandor Dungeon | 15 | pale orange |
| Duel Arena | 10 | orange |
| Ancient Prison | 1 | white |
| Saradomin's Encampment, Ancient Pyramid | 0 | place a few by hand |

Water matters little here: only Lumbridge clearly shows it in the screenshots. Lava shows on four boards.

### A ready example

Gielinor Survivors already has an HD look built from **the same exported files**: `crates/game/src/osrs_textured.wesl` there uses the glow flags, the baked ground shading, the ground variation and the shore map, and draws water with foam and reflections. It is written for another engine, but the ideas and formulas carry over to HLSL. That repository stays read-only.

## 2. What 117 HD does, and what matters here

Read from the local checkout (version 1.6.0, 2026-10-29) [V]. The project is active; its public history had commits on 2026-12-07 [V].

| 117 HD feature | Value for our fixed, high camera |
|---|---|
| **Light per area** (228 environments: sun, ambient, fog) | **High.** Gives each board its own mood |
| **Point lights** on objects, NPCs, projectiles and spells (2,909 entries) | **High.** The clearest "HD" moment in a fight |
| **Ground and model textures**, multiplied with the original colour, with normal maps | **High.** The ground fills our screen |
| Shadow filtering | High, cheap |
| Distance and ground fog | Medium. Hides ragged map edges |
| Shine (specular) | Medium. Good on ice, metal and wet stone |
| Blending between floor types | Medium. Our ground colours are already blended; hard path edges are not |
| Water | Low: one board |
| Parallax mapping | Low: too fine to see from this height |
| Sky, stars, day and night | None: the sky is never in view |
| Wind on grass | Low, pleasant extra |

Its shading model is simple: `texture × vertex colour × (ambient + sun × shadow + sky light + point lights + shine)`, then fog. That fits in our own shader. We don't need Unity's Lit shader.

## 3. Improvements, ranked by gain for the effort

Effort: **small** = a few places in one or two files. **Medium** = several files, no new formats. **Large** = new export data, new art, or a lot of tuning.

### 1. A light setup per board

- **Player sees:** a hot, low orange Fight Cave; a cold blue Encampment; warm sun in Lumbridge. Units stand out.
- **How:** replace `Mood` in `ArenaView.cs` with a `BoardLight` table: sun colour, strength and angle; ambient from above and below; fog colour. `ArenaView.Show` sets them as global shader values and turns the sun. `Osrs.shader` uses them instead of the constants on line 90. 117 HD's `environments.json` gives good starting values: there are entries for TzHaar, God Wars Dungeon, the Wilderness, the desert and the King Black Dragon.
- **Files:** `ArenaView.cs`, `GameClient.cs`, `Osrs.shader`, `BoardShots.cs` (it copies the sun).
- **Effort:** medium, mostly tuning 12 boards from screenshots. **Cost:** none. **Risk:** low. `Portraits` uses the same shader and sun: give it a fixed light, or shop pictures will change with the board.

### 2. Torches, lava and fires that light the scene

- **Player sees:** pools of flickering light on the ground, walls and units.
- **How:** read the rest of the `.garena` after the animated scenery (layout at the top of `map.rs`). Make a Unity point light per entry inside the view, placed with the existing `Place()`, radius × `Site.Scale`. A small `Flicker` component handles the flicker and pulse. Add a light loop to the shader, and set the renderer to **Forward+**.
- **Why Forward+ is needed:** a board is one merged mesh (`ArenaView.cs:290-304`). Plain Forward allows only a few lights per mesh (our asset says 4). Forward+ has no limit per object and allows 256 per camera.
- **Shader detail:** use URP's `LIGHT_LOOP_BEGIN` macros with `#pragma multi_compile _ _CLUSTER_LIGHT_LOOP`. The older name `_FORWARD_PLUS` is deprecated since 6.1.
- **Files:** `ArenaView.cs`, new `Osrs/BoardLights.cs`, `Osrs.shader`, `ProjectSetup.cs`.
- **Effort:** medium. **Cost:** low to moderate; point lights cast no shadows. **Risk:** 117 HD's strengths don't match Unity's units or falloff, so they need one common factor and tuning.

### 3. Tone mapping and a better finish

- **Player sees:** bright magic and lava keep their colour instead of turning into flat white or orange; richer contrast.
- **How:** add URP's `Tonemapping` in `CameraRig.Awake`. Start with **Neutral**; ACES shifts hues, and OSRS colours should stay recognisable. Then retune bloom, contrast and saturation.
- **Files:** `CameraRig.cs`.
- **Effort:** small. **Cost:** almost none. **Risk:** it also changes damage numbers and health bars drawn in the world. Check that they stay readable.

### 4. Lava and magic that glow

- **Player sees:** lava looks hot and blooms, also in shadow.
- **How:** keep the flag byte now skipped at `OsrsFiles.cs:108` and store it in `_OsrsScroll.z`. The shader lights those layers itself, above 1, so bloom picks them up. The lava in Chaos Temple and Crandor has no texture: `ArenaView.Molten` already finds it by colour and can mark it.
- **Files:** `OsrsFiles.cs`, `ArenaView.cs`, `Osrs.shader`.
- **Effort:** small. **Cost:** none. **Risk:** low.

### 5. Soft shadows and contact shadows that behave

- **Player sees:** softer shadow edges, and units that sit firmly on the ground.
- **How:** switch soft shadows on in `ProjectSetup.Quality` through `SerializedObject`, as the SSAO settings already are: the property can't be set from our code (`internal set`). Turn off SSAO's "After Opaque" and let the shader apply it to ambient light only (`_SCREEN_SPACE_OCCLUSION`).
- **Files:** `ProjectSetup.cs`, `Osrs.shader`.
- **Effort:** small. **Cost:** low. SSAO before drawing needs a depth pass first, and boards have many triangles. **Risk:** low.

### 6. Spells that light the board

- **Player sees:** a fire blast throws orange light over the units it passes. Likely the most noticeable change during a fight.
- **How:** a small pool of point lights in a new `Effects/FxLights.cs`. `OsrsFx` borrows one for a spell's flight and impact, with quick fade-out. Colour and radius come from `manifest.ron`, or simply from the glow colour `OsrsFx.Fly` already receives. Cap it at about 12 at once.
- **Files:** `OsrsFx.cs`, `Juice.cs`, `CombatPlayback.cs`.
- **Effort:** small once item 2 is done. **Cost:** low. **Risk:** too much flashing; keep it short and weaker than the spell itself.

### 7. Ground fog and soft map edges

- **Player sees:** a light mist in caves and the Wilderness; boards fade out instead of ending.
- **How:** a few lines at the end of `Osrs.shader`: fog by height and by distance from the board, in the board's fog colour. Keep the playing area clear. The existing `_Room` fade then goes to the fog colour instead of black.
- **Files:** `Osrs.shader`, `ArenaView.cs`.
- **Effort:** small. **Cost:** none. **Risk:** hazy units if it reaches the board. Portraits must be excluded.

### 8. Baked ground shading

- **Player sees:** darker ground at the foot of walls, trees and rocks.
- **How:** keep the bytes skipped at `ArenaView.cs:151`, pass them in a second UV channel through `Merge.Add`, and darken ambient light only.
- **Files:** `ArenaView.cs`, `Osrs.shader`.
- **Effort:** small. **Cost:** none.
- **Risk, two traps [A]:** the shading was made with objects we leave out, so force full light inside `Floor`. It was also made looking straight down, so ground under a roof or cave ceiling may be far too dark; use it at reduced strength there.

### 9. Textured ground and walls

- **Player sees:** real grass, sand, stone and snow with fine relief. With light, this is what people recognise as "117 HD".
- **How, the simple way first:** one or two materials per board, chosen by hand in the `BoardLight` table (for example Varrock: cobble, grass, stone wall). The shader projects them from above on ground and from the side on walls, by world position, so no UVs are needed. It multiplies them with the vertex colour, as 117 HD does, and picks between grass and dirt by the colour's hue. Textures and normal maps go in a second texture array.
- **How, the full way later:** the exporter writes floor and object numbers, and 117 HD's `tile_overrides.json` (1,146 entries) and `model_overrides.json` (5,451) turn them into materials. This needs a third patch like `upper-floors.patch`, a new file version and a full export.
- **Files:** `Osrs.shader`, `OsrsFiles.cs`, `ArenaView.cs`; for the full way also `tools/osrs-export`.
- **Effort:** medium for the simple way, large for the full way. **Cost:** moderate; the ground covers most pixels. **Risk:** photographic textures can clash with the OSRS style and make units harder to read. Keep the strength low under the hexes.

### 10. Units that stand out

- **Player sees:** a faint light edge around units, and a little shine on ice, crystal and metal.
- **How:** a rim term in the shader for units only, set per renderer in `OsrsBody`. Use `SetShaderUserValue` (new in 6.3) or a second shared material, so batching keeps working.
- **Files:** `OsrsBody.cs`, `Osrs.shader`, a short list in `UnitModels.cs`.
- **Effort:** small. **Cost:** none. **Risk:** too strong looks like plastic.

### 11. Smoother animation

- **Player sees:** fluid walking and attacks instead of stepping from frame to frame.
- **How:** give each frame mesh the next frame's positions in a spare UV channel, and blend in the vertex shader. All frames of a model have the same corners, so this fits the format.
- **Files:** `OsrsFiles.cs` (`Frame`), `OsrsBody.cs`, `Osrs.shader` (all three passes).
- **Effort:** medium. **Cost:** 12 more bytes per corner and frame. **Risk:** some players like the original stepping, and a few clips may jump; give it its own switch.

### 12. Better water

- **Player sees:** ripples, foam at the bank and a clear edge in Lumbridge.
- **How:** port the water part of Gielinor Survivors' shader, with the shore map already in the file. Skip true reflections.
- **Files:** `ArenaView.cs`, `Osrs.shader` or a new `Water.shader`.
- **Effort:** medium. **Cost:** low. **Risk:** low. Little gain until there are more water boards.

## 4. Unity 6.3 features: use or skip

Boards and units are loaded at run time and scenes are built in code, so nothing can be baked in the editor.

| Feature | Works here? | Verdict |
|---|---|---|
| Forward+ | Yes | **Use** (item 2) |
| Soft shadows | Yes | **Use** |
| SSAO | Yes, with our own `DepthOnly` pass | **Use**, on ambient only. Sourcing it from normals would need a `DepthNormals` pass |
| HDR, tone mapping, bloom | Yes | **Use** |
| Height fog | URP has no such effect | **Use our shader** |
| Volumetric fog, screen-space reflections | Not in URP 17.3 (no such effect or feature in the package) | Skip |
| Shadow cascades | Yes | Skip. The camera's distance hardly changes; one 4096 map covers the board |
| Probe volumes (APV), light probes | Need data baked beforehand | Skip |
| Surface Cache GI | The code is in the package, but behind a compile switch | Skip: unfinished |
| Reflection probes | A real-time probe can be made in code | Skip for now: almost nothing is shiny |
| Planar reflection for water | Yes, with a second camera, as `Portraits` already does | Skip: one board |
| Decals | Yes, but our shader would need extra code | Skip: flat quads in `Juice` do the job |
| MSAA | Yes | **Keep** 4×. It suits low-poly edges |
| TAA, STP | Need motion vectors, and can't be combined with MSAA. Our mesh-swapped animations give none | Skip: units would smear |
| GPU Resident Drawer | Needs shader changes, and excludes objects with a `MaterialPropertyBlock`. It helps with many copies of one mesh; our board is one mesh | Skip |

**A trap for all new switches:** our materials are made in code. Unity removes `shader_feature` variants that no saved material uses, so they would work in the editor and be missing in the build. Use `multi_compile`, or a plain number.

## 5. Licences

I am not a lawyer; this is what the files say.

**117 HD's code and data** (shaders, `lights.json`, `environments.json` and so on): **BSD 2-Clause** [V]. They may be copied, ported, changed and shipped. Condition: the copyright notice, the conditions and the disclaimer must be in the source, and in the documentation or other materials shipped with a build.

> **To do now, whatever else is decided:** the exported boards and `manifest.ron` already contain 117 HD's light data, and those go into every build. I found no notice for it in the repository [V]. Add a `THIRD-PARTY-NOTICES.txt` with the BSD text ("Copyright (c) 2021, 117") and ship it beside `GodsOfGielinor.exe`. If shader code is ported, also copy the names at the top of that file; some name Adam (RuneLite) or Hooder.

**117 HD's textures are not all covered by that licence.** `textures/000_licenses.txt` lists them one by one [V]:

| Group | Examples | Use it? |
|---|---|---|
| CC0 (ambientCG, 3dtextures, TextureCan and others) | bark, gravel, wall stone, rock 3–5, snow 1–4, carpet, concrete | **Yes.** No attribution needed; naming them is polite |
| BSD, by j-meds and the project | rock 1–2, wood grain | Yes, with the BSD notice |
| Pexels, Unsplash | wood grain 2, sand | Probably. Read those sites' terms first |
| Based on Jagex's work, "explicitly excluded" from the BSD licence | HD brick, marble 4, roof tiles, iron bars, stone pattern, sand brick, autumn and winter leaves | **No**, unless the written permission clearly covers other people's derivatives |
| Only for 117 HD and its forks, or by personal permission | wood plank 1, infernal cape | **No** |
| Unclear | "stone" from a background blog; textures with no entry of their own, such as grass, dirt, lava, water normal maps | **No** |

**Recommendation:** don't copy textures from 117 HD at all. Take the few we need, roughly 8 to 10, straight from **ambientCG**, whose whole library is CC0 [V]. Then no question is left open, and grass and dirt, which have no clear entry in 117 HD, are covered too. Downloading them is the user's step.

CC0 and BSD files may be committed to the repository, unlike Jagex's. Keep them in their own folder with a source list.

## 6. Build order

### Stage 1: Light (items 1–5), the biggest gain for the least work

One shader, one board file, no new art, no new export. Do it in this order, with a round of board screenshots after each step:

1. Add an average frame time per board to the `[autoplay]` log, so costs are measured from here on.
2. Soft shadows, Forward+, SSAO on ambient only (`ProjectSetup.cs`, shader).
3. Read the glow flags and the board lights; add the light loop.
4. The `BoardLight` table, replacing `Mood`. Tune Duel Arena, Fight Cave, Encampment and Chaos Temple first, then the rest.
5. Tone mapping, then retune bloom.
6. The HD switch (section 7), and the notices file.

Done when: the Fight Cave's rock glows near lava, each board has its own mood, units are easier to see than before, and shop portraits look unchanged.

### Stage 2: Fights and atmosphere (items 6, 7, 8, 10)

Spell lights, fog and soft edges, ground shading, rim light. Small steps that build on stage 1.

### Stage 3: Surfaces (item 9, the simple way)

Pick CC0 textures, add the second texture array and the projection. Start with one board, Varrock, and judge the style before doing the others.

### Stage 4: Extras, only if still wanted (items 11, 12, and 9 the full way)

Smooth animation, water, exported material numbers.

After stage 2, look again before going on: it may already be enough.

## 7. Settings

Keep quality and style apart: one is about the computer, the other about taste.

- **Style:** was planned as HD / Classic; Classic was dropped later.
- **Graphics: Low / Medium / High**, as now.

| | Low | Medium | High |
|---|---|---|---|
| Shadows | none | hard, 2048 | soft, 4096 |
| Board lights | the 8 nearest the board | all in view | all in view |
| Spell lights | none | 6 | 12 |
| SSAO | off | off | on |
| Bloom | off | on | on |
| Surface textures (stage 3) | colour only | with normal maps | with normal maps |
| Edges | none | MSAA 2× | MSAA 4× |
| Render scale | 75% | 100% | 100% |

**How:** add `Hd` to `State/Settings.cs`, saved as `"hd"`; a missing value means on. `Apply()` sets one global shader keyword with `multi_compile _ _OSRS_HD`, so Classic costs nothing extra, and tells `CameraRig` and `BoardLights`. One row in `UI/SettingsScreen.cs`.

Soft shadows can't be switched on the URP asset at run time. Leave them on there, and set the sun's `light.shadows` to Hard or Soft. Keep Forward+ on for both styles. `AutoPilot` should get an option to choose the style, for comparison shots.

## 8. What is not certain

- **Frame rate.** Not measured. The development PC has an RTX 5070 Ti, so it says nothing about a laptop. Test stage 1 on a weaker machine.
- **Triangles.** Boards hold up to about 800,000 scenery triangles in the file before the view is cut (Lumbridge, Fight Cave). They are drawn again for shadows and depth. If that is slow, cut the merged mesh into squares and join equal corners.
- **How strong 117 HD's lights look in Unity.** Only tuning will tell.
- **Style.** Whether photo-based textures suit this game is a matter of taste. That is why stage 3 starts with one board.
- **Other work in progress.** Sound is being added to `Settings.cs`, `SettingsScreen.cs` and playback. Start stage 1 after that is merged.

## Sources

- Code and data in this repository, `E:\osrs-cache\rlhd-ref`, and `E:\Gielinor Survivors` (read only)
- URP 17.3.0 source in `client/Library/PackageCache`
- [117 HD on GitHub](https://github.com/117HD/RLHD) and its [texture licences](https://raw.githubusercontent.com/117HD/RLHD/master/src/main/resources/rs117/hd/scene/textures/000_licenses.txt)
- [ambientCG licence](https://docs.ambientcg.com/license/)
- Unity 6.3 manual: [what's new](https://docs.unity.com/en-us/engine/6000.3/manual/whats-new/unity63), [anti-aliasing](https://docs.unity.com/en-us/engine/6000.3/manual/render-pipelines/universal-render-pipeline/anti-aliasing), [probe volumes](https://docs.unity.com/en-us/engine/6000.3/manual/lighting-overview/lighting/probevolumes/concept), [GPU Resident Drawer](https://docs.unity.com/en-us/engine/6000.3/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/make-object-compatible-gpu-rendering)
- Unity manual, current version, not 6.3: [Forward+ limits](https://docs.unity.com/en-us/engine/current/manual/render-pipelines/universal-render-pipeline/introduction/urp-concepts/rendering-paths/forward-plus-rendering-path-limitations)
