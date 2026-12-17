# Traits

Every unit has **1 Domain, 1–2 Classes and at most 1 Kin**. Heroes and followers have **2 Domains** (one per linked god), neutral units none. The units of a [faction](13-factions.md) have that faction instead of a Domain and a Kin.
A trait counts **unique unit types** on the board (two copies of the same unit count once), as is standard for the genre.

This page says what each trait is about. The numbers and the texts players read are in `data/traits.json`: `text` describes the trait, `tiers` each breakpoint, and both take their numbers from `values`. Every trait a unit carries works; validation refuses one that doesn't.

## Domains (by god)

| Domain | God | Breakpoints | What it does |
|---|---|---|---|
| **Holy Light** | Saradomin | 2 / 4 / 6 | Ability damage jumps on to other enemies. From 4 it strips magic resist; at 6 it hits a third enemy just as hard and the fight opens with bolts on the healthiest enemies. |
| **Chaos** | Zamorak | 2 / 4 / 6 | Every kill makes a Chaos unit attack faster and heal from its damage, up to 5 times. From 4 each kill gives much more, and a full stack adds damage; at 6 every kill of the team counts for all of them. |
| **Warfare** | Bandos | 2 / 4 / 6 | A shield from the start that keeps growing back. From 4 the first break of a shield throws neighbours back and stuns them; at 6 the rest of the team starts with a shield too. |
| **Shadow** | Zaros | 2 / 4 / 6 | Who dies rises once more as a weaker shade. At 6 that goes for the whole team. |
| **Tempest** | Armadyl | 2 / 4 / 6 | Every few attacks, a cutting wind adds magic damage to the target and half of it to its neighbours. At 4 it hits much harder, at 6 it comes more often. |

Their tiers differ in strength on purpose: 2 is a taste for a blended board, 6 is what a patron's own units are built for.

## Classes

| Class | Breakpoints | What it does |
|---|---|---|
| **Knight** (tank) | 2 / 4 / 6 | Armor. From 4 they close ranks: Knights next to each other take less damage, much less at 6. |
| **Brute** (bruiser) | 2 / 4 / 6 | HP for the whole team, much more for Brutes. |
| **Berserker** (fighter) | 2 / 4 | More damage the more HP they have lost. |
| **Ranger** (ranged carry) | 2 / 4 / 6 | Attack speed, more for each hex to the target. |
| **Rogue** (assassin) | 2 / 4 | Leap behind the enemy at the start, crit more often and harder. |
| **Mage** (caster) | 2 / 4 / 6 | Stronger abilities for the whole team, much stronger for Mages, who also start with mana. |
| **Priest** (healer) | 2 / 4 | Every 4 s each Priest heals the most wounded ally and lifts harmful effects from it. |
| **Commander** (aura) | 2 / 3 | Allies near a Commander deal more damage and resist more. Standing near two doesn't count twice. |
| **Beast** (monster bruiser) | 2 / 4 | HP, and attacks that also hit the target's neighbours. |
| **Slayer** (giant killer) | 2 / 4 | More damage to enemies with more max HP than the Slayer has. |

## Kin

What a unit is. Small traits that tie units of different gods together.

| Kin | Breakpoints | What it does |
|---|---|---|
| **Human** | 3 / 6 | Protection prayers: less damage taken. |
| **Demon** | 2 / 4 / 6 | Attacks burn for extra magic damage. |
| **Undead** | 2 / 4 / 6 | Attacks slow the target's attacks. From 4 the target also deals less damage. |
| **Winged** | 2 / 4 / 6 | Start the fight in the air, where melee attacks miss. |
| **Goblinoid** | 2 / 4 | When one dies, the others attack faster. |
| **Giant** | 2 / 3 | HP, and nothing stuns or throws them for the first 5 s. |
| **Mahjarrat** | 1 / 2 | HP and ability power. One is enough: there are only a few, all at cost 4 and 5. |

Units whose kind nobody shares have none (a unicorn, a tortoise, a fire spirit). The old "Monster" kin is gone: it said nothing about a unit. Gnomes, elves, dwarves and other peoples without a god are factions, see [13-factions.md](13-factions.md).

## God powers

A patron's passive, working in every fight whatever the board looks like. Texts and numbers are under `gods` in `data/traits.json`; see [01-game-design.md](01-game-design.md#4-patron-gods).

## How they are built

Traits, god powers and what champions do in a fight are all a `CombatEffect`: one class each, registered by ID, with hooks for the start of combat, ticks, attacks, casts, damage and deaths. Permanent bonuses go through `CombatUnit.AddBonus`, changing ones through `StatBonus`. Both work on the same list of stats (`StatKind`), so items and augments can use the same way in.

## Design rules for traits

- Say it in one sentence. If the text needs a second condition, cut one.
- Every breakpoint must be reachable on a full board with some patron and champion (`RosterTests` checks this).
- Every Class should appear in **at least 3 different sources** (gods, neutrals, champions) so blends are possible.
- No trait may give more than ~35% of a team's total power budget at its top breakpoint. Validate with the balance runner.
- Followers counting for **two Domains** is the main blending lever. Watch it: if follower-heavy boards always win, reduce follower stats rather than trait values.
