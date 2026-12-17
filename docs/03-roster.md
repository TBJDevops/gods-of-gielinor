# Roster

Built: **5 gods × 8 units = 40**, **8 neutrals**, **5 champions** with **30 followers**, and 13 wild monsters. The god-less peoples of Gielinor (dragonkin, TzHaar, elves, ...) are in [13-factions.md](13-factions.md).

Columns: **Cost** (1–5) · **Classes** · **Kin** · **Ability** (what it does, without numbers). Numbers and the texts players read are in `/data/units/*.json`, one file per god or champion.
Unit IDs use `snake_case` and match the data files, the ability registry (by ability ID) and `tools/osrs-export/skin.ron`.

Every god costs out as 1, 1, 2, 2, 3, 3, 4, 5 and has someone to hold the line (Knights or Brutes), someone who heals or protects (a Priest) and several who deal damage. Within that, gods differ on purpose.

Every unit is an NPC from OSRS who sensibly belongs where it is. Kin and allegiance were checked against the OSRS Wiki. Where OSRS has nobody who fits, the gap stays and is noted below.

---

## Saradomin — Holy Light

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Knight of Saradomin | `saradomin_knight` | Knight | Human | **Holy Shield:** Gains a shield; when it breaks, smites adjacent enemies. |
| 1 | Saradomin Ranger | `saradomin_ranger` | Ranger | Human | **Blessed Arrow:** A holy arrow at the farthest enemy. |
| 2 | Saradomin Priest | `saradomin_priest` | Mage, Priest | Human | **Saradomin Strike:** Calls lightning on the tightest group of enemies. |
| 2 | Starlight | `starlight` | Beast, Rogue | — | **Unicorn Charge:** Charges the enemy with the least HP and smites every enemy around him. |
| 3 | Justiciar Zachariah | `justiciar_zachariah` | Knight, Slayer | Human | **Zealot's Slam:** A shockwave that stuns his target and enemies next to it. |
| 3 | Abbot Langley | `abbot_langley` | Priest | Human | **Monastery Blessing:** Heals the most wounded allies and blesses their weapons. |
| 4 | Growler | `growler` | Beast, Mage | — | **Holy Roar:** A magic roar that hurts a group and takes the fight out of it. |
| 5 | Commander Zilyana | `commander_zilyana` | Commander, Berserker | Winged | **Light of Saradomin:** Lightning on every enemy around her, healing for allies there. |

Lightning and healing, carried by disciplined humans. Commander Zilyana's third bodyguard, the centaur archer Bree, is left out: Growler already is the cost 4, and two rangers would crowd out the casters. Starlight is a unicorn and Growler a lion, so neither has a kin.

## Zamorak — Chaos

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Bloodveld | `bloodveld` | Brute | Demon | **Blood Frenzy:** Attacks faster for a while, more when below half HP. |
| 1 | Zamorak Ranger | `zamorak_ranger` | Ranger | Human | **Unholy Volley:** Arrows at random enemies. |
| 2 | Imp | `imp` | Rogue | Demon | **Imp Ambush:** A strike on its target that always crits. |
| 2 | Monk of Zamorak | `zamorak_monk` | Priest | Human | **Dark Prayer:** Heals the most wounded ally and makes it attack faster. |
| 3 | Zakl'n Gritch | `zakln_gritch` | Ranger | Demon | **Demonic Barrage:** Bolts hit the target and enemies next to it, and make them bleed. |
| 3 | Tstanon Karlak | `tstanon_karlak` | Brute, Commander | Demon | **Infernal Command:** Allies near him gain damage and lifesteal. |
| 4 | Balfrug Kreeyath | `balfrug_kreeyath` | Mage | Demon | **Hellfire:** Fireballs at random enemies that leave them burning. |
| 5 | K'ril Tsutsaroth | `kril_tsutsaroth` | Brute, Commander | Demon | **Prayer Smash:** A smash that goes through any defence and leaves nothing to pray with. |

Demons and fanatics who snowball. No Knights: Zamorak's front line is Brutes. Tstanon Karlak is a greater demon, Zakl'n Gritch and Balfrug Kreeyath are a lesser and a black demon.

