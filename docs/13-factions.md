# Factions: peoples and places

Besides the gods, units come from ten peoples and places of Gielinor. A faction is a trait of its own (type `faction` in `traits.json`), next to the god domains, classes and kins. Numbers below describe intent; `/data` is the source of truth.

## Rules

- **Four units per faction**, each at a different cost, breakpoints **2 and 4**. Every unit has one or two classes, so factions and classes cross.
- **Four of the ten factions are in each game** (`factions_per_game`). The game's seed draws them with a random stream of their own, everyone sees them from the start (`Game.ActiveFactions`), and only their units are in the shared pool. This keeps shops focused and every game different.
- Faction units are neutral: anyone can buy them, whatever their patron. They have no domain and no kin; the faction takes that place. A unit never has both a domain and a faction, so followers such as Commander Montai's gnomes don't count for Gnomes.
- **Shop:** factions are a source of their own (see [01-game-design.md](01-game-design.md#6-shop-composition)). **Loyalty:** each different unit of a faction you have adds `faction_loyalty` (2) times its usual chance to that faction within the source: 1x, 3x, 5x, 7x. Factions don't come more often, but the one you are with does. That makes a pair easy to pick up and four a plan you commit to.
- Class breakpoints must be reachable without factions, because no faction is sure to be in a game.

## Traits

| ID | Faction | Who | Trait | 2 | 4 |
|---|---|---|---|---|---|
| `dragonkin` | Dragonkin | Dragonkin and the dragons they made | Dragonfire: what Dragonkin hit burns for 3 s, whatever its armor. | 0.9% of its max health a second | 1.3% of its max health a second |
| `wilderness` | Wilderness | Revenants, the mad and the monstrous north of the ditch | Skulled: Wilderness units deal more damage but take 10% more, and enemies they kill may drop gold. | +21% damage, 25% chance of 1 gold per kill | +25% damage, 50% chance of 1 gold per kill |
| `varrock` | Varrock | Guards, wizards and the crown of Misthalin | A city stands together: units take less damage for each ally next to them (up to 3). | Varrock units: 12% less per ally | Your whole team: 12% less per ally |
| `morytania` | Morytania | Vampyres and werewolves of the dark east | Blood: Morytania's units heal for part of all the damage they deal. | 13% of their damage | 28% of their damage |
| `fremennik` | Fremennik | Warriors of Rellekka and the sea | Glory: each enemy that falls heals your Fremennik and makes them stronger for the rest of the fight. | +13% damage and 5% of max health per enemy | +22% damage and 9% of max health per enemy |
| `kharidian` | Kharidian Desert | Menaphites, scarabs and kalphites | Desert heat: every 3 s, all enemies get weaker for the rest of the fight. | They deal 4% less damage each time, down to 16% less | They deal 7.5% less damage each time, down to 30% less |
| `tzhaar` | TzHaar | The obsidian people of the volcano | Obsidian skin: TzHaar have more armor, and attacking them hurts. | +32 armor, attackers take 30% of their damage back | +52 armor, attackers take 52% of their damage back |
| `elves` | Elves | Prifddinas and the Iorwerth clan | Singing crystal: every 6 hits by your Elves together, a crystal shot strikes the enemy with the most health. | 16% of its max health as magic damage | 19% of max health as magic damage, to the 2 healthiest enemies |
| `dwarves` | Dwarves | Keldagrim and its Black Guard | Engineering: a cannon joins your back row, as strong as the Dwarves who built it. | 25% of their health and 26% of their attack damage together | 36% of their health and 38% of their attack damage together |
| `gnomes` | Gnomes | The Tree Gnome Stronghold, its gnomeball and its cocktails | Small and quick: Gnomes dodge attacks, and after a dodge they attack faster for 2 s. | 26% dodged, +35% attack speed | 37% dodged, +65% attack speed |

## Units

Values per star level are separated by slashes.

| Faction | Cost | Unit | ID | Classes | Ability |
|---|---|---|---|---|---|
| Dragonkin | 1 | Baby Blue Dragon | `baby_blue_dragon` | Beast | **Growth Spurt**: Recovers 135/200/300 health and grows: 12/15/20% more damage for the rest of the fight, up to 4 times. |
| Dragonkin | 3 | Rune Dragon | `rune_dragon` | Knight | **Runic Discharge**: Electricity hits every enemy next to it for 170/255/380 magic damage. Gains a 130/195/290 shield per enemy hit, for 4 s. |
| Dragonkin | 4 | Zorgoth | `zorgoth` | Mage, Commander | **Dragonkin Fire**: Breathes fire through every enemy in a line: 370/555/1040 magic damage, and they lose 25/30/40% of their magic resist for 5 s. |
| Dragonkin | 5 | Vorkath | `vorkath` | Brute, Mage | **Deadly Firebomb**: Spits a fireball into the tightest group: 650/975/2400 magic damage to the enemy it lands on, 265/400/950 to those next to it. |
| Wilderness | 1 | Revenant Hellhound | `revenant_hellhound` | Rogue | **Tele Block**: Bites its target for 190/285/430 magic damage. It can't move for 3/3.5/4 s or use its ability for 3/3.5/4 s. |
| Wilderness | 2 | Crazy Archaeologist | `crazy_archaeologist` | Mage | **Rain of Knowledge**: Hurls 3 exploding books at random enemies: 120/180/270 magic damage each, and 55/83/125 to enemies next to them. |
| Wilderness | 4 | Callisto | `callisto` | Beast, Brute | **Callisto's Roar**: Enemies within 2 hexes take 220/330/680 physical damage, are thrown 2 hexes back and attack 30/35/45% slower for 4 s. |
| Wilderness | 5 | Chaos Elemental | `chaos_elemental` | Mage | **Primal Chaos**: Three bolts at random enemies. Confusion: 290/435/1050 magic damage and a teleport far away. Madness: 290/435/1050, and 50/60/80% less damage dealt for 5 s. Discord: 580/870/2100. |
| Varrock | 1 | Varrock Guard | `varrock_guard` | Knight | **Shield Wall**: Shields himself and every ally next to him for 120/180/280 during 4 s. |
| Varrock | 2 | Aubury | `aubury` | Mage | **Essence Teleport**: Sends the nearest enemy to the far side of the board with 260/390/580 magic damage. It is stunned for 1.25/1.5/2 s. |
| Varrock | 3 | Captain Rovin | `captain_rovin` | Slayer | **Captain's Orders**: Hits his target for 280/420/630 physical damage, 25/30/35% more for each ally next to him. |
| Varrock | 4 | King Roald | `king_roald` | Commander | **Royal Decree**: Every ally gains a 200/300/580 shield for 4 s. |
| Morytania | 1 | Werewolf | `werewolf` | Berserker | **Rend**: Tears at its target for 140/210/315 physical damage, 50% more if it is already bleeding, and leaves it bleeding for 25/38/57 a second over 5 s. |
| Morytania | 2 | Vyrewatch | `vyrewatch` | Rogue | **Blood Tithe**: Drains its target for 270/405/610 magic damage and gives 70% of that to the most wounded ally as health. |
| Morytania | 4 | Vanstrom Klause | `vanstrom_klause` | Mage | **Darkness**: Darkness takes his target and every enemy that is fighting him: 320/480/900 magic damage, and stunned for 1.5/1.75/2.5 s. |
| Morytania | 5 | Verzik Vitur | `verzik_vitur` | Mage, Ranger | **Crimson Tornadoes**: 3/3/4 blood tornadoes hit the healthiest enemies for 220/330/700 plus 15/18/25% of their current health as magic damage. She heals for 50% of it. |
| Fremennik | 1 | Fremennik Warrior | `fremennik_warrior` | Berserker | **Glory Strike**: Hits his target for 240/360/560 physical damage. If that kills it, he is ready to do it again. |
| Fremennik | 2 | Dagannoth | `dagannoth` | Ranger | **Spine Volley**: Shoots spines over the front line at the 2 farthest enemies for 220/330/500 physical damage each. |
| Fremennik | 3 | Koschei the Deathless | `koschei` | Slayer | **Trial of Combat**: Nobody wears armour in his trial: his target loses 60/70/85% of its armor and magic resist for 5 s. Then he hits it for 290/435/650 physical damage. |
| Fremennik | 4 | Brundt the Chieftain | `brundt` | Commander, Brute | **Toast to the Fallen**: Allies within 2 hexes recover 170/255/490 health, 20% more for each ally that has fallen. |
| Kharidian Desert | 1 | Menaphite Guard | `menaphite_guard` | Knight | **Sandstorm**: Sand blinds enemies next to him: 85/128/190 magic damage, and they deal 25/30/40% less damage for 4 s. |
| Kharidian Desert | 2 | High Priest of Scabaras | `high_priest_of_scabaras` | Priest | **Scarab Swarm**: Scarabs eat at the 2 nearest enemies for 25/38/57 damage a second over 4 s. The most wounded ally recovers 125/190/285 health. |
| Kharidian Desert | 3 | Locust Rider | `locust_rider` | Ranger | **Hop and Shoot**: Hops up to 2 hexes away from enemies close by, then hits its target for 260/390/600 physical damage. Poison deals 40/60/90 a second over 4 s, and the target heals 50% less. |
| Kharidian Desert | 5 | Kalphite Queen | `kalphite_queen` | Beast, Ranger | **Kalphite Barbs**: Shoots the 3/3/5 nearest enemies for 290/435/1050 physical damage. When she dies, she takes wing and fights on with 60/65/75% of her health, out of reach of melee attacks for 3 s. |
| TzHaar | 1 | TzHaar-Xil | `tzhaar_xil` | Ranger | **Obsidian Ring**: Throws a ring through every enemy in a line for 100/150/225 physical damage. It hits them again on its way back. |
| TzHaar | 2 | TzHaar-Ket | `tzhaar_ket` | Brute | **Obsidian Maul**: Crushes its target for 130/195/290 plus 8% of its own max health as physical damage and stuns it for 1/1.25/1.75 s. |
| TzHaar | 3 | TzHaar-Mej | `tzhaar_mej` | Priest | **Molten Blessing**: The 2 most wounded allies recover 125/190/310 health, and their attacks deal 25/38/57 more magic damage for 5 s. |
| TzHaar | 5 | TzTok-Jad | `tztok_jad` | Brute, Ranger | **Jad's Wrath**: In turn: a fireball into the tightest group for 420/630/1550 magic damage to an enemy and everyone next to it, or a boulder on the healthiest enemy for 880/1320/3200 physical damage and a 1.5/2/3 s stun. |
| Elves | 1 | Iorwerth Archer | `iorwerth_archer` | Ranger | **Long Shot**: Shoots the farthest enemy for 155/232/350 physical damage, 10% more for each hex the arrow flies (up to 8). |
| Elves | 2 | Elf Warrior | `elf_warrior` | Slayer | **Crystal Halberd**: Hits its target for 175/262/390 physical damage, twice if the target has more max health. |
| Elves | 3 | Arianwyn | `arianwyn` | Commander | **Crystal Song**: The 2 other allies closest to using their abilities gain 20/25/35 mana and 15/20/30% ability power for 5 s. |
| Elves | 4 | Crystalline Hunllef | `crystalline_hunllef` | Beast, Mage | **Crystal Tornadoes**: 4/4/6 tornadoes hit random enemies for 160/240/420 magic damage each. Its prayer takes 25/30/40% off all damage for 4 s. |
| Dwarves | 1 | Black Guard | `black_guard` | Knight | **Dwarven Steel**: Gains a 130/195/310 shield for 4 s, plus 200% of his armor. |
| Dwarves | 2 | Drunken Dwarf | `drunken_dwarf` | Priest | **Have a Kebab**: Hands the most wounded ally a kebab. It heals anything from 60/90/135 to 400/600/900 health, and the ally attacks 20/30/45% faster for 4 s. |
| Dwarves | 3 | Black Guard Berserker | `black_guard_berserker` | Berserker | **Whirling Mace**: Hits every enemy next to him for 250/375/580 physical damage and recovers 100/150/230 health for each. |
| Dwarves | 4 | Commander Veldaban | `commander_veldaban` | Commander, Knight | **Fire at Will**: He and allies within 2 hexes strike their targets at once for 120/150/240% of their attack damage as physical damage. |
| Gnomes | 1 | Gnome Guard | `gnome_guard` | Slayer | **Hit and Hide**: Hits his target for 185/278/415 physical damage and dodges 25/30/40% more attacks for 3 s. |
| Gnomes | 2 | Blurberry | `blurberry` | Priest | **Blurberry Special**: Mixes a cocktail for the 2 most wounded allies: 130/195/290 health, and they dodge 20/25/35% of attacks for 3 s. |
| Gnomes | 3 | Gnome Baller | `gnome_baller` | Rogue | **Pass and Tackle**: Passes the ball: the ally closest to using its ability gains 25/30/40 mana. Then tackles his target for 340/510/760 physical damage and a 1.25/1.5/2 s stun. |
| Gnomes | 4 | King Narnode Shareen | `king_narnode` | Mage | **Roots of the Grand Tree**: Roots hold the 3/3/4 nearest enemies for 2/2.5/3.5 s: 165/248/470 magic damage, and 50/75/140 a second over 4 s. |

Two more units are never in the shop and only join a fight: the Dwarves' cannon (`dwarf_cannon`) and the Kalphite Queen's second form (`kalphite_queen_airborne`). Both count as summons: killing them gives nothing, and they are not survivors.

## In the event log

- **The cannon** comes at tick 0, right after the `trait_active` events, in the middle of the back row: `spawn` with `src` (its id), `dst` (the first Dwarf), `unit` `dwarf_cannon`, `team`, `star` 1, `col`, `row`, `amount` (max health) and `kind` `summon`. It never walks and can't be stunned, pushed or teleported.
- **The Kalphite Queen** falls (`death`), then `spawn` with `unit` `kalphite_queen_airborne`, `kind` `summon` and `dst` the fallen queen, in her place; then `status_add` `airborne`, during which melee attacks miss.
- **`teleport`** (`src`, `col`, `row`): a unit vanishes and appears there at once (Aubury, the Chaos Elemental). The Locust Rider's hop is a `leap`.
- **`trait_proc`** with `kind` `gold` and `amount` 1: a Wilderness kill dropped a coin. The player gets it after the fight.
- Other `trait_proc`: `fremennik` (`count`: enemies fallen so far) and `elves` (`src` shoots a crystal at `dst`). The desert's `heat`, the dragonkin's `dragonfire` and the gnomes' `gnome_haste` are statuses.
