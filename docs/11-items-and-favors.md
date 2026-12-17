# Items, favors and other match systems

Genre mechanics only: no names, terms, art or exact numbers from other auto-battlers. Item effects follow what the item does in OSRS. The numbers in the tables are those of `/data` when this was written; the JSON is the truth.

**Status:** rules, data, server messages, bots and pictures are built. The client UI isn't.

## Items

- **8 components**, every pair makes exactly one of **36 items**. A component on a unit gives its stat; adding a second combines them at once. A finished item gives both components' stats plus its effect.
- A unit holds **3** items, heroes too. Creeps and summons can't hold any.
- Items can't be taken off, except with a **Grimy herb sack** (a rare drop that empties one unit). Selling a unit returns its items.
- When three copies merge, the new unit takes their items. Two loose components combine only when a player puts them together, so a second loose component goes to the inventory, like everything that doesn't fit.
- The inventory has **10** slots. Items are never lost: drops, sales and merges may push it past 10. Only the sack is refused when its items wouldn't fit.
- Combine by putting a component on a component, or on a unit that holds one. Components combine in the inventory at any time.
- Bench units can be given items during a fight, fielded ones only between fights.

| Component | ID | Stat |
|---|---|---|
| Dragon dagger | `dragon_dagger` | +12 attack damage |
| Bow string | `bow_string` | +12% attack speed |
| Rune kiteshield | `rune_kiteshield` | +22 armor |
| Mystic robe top | `mystic_robe_top` | +22 magic resist |
| Shark | `shark` | +180 health |
| Staff of air | `staff_of_air` | +12% spell power |
| Prayer potion | `prayer_potion` | +12 starting mana |
| Amulet of glory | `amulet_of_glory` | +12% critical chance |

| Recipe | Item | ID | Effect |
|---|---|---|---|
| Dragon dagger + Dragon dagger | Armadyl godsword | `armadyl_godsword` | Every 4th attack deals 225% damage. |
| Dragon dagger + Bow string | Abyssal whip | `abyssal_whip` | Each attack on the same target adds 5% attack speed, up to 8 times. |
| Dragon dagger + Rune kiteshield | Bandos godsword | `bandos_godsword` | Attacks lower the target's armor by 6 for 4 s, up to 5 times. |
| Dragon dagger + Mystic robe top | Voidwaker | `voidwaker` | Every 3rd attack also deals 70% of attack damage as magic damage that ignores magic resist. |
| Dragon dagger + Shark | Dharok's greataxe | `dharoks_greataxe` | The lower the holder's health, the harder its attacks hit, up to 90% more. |
| Dragon dagger + Staff of air | Staff of the dead | `staff_of_the_dead` | After casting, the holder takes 25% less damage for 3 s. |
| Dragon dagger + Prayer potion | Saradomin godsword | `saradomin_godsword` | Every 5th attack heals the holder for 8% of its max health and restores 15 mana. |
| Dragon dagger + Amulet of glory | Osmumten's fang | `osmumtens_fang` | The holder's critical hits ignore 60% of the target's armor and deal 40% more damage. |
| Bow string + Bow string | Toxic blowpipe | `toxic_blowpipe` | Attacks have a 25% chance to envenom for 6 s: 12 damage each second, and more every second. |
| Bow string + Rune kiteshield | Crystal bow | `crystal_bow` | Every 4 s of fighting gives 3.8% attack speed and 5 armor, up to 6 times. |
| Bow string + Mystic robe top | Twisted bow | `twisted_bow` | Attacks deal 0.8% more damage for each point of the target's magic resist, up to 60%. |
| Bow string + Shark | Berserker ring | `berserker_ring` | Below 50% health the holder attacks 35% faster. |
| Bow string + Staff of air | Harmonised nightmare staff | `harmonised_staff` | Casting gives 30% attack speed for 4 s. |
| Bow string + Prayer potion | Eldritch nightmare staff | `eldritch_staff` | Attacks restore 4 extra mana. |
| Bow string + Amulet of glory | Zaryte crossbow | `zaryte_crossbow` | Critical hits fire a second bolt at another enemy for 60% of the damage. |
| Rune kiteshield + Rune kiteshield | Dinh's bulwark | `dinhs_bulwark` | The holder takes 22% less damage from enemies that aren't next to it. |
| Rune kiteshield + Mystic robe top | Justiciar armour | `justiciar_armour` | The holder takes 12% less damage from everything. |
| Rune kiteshield + Shark | Torag's hammers | `torags_hammers` | Attacks slow the target's attacks by 22% for 3 s. |
| Rune kiteshield + Staff of air | Arcane spirit shield | `arcane_spirit_shield` | Casting gives the holder a shield of 15% of its max health for 4 s. |
| Rune kiteshield + Prayer potion | Elysian spirit shield | `elysian_spirit_shield` | 70% of the hits the holder takes are reduced by 20%. |
| Rune kiteshield + Amulet of glory | Verac's flail | `veracs_flail` | 25% of attacks go straight through armor and shields. |
| Mystic robe top + Mystic robe top | Spectral spirit shield | `spectral_spirit_shield` | Taking magic damage restores 8 mana. |
| Mystic robe top + Shark | Guthan's warspear | `guthans_warspear` | 35% of attacks heal the holder for all the damage they deal. |
| Mystic robe top + Staff of air | Ancestral robes | `ancestral_robes` | Allies next to the holder have 25% more spell power. |
| Mystic robe top + Prayer potion | Ring of life | `ring_of_life` | Once per fight, below 35% health: the holder teleports back to where it started and can't be attacked for 2 s. |
| Mystic robe top + Amulet of glory | Serpentine helm | `serpentine_helm` | Enemies next to the holder that attack it have a 60% chance to be envenomed for 6 s: 20 damage each second, and more every second. |
| Shark + Shark | Saradomin brew | `saradomin_brew` | The holder restores 2% of its max health each second. |
| Shark + Staff of air | Sanguinesti staff | `sanguinesti_staff` | The holder's ability damage heals it for 30%. |
| Shark + Prayer potion | Phoenix necklace | `phoenix_necklace` | Once per fight, below 20% health: the holder heals 30% of its max health. |
| Shark + Amulet of glory | Amulet of blood fury | `amulet_of_blood_fury` | Attacks have a 40% chance to heal the holder for 70% of their damage. |
| Staff of air + Staff of air | Tumeken's shadow | `tumekens_shadow` | All of the holder's spell power counts for 80% more. |
| Staff of air + Prayer potion | Kodai wand | `kodai_wand` | Each cast has a 22% chance to cost no mana. |
| Staff of air + Amulet of glory | Tome of fire | `tome_of_fire` | The holder's ability can deal critical hits, and burns for 28 damage each second for 3 s. |
| Prayer potion + Prayer potion | Super restore | `super_restore` | The holder restores 3 mana each second. |
| Prayer potion + Amulet of glory | Occult necklace | `occult_necklace` | After each cast the holder's ability deals 20% more damage for the rest of the fight, up to 5 times. |
| Amulet of glory + Amulet of glory | Scythe of Vitur | `scythe_of_vitur` | Attacks also hit up to two enemies beside the target, for 60% and 30% of the damage. |