## Bandos — Warfare

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Hobgoblin | `hobgoblin` | Knight | Goblinoid | **War Cry:** Braces itself and dares nearby enemies to come. |
| 1 | Goblin Priest | `goblin_priest` | Priest | Goblinoid | **Big High War God's Mercy:** The Big High War God mends the most wounded ally over time. |
| 2 | Ork Warrior | `ork_warrior` | Berserker, Brute | — | **Heavy Blow:** One blow that cracks armor. |
| 2 | Cyclops | `cyclops` | Brute | Giant | **Stomp:** Stomps, hurting and slowing everyone around it. |
| 3 | Sergeant Steelwill | `sergeant_steelwill` | Mage | Goblinoid | **Withering Curse:** Curses the nearest enemies, who then take more damage from everyone. |
| 3 | Sergeant Strongstack | `sergeant_strongstack` | Berserker | Goblinoid | **Flurry:** A string of blows on whoever is in front of him. |
| 4 | Sergeant Grimspike | `sergeant_grimspike` | Ranger, Commander | Goblinoid | **Skewer Shot:** A shot through every enemy in a line, slowing them. |
| 5 | General Graardor | `general_graardor` | Brute, Commander | Giant | **General's Slam:** Slams the ground so hard that everyone around him falls over. |

Goblinoids and giants behind shields. The three sergeants are goblins, as in the God Wars Dungeon. Orks are their own people, so the Ork Warrior has no kin. General Graardor is an ourg, which counts as a Giant here.

## Zaros — Shadow

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Zarosian Warrior | `zaros_warrior` | Knight | Human | **Deathless Ward:** Takes much less damage for a while. |
| 1 | Blood Reaver | `blood_reaver` | Brute | Demon | **Blood Bite:** Bites its target and heals for all of it. |
| 2 | Fumus | `fumus` | Mage | Human | **Smoke Barrage:** Choking smoke that poisons a group. |
| 2 | Umbra | `umbra` | Mage, Rogue | Human | **Shadow Barrage:** Shadows hit the strongest attacker and sap its strength. |
| 3 | Cruor | `cruor` | Mage, Priest | Human | **Blood Barrage:** Drains a group and gives the blood to his most wounded allies. |
| 3 | Glacies | `glacies` | Mage, Knight | Human | **Ice Barrage:** Freezes a group where it stands and slows its attacks. |
| 4 | Azzanadra | `azzanadra` | Mage, Priest | Mahjarrat | **Judgement of Zaros:** Strikes the healthiest enemy, and ends it if little is left. |
| 5 | Nex | `nex` | Mage, Commander | Winged | **Ancient Magicks:** Smoke, shadow, blood and ice, one after the other. |

Almost all Mages: the Ancient Magicks are what Zaros is known for, with Nex's four mages each casting the spell of their element. There is no Ranger on purpose; Zarosians who want one take Dharok's brother Karil. Nex flies on her own wings, hence Winged.

## Armadyl — Tempest

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Guardian of Armadyl | `guardian_of_armadyl` | Knight | Human | **Guardian's Oath:** Shields himself and the most wounded ally. |
| 1 | Aviansie Ranger | `armadyl_ranger` | Ranger | Winged | **Piercing Bolt:** A bolt that flies through every enemy in a line. |
| 2 | Aviansie Warrior | `armadyl_warrior` | Brute | Winged | **Wing Buffet:** Beats its wings, throwing enemies back, and is harder to hurt for a while. |
| 2 | Aviansie Mage | `armadyl_mage` | Mage, Priest | Winged | **Updraft:** A healing wind that also speeds up attacks. |
| 3 | Wingman Skree | `wingman_skree` | Mage | Winged | **Howling Gale:** A gale that hurts a group and drowns out its spells. |
| 3 | Flight Kilisa | `flight_kilisa` | Rogue, Berserker | Winged | **Death from Above:** Dives on the enemy with the least HP, and on the next one if it falls. |
| 4 | Flockleader Geerin | `flockleader_geerin` | Ranger, Slayer | Winged | **Feather Storm:** A storm of arrows at random enemies that wears down their armor. |
| 5 | Kree'arra | `kreearra` | Ranger, Commander | Winged | **Whirlwind:** A whirlwind in the middle of the enemy that throws everyone back. |

The aviansies and their human ally. The Guardian of Armadyl is a human from the Temple of Ikov. Aviansies of different jobs have no names of their own in OSRS, so theirs say what they do.

## Neutral

Available to every player at all times (shared lobby pool). They belong to no god and no faction.

