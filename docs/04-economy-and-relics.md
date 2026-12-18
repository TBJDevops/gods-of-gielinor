# Economy and Stats

All numbers are first-pass. The balance runner (see [05-architecture.md](05-architecture.md)) is the source of truth once it exists.

## Gold

| Source | Amount |
|---|---|
| Base income per round | 5 (Stage 1: 2, 2, 3, 4 for the first rounds) |
| Interest | +1 per 10 gold held at round start, max +5 |
| Win streak | 2–3: +1 · 4: +2 · 5+: +3 |
| Loss streak | 2–3: +1 · 4: +2 · 5+: +3 |
| PvP win | +1 |
| PvE round | +1 per monster killed |

Interest and streaks apply from round 2-1 (the first four rounds use the fixed incomes). PvE rounds don't change streaks. A draw counts as a loss for both players.

Gold won in a fight (kills, wins, loot, traits, favors) is held until the next round begins and paid with its income, so the gold shown does not jump in the middle of a fight. Interest counts it.

| Action | Cost |
|---|---|
| Reroll shop | 2 |
| Buy 4 XP | 4 |
| Buy unit | its cost |
| Sell unit | 1-star: full cost · 2+-star: (copies × cost) − 1 |

## Levels and XP

Passive: +2 XP per round from round 1-2 onwards (so players reach level 3 early in Stage 1).

| Level | XP to next | Board slots |
|---|---|---|
| 1 | 2 | 1 |
| 2 | 2 | 2 |
| 3 | 6 | 3 |
| 4 | 10 | 4 |
| 5 | 20 | 5 |
| 6 | 36 | 6 |
| 7 | 56 | 7 |
| 8 | 80 | 8 |
| 9 | — | 9 |

The champion takes one of these slots. Bench: 9 slots.

## Shop odds (% chance per slot, by cost)

| Level | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| 1–2 | 100 | 0 | 0 | 0 | 0 |
| 3 | 75 | 25 | 0 | 0 | 0 |
| 4 | 55 | 30 | 15 | 0 | 0 |
| 5 | 45 | 33 | 20 | 2 | 0 |
| 6 | 30 | 40 | 25 | 5 | 0 |
| 7 | 19 | 30 | 35 | 15 | 1 |
| 8 | 15 | 20 | 35 | 25 | 5 |
| 9 | 10 | 15 | 30 | 30 | 15 |

After the cost roll, the source roll uses the weights in [01-game-design.md](01-game-design.md#6-shop-composition).

## Pool sizes (copies of each unit)

Shared pools (god, neutral and faction units) are per lobby. Only the four factions drawn for the game have copies ([13-factions.md](13-factions.md)). Follower pools are per player.

| Cost | Shared pool copies | Private follower copies |
|---|---|---|
| 1 | 22 | 9 |
| 2 | 18 | 9 |
| 3 | 14 | 9 |
| 4 | 10 | 9 |
| 5 | 8 | 9 |

When a player is eliminated, their units return to the shared pools.

**A unit you own with three stars no longer appears in your shop**, because more copies are of no use to you. Copies still in your shop when it gets its third star go back to the pool and leave their slots empty, also in a locked shop. Other players still find it. If you sell it, it can turn up again. Loot and the Grand Exchange are not affected.

## Star levels

3 copies → 2-star, 3 two-stars → 3-star. Stat multiplier (HP and damage): 1★ ×1.0 · 2★ ×1.8 · 3★ ×3.24. Ability values have their own per-star numbers.

## Unit stat baseline (1-star)

Starting point for each cost tier. Each unit deviates by role.

| Cost | HP | Attack damage | Attack speed | Armor | MR | Mana (start / max) |
|---|---|---|---|---|---|---|
| 1 | 550 | 45 | 0.65 | 25 | 25 | 0 / 60 |
| 2 | 650 | 55 | 0.70 | 30 | 30 | 0 / 70 |
| 3 | 800 | 65 | 0.75 | 35 | 35 | 20 / 80 |
| 4 | 950 | 75 | 0.80 | 45 | 45 | 30 / 100 |
| 5 | 1150 | 90 | 0.85 | 55 | 55 | 40 / 120 |

Role adjustments: Knight +30% HP, +20 Armor, −20% damage · Ranger and Mage −25% HP, range 4 · Rogue range 1, +15% AS · Beast +20% HP. With two classes, take the middle.

### Attack rhythm
Every unit has an `attack_style`, an attack speed (`as`) and a wind-up (`windup`, ticks from the start of a swing until it lands). The table above gives the damage **per second** of a cost; split it by what the unit is:

| Kind of unit | Attacks every | Wind-up | Examples |
|---|---|---|---|
| Small and quick | 0.8–1.2 s | 3–4 ticks | Imp, goblin, thief, spiders, bloodveld |
| Archers, light fighters | 1.2–1.4 s | 4–5 | Rangers, aviansies, Nieve, Commander Zilyana |
| Armoured swordsmen | 1.4–1.7 s | 5–6 | Knight, Vannaka, basilisk |
| Mages | 1.5–1.8 s | 6 | Priests, monks, aberrant spectre |
| Great weapons, big beasts | 2.0–2.2 s | 8–9 | Zachariah, Dharok, cyclops, K'ril Tsutsaroth |
| Giants and dragons | 2.5–2.9 s | 10 | Moss giant, General Graardor, King Black Dragon |

When you change `as`, scale `ad` the other way (`new ad = old ad × old as ÷ new as`), so the rhythm changes and the strength doesn't.

Mana: +7 per second of attacking, paid per attack (a slow unit gets more per hit), +1 per 1% max HP lost, capped per hit.
Damage formula: `damage × 100 / (100 + armor)`, same for MR with magic damage. After that comes damage reduction (at most 75%), then shields. Dodge is at most 60%.
A unit casts as soon as its mana is full and its target is in attack range; abilities that jump to an enemy don't wait for range.

### Ability strength (1-star / 2-star / 3-star)

What to start from for a new ability, before anything else it does is taken off.

| Cost | One enemy | A group |
|---|---|---|
| 1 | 200 / 300 / 450 | 120 / 180 / 270 |
| 2 | 230 / 345 / 520 | 150 / 225 / 340 |
| 3 | 300 / 450 / 680 | 170 / 255 / 380 |
| 4 | 350 / 525 / 900 | 260 / 390 / 740 |
| 5 | — | 300 / 450 / 1000 |

Heroes are cost 5 by name only: they come for free, so their stats and abilities are about those of a cost 3.

## Items and favors

Items (once called relics), god symbols, the Grand Exchange and divine favors are in [11-items-and-favors.md](11-items-and-favors.md). What they add to the economy:

| Source | Amount |
|---|---|
| Extra of a monster round | sometimes 3 gold or a unit, the same kind for everyone |
| Boss rounds (3-6, 5-6, 7-6) | 4, 8, 12 gold and a unit of cost 3, 4, 5; slaying the boss adds 4, 6, 8 gold (`data/loot.json`) |
| Coin pouch, Bank interest, Blood money, God's whisper and others | gold now, +2 interest cap, or gold for kills |
| Stocked shop | 8 free rerolls |
| Shop lock | free: keeps the shop for one round |