**God symbols** (`symbol_of_<god>`, +120 health) give their holder that god's domain. A unit can't wear the symbol of a domain it already has, or the same symbol twice. They come from monster rounds from stage 4 and the God symbol favor.

### Where items come from

| Source | What |
|---|---|
| Monster rounds | 1-1: 1 component · 1-2: an extra · 1-3: 1 component · 2-6, 4-6: 1 component and an extra · later: 2 and an extra. Won or lost, the same number for everyone |
| Bosses | 3-6: 2 components, a unit, gold · 5-6: 1 component, 1 of 3 finished items, a unit, gold · 7-6: 2 components, 1 of 4 finished items, a unit, gold. Slaying the boss adds a component (7-6: a finished item) and gold |
| The extra | Rolled once for the lobby: 3 gold, a unit, a component, a herb sack, or (stage 4+) a god symbol |
| Grand Exchange | One pick a stage |
| Favors | Rune pack, Master smith, God symbol, Full set, Heroic |

Without favors that is 4 to 5 finished items at the end of stage 3 and 6 to 7 in stage 5. A player's components come from a bag with two of each, so nobody gets five of the same.

**Grand Exchange:** before the planning of 2-4, 3-4, 4-4 and so on, the players pick in pairs from a shared row of 9, the lowest health first (ties are random). Each offer is an item with a cheap unit. Components until stage 3, finished items from stage 4. Who doesn't choose in time gets a random offer. Units on offer come out of the shared pool; what is left goes back.

**Data:** `data/items.json` (items; `good_on` says who can use it: fighter, caster, tank; bots use it and the UI may show it) and `data/loot.json` (drops, exchange). A round there can give `components`, `combined`, `choose` (pick one of so many finished items), `gold`, `units` (with `unit_min_cost`, `unit_max_cost`) and `extra`, and `slain` adds to it for whoever won the fight. One class per effect in `sim/Pantheon.Sim/Items`, registered in `ItemRegistry`, built on the same hooks as traits. Every effect goes through `CombatSim`, so it appears in the event log.

