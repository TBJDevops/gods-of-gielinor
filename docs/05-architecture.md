# Technical Architecture

## Stack

| Part | Choice | Why |
|---|---|---|
| Client | **Unity 6 LTS, C#, URP** | Exports to PC, mobile and consoles; mature 3D tools; the browser version is in [16-browser.md](16-browser.md); animation retargeting; asset store for a solo dev. |
| Game rules + combat | **`Pantheon.Sim`**: pure C# library, `netstandard2.1`, C# 9 | One copy of the rules, shared by server, client, bots, tests and balance tools. |
| Server | **.NET 10 console app** (ASP.NET Core Kestrel + WebSockets), headless | Lighter and cheaper than a Unity server build; same language as the sim. |
| Content data | **JSON files in `/data`**, validated by tests | Units, traits, relics, favors and champions are data, not code. |
| Tests | **xUnit** on the sim | The rules are fully testable without Unity. |
| Hosting | One Linux VPS, one small process per match, Caddy for TLS ([09-hosting.md](09-hosting.md)) | A crash hurts one match only. Auto-battlers are cheap to host. |
| Accounts / matchmaking | `Pantheon.Platform`: a small ASP.NET Core service with SQLite | No lock-in, nothing else to run. |

**Why not Rust/Bevy:** no visual editor, no console support, pre-1.0 API churn. Most of a solo developer's time on this project goes into 3D content, where Unity saves the most time.

## Repository layout

```
/CLAUDE.md
/docs/                      design docs (this folder)
/data/                      game content, source of truth
   units/*.json             one file per god / neutral / champion
   traits.json
   relics.json
   favors.json
   economy.json             gold, XP, odds, pool sizes, stage damage
/sim/
   Pantheon.Sim/            netstandard2.1 class library: rules, shop, combat
   Pantheon.Sim.Tests/      xUnit, net10.0
/server/
   Pantheon.Platform/       net10.0: accounts, profiles, matchmaking queue, starts a match server per match
   Pantheon.Server/         net10.0 WebSocket server: one match for the platform (--match), or open lobbies without one
   Pantheon.Common/         what those two must agree on: signing, match config and result, name rules, limits
   Pantheon.ClientNet/      the Unity client's network code, compiled without Unity for the tests
   Pantheon.LoadTest/       simulated players; measures what a match costs
   Pantheon.Server.Tests/   xUnit: runs the real platform and match processes and plays over real sockets
/deploy/                    systemd units, Caddyfile, Docker files, publish script
/tools/
   Pantheon.Demo/           net10.0 console: runs the sample Saradomin vs Zamorak fight (M1)
   Pantheon.BalanceRunner/  net10.0 console: mass-simulates boards, outputs CSV (M2)
   Pantheon.DataCheck/      (optional) validates /data and prints the coverage tables
/client/                    Unity 6 project (6000.3 LTS, URP)
   Assets/Plugins/Pantheon.Sim/   built DLL copied here by an MSBuild post-build step (not committed)
   Assets/StreamingAssets/data/   /data copied here by the same step (not committed)
   Assets/Game/...                rendering, UI, input, networking client
/Pantheon.sln               contains sim, tests, server, tools (not the Unity project)
```

The Unity project consumes `Pantheon.Sim.dll` and the `/data` JSON. Building `Pantheon.Sim` copies both into the client (`CopyToUnityClient` target), so run `dotnet build` once before opening Unity on a fresh clone. In the editor the client reads the repo's `/data` directly (balance edits need no rebuild); players read `StreamingAssets/data`. Unity never contains a second copy of the rules.

## The simulation (`Pantheon.Sim`)

### Hard rules

These keep the sim deterministic, so a combat can be replayed from its inputs and the balance runner can be trusted.

1. **No `UnityEngine` references.** The library must build with plain `dotnet build`.
2. **No floating point in game logic.** Use integers. Percentages are per-mille (`1000 = 100%`). Times are ticks.
3. **No `System.Random`, no `DateTime.Now`, no `Guid.NewGuid()`.** Use the sim's own seeded RNG (PCG32) passed in explicitly.
4. **No unordered iteration** that affects results: don't iterate `Dictionary`/`HashSet` where order matters. Sort by unit instance ID.
5. **No static mutable state.** All state lives in a `GameState` / `CombatState` object.

