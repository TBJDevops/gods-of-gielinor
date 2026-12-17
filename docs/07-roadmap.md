# Roadmap

Solo project. Milestones are in order; each one ends with something playable or measurable.
No dates are set yet: track actual time per milestone and use it to estimate the next.

## M0 — Design on paper  ✅ (first pass)
- [x] Game design overview, traits, roster, economy, architecture, art docs
- [ ] Turn the rest of the roster and numbers into `/data/*.json` (M1 added the 12 Saradomin and Zamorak units and all trait breakpoints)

## M1 — Simulation core (no graphics)  ✅
Goal: two fixed boards fight in a console window and print an event log.
- [x] `Pantheon.sln` with `Pantheon.Sim` (netstandard2.1), `Pantheon.Sim.Tests` (xUnit), `tools/Pantheon.Demo`
- [x] Data loading from `/data` + validation tests (dependency-free JSON reader that rejects non-integers)
- [x] Seeded RNG (PCG32, checked against the reference output), integer math helpers
- [x] Hex grid, BFS pathfinding, targeting
- [x] Combat tick loop: move, attack, mana, cast, shields, statuses, death, sudden death; event log
- [x] 12 units with abilities (6 Saradomin, 6 Zamorak) + Holy Light, Chaos, Knight, Brute, Ranger, Rogue traits
- [x] Golden-replay test (same seed + boards → same log)

Carried over from M1:
- [x] **Balance:** the all-Saradomin sample board beat the all-Zamorak board in 999 of 1000 seeds. Fixed in M2 (see below).
- [ ] Knight 6 shield wall (no M1 board can reach 6 Knights)
- [ ] Cast times and projectile travel (M1 abilities and attacks resolve instantly)

## M2 — Full game loop with bots (still no graphics)  ✅
Goal: 8 bots play a full game to completion in the console.
- [x] Shop rolls (cost odds + source weights), shared/private pools, rerolls
- [x] Gold, interest, streaks, XP, levels, star-ups, bench
- [x] Rounds, PvE rounds, matchmaking (no rematches, ghost for odd players), player damage, elimination
- [x] Champion Offering, Renown, ascension, follower unlocks (Vannaka + 6 followers, 4 SlayerTasks)
- [x] Basic bot AI (uses only the public game API)
- [x] `Pantheon.BalanceRunner`: run N games in parallel, output CSVs + summary
- [x] First balance pass: Holy Light nerfed, Chaos buffed (sample fight now 502–498); Renown thresholds raised to 8 / 20

Carried over from M2:
- [ ] Patron gap in bot games: Zamorak players average 4.4 against Saradomin's 4.6. Weakest units on final boards: Saradomin Priest, Saradomin Ranger, Starlight, Turael.
- [ ] No neutral units yet, so their 15–30% shop share goes to the other sources
- [ ] Not built yet: patron god powers, relics, Divine Favors, shop lock, Vannaka's Master-tier team buff
- [ ] Bots are simple (fixed level curve, no positioning against the opponent): treat runner results as rough

## M3 — Server + Unity client skeleton (placeholder art)  ✅
Goal: you play a full game against 7 bots in Unity, with capsules for units.
- [x] `Pantheon.Server`: WebSocket, lobbies, intents, in-process mode for single-player (full snapshots instead of deltas; see [05-architecture.md](05-architecture.md))
- [x] Unity 6 project (6000.3 LTS), URP, sim DLL and `/data` copied by a post-build step
- [x] Board, drag-and-drop, shop/bench/trait UI (UI Toolkit)
- [x] Combat playback from event logs
- [x] `UnitCatalog` with placeholder fallback
- [x] Autopilot smoke test: the built player plays itself (`-autoplay`) and saves screenshots

Carried over from M3:
- Reconnect to a running game (today a bot takes the seat for good).
- Combat playback is plain: no mana bars.
- No scouting view of other boards, no shop lock.
- The bench can't be reordered (dropping on the bench only moves a unit off the board).

**Now:** the expansion in [08-expansion-plan.md](08-expansion-plan.md) pulls the content of M6 and the backend of M5 forward, and adds items, favors and a campaign.

## M4 — Vertical slice (Gielinor)
Goal: answer "is this fun?" with the real look.
- [x] Move from Greek mythology to Gielinor: data, code, tests, docs (rules and numbers unchanged)
- [x] OSRS models and animations for all 25 units, spell graphics, projectiles, hitsplats
- [x] OSRS interface, unit info on hover, shop pictures
- [x] 7 boards, unlocked with points earned in games
- [x] Visual pass: wider board, monsters at their own size, combat and board effects, redrawn interface
- [x] Sound effects and music
- [x] Cost 4–5 units for Saradomin and Zamorak (Growler, Zilyana, Balfrug, K'ril) and 4 neutrals
- [x] Items and favors ([11-items-and-favors.md](11-items-and-favors.md))
- [ ] Playtest with 3–5 people; write down what's fun and what isn't
- **Decision gate:** continue, change the design, or cut scope.

## M5 — Online multiplayer
- [x] Quick match, friends, parties, chat, ranks and leaderboards; many games on one host ([15-multiplayer.md](15-multiplayer.md))
- [x] Installer that updates itself; browser version for phones and tablets ([16-browser.md](16-browser.md)); website
- [ ] Put it online: GitHub, Railway, the website's host (the user's accounts)
- [ ] Try it on real phones and tablets
- [x] Bot backfill for empty seats
- [x] Reconnect, disconnect handling (bot takeover)
- [x] Simple accounts; move points and unlocked boards from the player's computer to the server
- [x] Basic anti-cheat by design (server-authoritative), rate limiting on intents

## M6 — MVP content complete
- [ ] All 4 gods (Saradomin, Bandos, Zaros, Zamorak), 8 neutrals, 6 champions × 6 followers: all 82 units with art
- [x] Single-player campaign, 5 storylines ([12-campaign.md](12-campaign.md))
- [x] All PvE rounds
- [x] 4 boards (there are 7)
- [ ] Balance passes with the balance runner + playtests
  - 2026-12-17, from 10,000 bot games: champions reach their tiers closer together (uneven champion fights 16% → 11%), early beasts and the top trait steps weaker, ignored units, traits and favors stronger, Holy Light (6) now clearly better than (4) (its lightning no longer gets weaker at six), Dharok, his followers, Starlight and the Knight of Saradomin trimmed to pay for it, the 4-unit steps of Chaos, Tempest, Knight and Undead made worth their units. Still off: Saradomin with Dharok (3.94) against Saradomin with Vannaka (4.92), a champion one tier ahead still wins about 90% of fights, early beasts still strong for their cost, Callisto and Bouncer weak, `winged` (2) does almost nothing.
- [ ] Tutorial / first-game guidance

## M7 — Release: on hold
A Steam release with monetisation doesn't fit a game made of Jagex's assets. Decide this after M4: either a free fan release within the written permission, or a theme of our own (the Greek version is kept).

## After launch
Seasons: [19-seasons.md](19-seasons.md). Smaller things:
- Guthix with champions
- Third follower per champion tier (9 per champion)
- More boards