**Pictures:** `item.<id>` and `favor.<id>` in `tools/osrs-export/skin.ron`, written to `StreamingAssets/osrs/icons/item.<id>.png` and `favor.<id>.png` (36 x 32, transparent). The symbols use the five god books, the herb sack the OSRS herb sack. The game must run without them.

## Divine favors (pick 1 of 3)

Offered at **2-2, 3-2 and 4-2** (2-1 belongs to the champion). One reroll per game. Everyone is offered the same tier in a round. Never a dead pick: a favor that needs something is only offered to players who can use it (a drill needs two different units of the class, God's whisper a god power that isn't stronger yet, Elite guard stage 3). A player who doesn't pick gets the first.

| Round | Steel | Rune | Dragon |
|---|---|---|---|
| 2-2 | 50% | 40% | 10% |
| 3-2 | 25% | 50% | 25% |
| 4-2 | 10% | 50% | 40% |

| Tier | Favor | ID | What it does |
|---|---|---|---|
| Steel | Coin pouch | `coin_pouch` | Gain 9 gold now. |
| Steel | Bank interest | `bank_interest` | Gain 8 gold now. You can earn 2 more interest each round. |
| Steel | Stocked shop | `stocked_shop` | Your next 8 rerolls are free. |
| Steel | Rune pack | `rune_pack` | Get a component and 4 gold now, and another component at the start of the next stage. |
| Steel | Iron rations | `iron_rations` | Restore 5 health after every round you win. Not offered in the campaign. |
| Steel | Front line | `front_line` | Units in your front row have 20 more armor and 20 more magic resist. |
| Steel | Back line | `back_line` | Units in your back row attack 15% faster. |
| Steel | Student of war | `student_of_war` | Gain 12 XP now. |
| Steel | Loyal band | `loyal_band` | Your champion and followers have 450 more health. |
| Steel | Small but quick | `small_but_quick` | Your units that cost 2 or less attack 26% faster. |
| Rune | Knight drill, Brute drill, ... (one per class) | `drill_<class>` | Your Knights count as 1 more. Gain 5 gold now (Rogue drill: 8). |
| Rune | God's whisper | `gods_whisper` | The power of your patron god is stronger. Gain 9 gold. |
| Rune | Master smith | `master_smith` | Choose 1 of 4 finished items. |
| Rune | Double Slayer points | `double_slayer_points` | Your champion gains 10 Renown now. |
| Rune | Blood money | `blood_money` | Gain 1 gold for every 2 enemies your units kill. |
| Rune | Redemption | `second_wind` | The first time one of your units dies in a fight, the others heal 25% of their max health. |
| Rune | Prayer group | `prayer_group` | Whenever one of your units casts, your weakest unit heals 4.5% of its max health. |
| Rune | Heavy hitters | `heavy_hitters` | Your slow units (0.6 attacks per second or less) deal 20% more damage. |
| Dragon | God symbol | `god_symbol` | Choose 1 of 3 god symbols. Its holder also counts for that god's domain. Gain 12 gold. |
| Dragon | Full set | `full_set` | Get 3 components and a grimy herb sack. |
| Dragon | Extra slot | `extra_slot` | You can field 1 more unit. |
| Dragon | Heroic | `heroic` | Your champion has 250 more health and can hold a 4th item. Choose 1 of 4 finished items. |
| Dragon | Wrath | `wrath` | The power of your patron god is stronger and works twice. |
| Dragon | Elite guard | `elite_guard` | Your units that cost 4 or more have 250 more health and deal 15% more damage. |
| Dragon | Three of a kind | `three_of_a_kind` | Get a 2-star unit that costs 3, and 4 gold. |

**Data:** `data/favors.json`; one class per effect in `GameLoop/Favors.cs` (`FavorRegistry`), fight effects in `Traits/FavorEffects.cs`.

## Other match systems

| System | Rule |
|---|---|
| Shop lock | Built. Keeps the shop for the next round; bought slots refill, then the lock opens again |
| Scouting | Data built (`state.players`). Click a player to see their board, items, traits, favors and bench count |
| Fight report | Data built (`combat.report`). Damage dealt by type, taken, shielded, healed and kills per unit |
| Streak and interest display | Data built (`next_income`). The HUD says what next round pays and why |
| Sudden death | Exists; show a warning at 25 s |
| Move any time | Bench and inventory stay usable during a fight; board changes wait for planning |
| Quick keys | D reroll, F buy XP, E sell, W field/bench, Space ready |

## Protocol

