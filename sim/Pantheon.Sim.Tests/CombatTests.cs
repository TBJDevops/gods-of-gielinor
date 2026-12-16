using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Samples;

namespace Pantheon.Sim.Tests;

public class CombatTests
{
    private static CombatResult Run(CombatSetup setup) => new CombatSim(TestData.Data, setup).Run();

    private static List<CombatEvent> Events(CombatResult r, string type) => r.Events.Where(e => e.Type == type).ToList();

    [Fact]
    public void Same_seed_same_event_log()
    {
        var a = Run(SampleBoards.SaradominVsZamorak(7)).ToJsonLines();
        var b = Run(SampleBoards.SaradominVsZamorak(7)).ToJsonLines();
        Assert.Equal(a, b);
    }

    [Fact]
    public void Different_seeds_change_the_log()
    {
        var a = Run(SampleBoards.SaradominVsZamorak(1)).ToJsonLines();
        var b = Run(SampleBoards.SaradominVsZamorak(2)).ToJsonLines();
        Assert.NotEqual(a, b);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(42UL)]
    [InlineData(999UL)]
    public void Combat_ends_with_a_result(ulong seed)
    {
        var r = Run(SampleBoards.SaradominVsZamorak(seed));
        var end = r.Events.Last();
        Assert.Equal("combat_end", end.Type);
        Assert.Equal(r.Winner, end.Winner);
        Assert.InRange(r.Ticks, 1, CombatRules.MaxTicks);
        if (r.Winner >= 0) Assert.All(r.Survivors, u => Assert.Equal(r.Winner, u.Team));
    }

    [Fact]
    public void Units_never_share_a_hex()
    {
        var r = Run(SampleBoards.SaradominVsZamorak(42));
        var pos = new Dictionary<int, Hex>();
        var alive = new HashSet<int>();
        foreach (var e in r.Events)
        {
            switch (e.Type)
            {
                case "spawn": pos[e.Src!.Value] = new Hex(e.Col!.Value, e.Row!.Value); alive.Add(e.Src.Value); break;
                case "move" or "leap" or "dash" or "push": pos[e.Src!.Value] = new Hex(e.Col!.Value, e.Row!.Value); break;
                case "death": alive.Remove(e.Dst!.Value); break;
            }
            var occupied = alive.Select(id => pos[id]).ToList();
            Assert.Equal(occupied.Count, occupied.Distinct().Count());
        }
    }

    [Fact]
    public void Ids_alternate_between_teams()
    {
        var spawns = Events(Run(SampleBoards.SaradominVsZamorak(1)), "spawn");
        Assert.Equal(0, spawns[0].Team);
        Assert.Equal(1, spawns[1].Team);
        Assert.Equal(0, spawns[2].Team);
    }

    [Fact]
    public void Placement_rejects_overlaps_and_out_of_bounds()
    {
        Assert.Throws<ArgumentException>(() => new CombatSim(TestData.Data,
            new CombatSetup(1).Add(0, "saradomin_ranger", 1, 0, 0).Add(0, "saradomin_knight", 1, 0, 0)));
        Assert.Throws<ArgumentException>(() => new CombatSim(TestData.Data,
            new CombatSetup(1).Add(0, "saradomin_ranger", 1, 0, 4)));
    }

    [Fact]
    public void Lone_units_walk_and_fight_to_a_finish()
    {
        var r = Run(new CombatSetup(3).Add(0, "saradomin_knight", 1, 0, 3).Add(1, "bloodveld", 1, 0, 3));
        Assert.NotEmpty(Events(r, "move"));
        Assert.NotEmpty(Events(r, "attack"));
        Assert.Single(Events(r, "death"));
    }

    [Fact]
    public void Star_levels_scale_hp()
    {
        var spawns = Events(Run(new CombatSetup(1)
            .Add(0, "saradomin_ranger", 1, 0, 3).Add(0, "saradomin_ranger", 2, 2, 3).Add(0, "saradomin_ranger", 3, 4, 3)
            .Add(1, "saradomin_knight", 1, 3, 0)), "spawn");
        var hp = spawns.Where(s => s.Team == 0).Select(s => s.Amount!.Value).ToArray();
        int one = TestData.Data.Unit("saradomin_ranger").Stats.Hp;
        Assert.Equal(CombatRules.StarMultiplierPm.Select(m => Pm.Of(one, m)), hp);
    }
}

public class AttackTimingTests
{
    private static List<CombatEvent> Fight(string a, string b, int rowB = 0) =>
        new CombatSim(TestData.Data, new CombatSetup(3).Add(0, a, 1, 3, 0).Add(1, b, 1, 3, rowB)).Run().Events.ToList();

    [Fact]
    public void Sides_start_apart_and_walk_before_the_first_swing()
    {
        var log = Fight("saradomin_knight", "bloodveld");
        int walked = log.FindIndex(e => e.Type == "move"), swung = log.FindIndex(e => e.Type == "attack");
        Assert.InRange(walked, 0, swung);
    }

    [Theory]
    [InlineData("imp")]
    [InlineData("hill_giant")]
    [InlineData("saradomin_ranger")]
    public void Hits_land_after_windup_and_flight(string id)
    {
        var log = Fight(id, "gargoyle");
        var swing = log.First(e => e.Type == "attack" && e.Src == 1);
        var hit = log.First(e => e.Type == "damage" && e.Src == 1 && e.Ability == null);
        Assert.Equal(TestData.Data.Unit(id).Stats.Windup, swing.Windup);
        Assert.Equal(swing.Tick + swing.Windup!.Value + (swing.Travel ?? 0), hit.Tick);
        Assert.Equal(id == "saradomin_ranger", swing.Travel != null);
    }

    [Fact]
    public void Melee_fighters_who_fall_mid_swing_do_not_hit()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var log = new CombatSim(TestData.Data, SampleBoards.SaradominVsZamorak(seed)).Run().Events;
            var melee = log.Where(e => e.Type == "spawn" && TestData.Data.Unit(e.Unit!).Stats.Range == 1).Select(e => e.Src).ToHashSet();
            var fell = log.Where(e => e.Type == "death").ToDictionary(e => e.Dst!.Value, e => e.Tick);
            Assert.DoesNotContain(log, e => e.Type == "damage" && e.Kind == "physical" && e.Ability == null && melee.Contains(e.Src)
                && fell.TryGetValue(e.Src!.Value, out int t) && e.Tick > t);
        }
    }
}