### Combat model

- Hex board: 7 columns × 10 rows (4 rows per player and 2 empty rows between them, so fights open with a charge), "odd-r" offset coordinates (odd rows shifted right); distance via cube coordinates.
  Players place units in their own coordinates (row 0 = front); team 1's half is rotated 180° (`CombatSim.ToBoard`).
  The server should randomize which player is team 0.
- Fixed tick: **20 ticks per second** (50 ms). Sudden death after 30 s (600 ticks): true damage pulses every second, growing by 50 each pulse. Hard stop at 60 s = draw.
- Unit IDs alternate between teams (team 0, team 1, team 0, …) so neither side always acts first.
- Each tick, in unit-ID order: tick statuses and shields (bleeds deal damage) → if stunned, skip → if mana full, cast (instant in M1) → if target in range, add attack speed to an attack meter and start an attack when it fills → else move one hex along a BFS path (one hex per 10 ticks). Units move one at a time in ID order, so two units can never claim the same hex. An attack lands after its wind-up; arrows and spells then fly 1.5 ticks per hex. Landings are resolved at the start of a tick, oldest first. A melee fighter who dies mid-swing doesn't hit; a missile already in the air does. The `attack` event carries `windup` and `travel` so the client can time the swing and the arrow to the hit.
- Combat constants live in `CombatRules` (`sim/Pantheon.Sim/Combat/CombatUnit.cs`).
- Output: a **combat event log**, e.g.

```json
{ "t": 132, "type": "damage", "src": 14, "dst": 22, "amount": 87, "kind": "magic", "crit": false, "ability": "saradomin_strike" }
```

Event types (M1): `spawn, trait_active, move, leap, dash, push, teleport, attack, cast, damage, heal, shield, shield_end, status_add, status_remove, trait_proc, death, combat_end`. `revive` comes with the Shadow trait.

The client never simulates. It **plays back** the event log with animations. The server is the only one that computes results.

### Abilities and traits as data + code

- Unit stats, costs, traits and ability numbers live in JSON.
- Ability *behavior* is C# code in the sim, one class per ability, registered by ID (`"saradomin_strike" → CallStormAbility`).
  Shared building blocks (`DamageInArea`, `ChainToTargets`, `ApplyStatus`, `Dash`, `Summon`) keep each ability small.
- Trait effects work the same way: one class per trait, registered by ID, numbers from JSON.

## Game loop (`Pantheon.Sim.GameLoop`)

Built in M2, inside the sim library so the server, single-player and the balance runner share it.

- `Game`: one lobby. Public action methods (`PickPatron`, `Buy`, `Sell`, `Reroll`, `BuyXp`, `PlaceOnBoard`, `MoveToBench`, `PickChampion`) validate input and return an `ActionError`; `EndPlanning()` runs the round's combats and starts the next round. These become the server's intents in M3.
- Shops take copies out of the pool when they roll and put them back on reroll, so players compete for copies. Each player has a private follower pool.
- One seeded RNG drives shops, matchmaking and combat seeds, so a game is reproducible from its seed plus the sequence of actions.
- `Bot`: plays through the same public actions. `GameRunner.RunBotGame` plays a whole bot-only game.

## Game flow on the server

```
Lobby (8 seats, empty seats filled with bots)
 → PatronPick (all players, 20 s)
 → loop rounds:
      Planning (timed)  ← client intents: BuyUnit, SellUnit, MoveUnit, Reroll, BuyXp, EquipRelic, PickFavor, PickChampion, LockShop
      Matchmaking pairs players (avoid repeats; ghost of a random player if odd count)
      Combat: server runs each pairing's sim, sends both players the event log
      Resolve: damage, gold, Renown, XP, eliminations
 → GameOver (placements)
```

- **Intents are validated** against the server's state; invalid ones are rejected with a reason code.
- After each accepted intent, and at each phase change, the server sends the player a **full state snapshot** of what they may see (their shop, gold, bench, board; everyone's HP, level, patron and board for scouting; others' patrons only once everyone has picked). Snapshots are a few KB, so M3 skips deltas; add them only if bandwidth matters.
- **Disconnect:** a bot covers the seat. It acts only when a phase ends, so a short drop costs nothing. In a match from the platform the player can come back with the same token at any time and gets the seat back (see Reconnecting).

