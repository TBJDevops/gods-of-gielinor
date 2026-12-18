# Gods of Gielinor — Game Design Overview

> Auto-battler (auto chess genre) set in Old School RuneScape's Gielinor.
> It started as a Greek-mythology game ("Pantheon Wars"); the rules are the same, the theme changed on 2026-12-15. Numbers in these docs are first-pass and expected to change through balancing.

## 1. Pitch

Choose a patron god, recruit their followers, and take a champion whose loyalties let you blend two gods' powers.
Eight players draft, position and battle on a hex board until one remains. Each side places units on its own 4 rows; two empty rows lie between them, so every fight opens with both sides walking in.

## 2. Locked decisions

| Area | Decision |
|---|---|
| Pool model | **Patron pool (Option B).** Your shop draws from your patron god, your champion's linked god, your champion's followers, a small neutral pool, and the four factions in this game. |
| Champions | Offered **1 of 2** at the start of Stage 2. Each links two gods and brings **its own follower units**. |
| Followers | Unlock over **3 ascension tiers** (Novice → Veteran → Master), **2 per tier (6 per champion)**. |
| Platform | **Windows and browsers**, phones and tablets too ([16-browser.md](16-browser.md)). Store releases are on hold, see doc 07. |
| Engine | **Unity 6 (C#)** client, **.NET 10** headless server, shared pure-C# simulation library. See [05-architecture.md](05-architecture.md). |
| Multiplayer | **Full online multiplayer**, 8-player lobbies, server-authoritative, bot backfill. |
| Visuals | **Old School RuneScape's own models, animations, maps and interface**, exported from a local cache. See [06-art-and-content-pipeline.md](06-art-and-content-pipeline.md). |
| Assets and money | Fan game with Jagex's assets: **no monetisation**, and nothing is distributed beyond what written permission covers (see doc 06). |
| Team | **Solo developer.** Scope is cut to match; art throughput is the main constraint. |

## 3. Core loop

```
Lobby (8 players) → Pick Patron God
  └─ Stage 1: PvE creeps, buy patron + neutral units, learn the board
  └─ Stage 2 start: Champion Offering (pick 1 of 2) → hero joins board, linked god + Novice-tier followers enter your shop
  └─ Stages 2–6: Planning phase (shop / level / position / relics) → Combat phase (auto-resolved)
        • every combat earns Renown → champion ascends → new followers unlock
        • Divine Favor picks at 2-1, 3-2, 4-2
        • PvE monster rounds drop relic components
  └─ Lose all HP → eliminated. Last player standing wins; placement 1–8 decides rank.
```

### Round structure

| Stage | Rounds | Notes |
|---|---|---|
| 1 | 1-1 … 1-3 | PvE only (goblins, rats, spiders, dark wizards, cows). The patron's power works from the first fight. Any one unit of the first shop, alone and anywhere, beats round 1-1 (`FirstRoundTests`). |
| 2 | 2-1 … 2-6 | 2-1: Champion Offering + first Divine Favor. 2-6: PvE (aviansies or spiders). |
| 3 | 3-1 … 3-6 | 3-2: Divine Favor. 3-6: **boss** (Giant Mole or King Black Dragon). |
| 4 | 4-1 … 4-6 | 4-2: Divine Favor. 4-6: PvE (hill giants, ice trolls or abyssal demons). |
| 5 | 5-1 … 5-6 | 5-6: **boss** (Cerberus or a Tormented Demon). |
| 6 | 6-1 … 6-6 | 6-6: PvE (a big monster with a full group). |
| 7 | 7-1 … 7-6 | 7-6: **boss** (King Black Dragon or Cerberus, at their worst). |
| 8+ | x-1 … x-6 | x-6: PvE as in stage 6. |

Each PvE round has several versions; the lobby meets one of them at random, the same for everyone. Monsters use abilities too.

**Boss rounds.** One boss with a little company, seen on the far half of the board and named while everyone plans. Each player fights it on their own board. It leaves far more than other monsters to everyone, and more again to whoever slays it. The aim is a fight that about 80% of players win, with no god far behind the others; losing costs health like any lost round. All of it is data:

| What | Where |
|---|---|
| Which stage, which boss, its health (`hp_pm`) and damage (`damage_pm`), who stands with it | the round's entries in `data/pve.json` |
| What everyone gets, and what `slain` adds | the same round in `data/loot.json` |
| How often it is beaten | "Monster rounds" at the end of the balance runner's output |

To make a boss harder raise `damage_pm` before `hp_pm`. A boss with a lot of health turns the round into a race against sudden death, which Zamorak wins and Zaros loses (97% and 41% when it was tried).

Planning phase: 60 s (stage 1: 40 s), shorter once every player is ready. The round begins with it: income, experience and the fresh shop come when planning starts, not when the fight does. Combat: up to 30 s, then sudden death (Fury of the Gods: all units take ramping true damage).

## 4. Patron gods

Each player picks one patron at lobby start. Duplicates across the lobby are allowed (and create pool contention).

| God | Domain trait | God power (passive, every combat) | Fantasy |
|---|---|---|---|
| **Saradomin** | Holy Light | Some seconds into the fight, lightning strikes the healthiest enemy for a share of its max HP. | Burst, chain lightning, healing |
| **Zamorak** | Chaos | The whole team attacks faster for every enemy that dies. | Snowballing aggression |
| **Bandos** | Warfare | The front row starts with a shield worth a share of its max HP. | Shields, brawling, knockback |
| **Zaros** | Shadow | The first ally to die rises as a shade. | Attrition, ancient magicks |
| **Armadyl** | Tempest | The first attack against each ally misses. | Wind, ranged attacks, flight |

Numbers are under `gods` in `data/traits.json`. Possible later: Guthix and Seren (see [19-seasons.md](19-seasons.md)). The peoples without a god are factions, see [13-factions.md](13-factions.md).

## 5. Champions (summary)

Full detail: [03-roster.md](03-roster.md#champions).

- Offered at **2-1**: two champions linked to your patron, drawn at random from those available.
- The champion is a **unique hero**: it cannot be bought, sold or duplicated, and it takes a board slot.
- It earns **Renown** each combat and **ascends**: Novice → Veteran (13 Renown) → Master (33 Renown).
- Each tier unlocks new **followers** into your **private** follower pool and upgrades the hero's kit.
- Followers carry **both** of the champion's Domain traits. They are the glue that blends two gods.

| Champion | Links | What only they do |
|---|---|---|
| **Vannaka** | Saradomin / Zamorak | Slayer tasks make him stronger for good. |
| **General Khazard** | Zamorak / Bandos | Challenges the biggest enemy to a duel. |
| **Commander Montai** | Bandos / Armadyl | His ballista keeps shooting the healthiest enemy. |
| **Lucien** | Armadyl / Zaros | Grows with every enemy his team kills. |
| **Dharok** | Zaros / Saradomin | Every few fights a follower joins for free. |

Each god is linked by exactly 2 champions, so a patron currently always sees both of theirs. A third per god would bring back the draw.

## 6. Shop composition

The shop shows 5 slots. Each slot rolls **cost tier first** (by player level, see [04-economy-and-relics.md](04-economy-and-relics.md)), then **source**:

| Source | Weight (after champion) | Weight (Stage 1) | Pool |
|---|---|---|---|
| Patron god units | 34 | 64 | Shared lobby pool |
| Linked god units | 22 | — | Shared lobby pool |
| Champion followers (unlocked tiers only) | 18 | — | **Private** per-player pool |
| Neutral units | 4 | 10 | Shared lobby pool |
| Units of the four [factions](13-factions.md) in this game | 22 | 26 | Shared lobby pool |

The weights are in `data/economy.json`.

If a source has no unit available at the rolled cost, its weight is redistributed proportionally to the others.

## 7. Win/loss and damage

Player damage on loss = `stage damage + sum(surviving enemy unit stars)`.
Stage damage: S1 0, S2 2, S3 5, S4 8, S5 10, S6+ 12. Players start at 100 HP.

## 8. Points and boards

As in TFT, each player brings a **board**: the place their games are played in. Boards never affect combat.

- **Earning:** 5 points per won player fight, plus 100 / 75 / 55 / 40 / 30 / 20 / 15 / 10 for finishing 1st to 8th. A typical game pays 50–150.
- **Spending:** the Boards screen in the main menu shows every board behind the panel before you unlock it. Points buy nothing else, and points can't be bought.
- **In a game:** you plan on your own board. A fight happens on the **home** player's board, so away fights show you other people's boards. Bots bring one each.
- Numbers and the list are in `data/boards.json`:

| Board | What it shows | Price |
|---|---|---|
| Duel Arena | a sand pit before a gallery of arches; also the menu's background | free |
| Lumbridge Castle | a meadow in a bend of the river, before the castle | 150 |
| Varrock Square | the market between lit houses, in the evening | 300 |
| Chaos Temple | a broken circle of stone in a lake of blood | 500 |
| King Black Dragon Lair | a cave with pools of poison, a hoard and its owner | 750 |
| TzHaar Fight Cave | a disc of obsidian in lava, with Jad watching | 1000 |
| Temple of Saradomin | marble and gold above the clouds | 1500 |
| Infernal Temple | a throne of skulls over a sea of lava | 2000 |

The more a board costs, the grander it is. Five more are won in the campaign.

The server counts the points in a game; the total and the unlocks are saved on the player's computer (`profile.json`) until there are accounts. Someone could edit that file, which is acceptable for cosmetics.

Later: a ranked ladder, and a season rotation of gods.

## 9. Design pillars

1. **Your god is your identity.** The patron choice should feel like picking a faction, not a stat bonus.
2. **The champion is the pivot.** The 1-of-2 choice at 2-1 should be the most interesting decision of the game.
3. **Readable at a glance.** Every unit's role is clear from its silhouette and its trait icons.
4. **Faithful flavour, game-first mechanics.** Units do what players expect from OSRS, but balance wins over accuracy.

## 10. Doc index

| Doc | Contents |
|---|---|
| [02-traits.md](02-traits.md) | Domains, Classes, Kin, breakpoints |
| [03-roster.md](03-roster.md) | All units, champions, followers, monsters |
| [04-economy-and-relics.md](04-economy-and-relics.md) | Gold, XP, shop odds, pool sizes, stats baseline, relics, favors |
| [05-architecture.md](05-architecture.md) | Tech stack, simulation, networking, repo layout |
| [06-art-and-content-pipeline.md](06-art-and-content-pipeline.md) | Art direction, budgets, rigs, animation list |
| [07-roadmap.md](07-roadmap.md) | Milestones and task checklists |
