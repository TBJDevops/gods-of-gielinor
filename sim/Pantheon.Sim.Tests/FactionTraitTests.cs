using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Tests;

/// <summary>Every faction trait, at 2 and at 4 units (docs/13-factions.md).</summary>
public class FactionTraitTests
{
    private static readonly GameData Data = TestData.Data;

    public static IEnumerable<object[]> Tiers() => new[] { new object[] { 1 }, new object[] { 2 } };

    private static string[] Units(string faction, int tier) =>
        Data.Units.Where(u => u.Faction == faction && u.Category == UnitCategory.Neutral).OrderBy(u => u.Cost).Take(tier * 2).Select(u => u.Id).ToArray();

    /// <summary>The faction's two or four cheapest units against tough enemies that belong to no faction.</summary>
    private static CombatSim Sim(string faction, int tier, params string[] enemies)
    {
        var setup = new CombatSetup(11).Team(0, Units(faction, tier));
        return Fight.Sim(setup.Team(1, enemies.Length > 0 ? enemies : new[] { "moss_giant", "cyclops", "corporeal_beast" }));
    }

    private static int V(string trait, string key, int tier) => Fight.V(trait, key, tier);

    private static void IsActive(CombatResult r, string trait, int tier) =>
        Assert.Contains(r.Events, e => e.Type == "trait_active" && e.Team == 0 && e.Trait == trait && e.Tier == tier);

    private static List<CombatUnit> Mine(CombatSim sim) => sim.Units.Where(u => u.Team == 0 && !u.IsSummon).ToList();

