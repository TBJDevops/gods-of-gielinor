using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.GameLoop
{
    public enum GamePhase { PatronPick, Planning, Finished }

    /// <summary>Why an action was refused. The server will send these back to clients as reason codes.</summary>
    public enum ActionError
    {
        None,
        WrongPhase,
        UnknownPlayer,
        PlayerEliminated,
        UnknownGod,
        AlreadyChosen,
        NotOffered,
        InvalidSlot,
        NotEnoughGold,
        BenchFull,
        BoardFull,
        UnknownUnit,
        CannotSellHero,
        CannotBenchHero,
        OutOfBounds,
        MaxLevel,
        UnknownArena,
        /// <summary>Campaign: there is no shop this round.</summary>
        ShopClosed,
        ItemSlotsFull,
        NotCombinable,
        AlreadyHasDomain,
        UnitIsFighting,
        NoSack,
        NothingToTakeOff,
        InventoryFull,
        NotYourTurn,
        AlreadyTaken,
        NoRerollLeft,
    }

    /// <summary>One fight in a round, for logs and tests.</summary>
    public sealed class FightRecord
    {
        public int PlayerA;
        /// <summary>Opponent player, or -1 for a PvE round.</summary>
        public int PlayerB;
        /// <summary>True if PlayerB's board was a ghost copy (PlayerB is not affected).</summary>
        public bool Ghost;
        /// <summary>Winning player id, -1 for PvE monsters, -2 for a draw.</summary>
        public int Winner;
        public int DamageToA;
        public int DamageToB;
        public int Ticks;
        /// <summary>Which combat team PlayerA was (PlayerB, or the monsters, is the other).</summary>
        public int TeamOfA;
        /// <summary>The full combat, including its event log (sent to clients for playback).</summary>
        public CombatResult? Result;
    }

    public sealed class RoundRecord
    {
        public string Round = "";
        public bool Pve;
        /// <summary>The boss of a boss round.</summary>
        public string? Boss;
        public List<FightRecord> Fights = new List<FightRecord>();
        public List<int> Eliminated = new List<int>();
        /// <summary>Monster rounds: what each player got.</summary>
        public List<LootRecord> Loot = new List<LootRecord>();
    }

    /// <summary>
    /// One lobby's full game: patron pick, planning (shop, XP, board), combat, damage, elimination.
    /// Deterministic for a given seed and the same sequence of player actions.
    /// All player input goes through the public action methods, which validate and return an <see cref="ActionError"/>.
    /// </summary>
    public sealed partial class Game
    {
        public GameData Data { get; }
        public EconomyConfig Econ { get; }
        public GamePhase Phase { get; private set; } = GamePhase.PatronPick;
        public int Stage { get; private set; } = 1;
        public int RoundInStage { get; private set; } = 1;
        /// <summary>1-based count of rounds started.</summary>
        public int RoundNumber { get; private set; }
        public string RoundName => Script?.RoundName ?? $"{Stage}-{RoundInStage}";
        public bool IsPveRound => Script != null || Stage == 1 || RoundInStage == Econ.RoundsPerStage;
        public IReadOnlyList<Player> Players => _players;
        public List<RoundRecord> History { get; } = new List<RoundRecord>();
        /// <summary>The factions in this game, by id: drawn from the seed, known to everyone from the start. Only their units are in the pool.</summary>
        public IReadOnlyList<string> ActiveFactions { get; }

        /// <summary>A campaign chapter's own rounds and rules; null in a normal game.</summary>
        public GameScript? Script { get; }

        private readonly List<Player> _players = new List<Player>();
        private readonly Pcg32 _rng;
        internal Pcg32 Rng => _rng;
        /// <summary>Shared lobby pool: copies left per unit, indexed by UnitDef.Index (0 for non-shop units).</summary>
        private readonly int[] _pool;
        private int _nextInstanceId = 1;

        public Game(GameData data, ulong seed, int? playerCount = null, GameScript? script = null)
        {
            Data = data;
            Script = script;
            Econ = script?.Economy ?? data.Economy ?? throw new InvalidOperationException("economy.json is not loaded");
            if (data.Pve == null) throw new InvalidOperationException("pve.json is not loaded");
            _rng = new Pcg32(seed, 7);
            ActiveFactions = DrawFactions(data, seed, Econ.FactionsPerGame);
            _pool = new int[data.Units.Count];
            foreach (var u in data.Units)
                if (u.Category == UnitCategory.God || u.Category == UnitCategory.Neutral && (u.Faction == null || ActiveFactions.Contains(u.Faction)))
                    _pool[u.Index] = Econ.PoolCopies[u.Cost - 1];
            int n = playerCount ?? Econ.Players;
            for (int i = 0; i < n; i++)
                _players.Add(new Player { Id = i, Hp = Econ.StartHp, FavorRerolls = data.Favors.Rerolls, Shop = new UnitDef?[Econ.ShopSize] });
        }

        /// <summary>Draws this game's factions with a random stream of their own, so the rest of the game rolls the same with or without them.</summary>
        private static List<string> DrawFactions(GameData data, ulong seed, int count)
        {
            var rng = new Pcg32(seed, 13);
            var all = data.Factions();
            while (all.Count > count) all.RemoveAt(rng.NextInt(all.Count));
            return all;
        }

        /// <summary>Copies of a unit left in the shared pool (for tests and UI).</summary>
        public int PoolCount(string unitId) => _pool[Data.Unit(unitId).Index];

        public IEnumerable<Player> AlivePlayers => _players.Where(p => p.Alive);

        // =====================================================================
        // Patron pick
        // =====================================================================

        public ActionError PickPatron(int playerId, string god)
        {
            if (Phase != GamePhase.PatronPick) return ActionError.WrongPhase;
            var p = Get(playerId, out var err);
            if (p == null) return err;
            if (p.Patron != null) return ActionError.AlreadyChosen;
            if (!Data.PlayableGods().Contains(god)) return ActionError.UnknownGod;
            p.Patron = god;
            return ActionError.None;
        }

        /// <summary>Ends the patron pick (players who didn't pick get a random god) and starts round 1-1.</summary>
        public void StartGame()
        {
            if (Phase != GamePhase.PatronPick) throw new InvalidOperationException("Game already started");
            var gods = Data.PlayableGods();
            foreach (var p in _players)
                if (p.Patron == null) p.Patron = gods[_rng.NextInt(gods.Count)];
            Phase = GamePhase.Planning;
            Script?.OnStart(this);
            StartPlanning();
        }

        // =====================================================================
        // Planning actions
        // =====================================================================

        public ActionError Buy(int playerId, int shopSlot)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (!ShopOpen) return ActionError.ShopClosed;
            if (shopSlot < 0 || shopSlot >= p.Shop.Length || p.Shop[shopSlot] == null) return ActionError.InvalidSlot;
            var def = p.Shop[shopSlot]!;
            if (p.Gold < def.Cost) return ActionError.NotEnoughGold;
            bool completesStarUp = p.Units.Count(u => !u.IsFixed && u.Def == def && u.Star == 1) >= 2;
            if (p.BenchCount >= Econ.BenchSize && !completesStarUp) return ActionError.BenchFull;

            p.Gold -= def.Cost;
            p.Shop[shopSlot] = null; // the copy left the pool when the shop was rolled
            var unit = new OwnedUnit(_nextInstanceId++, def) { BenchSlot = FreeBenchSlot(p) };
            p.Units.Add(unit);
            CombineCopies(p);
            return ActionError.None;
        }

        public ActionError Sell(int playerId, int instanceId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var u = p.Find(instanceId);
            if (u == null) return ActionError.UnknownUnit;
            if (u.IsFixed) return ActionError.CannotSellHero;
            if (BoardLocked && u.OnBoard) return ActionError.UnitIsFighting;
            p.Gold += SellValue(u);
            ReturnToPool(p, u.Def, u.Copies);
            TakeItemsBack(p, u);
            p.Units.Remove(u);
            Script?.OnSold(p);
            return ActionError.None;
        }

        public static int SellValue(OwnedUnit u) => u.Star == 1 ? u.Def.Cost : u.Copies * u.Def.Cost - 1;

        public ActionError Reroll(int playerId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (!ShopOpen) return ActionError.ShopClosed;
            if (p.FreeRerolls > 0) p.FreeRerolls--;
            else if (p.Gold < Econ.RerollCost) return ActionError.NotEnoughGold;
            else
            {
                p.Gold -= Econ.RerollCost;
                Script?.OnPaidReroll(p);
            }
            RefreshShop(p);
            return ActionError.None;
        }

        public ActionError BuyXp(int playerId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (p.Level >= Econ.MaxLevel) return ActionError.MaxLevel;
            if (p.Gold < Econ.XpCost) return ActionError.NotEnoughGold;
            p.Gold -= Econ.XpCost;
            AddXp(p, Econ.XpPerBuy);
            return ActionError.None;
        }

        /// <summary>Puts a unit on the board at (col, row) in the player's coordinates. Swaps with a unit already there.</summary>
        public ActionError PlaceOnBoard(int playerId, int instanceId, int col, int row)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var u = p.Find(instanceId);
            if (u == null) return ActionError.UnknownUnit;
            if (col < 0 || col >= Board<object>.Cols || row < 0 || row >= Board<object>.RowsPerTeam || !CellOpen(col, row)) return ActionError.OutOfBounds;
            var occupant = p.AtBoard(col, row);
            if (occupant == u) return ActionError.None;

            if (!u.OnBoard && occupant == null && p.BoardCount >= p.BoardSlots) return ActionError.BoardFull;
            if (occupant != null)
            {
                if (u.OnBoard) { occupant.Col = u.Col; occupant.Row = u.Row; }
                else
                {
                    if (occupant.IsFixed) return ActionError.CannotBenchHero;
                    occupant.OnBoard = false;
                    occupant.BenchSlot = u.BenchSlot;
                }
            }
            u.OnBoard = true;
            u.BenchSlot = -1;
            u.Col = col;
            u.Row = row;
            return ActionError.None;
        }

        /// <summary>Puts a unit on the bench, or moves it there. Changes places with a benched unit already in that slot.</summary>
        /// <param name="slot">-1 = the first free one.</param>
        public ActionError MoveToBench(int playerId, int instanceId, int slot = -1)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var u = p.Find(instanceId);
            if (u == null) return ActionError.UnknownUnit;
            if (slot < -1 || slot >= Econ.BenchSize) return ActionError.InvalidSlot;
            var there = slot < 0 ? null : p.Units.FirstOrDefault(o => !o.OnBoard && o.BenchSlot == slot);
            if (!u.OnBoard)
            {
                if (slot < 0) return ActionError.None;
                if (there != null) there.BenchSlot = u.BenchSlot;
                u.BenchSlot = slot;
                return ActionError.None;
            }
            if (BoardLocked) return ActionError.UnitIsFighting;
            if (u.IsFixed) return ActionError.CannotBenchHero;
            if (p.BenchCount >= Econ.BenchSize) return ActionError.BenchFull;
            u.OnBoard = false;
            u.BenchSlot = slot >= 0 && there == null ? slot : FreeBenchSlot(p);
            return ActionError.None;
        }

        public ActionError PickChampion(int playerId, string championId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (p.Champion != null) return ActionError.AlreadyChosen;
            if (!p.ChampionOffer.Contains(championId)) return ActionError.NotOffered;
            ChooseChampion(p, Data.Champion(championId));
            return ActionError.None;
        }

        // =====================================================================
        // Round flow
        // =====================================================================

        /// <summary>The monsters of this round, the same for everyone; null if it isn't a monster round (or a story brings its own).</summary>
        public PveGroup? Monsters { get; private set; }

        /// <summary>The fights of this round are over and <see cref="NextRound"/> hasn't begun the next one yet. Players can still use the shop
        /// and the bench: it is this round's shop, and this round's gold.</summary>
        public bool RoundOver { get; private set; }

        /// <summary>Ends planning and goes straight on to the next round, for games nobody watches.</summary>
        public RoundRecord EndPlanning()
        {
            var record = Fight();
            NextRound();
            return record;
        }

        /// <summary>Begins the next round, after <see cref="Fight"/>: income, experience, a fresh shop, offers. Does nothing once the game is over.</summary>
        public void NextRound()
        {
            if (!RoundOver) return;
            RoundOver = false;
            if (Script == null) AdvanceRound();
            StartPlanning();
        }

        /// <summary>Ends planning: resolves any open choices, runs every combat and applies the results.</summary>
        public RoundRecord Fight()
        {
            if (RoundOver) throw new InvalidOperationException("This round has been fought");
            if (Phase != GamePhase.Planning) throw new InvalidOperationException("Not in planning");

            while (Exchange != null) EndExchangeTurn();
            // Anyone who didn't choose a champion gets the first one offered.
            foreach (var p in AlivePlayers.ToList())
                if (p.Champion == null && p.ChampionOffer.Count > 0) ChooseChampion(p, Data.Champion(p.ChampionOffer[0]));
            foreach (var p in AlivePlayers) ResolveFavors(p);
            var goldBefore = _players.Select(p => p.Gold).ToArray();

            var record = new RoundRecord { Round = RoundName, Pve = IsPveRound };
            if (Script != null)
            {
                foreach (var p in AlivePlayers.ToList()) record.Fights.Add(FightScripted(p, Script));
                if (Script.Loot != null) record.Loot.Add(Script.Loot);
            }
            else if (Monsters != null)
            {
                record.Boss = Monsters.Boss;
                foreach (var p in AlivePlayers.ToList()) record.Fights.Add(FightPve(p, Monsters));
            }
            else
                foreach (var (a, b, ghost) in Matchmake()) record.Fights.Add(FightPvp(a, b, ghost));

            if (record.Pve && Script == null) DropLoot(record);
            if (Script == null) EliminateDefeated(record);
            // What the fights paid arrives with the next round, not in the middle of the fight.
            for (int i = 0; i < _players.Count; i++)
            {
                int won = _players[i].Gold - goldBefore[i];
                if (won > 0) { _players[i].Gold -= won; _players[i].PendingGold += won; }
            }
            // Only the latest round keeps its combat logs (they're large; clients have already received older ones).
            if (History.Count > 0) foreach (var f in History[History.Count - 1].Fights) f.Result = null;
            History.Add(record);

            if (Script != null)
            {
                if (Script.Finished) FinishGame();
                else RoundOver = true;
                return record;
            }
            if (AlivePlayers.Count() <= 1 || Stage >= Econ.MaxStage && RoundInStage >= Econ.RoundsPerStage)
            {
                FinishGame();
                return record;
            }
            RoundOver = true;
            return record;
        }

        private void AdvanceRound()
        {
            RoundInStage++;
            int roundsThisStage = Stage == 1 ? Econ.Stage1Rounds : Econ.RoundsPerStage;
            if (RoundInStage > roundsThisStage)
            {
                Stage++;
                RoundInStage = 1;
            }
        }

        private void StartPlanning()
        {
            RoundNumber++;
            if (Script != null)
            {
                Stage = Script.Stage;
                RoundInStage = Script.RoundInStage;
                Script.OnPlanning(this);
            }
            Monsters = null;
            if (Script == null && IsPveRound)
            {
                var variants = Data.Pve!.ForRound(RoundName);
                Monsters = variants[_rng.NextInt(variants.Count)];
            }
            foreach (var p in AlivePlayers)
            {
                p.Gold += p.PendingGold;
                p.PendingGold = 0;
                int income;
                if (Script != null) income = Script.Income(this, p);
                else if (RoundNumber <= Econ.FirstRoundsIncome.Length) income = Econ.FirstRoundsIncome[RoundNumber - 1];
                else income = Econ.BaseIncome + Interest(p) + StreakBonus(Math.Max(p.WinStreak, p.LossStreak));
                p.Gold += income;
                if (RoundNumber > 1) AddXp(p, Econ.PassiveXp);
                if (p.ShopLocked) FillShop(p);
                else RefreshShop(p);
                p.ShopLocked = false;

                if (Script == null && p.Champion == null && Stage >= Econ.ChampionOfferStage && p.ChampionOffer.Count == 0) OfferChampions(p);
                if (p.Champion != null) ChampionKits.Get(p.Champion.Id).OnPlanning(this, p);
                EachFavor(p, (favor, f) => favor.OnPlanning(this, p, f));
            }
            if (Script != null) return; // the story decides what there is to find
            OfferFavors();
            OpenExchange();
        }

        public int Interest(int gold) => Math.Min(Econ.InterestMax, gold / Econ.InterestPerGold);

        /// <summary>Interest a player would get now.</summary>
        public int Interest(Player p) => Math.Min(Econ.InterestMax + p.ExtraInterest, p.Gold / Econ.InterestPerGold);

        public int StreakBonus(int streak) => Econ.StreakBonus[Math.Min(streak, Econ.StreakBonus.Length - 1)];

        internal void AddXp(Player p, int amount)
        {
            if (p.Level >= Econ.MaxLevel) return;
            p.Xp += amount;
            while (p.Level < Econ.MaxLevel && p.Xp >= Econ.XpToNext[p.Level - 1])
            {
                p.Xp -= Econ.XpToNext[p.Level - 1];
                p.Level++;
            }
            if (p.Level >= Econ.MaxLevel) p.Xp = 0;
        }

        // =====================================================================
        // Shop
        // =====================================================================

        private void RefreshShop(Player p)
        {
            for (int i = 0; i < p.Shop.Length; i++)
            {
                if (p.Shop[i] != null) ReturnToPool(p, p.Shop[i]!, 1);
                p.Shop[i] = null;
            }
            FillShop(p);
        }

        private void FillShop(Player p)
        {
            if (!ShopOpen) return;
            for (int i = 0; i < p.Shop.Length; i++) p.Shop[i] ??= Draw(p);
        }

        /// <summary>Rolls one shop slot: cost by level odds, then source by weight, then unit by copies left.</summary>
        private UnitDef? Draw(Player p)
        {
            int cost = RollCost(p.Level);
            foreach (int c in CostFallbackOrder(cost))
            {
                var sources = Sources(p, c);
                int total = sources.Sum(s => s.weight);
                if (total == 0) continue;
                int roll = _rng.NextInt(total);
                foreach (var (weight, units) in sources)
                {
                    if (roll >= weight) { roll -= weight; continue; }
                    int copies = units.Sum(u => u.copies);
                    int pick = _rng.NextInt(copies);
                    foreach (var (def, n) in units)
                    {
                        if (pick >= n) { pick -= n; continue; }
                        TakeFromPool(p, def);
                        return def;
                    }
                }
            }
            return null; // every pool is empty
        }

        private int RollCost(int level)
        {
            var odds = Econ.ShopOddsPct[level - 1];
            int roll = _rng.NextInt(100);
            for (int i = 0; i < odds.Length; i++)
            {
                if (roll < odds[i]) return i + 1;
                roll -= odds[i];
            }
            return 1;
        }

        /// <summary>Rolled cost first, then cheaper costs, then more expensive ones.</summary>
        private static IEnumerable<int> CostFallbackOrder(int cost)
        {
            for (int c = cost; c >= 1; c--) yield return c;
            for (int c = cost + 1; c <= 5; c++) yield return c;
        }

        /// <summary>The player's shop sources at one cost: (weight, units with copies left or how likely each is). Empty sources are left out.</summary>
        private List<(int weight, List<(UnitDef def, int copies)> units)> Sources(Player p, int cost)
        {
            var w = p.Champion == null ? Econ.SourceWeightsEarly : Econ.SourceWeightsLate;
            string? linked = p.Champion?.OtherLink(p.Patron!);
            var result = new List<(int, List<(UnitDef, int)>)>();
            var maxed = p.Units.Where(IsMaxed).Select(u => u.Def).ToList();

            void AddSource(int weight, Func<UnitDef, bool> include, bool privatePool, Func<UnitDef, int>? times = null)
            {
                if (weight <= 0) return;
                var units = new List<(UnitDef, int)>();
                foreach (var u in Data.Units)
                {
                    if (u.Cost != cost || maxed.Contains(u) || !include(u)) continue;
                    int n = privatePool ? p.PrivatePool[u.Index] : _pool[u.Index];
                    if (n > 0) units.Add((u, times == null ? n : n * times(u)));
                }
                if (units.Count > 0) result.Add((weight, units));
            }

            AddSource(w.Patron, u => u.Category == UnitCategory.God && (Script?.SoldByPatron(this, p, u) ?? Data.GodOfUnit(u) == p.Patron), false);
            if (linked != null) AddSource(w.Linked, u => u.Category == UnitCategory.God && Data.GodOfUnit(u) == linked, false);
            if (p.Champion != null) AddSource(w.Followers, u => u.Category == UnitCategory.Follower && FollowerUnlocked(p, u.Id), true);
            AddSource(w.Neutral, u => u.Category == UnitCategory.Neutral && u.Faction == null, false);
            // Word gets around: the more units of a faction a player has, the more it sends. (Those that aren't in this game have no copies.)
            AddSource(w.Factions, u => u.Faction != null, false, u => 1 + Econ.FactionLoyalty * p.FactionUnits(u.Faction!));
            return result;
        }

        /// <summary>A three-star unit can't get better, so its owner's shop stops selling it. Once sold it can turn up again.</summary>
        private static bool IsMaxed(OwnedUnit u) => !u.IsFixed && u.Star >= 3;

        /// <summary>Puts copies of units that have just reached three stars back, also from a locked shop. Their slots stay empty, as if bought.</summary>
        private void ClearMaxedFromShop(Player p)
        {
            for (int i = 0; i < p.Shop.Length; i++)
            {
                var def = p.Shop[i];
                if (def == null || !p.Units.Any(u => IsMaxed(u) && u.Def == def)) continue;
                ReturnToPool(p, def, 1);
                p.Shop[i] = null;
            }
        }

        private static bool FollowerUnlocked(Player p, string unitId)
        {
            if (p.Champion == null) return false;
            for (int tier = 0; tier < p.Tier && tier < p.Champion.Followers.Count; tier++)
                if (p.Champion.Followers[tier].Contains(unitId)) return true;
            return false;
        }

        private void TakeFromPool(Player p, UnitDef def)
        {
            if (def.Category == UnitCategory.Follower) p.PrivatePool[def.Index]--;
            else _pool[def.Index]--;
        }

        private void ReturnToPool(Player p, UnitDef def, int copies)
        {
            if (def.Category == UnitCategory.Follower) p.PrivatePool[def.Index] += copies;
            else if (def.Category == UnitCategory.God || def.Category == UnitCategory.Neutral) _pool[def.Index] += copies;
        }

        // =====================================================================
        // Units
        // =====================================================================

        private int FreeBenchSlot(Player p)
        {
            for (int i = 0; i < Econ.BenchSize; i++)
                if (!p.Units.Any(u => !u.OnBoard && u.BenchSlot == i)) return i;
            return -1; // only while a star-up is about to absorb this unit
        }

        /// <summary>Combines 3 copies of the same unit and star into one of the next star, repeatedly.</summary>
        private void CombineCopies(Player p)
        {
            while (true)
            {
                var group = p.Units
                    .Where(u => !u.IsFixed && u.Star < 3)
                    .GroupBy(u => (u.Def.Index, u.Star))
                    .OrderBy(g => g.Key.Index).ThenBy(g => g.Key.Star)
                    .FirstOrDefault(g => g.Count() >= 3);
                if (group == null) break;

                // Keep a board copy if there is one (it stays in place), otherwise the oldest bench copy.
                var ordered = group.OrderByDescending(u => u.OnBoard).ThenBy(u => u.InstanceId).Take(3).ToList();
                var keeper = ordered[0];
                foreach (var copy in ordered.Skip(1))
                {
                    MoveItems(p, copy, keeper);
                    p.Units.Remove(copy);
                }
                keeper.Star++;
                if (!keeper.OnBoard && keeper.BenchSlot < 0) keeper.BenchSlot = FreeBenchSlot(p);
                if (keeper.Star == 3 && p.Champion != null) AddRenown(p, Econ.RenownPerThreeStar);
            }
            ClearMaxedFromShop(p);
        }

        // =====================================================================
        // Champions and Renown
        // =====================================================================

        private void OfferChampions(Player p)
        {
            var eligible = Data.Champions.Where(d => d.Links.Contains(p.Patron!)).Select(d => d.Id).ToList();
            // Pick up to N at random without replacement.
            while (eligible.Count > 0 && p.ChampionOffer.Count < Econ.ChampionOfferCount)
            {
                int i = _rng.NextInt(eligible.Count);
                p.ChampionOffer.Add(eligible[i]);
                eligible.RemoveAt(i);
            }
        }

        internal void ChooseChampion(Player p, ChampionDef d)
        {
            p.Champion = d;
            p.ChampionOffer.Clear();
            p.Tier = 1;
            p.PrivatePool = new int[Data.Units.Count];
            foreach (var tier in d.Followers)
                foreach (var f in tier) p.PrivatePool[Data.Unit(f).Index] = Econ.FollowerCopies;

            var hero = new OwnedUnit(_nextInstanceId++, Data.Unit(d.HeroUnit)) { IsHero = true, Star = 1 };
            if (p.BoardCount >= p.BoardSlots)
            {
                // Make room: the cheapest board unit goes to the bench, or is sold if the bench is full.
                var bump = p.Board.Where(u => !u.IsFixed).OrderBy(u => u.Def.Cost * u.Copies).ThenBy(u => u.InstanceId).First();
                if (p.BenchCount < Econ.BenchSize) { bump.OnBoard = false; bump.BenchSlot = FreeBenchSlot(p); }
                else { p.Gold += SellValue(bump); ReturnToPool(p, bump.Def, bump.Copies); TakeItemsBack(p, bump); p.Units.Remove(bump); }
            }
            var spot = FreeBoardCell(p, hero.Def.Stats.Range <= 1 ? 0 : 3, CellOpen);
            hero.OnBoard = true;
            hero.Col = spot.col;
            hero.Row = spot.row;
            p.Units.Add(hero);
            ChampionKits.Get(d.Id).OnPlanning(this, p);
        }

        /// <summary>A free cell, trying the preferred row first (centre columns first).</summary>
        public static (int col, int row) FreeBoardCell(Player p, int preferredRow, Func<int, int, bool>? open = null)
        {
            int[] cols = { 3, 2, 4, 1, 5, 0, 6 };
            open ??= (c, r) => true;
            var rows = new[] { preferredRow }.Concat(Enumerable.Range(0, Board<object>.RowsPerTeam).Where(r => r != preferredRow));
            foreach (int r in rows)
                foreach (int c in cols)
                    if (p.AtBoard(c, r) == null && open(c, r)) return (c, r);
            throw new InvalidOperationException("Board is full");
        }

        internal void AddRenown(Player p, int amount)
        {
            if (p.Champion == null) return;
            p.Renown += amount;
            int tier = 1 + (p.Renown >= Econ.RenownForVeteran ? 1 : 0) + (p.Renown >= Econ.RenownForMaster ? 1 : 0);
            if (tier <= p.Tier) return;
            p.Tier = tier;
            var hero = p.Hero;
            if (hero != null) hero.Star = tier; // the hero's star level is its tier
        }

        /// <summary>A free unit: onto the bench, or its cost in gold if there's no room.</summary>
        internal void GiveUnit(Player p, UnitDef def, int star = 1)
        {
            var u = new OwnedUnit(_nextInstanceId++, def) { Star = star };
            if (p.BenchCount >= Econ.BenchSize) { p.Gold += SellValue(u); return; }
            for (int i = 0; i < u.Copies; i++) TakeFromPool(p, def);
            u.BenchSlot = FreeBenchSlot(p);
            p.Units.Add(u);
            CombineCopies(p);
        }

        internal List<UnitDef> UnlockedFollowers(Player p) =>
            Data.Units.Where(u => u.Category == UnitCategory.Follower && FollowerUnlocked(p, u.Id)).ToList();

        // =====================================================================
        // Combat
        // =====================================================================

        private ulong NextCombatSeed() => ((ulong)_rng.NextUInt() << 32) | _rng.NextUInt();

        /// <summary>A player's board as it would go into a fight now, as team 0 (for tests and previews).</summary>
        public CombatSetup SetupFor(Player p)
        {
            var setup = new CombatSetup(0);
            AddBoard(setup, 0, p);
            return setup;
        }

        /// <summary>A player's side of a fight: their board, their god's power and their champion's kit.</summary>
        private void AddBoard(CombatSetup setup, int team, Player p)
        {
            foreach (var u in p.Board.Where(CanFight).OrderBy(u => u.InstanceId))
            {
                var place = new Placement(u.Def.Id, u.Star, u.Col, u.Row);
                place.Items.AddRange(u.Items);
                setup.Teams[team].Add(place);
                EachFavor(p, (favor, f) => favor.OnUnit(this, p, f, u, place));
                if (!u.IsHero) continue;
                place.With(StatKind.MaxHp, p.HeroBonusHp)
                    .With(StatKind.AttackDamage, p.HeroBonusAttackDamage)
                    .With(StatKind.AbilityPowerPm, p.HeroBonusAbilityPowerPm);
                if (EffectRegistry.Exists(p.Champion!.Id))
                    setup.AddEffect(team, new EffectRef(p.Champion.Id, p.Champion.KitValues, p.Tier, place));
            }
            var god = p.Patron == null ? null : Data.God(p.Patron);
            for (int i = 0; god != null && i < p.GodPowerCount; i++) setup.AddEffect(team, new EffectRef(god.Id, god.Values, p.GodPowerTier));
            EachFavor(p, (favor, f) => favor.OnBoard(this, p, f, setup, team));
        }

        private int StageDamage() => Econ.StageDamage[Math.Min(Stage - 1, Econ.StageDamage.Length - 1)];

        private static int SurvivorStars(CombatResult r, int team) => r.Survivors.Where(u => u.Team == team).Sum(u => u.Star);

        private FightRecord FightPve(Player p, PveGroup monsters)
        {
            var setup = new CombatSetup(NextCombatSeed());
            AddBoard(setup, 0, p);
            foreach (var m in monsters.Units)
            {
                var place = new Placement(m.UnitId, m.Star, m.Col, m.Row);
                if (m.UnitId == monsters.Boss) place.Strengthen(Data.Unit(m.UnitId), monsters.HpPm, monsters.DamagePm);
                setup.Teams[1].Add(place);
            }
            var r = new CombatSim(Data, setup).Run();

            bool won = r.Winner == 0;
            int damage = won ? 0 : StageDamage() + SurvivorStars(r, 1);
            p.Hp -= damage;
            p.Gold += r.KillsBy(0) * Data.Pve!.GoldPerKill;
            AfterCombat(p, won, r, 0);
            return new FightRecord { PlayerA = p.Id, PlayerB = -1, Winner = won ? p.Id : (r.Winner == 1 ? -1 : -2), DamageToA = damage, Ticks = r.Ticks, TeamOfA = 0, Result = r };
        }

        /// <summary>One round of a campaign chapter: the script brings the enemy and decides what the outcome means.</summary>
        private FightRecord FightScripted(Player p, GameScript script)
        {
            script.BeforeFight(this, p);
            var setup = new CombatSetup(NextCombatSeed());
            AddBoard(setup, 0, p);
            script.OnSetup(this, p, setup);
            var r = new CombatSim(Data, setup).Run();
            bool won = r.Winner == 0;
            AfterCombat(p, won, r, 0);
            var record = new FightRecord { PlayerA = p.Id, PlayerB = -1, Winner = won ? p.Id : (r.Winner == 1 ? -1 : -2), Ticks = r.Ticks, TeamOfA = 0, Result = r };
            script.AfterFight(this, p, record, setup);
            return record;
        }

        private FightRecord FightPvp(Player a, Player b, bool ghost)
        {
            var setup = new CombatSetup(NextCombatSeed());
            // Random sides, so board-side quirks can't favour anyone.
            bool swap = _rng.NextInt(2) == 1;
            int teamA = swap ? 1 : 0, teamB = 1 - teamA;
            if (swap) { AddBoard(setup, 0, b); AddBoard(setup, 1, a); }
            else { AddBoard(setup, 0, a); AddBoard(setup, 1, b); }
            var r = new CombatSim(Data, setup).Run();

            bool aWon = r.Winner == teamA, bWon = r.Winner == teamB;
            int damageA = aWon ? 0 : StageDamage() + SurvivorStars(r, teamB);
            int damageB = bWon || ghost ? 0 : StageDamage() + SurvivorStars(r, teamA);
            a.Hp -= damageA;
            ApplyStreak(a, aWon);
            AfterCombat(a, aWon, r, teamA);
            a.LastOpponent = b.Id;
            if (!ghost)
            {
                b.Hp -= damageB;
                ApplyStreak(b, bWon);
                AfterCombat(b, bWon, r, teamB);
                b.LastOpponent = a.Id;
            }
            return new FightRecord
            {
                PlayerA = a.Id, PlayerB = b.Id, Ghost = ghost,
                Winner = aWon ? a.Id : bWon ? b.Id : -2,
                DamageToA = damageA, DamageToB = damageB, Ticks = r.Ticks,
                TeamOfA = teamA, Result = r,
            };
        }

        private void ApplyStreak(Player p, bool won)
        {
            if (won)
            {
                p.WinStreak++;
                p.LossStreak = 0;
                p.Gold += Econ.PvpWinGold;
                p.Points += Data.Boards.WinPoints;
            }
            else
            {
                p.LossStreak++;
                p.WinStreak = 0;
            }
        }

        private void AfterCombat(Player p, bool won, CombatResult r, int team)
        {
            foreach (var e in r.Events)
                if (e.Type == "trait_proc" && e.Kind == "gold" && e.Team == team) p.Gold += e.Amount ?? 0;
            AddRenown(p, Econ.RenownPerCombat + (won ? Econ.RenownPerWin : 0));
            if (p.Champion != null) ChampionKits.Get(p.Champion.Id).AfterCombat(this, p, won, r, team);
            EachFavor(p, (favor, f) => favor.AfterCombat(this, p, f, won, r, team));
        }

        /// <summary>Random pairs, avoiding a rematch of last round where possible. An odd player out fights a ghost.</summary>
        private List<(Player a, Player b, bool ghost)> Matchmake()
        {
            var alive = AlivePlayers.ToList();
            for (int i = alive.Count - 1; i > 0; i--)
            {
                int j = _rng.NextInt(i + 1);
                (alive[i], alive[j]) = (alive[j], alive[i]);
            }
            // Fix rematches by swapping with the next pair.
            for (int i = 0; i + 1 < alive.Count; i += 2)
            {
                if (alive[i].LastOpponent != alive[i + 1].Id) continue;
                for (int k = i + 2; k < alive.Count; k++)
                {
                    if (alive[i].LastOpponent == alive[k].Id) continue;
                    (alive[i + 1], alive[k]) = (alive[k], alive[i + 1]);
                    break;
                }
            }
            var pairs = new List<(Player, Player, bool)>();
            for (int i = 0; i + 1 < alive.Count; i += 2) pairs.Add((alive[i], alive[i + 1], false));
            if (alive.Count % 2 == 1)
            {
                var odd = alive[alive.Count - 1];
                var others = alive.Where(x => x != odd).ToList();
                if (others.Count > 0) pairs.Add((odd, others[_rng.NextInt(others.Count)], true));
            }
            return pairs;
        }

        // =====================================================================
        // Elimination and end of game
        // =====================================================================

        private void EliminateDefeated(RoundRecord record)
        {
            int aliveBefore = AlivePlayers.Count();
            var dead = AlivePlayers.Where(p => p.Hp <= 0).OrderBy(p => p.Hp).ThenByDescending(p => p.Id).ToList();
            if (dead.Count == aliveBefore)
            {
                // Everyone left fell together: the healthiest one wins instead of nobody.
                dead = dead.Take(dead.Count - 1).ToList();
            }
            int place = aliveBefore;
            foreach (var p in dead)
            {
                p.Alive = false;
                p.Placement = place--;
                p.Points += Data.Boards.ForPlacement(p.Placement);
                Snapshot(p);
                foreach (var u in p.Units) ReturnToPool(p, u.Def, u.Copies);
                for (int i = 0; i < p.Shop.Length; i++)
                    if (p.Shop[i] != null) { ReturnToPool(p, p.Shop[i]!, 1); p.Shop[i] = null; }
                p.Units.Clear();
                record.Eliminated.Add(p.Id);
            }
        }

        private void FinishGame()
        {
            // Usually one player is left. At the stage cap, the rest are ranked by HP.
            var ranked = AlivePlayers.OrderByDescending(p => p.Hp).ThenBy(p => p.Id).ToList();
            for (int i = 0; i < ranked.Count; i++)
            {
                ranked[i].Placement = i + 1;
                if (Script == null) ranked[i].Points += Data.Boards.ForPlacement(i + 1);
                Snapshot(ranked[i]);
                ranked[i].Alive = i == 0; // only the winner stays "alive"
            }
            Phase = GamePhase.Finished;
        }

        private void Snapshot(Player p)
        {
            p.FinalBoard = p.Board.OrderBy(u => u.Def.Id, StringComparer.Ordinal).Select(u => (u.Def.Id, u.Star)).ToList();
            p.FinalItems = p.Board.OrderBy(u => u.InstanceId).SelectMany(u => u.Items.Select(i => (u.Def.Id, i.Id))).ToList();
            p.FinalRound = RoundName;
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        /// <summary>False while a campaign chapter has no shop.</summary>
        public bool ShopOpen => Script?.ShopOpen ?? true;
        /// <summary>False for a board hex a campaign chapter closes.</summary>
        public bool CellOpen(int col, int row) => Script?.CellOpen(col, row) ?? true;
        /// <summary>False for a unit that has to sit this fight out (campaign).</summary>
        public bool CanFight(OwnedUnit u) => Script?.CanFight(u) ?? true;

        /// <summary>Puts a unit a campaign chapter gives straight into a player's hands: on the board if there is room, else on the bench.</summary>
        internal OwnedUnit AddUnit(Player p, UnitDef def, int star, bool guest, int col = -1, int row = -1)
        {
            var u = new OwnedUnit(_nextInstanceId++, def) { Star = star, IsGuest = guest };
            if (guest) p.GuestSlots++;
            if (guest || p.BoardCount < p.BoardSlots)
            {
                bool free = col >= 0 && CellOpen(col, row) && p.AtBoard(col, row) == null;
                var spot = free ? (col, row) : FreeBoardCell(p, col >= 0 ? row : def.Stats.Range <= 1 ? 0 : 3, CellOpen);
                u.OnBoard = true;
                u.Col = spot.Item1;
                u.Row = spot.Item2;
            }
            else if (p.BenchCount < Econ.BenchSize) u.BenchSlot = FreeBenchSlot(p);
            else { p.Gold += SellValue(u); return u; }
            p.Units.Add(u);
            CombineCopies(p);
            return u;
        }

        private Player? Get(int playerId, out ActionError error)
        {
            error = ActionError.None;
            if (playerId < 0 || playerId >= _players.Count) { error = ActionError.UnknownPlayer; return null; }
            return _players[playerId];
        }

        private Player? Planner(int playerId, out ActionError error)
        {
            var p = Get(playerId, out error);
            if (p == null) return null;
            if (Phase != GamePhase.Planning) { error = ActionError.WrongPhase; return null; }
            if (!p.Alive) { error = ActionError.PlayerEliminated; return null; }
            return p;
        }
    }
}