| Cost | Unit | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|
| 1 | Druid | `druid` | Priest | Human | **Herbal Brew:** A potion for the most wounded ally: HP and mana. |
| 1 | Thief | `thief` | Rogue | Human | **Pickpocket:** Stabs his target and takes its mana. |
| 2 | Skeleton | `skeleton` | Knight | Undead | **Reassemble:** Pulls itself together: HP and armor. |
| 2 | Barbarian | `barbarian` | Berserker | Human | **Battle Rage:** Attacks faster and heals from his hits for a while. |
| 3 | Moss Giant | `moss_giant` | Brute | Giant | **Mossy Slam:** Hits its target and everyone next to it, and the moss grows back. |
| 3 | Duradel | `duradel` | Slayer, Commander | Human | **Slayer's Dart:** A magic dart that hits the healthiest enemy for part of its own HP. |
| 4 | Wise Old Man | `wise_old_man` | Mage | Human | **Old Tricks:** Lightning that jumps from enemy to enemy. |
| 5 | Corporeal Beast | `corporeal_beast` | Beast, Brute | — | **Dark Energy Core:** Dark energy drains the nearest enemies while little can hurt it. |

The Corporeal Beast is a spirit beast, not a Giant or a Demon, so it has no kin.

---

## Champions

### Rules

- Offered at **2-1**: two champions that have your patron among their links. Every god has exactly 2 champions, so for now everyone sees both of theirs, and a third champion for a god would bring back the random draw.
- **Unique hero:** placed on your board for free, takes a board slot, cannot be sold or benched. It counts for both of its Domains, its Classes and its Kin.
- Earns **Renown**: +2 per combat, +1 more per win, +3 for 3-starring any unit.
- **Ascension:** Novice (start) → **Veteran** at 13 Renown → **Master** at 33 Renown. The hero's star level equals its tier (1★ → 2★ → 3★), which upgrades its stats and ability values. *(Until 2026-12-17 it was 8 / 20 with +1 per combat. Winners then climbed twice as fast as losers, and a champion one tier ahead wins about nine fights in ten.)*
- Each tier unlocks its followers into your **private follower pool** (only you can roll them; 9 copies of each follower, same 3-star rules as other units).
- Followers have **both** Domains plus Classes. Novice-tier followers cost 1–2, Veteran-tier cost 3, Master-tier cost 4–5.
- Each champion has a **kit**: one thing only they do, which a player can repeat after hearing it once. Its name, text and numbers (per tier) are under `kit` in `data/champions.json`. What happens between fights is a `ChampionKit` (`GameLoop/ChampionKits.cs`), what happens in a fight a `CombatEffect` with the same ID (`Traits/ChampionEffects.cs`).
- The five champions form a ring around the five gods: Saradomin – Zamorak – Bandos – Armadyl – Zaros – Saradomin.

### Vannaka — Saradomin / Zamorak

A Slayer master takes tasks from anyone. Hero: **Slayer, Brute** (Human). **Slayer's Cleave:** Cuts through his target and every enemy next to it.

Kit, **Slayer Tasks:** he gets one to three tasks each round; each one completed makes him stronger for the rest of the game. Tasks: win the fight · kill a number of enemies · Vannaka survives · Vannaka kills someone himself.

| Tier | Cost | Follower | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|---|
| Novice | 1 | Basilisk | `basilisk` | Beast | — | **Petrifying Gaze:** Hits its target and stuns it briefly. |
| Novice | 2 | Turael | `turael` | Slayer, Priest | Human | **Slayer Supplies:** Heals the most wounded ally and shields it. |
| Veteran | 3 | Gargoyle | `gargoyle` | Knight, Beast | — | **Stone Skin:** Shields itself for a share of its max HP. |
| Veteran | 3 | Nieve | `nieve` | Slayer, Commander | Human | **Slayer Tactics:** Allies near her attack faster. |
| Master | 4 | Aberrant Spectre | `aberrant_spectre` | Mage | Undead | **Foul Stench:** A stench that hits hard and lingers. |
| Master | 5 | Dark Beast | `dark_beast` | Beast, Brute | — | **Beast Charge:** Charges the farthest enemy and stuns everyone it lands next to. |

### General Khazard — Zamorak / Bandos

A Mahjarrat of Zamorak who commands an army in the war against the gnomes. Hero: **Commander, Berserker** (Mahjarrat). **Warlord's Fury:** Dark magic on his target and everyone next to it, weakening them.

