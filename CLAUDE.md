# CLAUDE.md

## Project

**Gods of Gielinor**: a 3D auto-battler (auto chess genre) set in Old School RuneScape's Gielinor.
Players pick a patron god, recruit that god's units, and at the start of Stage 2 choose 1 of 2 champions,
who links a second god and brings their own follower units. 8-player online lobbies, server-authoritative.

- **Solo developer.** Keep solutions simple; scope is deliberately cut (see `docs/07-roadmap.md`).
- **Status:** M1 (combat sim), M2 (game loop, bots, balance runner) and M3 (server + Unity client with placeholder art) are done. M4 (vertical slice with the OSRS look) is in progress, together with a large expansion: five gods, a menu and profile, a hostable backend, items and a campaign. `docs/08-expansion-plan.md` says what is decided and in which order it is built.
- It is a fan game using Jagex's assets. Exported files are generated: never commit them, never need them in a test, and the game must run without them. No monetisation. The user confirmed on 2026-12-15 that their written permission covers this game; keep releases within it (`docs/06-art-and-content-pipeline.md`).
- Genre mechanics only: don't copy names, terms, art or exact numbers from other auto-battlers.
- Until 2026-12-16 it was called "Gielinor Auto Chess"; saves made then are copied over (`GameClient.MoveSaves`). Seasons get a subtitle.
- It used to be Greek-themed ("Pantheon Wars"): code namespaces stay `Pantheon.*`, and the old version is in `E:\auto-chess-god-game-greek-backup-2026-12-15`.

## Docs (read the relevant one before changing a system)

| Doc | Read it when working on |
|---|---|
| `docs/01-game-design.md` | Core loop, rounds, pool model, patron gods, champion rules, points and boards |
| `docs/02-traits.md` | Domains, Classes, Kin, breakpoints |
| `docs/03-roster.md` | Units, champions, followers, IDs, class coverage table |
| `docs/04-economy-and-relics.md` | Gold, XP, shop odds, pool sizes, stats baseline |
| `docs/05-architecture.md` | Tech stack, repo layout, sim rules, networking, testing |
| `docs/06-art-and-content-pipeline.md` | OSRS assets: rules, how units and boards get their look, the export |
| `docs/07-roadmap.md` | Milestones and their checklists |
| `docs/08-expansion-plan.md` | Decisions and contracts of the current expansion, who owns which files |
| `docs/09-hosting.md` | Running and hosting the platform and match servers |
| `docs/15-multiplayer.md` | Railway, accounts, friends, chat, ranks, many games at once, releases and the launcher |
| `docs/16-browser.md` | The browser version, phones, the website and where to host them |
| `docs/17-run-it-yourself.md` | Building everything and running the server locally in Docker (`deploy/local`) |
| `docs/18-go-online.md` | Click-by-click: GitHub, Railway, installer, website (for the user) |
| `docs/19-seasons.md` | Plan for after launch: seasons, new regions, rules and gods |
| `docs/10-ui.md` | Screens, unit and trait explanations, text and scale rules |
| `docs/11-items-and-favors.md` | Items, recipes, favors, shop lock, scouting |
| `docs/13-factions.md` | Factions: cities, races, places; which are in play |
| `docs/14-hd-graphics.md` | Better graphics: light per board, lamps and surfaces are built, the rest is a plan; licences of 117 HD |
| `docs/12-campaign.md` | The five single-player storylines, chapters, rewards |

When a design decision changes, **update the doc in the same change**. Once `/data` exists, the JSON is the source of truth for numbers; the docs describe intent and rules.

## Skills

Step-by-step guides in `.claude/skills`, for the main session and for agents: `add-unit`, `add-trait`, `add-item`, `add-board`, `add-campaign-chapter`, `osrs-lore` (checks against the OSRS Wiki), `balance-pass`, `build-and-playtest`, `backend`, `security-check`.

## Working rules

- **The user delegates design calls.** Choose a sensible default, record it in the doc, don't ask.
- **Lore is checked** on the Old School RuneScape Wiki before a name, faction or story goes into the game.
- **Looks are judged from screenshots**, not from code. The user wants boards that are laid out by hand and look good (no cut or overlapped buildings, dearer ones grander), monsters at their true size, and a small, clear UI.
- **Agents working at the same time** each own a list of files (doc 08) and use their own copy of the repository; only one may run Unity on `client/`.
- **Never stop a `GodsOfGielinor.exe` without `-autoplay`:** it is the user's own game. Never change `E:\Gielinor Survivors`.
- **Deploying, spending money and creating accounts are the user's decisions.** Prepare them, then ask.

## Stack