### Lobbies (M3)

`LobbySession` (`Pantheon.Sim.Net`) is one lobby, independent of the transport: it takes messages and the current time, and calls each seat's send callback. Both the server and single-player drive it.

- Phases: `patron_pick` (20 s) → `planning` (20 s in stage 1, then 30 s) → `combat` → … → `finished`. A phase ends at its deadline, or as soon as every human still alive is ready (or has picked a patron).
- The combat phase lasts as long as the longest fight's playback (ticks × 50 ms) plus 2 s, so clients can watch it.
- Empty seats get bots when the lobby starts. If no humans remain, the lobby runs to the end at once (after `ReconnectGraceMs`, where they could come back).
- `ReserveSeat` keeps a seat for a human who hasn't connected yet; `Reconnect` gives a seat to its human, the first time or again.
- The server has two modes. **Match mode** (`--match`, `MatchApp`/`MatchHost`) is one match for the platform: the config comes on standard input, the match starts when everyone has joined or after 30 s, and the process reports the result and exits.
- **Without a platform** (`ServerApp`/`LobbyManager`): public lobbies start when 8 humans have joined, or 15 s after the first one (bots fill the rest); `solo` asks for a private lobby with 7 bots. A 100 ms timer ticks every lobby; each lobby has its own lock, and each socket has one writer task, so sends never overlap.
- Both modes share `GameSocket`: it reads and checks messages, answers pings, and sends from a bounded queue. Its limits are in `SocketLimits` and listed in [09-hosting.md](09-hosting.md).

### Transport and protocol

- WebSocket at `/ws`, one JSON object per message; `GET /healthz` is a health check. Switch to MessagePack later if bandwidth matters.
- The client's first message is `{"type":"join","name":"...","solo":false}`. In a match from the platform it needs `"token"`, and the name is ignored.
- Client → server: `pick_patron {god}`, `pick_champion {id}`, `buy {slot}`, `sell {unit}`, `reroll`, `buy_xp`, `place {unit,col,row}` (own coordinates, row 0 = front; swaps if occupied), `bench {unit}`, `ready`, `set_arena {id}`, `set_look {icon,frame,backdrop,title}`, `ping` (answered with `pong`; only the connection code sends and sees them).
- Server → client: `welcome {seat,lobby,seats}`, `phase {phase,ms_left,round,stage,pve,gods,boss}` (planning of a boss round also has `boss_hp_pm`, `boss_damage_pm` and `foes` [[unit,star,col,row]]), `state {round,you,players}`, `combat {round,your_team,opponent,pve,ghost,ticks,events}`, `round_result {round,fights,eliminated}`, `game_over {placements}`, `ack {seq,ok,error}`, `error {message}`.
- **When a round begins:** `Game.Fight()` plays the fights, `Game.NextRound()` gives income, experience, shop and offers. `LobbySession` calls the second only when the fights have been shown, so every `state` during a fight still belongs to the round being fought. `Game.EndPlanning()` does both at once, for games nobody watches.
- Every client message may carry a `seq`; the server acks with the same `seq`. Error codes are the snake_case `ActionError` names (`not_enough_gold`, `board_full`, …), plus `not_allowed` and `unknown_look` (`ProtocolErrors`).
- **Looks:** `welcome.seats[]` and `state.players[]` carry `look {icon,frame,backdrop,title}` (IDs from `data/cosmetics.json`). Bots get one from their seat and the lobby's id, never from the game's RNG or seed: everyone sees it, and it would give away part of the seed. With a platform, the look, name and board come from the account: `set_look` and `set_arena` are refused with `not_allowed`.
- **Reconnecting:** joining again with the same token gives the same seat, also from a bot or from an older connection (which is closed). The server sends `welcome`, `phase` (with the time that is left), `state`, and in a fight `combat`, or `game_over` after the end. `WebSocketConnection` does this by itself for 90 s after losing the connection.
- **Close codes** (`CloseCodes`) tell the client whether trying again makes sense: 1000 finished, 1001 going away, 4001 bad join or token, 4002 joined elsewhere, 4003 too slow, 4004 too many messages, 4005 silent, 4006 full, 4007 joined too often (wait a little). It doesn't after 1000, 4001, 4002 and 4004.
- Client messages may be nested at most 8 deep and 8 KB long. New intents (items, augments) only need a name in `MessageTypes` and a case in `LobbySession.Receive`; new fields in `state` reach reconnecting players without extra work, because a reconnect sends the whole state.
- Message names and builders live in `Pantheon.Sim.Net` (`MessageTypes`, `ServerMessages`, `ClientMessage`) inside the sim library, so client and server can't drift. `JsonWriter` is the sim's dependency-free writer.
- `combat.events` is the sim's event log as-is (the same lines as the golden replays). `your_team` says which side the player was; the client turns the view 180° for team 1.