Kit, **Challenge:** he challenges the biggest enemy: it has to fight him, and he hits it harder. When it falls, he picks the next.

| Tier | Cost | Follower | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|---|
| Novice | 1 | Khazard Trooper | `khazard_trooper` | Knight | Human | **Close Ranks:** Shields himself and allies next to him. |
| Novice | 2 | Khazard Scorpion | `khazard_scorpion` | Beast | — | **Venomous Sting:** A sting whose venom does most of the work. |
| Veteran | 3 | Khazard Ogre | `khazard_ogre` | Brute | Giant | **Club Swing:** Bats its target away and leaves it dazed. |
| Veteran | 3 | Khazard Warlord | `khazard_warlord` | Commander, Berserker | Human | **Rallying Blow:** Strikes his target, which gives allies around him heart. |
| Master | 4 | Bouncer | `bouncer` | Beast | Demon | **Savage Pounce:** Pounces on the enemy with the least HP and tears it open. |
| Master | 5 | Hazeel | `hazeel` | Mage, Priest | Mahjarrat | **Hazeel's Rite:** Takes life from a wide group of enemies and shares it with every ally. |

Khazard's army is not sworn to Bandos in OSRS. It stands in for him because it fights his kind of war, with ogres and beasts.

### Commander Montai — Bandos / Armadyl

He leads the gnomes against Khazard's army. Hero: **Commander, Ranger**. **Hold the Line:** An order that shields every ally.

Kit, **Ballista:** while he stands, his ballista keeps shooting the healthiest enemy.

| Tier | Cost | Follower | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|---|
| Novice | 1 | Gnome Archer | `tortoise_archer` | Ranger | — | **Split Shot:** An arrow for each of the nearest enemies. |
| Novice | 2 | Terrorbird Rider | `terrorbird_rider` | Beast, Rogue | — | **Peck and Run:** A hard peck, then hard to hit for a while. |
| Veteran | 3 | Gnome Mage | `tortoise_mage` | Mage | — | **Entangle:** Roots hold the healthiest enemy in place. |
| Veteran | 3 | Gnome Driver | `tortoise_driver` | Knight | — | **Decoy:** Makes nearby enemies come after him and ducks most of it. |
| Master | 4 | Hazelmere | `hazelmere` | Mage, Priest | — | **Ancient Wisdom:** Heals every ally, lifts what enemies put on them and strengthens their abilities. |
| Master | 5 | Battle Tortoise | `battle_tortoise` | Beast, Knight | — | **Withdraw:** Pulls into its shell. When it falls, its crew hops off and fights on. |

