using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Xunit;
using Xunit.Abstractions;

namespace Pantheon.Sim.Tests;

/// <summary>The first monster round must be won by any one unit the first shop can sell, wherever the player puts it.</summary>
public class FirstRoundTests
{
    private readonly ITestOutputHelper _out;
    public FirstRoundTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Every_first_shop_unit_wins_round_1_1_alone()
    {
        var data = TestData.Data;
        var units = data.Units.Where(u => u.Cost == 1 && u.Category is UnitCategory.God or UnitCategory.Neutral or UnitCategory.Follower).ToList();
        Assert.NotEmpty(units);
        var lost = new List<string>();
        foreach (var u in units)
            foreach (var monsters in data.Pve!.ForRound("1-1"))
                foreach (var (col, row) in new[] { (3, 0), (3, 1), (3, 3), (0, 0), (6, 3) })
                    for (ulong seed = 1; seed <= 10; seed++)
                    {
                        var setup = new CombatSetup(seed);
                        setup.Teams[0].Add(new Placement(u.Id, 1, col, row));
                        foreach (var m in monsters.Units) setup.Teams[1].Add(new Placement(m.UnitId, m.Star, m.Col, m.Row));
                        var r = new CombatSim(data, setup).Run();
                        if (r.Winner != 0) { lost.Add($"{u.Id} at {col},{row} vs {monsters.Units[0].UnitId} (seed {seed})"); break; }
                    }
        foreach (var l in lost) _out.WriteLine(l);
        Assert.Empty(lost);
    }
}