    [Fact]
    public void One_unit_is_not_a_faction()
    {
        foreach (var f in Data.Factions())
        {
            var r = Fight.Sim(new CombatSetup(1).Team(0, Units(f, 1)[0]).Team(1, "moss_giant")).Run();
            Assert.DoesNotContain(r.Events, e => e.Type == "trait_active" && e.Trait == f);
        }
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Dragonkin_set_what_they_hit_on_fire(int tier)
    {
        var sim = Sim("dragonkin", tier);
        var r = sim.Run();
        IsActive(r, "dragonkin", tier);
        var fire = r.Events.First(e => e.Type == "status_add" && e.Status == "dragonfire");
        var burning = sim.Units.First(u => u.Id == fire.Dst);
        Assert.Equal(1, burning.Team);
        Assert.Equal(Pm.Of(burning.MaxHp, V("dragonkin", "burn_pm", tier)), fire.Amount);
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Dst == burning.Id && e.Ability == "dragonfire");
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Wilderness_deals_and_takes_more_damage(int tier)
    {
        var sim = Sim("wilderness", tier);
        var plain = Fight.Sim(new CombatSetup(11).Team(0, "revenant_hellhound").Team(1, "moss_giant"));
        Assert.Equal(plain.StatBonus(plain.Unit("revenant_hellhound"), StatKind.DamageAmpPm) + V("wilderness", "damage_pm", tier),
            sim.StatBonus(sim.Unit("revenant_hellhound"), StatKind.DamageAmpPm));
        Assert.Equal(plain.StatBonus(plain.Unit("revenant_hellhound"), StatKind.DamageReductionPm) - V("wilderness", "taken_pm", tier),
            sim.StatBonus(sim.Unit("revenant_hellhound"), StatKind.DamageReductionPm));
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Wilderness_kills_may_drop_gold(int tier)
    {
        int kills = 0, gold = 0;
        for (ulong seed = 1; seed <= 150; seed++)
        {
            var setup = new CombatSetup(seed).Team(1, "thief", "druid", "thief", "druid");
            foreach (var id in Units("wilderness", tier)) setup.Add(0, id, 3, setup.Teams[0].Count + 1, 0);
            var r = Fight.Sim(setup).Run();
            kills += r.KillsBy(0);
            var drops = r.Events.Where(e => e.Type == "trait_proc" && e.Trait == "wilderness").ToList();
            Assert.All(drops, e => Assert.True(e.Kind == "gold" && e.Amount == 1 && e.Team == 0));
            gold += drops.Count;
        }
        int expected = kills * V("wilderness", "gold_pm", tier) / 1000;
        Assert.InRange(gold, expected * 3 / 4, expected * 5 / 4);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Varrock_stands_together(int tier)
    {
        // All in a row, with someone who isn't from Varrock behind them.
        var setup = new CombatSetup(1);
        var ids = Units("varrock", tier);
        for (int i = 0; i < ids.Length; i++) setup.Add(0, ids[i], 1, i, 0);
        setup.Add(0, "moss_giant", 1, 0, 1).Team(1, "cyclops");
        var sim = Fight.Sim(setup);
        int per = V("varrock", "reduction_pm", tier);
        int Beside(CombatUnit u) => Mine(sim).Count(o => o != u && Hex.Distance(o.Pos, u.Pos) == 1);
        int Base(string id)
        {
            var s = Fight.Sim(new CombatSetup(1).Team(0, id).Team(1, "cyclops"));
            return s.StatBonus(s.Unit(id), StatKind.DamageReductionPm);
        }
        foreach (var u in Mine(sim))
        {
            bool covered = tier == 2 || u.Def.Faction == "varrock";
            Assert.Equal(covered ? Math.Min(V("varrock", "max_allies", tier), Beside(u)) * per : 0, sim.StatBonus(u, StatKind.DamageReductionPm) - Base(u.Def.Id));
        }
        Assert.True(Beside(sim.Unit("moss_giant")) >= 1);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Morytania_heals_from_its_damage(int tier)
    {
        var sim = Sim("morytania", tier);
        Assert.All(Mine(sim), u => Assert.True(sim.StatBonus(u, StatKind.LifestealPm) >= V("morytania", "lifesteal_pm", tier)));
        var r = sim.Run();
        IsActive(r, "morytania", tier);
        Assert.Contains(r.Events, e => e.Type == "heal" && e.Src == e.Dst && e.Amount > 0);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Fremennik_grow_with_every_enemy_that_falls(int tier)
    {
        var sim = Sim("fremennik", tier, "thief", "corporeal_beast");
        var warrior = sim.Unit("fremennik_warrior");
        int before = sim.StatBonus(warrior, StatKind.DamageAmpPm);
        warrior.Hp /= 2;
        int hp = warrior.Hp;
        sim.DealDamage(null, sim.Unit("thief", 1), 99999, DamageKind.True, DamageSource.SuddenDeath, null); // whoever or whatever did it
        Assert.Equal(before + V("fremennik", "damage_pm", tier), sim.StatBonus(warrior, StatKind.DamageAmpPm));
        Assert.Equal(hp + Pm.Of(warrior.MaxHp, V("fremennik", "heal_pm", tier)), warrior.Hp);
        Assert.Equal(tier * 2, sim.Run().Events.Count(e => e.Type == "trait_proc" && e.Trait == "fremennik" && e.Count == 1 && e.Tick == 0));
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Desert_heat_wears_every_enemy_down_to_a_limit(int tier)
    {
        var r = Sim("kharidian", tier).Run();
        int every = V("kharidian", "interval", tier), step = V("kharidian", "weaken_pm", tier), max = V("kharidian", "max_pm", tier);
        var heat = r.Events.Where(e => e.Type == "status_add" && e.Status == "heat").ToList();
        Assert.Equal(3, heat.Count(e => e.Tick == every));
        Assert.All(heat, e => Assert.Equal(-Math.Min(max, e.Tick / every * step), e.Amount));
        Assert.Contains(heat, e => e.Amount == -2 * step);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Tzhaar_skin_is_hard_and_hurts(int tier)
    {
        var sim = Sim("tzhaar", tier);
        var ket = sim.Unit("tzhaar_ket");
        var r = sim.Run();
        Assert.Equal(ket.Def.Stats.Armor + V("tzhaar", "armor", tier), ket.Armor);
        int at = r.Events.FindIndex(e => e.Type == "damage" && e.Ability == "tzhaar");
        var back = r.Events[at];
        var hit = r.Events.Take(at).Last(e => e.Type == "damage" && e.Src == back.Dst && e.Dst == back.Src);
        Assert.InRange(back.Amount ?? 0, 1, Pm.Of(hit.Amount ?? 0, V("tzhaar", "reflect_pm", tier)) + 1);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Elves_charge_a_crystal_together(int tier)
    {
        var sim = Sim("elves", tier);
        var r = sim.Run();
        var elves = Mine(sim).Select(u => u.Id).ToHashSet();
        var shots = r.Events.Where(e => e.Type == "trait_proc" && e.Trait == "elves").ToList();
        int hits = r.Events.Count(e => e.Type == "damage" && e.Ability == null && e.Amount > 0 && elves.Contains(e.Src ?? -1));
        Assert.Equal(V("elves", "shots", tier), shots.Count(e => e.Tick == shots[0].Tick));
        Assert.True(shots.Count <= hits / V("elves", "hits", tier) * V("elves", "shots", tier) + V("elves", "shots", tier));
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "elves" && e.Amount > 0);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Dwarves_bring_a_cannon_as_strong_as_they_are(int tier)
    {
        var sim = Sim("dwarves", tier);
        var r = sim.Run();
        var dwarves = Mine(sim);
        var spawn = Assert.Single(r.Events, e => e.Type == "spawn" && e.Unit == DwarvesTrait.Cannon);
        Assert.Equal((0, 0, 1, "summon"), (spawn.Tick, spawn.Team ?? -1, spawn.Star ?? 0, spawn.Kind));
        Assert.Contains(spawn.Dst ?? -1, dwarves.Select(d => d.Id));
        var cannon = sim.Units.Single(u => u.Def.Id == DwarvesTrait.Cannon);
        Assert.Equal(spawn.Src, cannon.Id);
        Assert.Equal(spawn.Amount, cannon.MaxHp);
        Assert.InRange(cannon.MaxHp, 1, Pm.Of(dwarves.Sum(d => d.MaxHp), V("dwarves", "hp_pm", tier)));
        Assert.Contains(r.Events, e => e.Type == "attack" && e.Src == cannon.Id);
        Assert.DoesNotContain(r.Events, e => e.Src == cannon.Id && (e.Type is "move" or "push" or "teleport")); // it never leaves its place
        Assert.DoesNotContain(r.Events, e => e.Type == "status_add" && e.Status == "stun" && e.Dst == cannon.Id);
    }

    [Theory, MemberData(nameof(Tiers))]
    public void Gnomes_dodge_and_speed_up(int tier)
    {
        var sim = Sim("gnomes", tier);
        var guard = sim.Unit("gnome_guard");
        Assert.Equal(V("gnomes", "dodge_pm", tier), sim.StatBonus(guard, StatKind.DodgePm));
        var r = sim.Run();
        var haste = r.Events.First(e => e.Type == "status_add" && e.Status == "gnome_haste");
        Assert.Equal(V("gnomes", "attack_speed_pm", tier), haste.Amount);
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Tick == haste.Tick && e.Dst == haste.Dst && e.Amount == 0);
    }
}