- **Client:** Unity 6 LTS (6000.3.8f1), C#, URP, UI Toolkit, in `/client`. Scenes are built in code from `Scenes/Boot.unity`.
- **Rules + combat:** `sim/Pantheon.Sim`, pure C# library, `netstandard2.1`, C# 9
- **Server:** `server/Pantheon.Server`, .NET 10, WebSockets; tests in `server/Pantheon.Server.Tests`
- **Launcher:** `launcher/` (installer and updater in one .exe, .NET Framework 4.8, not in the solution); releases by GitHub on a tag (`.github/workflows/release.yml`)
- **Tools:** `tools/Pantheon.Demo` (sample fight), `tools/Pantheon.BalanceRunner` (bot games → CSV), `tools/Pantheon.CampaignRunner` (bot plays the campaign, tunes it), `tools/frames` (draws the avatar borders), `tools/osrs-export` (OSRS models, boards, interface and fonts from a local cache; see its README)
- **Website:** `website/` (plain HTML); `brand/` is the logo, pictures, Discord and launch texts
- **Content:** JSON in `/data`
- **Tests:** xUnit in `sim/Pantheon.Sim.Tests`

## Simulation rules (must not be broken)

`Pantheon.Sim` must stay deterministic and engine-free:

1. No `UnityEngine` references. It must build with `dotnet build`.
2. No floating point in game logic: integers only; percentages in per-mille (`1000 = 100%`), time in ticks (20 ticks/s).
3. No `System.Random`, `DateTime.Now` or `Guid.NewGuid()`. Use the sim's seeded RNG, passed in explicitly.
4. Never let `Dictionary`/`HashSet` iteration order affect results. Iterate in unit-instance-ID order.
5. No static mutable state.
6. No package dependencies (Unity loads the DLL as-is). JSON goes through the sim's own `Data/Json.cs` reader.

The **server** is the only place results are computed. The **client** sends intents and plays back combat event logs; it never simulates combat itself.
Single-player runs the same server code in-process with bots. Do not add a separate offline code path.

## Conventions

- IDs are `snake_case` and identical across `/data`, sim code registries and `tools/osrs-export/skin.ron` (e.g. `saradomin_knight`).
- One class per ability and per trait in the sim, registered by ID; numbers come from JSON, behavior from code.
- New units must work in-game with the placeholder capsule before they have a model.
- Adding or changing a unit: update `/data`, register its ability in `AbilityRegistry`, keep the class coverage table in `docs/03-roster.md` correct, add or update tests.
- New traits: add a `TraitBehavior` class and register it in `TraitRegistry`. A trait with `values` in `traits.json` but no behavior fails validation.
- Abilities and traits only change the sim through `CombatSim` methods (`DealDamage`, `Heal`, `AddShield`, `AddStatus`, `MoveUnit`, `JumpNextTo`), so every effect shows up in the event log.

## Code map

- `sim/Pantheon.Sim/Core`: `Pcg32` RNG, `Pm` per-mille math, `Hex` (odd-r offset coordinates), `Board` (occupancy + BFS)
- `sim/Pantheon.Sim/Data`: `Json` reader, `JsonWriter`, definitions, `GameData` (load + `Validate`)
- `sim/Pantheon.Sim/Combat`: `CombatSim` (tick loop, damage pipeline), `CombatUnit`, `CombatRules` constants, `CombatEvent` log, `CombatSetup`
- `sim/Pantheon.Sim/Abilities`: one class per ability, grouped by god; `AbilityRegistry`
- `sim/Pantheon.Sim/Traits`: `TraitBehavior` hooks, domain and class traits; `TraitRegistry`
- `sim/Pantheon.Sim/GameLoop`: `Game` (lobby: shop, pools, economy, rounds, matchmaking, champions, Slayer tasks, points), `Player`/`OwnedUnit`, `Bot`, `GameRunner`
- `sim/Pantheon.Sim/Campaign`: single-player campaign (`docs/12-campaign.md`): `CampaignRun` (a `GameScript`: the rounds of a `Game`), `CampaignSession` (protocol, saves), twists, progress; data in `data/campaigns`
- `sim/Pantheon.Sim/Samples`: fixed boards used by the demo and golden tests
- `sim/Pantheon.Sim/Net`: wire protocol (`MessageTypes`, `ServerMessages`, `ClientMessage`) and `LobbySession` (one lobby, transport-agnostic, used by the server and single-player)
- `server/Pantheon.Platform`: accounts, queue, `SocialHub` (friends, chat, parties), ranks; `HostMatchAllocator` gives games to game hosts (`Pantheon.Server --host`, `HostApp`)
- `server/Pantheon.Server`: `LobbyManager` (matchmaking, tick loop, a lock per lobby), `ServerApp` (WebSocket endpoint)
- `client/Assets/Game`: `Boot/GameClient` (message handling), `Net`, `State`, `Board`, `Playback`, `State/Profile` (points, unlocked boards), `Osrs` (loads and plays exported assets; boards: `ArenaView.Boards`/`.Temple` are the layouts, `.Kit` the tools, `.Life` their surroundings with `BoardLife` (fires, water, animals, crowd), `.Stuff` their surfaces, grass and trees, `BoardLights` their light), `Effects/Juice` (our own particles and rings), `Audio` (music and sounds), `Board/CameraRig` (zoom, shake, post-processing), `Units/UnitModels` (unit and ability looks, unit sizes), `UI/Hud` + `UI/Skin`, `Editor/ProjectSetup`
- `data/`: `units/*.json` (category god / follower / hero / creep), `traits.json`, `champions.json`, `boards.json` (cosmetic boards, points), `economy.json`, `pve.json`