OSRS has no champion who serves both Bandos and Armadyl. Montai holds a battlefield (Bandos' trade) for a people who love the air and the trees, and no one else fits better. The gnomes here have no kin, because gnomes are a faction of their own (doc 13); the crew of the tortoise has its own unit IDs for the same reason. When the Battle Tortoise falls, its crew jumps off and fights on.

### Lucien — Armadyl / Zaros

Hero: **Mage, Commander** (Mahjarrat). **Staff of Armadyl:** Drains his target and everyone next to it with the stolen staff.

Kit, **Stolen Power:** every enemy his team kills makes his ability stronger for the rest of the game.

| Tier | Cost | Follower | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|---|
| Novice | 1 | Mercenary Axeman | `mercenary_axeman` | Berserker | Human | **Dirty Fighting:** Hits twice as hard once his target is below half HP. |
| Novice | 2 | Mercenary Mage | `mercenary_mage` | Mage | Human | **Enfeeble:** A hex that breaks down the magic resist of his target and those next to it. |
| Veteran | 3 | Fire Warrior of Lesarkus | `fire_warrior_of_lesarkus` | Knight, Mage | — | **Wall of Fire:** Wraps himself in fire that burns whoever is close. |
| Veteran | 3 | Movario | `movario` | Mage, Rogue | Human | **Stolen Secrets:** Silences the enemy closest to casting and takes its mana. |
| Master | 4 | Elite Black Knight | `elite_black_knight` | Knight | Human | **Black Guard:** A big shield, and nearby enemies have to get through it. |
| Master | 5 | Tormented Demon | `tormented_demon` | Brute | Demon | **Tormented Fire:** Fire on a group while its shield turns most damage away. |

Lucien serves nobody but himself. He was one of Zaros' Mahjarrat until he joined Zamorak's rebellion, and he wields the stolen Staff of Armadyl, which is his only link to Armadyl. His followers come from the hunt for it and from While Guthix Sleeps: his henchmen, the treasure hunter Movario, the Fire Warrior who guards the way to the staff, and the elite of the Black Knights.

### Dharok — Zaros / Saradomin

Hero: **Berserker, Knight** (Undead). **Wretched Strength:** The closer he is to falling, the harder he swings.

Kit, **Barrows Chest:** every few fights, one of his followers joins for free.

| Tier | Cost | Follower | ID | Classes | Kin | Ability |
|---|---|---|---|---|---|---|
| Novice | 1 | Crypt Spider | `crypt_spider` | Beast, Rogue | — | **Sticky Web:** Bites its target and pins it down with web. |
| Novice | 2 | Torag the Corrupted | `torag` | Knight, Brute | Undead | **Corruption:** Twin hammers that tire out his target and everyone next to it. |
| Veteran | 3 | Verac the Defiled | `verac` | Berserker, Priest | Undead | **Defiler:** His flail goes through armor, prayer and shield alike. |
| Veteran | 3 | Karil the Tainted | `karil` | Ranger | Undead | **Tainted Bolts:** A burst of bolts, each taking some of the mana of his target. |
| Master | 4 | Guthan the Infested | `guthan` | Knight | Undead | **Infestation:** Runs every enemy in front of him through and heals for what he deals. |
| Master | 5 | Ahrim the Blighted | `ahrim` | Mage | Undead | **Blighted Aura:** Blight over a wide group, sapping its strength. |

The six brothers were Saradominist warriors; the Mahjarrat Sliske gave them their arms and raised them as wights in the service of Zaros. They count as Undead here, although OSRS's salve amulet doesn't work on them. Spiders share their crypts.

---

## Wild monsters (PvE)

They have no traits and are never in the shop. Each has one ability, so PvE rounds have something to watch for.

| Unit | ID | Ability |
|---|---|---|
| Goblin | `goblin` | **Goblin Rage:** Gets angry and attacks faster. |
| Giant Rat | `giant_rat` | **Gnaw:** A bite that keeps bleeding. |
| Dark Wizard | `dark_wizard` | **Dark Curse:** A curse that hurts and weakens his target. |
| Giant Spider | `giant_spider` | **Spider Bite:** Poison. |
| Cow | `cow` | **Kick:** Kicks its target away. |
| Aviansie | `aviansie` | **Gust of Wind:** A gust that throws the nearest enemy back. |
| Hill Giant | `hill_giant` | **Ground Pound:** Pounds the ground, stunning everyone around it. |
| Ice Troll | `ice_troll` | **Rock Throw:** Hurls a rock at the farthest enemy. |
| Lesser Demon | `lesser_demon` | **Fireball:** A fireball that sets a group alight. |
| Abyssal Demon | `abyssal_demon` | **Abyssal Leap:** Appears next to a random enemy and lashes out. |
| Giant Mole | `giant_mole` | **Burrow:** Digs under the board and comes up among the farthest enemies. |
| King Black Dragon | `king_black_dragon` | **Dragon Breath:** Fire, poison, ice and shock, one after the other, over everyone in front of it. |
| Cerberus | `cerberus` | **Soul Leech:** Three heads, each burning a random enemy and feeding on it. |

Every PvE round has two or three versions (`data/pve.json`). The lobby meets one of them, the same for everyone.

---

## Coverage check

Class sources, counting god units, neutrals (the forty units of the factions included), and champions (heroes and followers). `RosterTests` checks this table against the data.

| Class | Gods | Neutral | Champions | Total |
|---|---|---|---|---|
| Knight | 6 | 6 | 9 | 21 |
| Brute | 8 | 7 | 5 | 20 |
| Berserker | 4 | 4 | 5 | 13 |
| Ranger | 7 | 7 | 3 | 17 |
| Rogue | 4 | 4 | 3 | 11 |
| Mage | 12 | 10 | 9 | 31 |
| Priest | 7 | 5 | 4 | 16 |
| Commander | 7 | 6 | 5 | 18 |
| Beast | 2 | 5 | 8 | 15 |
| Slayer | 2 | 5 | 3 | 10 |

Keep this table up to date whenever the roster changes.