### Single-player

Single-player runs the **same `LobbySession` in-process** with 7 bots (`LocalConnection` in the client). There is no separate offline code path.

## Bots

Bot logic lives in the sim (`Pantheon.Sim.Bots`), so the server, the balance runner and single-player all use it.
MVP bot: picks a patron, chooses a target composition from the champion it gets, buys toward it, levels on a fixed curve, positions tanks in front and carries behind.

## Balance runner

`tools/Pantheon.BalanceRunner` runs thousands of bot-vs-bot games or fixed board-vs-board fights headlessly and outputs CSV: win rate by trait, by unit, by champion, by relic. Run it after every balance change.
With `--fights` it also writes both boards of every fight, and `tools/Pantheon.BalanceRunner/analyse.py` (needs numpy) works out what each unit, trait step, item and favor adds to the chance to win. Judge units and traits by that, not by final boards: dear units are only there because their owner survived.

## Unity client structure

```
Assets/Game/
   Boot/          Boot (on the only GameObject in Scenes/Boot.unity), GameClient (loads data, builds the scene, handles messages), AutoPilot
   Net/           IConnection: LocalConnection (in-process lobby) and WebSocketConnection; PlatformClient (accounts, profile, queue).
                  Only Connections.cs may use UnityEngine: the rest is also compiled and tested in server/Pantheon.ClientNet
   State/         client mirror of the player's state, replaced by each snapshot
   Board/         hex layout (matches the sim's odd-r coordinates), tiles, bench, drag & drop
   Playback/      turns combat event logs into movement, hits, floating numbers and deaths at 20 ticks/s
   Units/         UnitView, UnitCatalog (Resources/UnitCatalog.asset), placeholder looks
   UI/            Hud: top bar, shop, traits, scoreboard and overlays, built in code with UI Toolkit
   Editor/        ProjectSetup: creates URP assets, materials, Boot scene and player settings; Windows build
   Audio/         (later)
```

- Everything is built in code from the Boot scene, so there are almost no hand-made assets to keep in sync. `Pantheon > Set Up Project` (or `-executeMethod Pantheon.Client.EditorTools.ProjectSetup.Run`) recreates the ones there are.
- Drag a unit onto a hex to place it, onto the bench to bench it, or onto the shop to sell it. The client sends the intent and waits for the server's snapshot to move units.
- **Autopilot smoke test:** a player started with `-autoplay` plays a solo game by itself through the normal intents, saves screenshots (`-autoplay-out DIR`), logs `[autoplay]` lines and quits after `-autoplay-rounds N` rounds (default 10). With `-autoplay-server URL` it plays online instead.

- `UnitModels` builds a unit from its exported OSRS model (`model.unit.<id>`), or a placeholder capsule when there is none, so new units can be tested before they have a model. It also maps abilities to spell graphics.
- **Boards:** the client sends `set_arena {id}` after `welcome`; `state` lists every player's `arena`, and `combat` says which one the fight is on (the home player's: team 0). Bots' boards come from the lobby's id, never the game's RNG or seed. `you.points` in `state` and `points` in `game_over` are the points earned this game; `State/Profile` banks them.

## Testing strategy

- **Sim unit tests:** shop odds, pool depletion, star-ups, trait counting, each trait breakpoint, each ability.
- **Golden replays:** fixed seed + fixed boards → the event log must match a stored file byte-for-byte. Catches accidental non-determinism.
- **Data tests:** every unit ID in `/data` has an ability class registered; every relic recipe is unique; class coverage table (see [03-roster.md](03-roster.md)) meets minimums.
- **Server tests:** tokens, unlocks, crediting, the queue and the allocator's failures on their own; and end to end, with the real platform starting real match processes in which simulated players play a whole quick game, lose the connection and come back.