## Commands

```
dotnet build Pantheon.sln
dotnet test
dotnet run --project tools/Pantheon.Demo                     # readable log of the sample fight (seed 42)
dotnet run --project tools/Pantheon.Demo -- --seed 7 --json  # raw event log
dotnet run --project tools/Pantheon.Demo -- --sweep 1000     # win counts over seeds 1..1000 (add --swap to swap sides)
dotnet run -c Release --project tools/Pantheon.BalanceRunner -- --games 500   # bot games; CSVs in balance-out/
dotnet run -c Release --project tools/Pantheon.BalanceRunner -- --games 2000 --threads 10 --fights --out <dir>   # also every fight; then: python tools/Pantheon.BalanceRunner/analyse.py out.json <dir>
dotnet run -c Release --project tools/Pantheon.CampaignRunner -- --runs 200   # finish rate of every campaign chapter; --tune sets its strength
```

Data files are read at runtime, so balance changes to `/data` need no rebuild (use `--no-build`).

**Golden replays** (`sim/Pantheon.Sim.Tests/Golden/*.jsonl`): any change to rules, data or event format changes them and fails `GoldenReplayTests`.
If the change is intended, regenerate with `$env:UPDATE_GOLDEN = "1"; dotnet test; Remove-Item Env:UPDATE_GOLDEN` and review the diff.
If the change was not intended, it is a determinism bug: fix it, don't regenerate.

Server and client:

```
deploy/local/server.ps1 start                                # platform, game host and website in Docker on this PC (stop, status, logs, reset)
tools/build.ps1 game|web|zip                                 # the three Unity and packing steps below in one script
dotnet run --project server/Pantheon.Server                  # ws://localhost:5080/ws  (--port, --fill-wait-ms, --planning-ms)
dotnet build sim/Pantheon.Sim                                # also copies the DLL and /data into client/Assets (run before opening Unity)
& "C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe" -batchmode -quit -projectPath client -executeMethod Pantheon.Client.EditorTools.ProjectSetup.BuildWindows
client/Builds/Windows/GodsOfGielinor.exe -autoplay -autoplay-rounds 8 -autoplay-out <dir>   # plays itself, saves screenshots, logs [autoplay] lines; add -autoplay-boards to view every board, -autoplay-showcase to line up all units and stage a boss fight
Unity.exe ... -buildTarget WebGL -executeMethod Pantheon.Client.EditorTools.WebBuild.Build   # browser version in client/Builds/Web (doc 16); needs ffmpeg
python tools/site/build.py                                   # website + browser version in release/site
git tag v0.8.1; git push origin v0.8.1                       # release: GitHub builds and publishes game, launcher and website (docs 15 and 18)
tools/release/assets.ps1                                     # after an export: sends the OSRS files to where GitHub's builds take them from
client/Builds/Windows/GodsOfGielinor.exe -autoplay -autoplay-press tools/press/shots.txt -autoplay-out <dir>   # press pictures; then tools/press/brand.py <dir>
tools/osrs-export/export.ps1                                 # OSRS cache -> client assets (after editing skin.ron)
GodsOfGielinor.exe -autoplay -autoplay-video <dir> -autoplay-dry -autoplay-seed N -autoplay-name Krizz -autoplay-patron zamorak -autoplay-board saradomin_encampment -screen-width 1920 -screen-height 1080 -screen-fullscreen 0   # rehearses a filmed game fast: "video: game over, place P" in its log
(the same without -autoplay-dry)                             # films that game, the same moves and result, with a pointer, as a player would; then: python tools/press/gameplay.py <dir> 360 -> <dir>/gameplay.mp4
```

Client rules: the client never computes results. It sends intents and draws server snapshots and event logs. Single-player uses the same `LobbySession` in-process (`LocalConnection`).