Everything here is added to the existing messages; nothing was renamed or removed. Item and favor names and texts come from `/data` through `Describe.Item`, `Describe.Stats` (the stat line) and `Describe.Favor`.

### Client to server
Answered with `ack` as usual.

| Message | Fields | When |
|---|---|---|
| `equip` | `item` (index in `inventory`), `unit` (instance id) | planning, exchange, combat |
| `combine` | `a`, `b` (indexes in `inventory`) | planning, exchange, combat |
| `use_sack` | `unit` | planning, exchange, combat. `equip` with the sack does the same |
| `pick_favor` | `id` | planning |
| `reroll_favors` | | planning |
| `pick_item` | `id` (one of `item_offer`) | planning |
| `lock` | `locked` (bool) | planning |
| `exchange_pick` | `slot` (index in `slots`) | phase `exchange`, on your turn |

Indexes shift after every change: use those of the latest `state`. New error codes: `item_slots_full`, `not_combinable`, `already_has_domain`, `unit_is_fighting` (fielded unit during a fight), `no_sack`, `nothing_to_take_off`, `inventory_full`, `not_your_turn`, `already_taken`, `no_reroll_left`.

### State
`state.you` adds:

| Field | Meaning |
|---|---|
| `inventory`, `inventory_slots` | Item ids in order; the normal size (10). The list can be longer |
| `units[].items`, `units[].item_slots` | Item ids it holds; how many it can hold (3, or 4 for a Heroic champion) |
| `favors`, `favor_offer`, `favor_rerolls` | Favors owned; the ids to choose from now (empty: nothing to choose); rerolls left |
| `item_offer` | Items to choose 1 from (Master smith, God symbol, Heroic); empty if none. A second offer follows when the first is taken |
| `free_rerolls`, `shop_locked` | The next rerolls that cost nothing; the lock |
| `god_power_tier` | 1 normal, 2 stronger. Pass it to `Describe.Power(god, tier)` |
| `next_income` | `base`, `interest`, `interest_max`, `streak`: what the next round pays if nothing changes |
| `traits` | `[[id, count], ...]` of the board, symbols and drills included. Use this instead of counting in the client |

Each entry of `state.players` (scouting) adds `board_units` (`unit`, `star`, `col`, `row`, `items`), `bench_count`, `favors`, `traits`. Inventories, shops and offers of others are never sent.

The state sent when planning ends already belongs to the next round: while the fight plays it holds the loot and the new inventory. Hold new items back until the fight is over, or show them from `round_result.loot`.

### Grand Exchange
A new phase `exchange` comes before `planning` in rounds 2-4, 3-4, ... A `phase` message is sent at the start of every turn with that turn's `ms_left`. `ready` doesn't shorten it.

`exchange`: `done`, `turn`, `ms_left`, `groups` (seats per turn, in order), `waiting` (seats still to choose this turn), `slots` (`item`, `unit` or null, `taken_by` seat or null). Sent at the start of every turn and after every pick, and once more with `done: true` before planning starts.

### Results
- `round_result.loot`: `[{seat, gold, unit, units, items, slain, choice}]` for monster rounds. `unit` is the first of `units`, or null; `slain`: beat the boss; `choice`: an `item_offer` follows when planning begins.
- `combat.report`: one entry per unit: `id` (as in the event log), `team`, `unit`, `star`, `physical`, `magic`, `true` (damage dealt by type), `taken`, `shielded`, `healed`, `kills`. It comes with the fight, so show it after the playback, or count along from the events.

### New combat events

| Event | Fields | Meaning |
|---|---|---|
| `item_proc` | `src` holder, `dst` if it has a target, `ability` item id | An item did something worth showing |
| `mana` | `dst`, `amount`, `ability` | Mana from an item |
| `spawn` | adds `items` | What the unit carries |

Damage, heals, shields and statuses from items and favors carry the item or favor id where an ability id would be. New statuses: `venom` (damage that grows every second) and `untargetable` (Ring of life; it comes with a `leap` back to the start). Second wind shows as a `trait_proc` with `trait: second_wind`.

### Timing (`LobbyOptions`)

| Option | Default | Meaning |
|---|---|---|
| `FavorMs` | 10000 | Extra planning time in a favor round |
| `ExchangeTurnMs` | 14000 | A turn with a human in it |
| `ExchangeBotMinMs`, `ExchangeBotTurnMs` | 2500, 5500 | A bot chooses somewhere between these; a turn of only bots is over when the slowest has |

## Order of work
1. Done: items, favors, Grand Exchange, shop lock, report, scouting data, bots, pictures. 2. The UI for all of it, and the quick keys.
