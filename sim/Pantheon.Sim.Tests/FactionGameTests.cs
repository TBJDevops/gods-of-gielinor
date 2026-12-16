using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Tests;

/// <summary>The factions' rules: who is in them, which of them are in a game, and what that does to the shop.</summary>
public class FactionGameTests
{
    private static readonly GameData Data = TestData.Data;

    private static List<UnitDef> Of(string faction) => Data.Units.Where(u => u.Faction == faction && u.Category == UnitCategory.Neutral).ToList();

    [Fact]
    public void Ten_factions_of_four_units_each()
    {
        Assert.Equal(10, Data.Factions().Count);
        foreach (var f in Data.Factions())
        {
            var units = Of(f);
            Assert.Equal(4, units.Count);
            Assert.Equal(4, units.Select(u => u.Cost).Distinct().Count());
            Assert.Equal(new[] { 2, 4 }, Data.Trait(f).Breakpoints);
            Assert.Equal(TraitType.Faction, Data.Trait(f).Type);
            Assert.All(units, u => Assert.True(u.Domains.Count == 0 && u.Kin == null && u.Classes.Count is 1 or 2, u.Id));
        }
        var costs = Data.Factions().SelectMany(Of).GroupBy(u => u.Cost).ToDictionary(g => g.Key, g => g.Count());
        Assert.True(costs[5] < costs[1] && costs[5] < costs[4]);
    }

    [Fact]
    public void Every_faction_ability_is_its_own()
    {
        var all = Data.Units.Where(u => u.Category != UnitCategory.Creep).ToList();
        Assert.All(Data.Factions().SelectMany(Of), u => Assert.Single(all, o => o.Ability.Id == u.Ability.Id));
    }

    [Fact]
    public void Four_factions_are_drawn_from_the_seed()
    {
        var seen = new HashSet<string>();
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var g = new Game(Data, seed);
            Assert.Equal(Data.Economy!.FactionsPerGame, g.ActiveFactions.Distinct().Count());
            Assert.Equal(g.ActiveFactions, new Game(Data, seed).ActiveFactions);
            seen.UnionWith(g.ActiveFactions);
            foreach (var f in Data.Factions())
                Assert.All(Of(f), u => Assert.Equal(g.ActiveFactions.Contains(f) ? Data.Economy.PoolCopies[u.Cost - 1] : 0, g.PoolCount(u.Id)));
        }
        Assert.Equal(Data.Factions().OrderBy(f => f), seen.OrderBy(f => f));
    }

    /// <summary>Rolls many shops for a player who owns these units, and counts the slots by source.</summary>
    private static (int faction, int loyal, int patron, int all) Roll(Func<Game, IEnumerable<UnitDef>> owned)
    {
        int faction = 0, loyal = 0, patron = 0, all = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var g = new Game(Data, seed, 2);
            foreach (var p in g.Players) g.PickPatron(p.Id, "saradomin");
            g.StartGame();
            var me = g.Players[0];
            me.Level = 6;
            foreach (var u in owned(g)) me.Units.Add(new OwnedUnit(9000 + me.Units.Count, u));
            for (int i = 0; i < 80; i++)
            {
                me.Gold = 10;
                Assert.Equal(ActionError.None, g.Reroll(0));
                foreach (var u in me.Shop.Where(s => s != null).Select(s => s!))
                {
                    all++;
                    if (u.Category == UnitCategory.God) patron++;
                    if (u.Faction == null) continue;
                    Assert.Contains(u.Faction, g.ActiveFactions);
                    faction++;
                    if (u.Faction == g.ActiveFactions[0]) loyal++;
                }
            }
        }
        return (faction, loyal, patron, all);
    }

    [Fact]
    public void Shops_are_mostly_the_patrons_and_factions_answer_loyalty()
    {
        var plain = Roll(_ => Array.Empty<UnitDef>());
        Assert.True(plain.patron > plain.all / 2);
        Assert.InRange(plain.faction * 100 / plain.all, 15, 35);
        var loyal = Roll(g => Of(g.ActiveFactions[0]).Take(2));
        Assert.InRange(loyal.faction * 100 / loyal.all, 15, 35); // no more of them in all...
        Assert.True(loyal.loyal > plain.loyal * 3 / 2, $"{plain.loyal} -> {loyal.loyal}"); // ...but more of the one you are with
    }

    [Fact]
    public void Wilderness_gold_reaches_the_player()
    {
        int dropped = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            Player Play(bool skulls, out int gold)
            {
                var g = new Game(Data, seed, 2);
                foreach (var p in g.Players) g.PickPatron(p.Id, "saradomin");
                g.StartGame();
                var me = g.Players[0];
                me.Units.Clear();
                int id = 9000;
                foreach (var u in skulls ? new[] { "revenant_hellhound", "callisto" } : new[] { "werewolf", "brundt" })
                    me.Units.Add(new OwnedUnit(id++, Data.Unit(u)) { Star = 3, OnBoard = true, Col = id % 7 });
                int before = me.Gold;
                g.EndPlanning();
                gold = me.Gold - before;
                return me;
            }
            Play(true, out int with);
            Play(false, out int without);
            Assert.True(with >= without); // both win this round
            dropped += with - without;
        }
        Assert.True(dropped > 0);
    }

    [Fact]
    public void Games_with_factions_replay_the_same()
    {
        string Play()
        {
            var g = new Game(Data, 77);
            var bots = g.Players.Select(p => new Bot(p.Id, 77)).ToList();
            foreach (var b in bots) b.PickPatron(g);
            g.StartGame();
            while (g.Phase == GamePhase.Planning)
            {
                foreach (var b in bots) b.Plan(g);
                g.EndPlanning();
            }
            return string.Join("\n", g.Players.Select(p => $"{p.Placement} {p.Gold} {string.Join(",", p.Units.Select(u => u.Def.Id + u.Star))}"));
        }
        Assert.Equal(Play(), Play());
    }
}
