using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>
    /// Simple bot. Uses only the public <see cref="Game"/> action API, so the same code can fill empty seats on the server.
    /// Strategy: pick a patron, buy pairs and on-theme units, keep interest gold, level on a fixed curve,
    /// roll down when rich or low on HP, put the strongest mix of units and traits on the board (tanks front, ranged back),
    /// give the best units items that suit their role. It looks only at its own player and at what everyone can see.
    /// </summary>
    public sealed partial class Bot
    {
        public int PlayerId { get; }
        private readonly Pcg32 _rng;
        /// <summary>The faction it looks out for this game, besides any it happens to have units of.</summary>
        private string? _faction;

        /// <summary>Target level at the start of a stage's first round: index = stage.</summary>
        private static readonly int[] LevelByStage = { 0, 3, 5, 6, 7, 8, 9 };
        private const int MaxRerollsPerTurn = 15;

        public Bot(int playerId, ulong seed)
        {
            PlayerId = playerId;
            _rng = new Pcg32(seed, (ulong)(1000 + playerId));
        }

        public void PickPatron(Game g)
        {
            var gods = g.Data.PlayableGods();
            g.PickPatron(PlayerId, gods[_rng.NextInt(gods.Count)]);
            if (g.ActiveFactions.Count > 0) _faction = g.ActiveFactions[_rng.NextInt(g.ActiveFactions.Count)];
        }

        public void Plan(Game g)
        {
            var p = g.Players[PlayerId];
            if (!p.Alive || g.Phase != GamePhase.Planning) return;

            if (p.Champion == null && p.ChampionOffer.Count > 0)
                g.PickChampion(PlayerId, p.ChampionOffer[_rng.NextInt(p.ChampionOffer.Count)]);

            if (p.FavorOffer.Count > 0) PickFavor(g, p);
            while (p.ItemOffers.Count > 0) g.PickItem(PlayerId, BestItem(g, p, p.ItemOffers[0]).Id);

            Level(g, p);
            BuyFromShop(g, p);
            for (int i = 0; i < MaxRerollsPerTurn && ShouldRoll(g, p); i++)
            {
                if (g.Reroll(PlayerId) != ActionError.None) break;
                BuyFromShop(g, p);
            }
            Level(g, p); // spend leftover gold above the interest cap on XP
            ArrangeBoard(g, p);
            TidyBench(g, p);
            UseItems(g, p);
            // A pair it can't pay for yet is worth keeping.
            g.LockShop(PlayerId, p.Shop.Any(s => s != null && CopiesOwned(p, s) > 0 && p.Gold < s.Cost));
        }

        // ---------------- Economy ----------------

        private static int Reserve(Game g, Player p)
        {
            if (g.Stage == 1 || p.Hp < 40) return 0;
            return Math.Min(50, 10 * (g.Stage - 1));
        }

        private static int TargetLevel(Game g)
        {
            int lvl = LevelByStage[Math.Min(g.Stage, LevelByStage.Length - 1)];
            if (g.RoundInStage >= 4) lvl++; // a mid-stage bump
            return Math.Min(lvl, g.Econ.MaxLevel);
        }

        private void Level(Game g, Player p)
        {
            while (p.Level < g.Econ.MaxLevel && p.Gold >= g.Econ.XpCost)
            {
                bool behindCurve = p.Level < TargetLevel(g) && p.Gold - g.Econ.XpCost >= Reserve(g, p) / 2;
                bool excess = p.Gold - g.Econ.XpCost >= 50 && g.Stage >= 3;
                if (!behindCurve && !excess) break;
                if (g.Script != null && p.Units.Count < p.Level) break; // a chapter can start with little gold: people first
                if (g.BuyXp(PlayerId) != ActionError.None) break;
            }
        }

        private static bool ShouldRoll(Game g, Player p)
        {
            int reserve = Reserve(g, p);
            if (p.FreeRerolls > 0 && (p.Level >= 5 || p.Hp < 40)) return true;
            if (p.Hp < 40) return p.Gold >= g.Econ.RerollCost;
            return p.Level >= 7 && p.Gold - g.Econ.RerollCost >= reserve;
        }

        // ---------------- Buying ----------------

        private int CopiesOwned(Player p, UnitDef def) =>
            p.Units.Where(u => !u.IsFixed && u.Def == def && u.Star < 3).Sum(u => u.Copies);

        private int Score(Game g, Player p, UnitDef def)
        {
            int score = def.Cost;
            int owned = CopiesOwned(p, def);
            if (p.Units.Any(u => u.Def == def && u.Star == 3)) return -1; // already maxed
            score += owned * 4;
            if (OnTheme(g, p, def)) score += 3;
            if (owned == 0) score += FactionUnits(p, def); // the closer to a faction's next breakpoint, the better
            if (owned == 0 && p.Units.All(u => u.Def != def)) score += TraitGain(g, p, def) / 6;
            return score;
        }

        private bool OnTheme(Game g, Player p, UnitDef def)
        {
            if (def.Faction != null) return def.Faction == _faction || FactionUnits(p, def) > 0;
            if (def.Category == UnitCategory.Follower || def.Category == UnitCategory.Neutral) return true;
            string? god = g.Data.GodOfUnit(def);
            return god != null && (god == p.Patron || (p.Champion != null && god == p.Champion.OtherLink(p.Patron!)));
        }

        /// <summary>How many different other units of its faction the player has.</summary>
        private static int FactionUnits(Player p, UnitDef def) =>
            def.Faction == null ? 0 : p.FactionUnits(def.Faction) - (p.Units.Any(u => u.Def == def) ? 1 : 0);

        private void BuyFromShop(Game g, Player p)
        {
            var slots = Enumerable.Range(0, p.Shop.Length)
                .Where(i => p.Shop[i] != null)
                .OrderByDescending(i => Score(g, p, p.Shop[i]!)).ThenBy(i => i)
                .ToList();
            foreach (int i in slots)
            {
                var def = p.Shop[i];
                if (def == null) continue;
                int score = Score(g, p, def);
                if (score < 0) continue;
                bool pair = CopiesOwned(p, def) > 0;
                if (p.Gold < def.Cost) continue;
                if (!pair && p.Gold - def.Cost < Reserve(g, p)) continue;
                if (!pair && !OnTheme(g, p, def) && p.Units.Count >= p.BoardSlots + 3) continue;

                var result = g.Buy(PlayerId, i);
                if (result == ActionError.BenchFull && SellWeakestBenchUnit(g, p, def)) result = g.Buy(PlayerId, i);
            }
        }

        /// <summary>Sells the least valuable bench unit (never one that pairs with <paramref name="keep"/>).</summary>
        private bool SellWeakestBenchUnit(Game g, Player p, UnitDef? keep)
        {
            var victim = p.Bench
                .Where(u => u.Def != keep)
                .OrderBy(u => Power(g, p, u)).ThenBy(u => u.InstanceId)
                .FirstOrDefault();
            if (victim == null) return false;
            return g.Sell(PlayerId, victim.InstanceId) == ActionError.None;
        }

        // ---------------- Board ----------------

        /// <summary>A rough strength: cost and star level, with a nudge for the player's own gods.</summary>
        private int Power(Game g, Player p, OwnedUnit u) =>
            Pm.Of(10 + u.Def.Cost * 5, CombatRules.StarMultiplierPm[u.Star - 1]) + (OnTheme(g, p, u.Def) ? 2 : 0) + 2 * FactionUnits(p, u.Def) + u.Items.Count * 3 + (u.IsFixed ? 1000 : 0);

        /// <summary>What the traits of a set of units are worth, in the same currency as <see cref="Power"/>.</summary>
        private static int TraitValue(Game g, Player p, List<OwnedUnit> units)
        {
            int total = 0;
            foreach (var t in g.Data.Traits)
            {
                int tier = t.TierFor(p.TraitCount(units, t.Id));
                if (tier == 0) continue;
                int value = t.Breakpoints[tier - 1] * (4 + 2 * tier);
                total += t.Type == TraitType.Faction ? value * 5 / 4 : value; // a faction is whole at 4
            }
            return total;
        }

        private static int TraitGain(Game g, Player p, UnitDef extra)
        {
            var board = p.Board.ToList();
            int before = TraitValue(g, p, board);
            board.Add(new OwnedUnit(0, extra));
            return TraitValue(g, p, board) - before;
        }

        /// <summary>The strongest board: one built from the best units, or one built around a faction (swapping unit by unit
        /// never gets there, since a faction gives nothing halfway).</summary>
        private List<OwnedUnit> BestBoard(Game g, Player p)
        {
            var best = BestBoard(g, p, null, out int worth);
            foreach (var f in g.ActiveFactions)
            {
                if (p.FactionUnits(f) < 2) continue;
                var board = BestBoard(g, p, f, out int w);
                if (w > worth) { best = board; worth = w; }
            }
            return best;
        }

        /// <summary>Starts with the best units (the champion and a faction's first), then swaps in others as long as that helps.</summary>
        private List<OwnedUnit> BestBoard(Game g, Player p, string? faction, out int best)
        {
            var bench = p.Units.Where(g.CanFight).OrderByDescending(u => u.IsHero ? 2 : faction != null && u.Def.Faction == faction ? 1 : 0)
                .ThenByDescending(u => Power(g, p, u)).ThenBy(u => u.InstanceId).ToList();
            var board = bench.Take(p.BoardSlots).ToList();
            bench.RemoveRange(0, board.Count);
            int Worth() => board.Sum(u => Power(g, p, u)) + TraitValue(g, p, board);
            best = Worth();
            for (bool better = true; better;)
            {
                better = false;
                for (int i = 0; i < board.Count; i++)
                    for (int j = 0; j < bench.Count; j++)
                    {
                        if (board[i].IsFixed) continue;
                        (board[i], bench[j]) = (bench[j], board[i]);
                        int worth = Worth();
                        if (worth > best) { best = worth; better = true; }
                        else (board[i], bench[j]) = (bench[j], board[i]);
                    }
            }
            return board.OrderByDescending(u => Power(g, p, u)).ThenBy(u => u.InstanceId).ToList();
        }

        private void ArrangeBoard(Game g, Player p)
        {
            var chosen = BestBoard(g, p);

            foreach (var u in p.Board.Where(u => !chosen.Contains(u)).ToList())
                if (g.MoveToBench(PlayerId, u.InstanceId) == ActionError.BenchFull)
                    g.Sell(PlayerId, u.InstanceId);

            var taken = new HashSet<(int, int)>();
            foreach (var u in chosen)
            {
                if (u.IsGuest && g.CellOpen(u.Col, u.Row) && taken.Add((u.Col, u.Row))) continue; // where the story put them
                var cell = PreferredCell(g, u.Def, taken);
                taken.Add(cell);
                g.PlaceOnBoard(PlayerId, u.InstanceId, cell.col, cell.row);
            }
        }

        private static int PreferredRow(UnitDef def)
        {
            if (def.Classes.Contains("rogue")) return 1;
            if (def.Stats.Range >= 3) return 3;
            if (def.Stats.Range == 2) return 2;
            return 0;
        }

        private static (int col, int row) PreferredCell(Game g, UnitDef def, HashSet<(int, int)> taken)
        {
            int[] cols = { 3, 2, 4, 1, 5, 0, 6 };
            int preferred = PreferredRow(def);
            // Preferred row, then rows nearest to it.
            var rows = Enumerable.Range(0, Board<object>.RowsPerTeam).OrderBy(r => Math.Abs(r - preferred)).ThenBy(r => r);
            foreach (int r in rows)
                foreach (int c in cols)
                    if (!taken.Contains((c, r)) && g.CellOpen(c, r)) return (c, r);
            throw new InvalidOperationException("No free cell");
        }

        private void TidyBench(Game g, Player p)
        {
            // Keep two bench slots free so pairs can still be bought.
            while (p.BenchCount > g.Econ.BenchSize - 2)
                if (!SellWeakestBenchUnit(g, p, null)) break;
        }
    }

    /// <summary>Runs whole bot-only games (single-player stand-in, balance runner, tests).</summary>
    public static class GameRunner
    {
        public static Game RunBotGame(GameData data, ulong seed, int? players = null)
        {
            var game = new Game(data, seed, players);
            var bots = game.Players.Select(p => new Bot(p.Id, seed)).ToList();
            foreach (var b in bots) b.PickPatron(game);
            game.StartGame();
            int guard = 0;
            while (game.Phase == GamePhase.Planning)
            {
                while (game.Exchange != null)
                {
                    foreach (int id in game.Exchange.Waiting) bots[id].PickFromExchange(game);
                }
                foreach (var b in bots) b.Plan(game);
                game.EndPlanning();
                if (++guard > 500) throw new InvalidOperationException("Game did not finish");
            }
            return game;
        }
    }
}
