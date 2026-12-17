using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.Samples;

namespace Pantheon.Sim.Tests;

/// <summary>Short ways to set up a fight and look at what happened in it.</summary>
internal static class Fight
{
    public static CombatSim Sim(CombatSetup setup) => new(TestData.Data, setup);

    /// <summary>Puts 1-star units of one team on the board: front row from the left, then the rows behind it.</summary>
    public static CombatSetup Team(this CombatSetup setup, int team, params string[] ids)
    {
        for (int i = 0; i < ids.Length; i++) setup.Add(team, ids[i], 1, i % 7, i / 7);
        return setup;
    }

    public static CombatSetup WithGod(this CombatSetup setup, int team, string god) =>
        setup.AddEffect(team, new EffectRef(god, TestData.Data.God(god)!.Values));

    public static CombatUnit Unit(this CombatSim sim, string id, int team = 0) => sim.Units.First(u => u.Team == team && u.Def.Id == id);

    public static int V(string trait, string key, int tier = 1) => TestData.Data.Trait(trait).Values.Get(key, tier - 1);
}

public class TraitTests
{
    private static CombatResult Run(CombatSetup setup) => Fight.Sim(setup).Run();

    private static CombatEvent? TraitActive(CombatResult r, int team, string trait) =>
        r.Events.FirstOrDefault(e => e.Type == "trait_active" && e.Team == team && e.Trait == trait);

    [Fact]
    public void Duplicate_units_count_once()
    {
        var r = Run(new CombatSetup(1)
            .Add(0, "saradomin_ranger", 1, 0, 3).Add(0, "saradomin_ranger", 1, 1, 3)
            .Add(1, "saradomin_knight", 1, 3, 0));
        Assert.Null(TraitActive(r, 0, "holy_light")); // two copies = 1 unique Holy Light unit
    }

    // ---------------- Domains ----------------

    [Fact]
    public void Holy_light_six_opens_with_bolts_and_chains_abilities()
    {
        var r = Run(SampleBoards.SaradominVsZamorak(42));
        Assert.Equal(3, TraitActive(r, 0, "holy_light")!.Tier);
        Assert.Equal(Fight.V("holy_light", "opening_bolt_targets", 3),
            r.Events.Count(e => e.Type == "damage" && e.Tick == 0 && e.Ability == "holy_light" && e.Src == null));
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "holy_light" && e.Src != null);
        Assert.Contains(r.Events, e => e.Type == "status_add" && e.Status == "holy_light_shred");
    }

    [Fact]
    public void Chaos_takedowns_grant_stacks()
    {
        var r = Run(new CombatSetup(1).Add(0, "bloodveld", 3, 2, 0).Add(0, "imp", 3, 4, 0).Team(1, "thief", "druid"));
        Assert.Contains(r.Events, e => e.Type == "trait_proc" && e.Trait == "chaos" && e.Count >= 1);
    }

    [Fact]
    public void Warfare_shields_grow_back_and_breaking_one_throws_enemies_off()
    {
        var setup = new CombatSetup(1).Team(0, "hobgoblin", "cyclops", "ork_warrior", "goblin_priest")
            .Add(1, "bloodveld", 3, 5, 0).Add(1, "tstanon_karlak", 3, 4, 0).Add(1, "imp", 3, 6, 0);
        var r = Run(setup);
        var shields = r.Events.Where(e => e.Type == "shield" && e.Status == "warfare").ToList();
        Assert.Equal(4, shields.Count(e => e.Tick == 0 && e.Amount == Fight.V("warfare", "shield", 2)));
        Assert.Contains(shields, e => e.Tick > 0 && e.Amount <= Fight.V("warfare", "regrow", 2));
        var broke = r.Events.First(e => e.Type == "trait_proc" && e.Trait == "warfare");
        Assert.Contains(r.Events, e => e.Tick == broke.Tick && e.Type == "status_add" && e.Status == "stun" && e.Src == broke.Src);
        Assert.Contains(r.Events, e => e.Type == "push");
    }

    [Fact]
    public void Shadow_units_rise_once_as_weaker_shades_that_do_not_count()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "zaros_warrior", "blood_reaver")
            .Add(1, "kril_tsutsaroth", 3, 3, 0).Add(1, "bloodveld", 3, 2, 0));
        var r = sim.Run();
        var shades = r.Events.Where(e => e.Type == "spawn" && e.Kind == "shade").ToList();
        Assert.Equal(2, shades.Count);
        Assert.All(shades, s =>
        {
            var from = sim.Units[s.Dst!.Value - 1];
            Assert.Equal(from.Def.Id, s.Unit);
            Assert.Equal(Pm.Of(from.MaxHp, Fight.V("shadow", "shade_pm")), s.Amount);
            Assert.Equal(s.Src, sim.Units[s.Src!.Value - 1].Id); // IDs stay index + 1
        });
        Assert.Equal(4, r.Events.Count(e => e.Type == "death"));
        Assert.Equal(2, r.KillsBy(1));
    }

    [Fact]
    public void Tempest_sends_a_wind_every_few_attacks()
    {
        var r = Run(new CombatSetup(1).Team(0, "guardian_of_armadyl", "armadyl_ranger").Add(1, "moss_giant", 3, 3, 0));
        int attacks = Fight.V("tempest", "attacks");
        int ranger = r.Units.First(u => u.Def.Id == "armadyl_ranger").Id;
        int hits = r.Events.Count(e => e.Type == "damage" && e.Src == ranger && e.Ability == null && e.Amount > 0);
        Assert.Equal(hits / attacks, r.Events.Count(e => e.Type == "trait_proc" && e.Trait == "tempest" && e.Src == ranger));
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "tempest" && e.Kind == "magic");
    }

    // ---------------- Classes ----------------

    [Fact]
    public void Knights_gain_armor_and_six_of_them_hold_together()
    {
        var sim = Fight.Sim(new CombatSetup(1)
            .Team(0, "saradomin_knight", "hobgoblin", "zaros_warrior", "guardian_of_armadyl", "skeleton", "torag")
            .Team(1, "cow"));
        var knight = sim.Unit("saradomin_knight");
        sim.Run();
        Assert.Equal(knight.Def.Stats.Armor + Fight.V("knight", "armor", 3), knight.Armor);

        var apart = Fight.Sim(new CombatSetup(1)
            .Team(0, "saradomin_knight", "hobgoblin", "zaros_warrior", "guardian_of_armadyl", "torag").Add(0, "skeleton", 1, 6, 3)
            .Team(1, "cow"));
        Assert.Equal(0, apart.StatBonus(apart.Unit("skeleton"), StatKind.DamageReductionPm));
        Assert.True(apart.StatBonus(apart.Unit("torag"), StatKind.DamageReductionPm) >= Fight.V("knight", "reduction_pm", 3));
    }

    [Fact]
    public void Brute_gives_team_and_brute_hp()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "ork_warrior", "bloodveld", "saradomin_ranger").Team(1, "saradomin_knight"));
        sim.Run();
        var ranger = sim.Unit("saradomin_ranger");
        var ork = sim.Unit("ork_warrior");
        Assert.Equal(ranger.Def.Stats.Hp + Fight.V("brute", "team_hp"), ranger.MaxHp);
        Assert.Equal(ork.Def.Stats.Hp + Fight.V("brute", "team_hp") + Fight.V("brute", "brute_hp"), ork.MaxHp);
    }

    [Fact]
    public void Berserkers_hit_harder_the_more_hp_they_lost()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "barbarian", "ork_warrior").Team(1, "cow"));
        var b = sim.Unit("barbarian");
        Assert.Equal(0, sim.StatBonus(b, StatKind.DamageAmpPm));
        b.Hp = b.MaxHp / 2;
        Assert.InRange(sim.StatBonus(b, StatKind.DamageAmpPm), Fight.V("berserker", "damage_pm") / 2 - 1, Fight.V("berserker", "damage_pm") / 2 + 1);
    }

    [Fact]
    public void Rangers_attack_faster_the_further_their_target()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "saradomin_ranger", "zamorak_ranger").Team(1, "cow"));
        var ranger = sim.Unit("saradomin_ranger");
        Assert.Equal(Fight.V("ranger", "attack_speed_pm"), sim.StatBonus(ranger, StatKind.AttackSpeedPm));
        ranger.Target = sim.Unit("cow", 1);
        int hexes = Math.Min(Fight.V("ranger", "max_hexes"), Hex.Distance(ranger.Pos, ranger.Target.Pos));
        Assert.Equal(Fight.V("ranger", "attack_speed_pm") + hexes * Fight.V("ranger", "attack_speed_pm_per_hex"), sim.StatBonus(ranger, StatKind.AttackSpeedPm));
    }

    [Fact]
    public void Rogues_leap_to_the_backline()
    {
        var r = Run(new CombatSetup(1)
            .Add(0, "thief", 1, 3, 0).Add(0, "imp", 1, 4, 0)
            .Add(1, "saradomin_knight", 1, 3, 0).Add(1, "saradomin_ranger", 1, 3, 3));
        var leaps = r.Events.Where(e => e.Type == "leap").ToList();
        Assert.Equal(2, leaps.Count);
        Assert.All(leaps, l => Assert.Equal(0, l.Tick));
        var ranger = CombatSim.ToBoard(1, 3, 3);
        Assert.All(leaps, l => Assert.True(Hex.Distance(new Hex(l.Col!.Value, l.Row!.Value), ranger) <= 1));
    }

    [Fact]
    public void Mages_strengthen_abilities_and_start_with_mana()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "fumus", "mercenary_mage", "thief").Team(1, "cow"));
        sim.Run();
        Assert.Equal(Fight.V("mage", "mage_power_pm"), sim.StatBonus(sim.Unit("fumus"), StatKind.AbilityPowerPm));
        Assert.Equal(Fight.V("mage", "team_power_pm"), sim.StatBonus(sim.Unit("thief"), StatKind.AbilityPowerPm));
        Assert.Equal(1000 + Fight.V("mage", "mage_power_pm"), sim.WithAbilityPower(sim.Unit("fumus"), 1000));
    }

    [Fact]
    public void Priests_heal_the_most_wounded_and_lift_harmful_effects()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "druid", "goblin_priest", "hobgoblin").Add(1, "cow", 1, 6, 3));
        var hurt = sim.Unit("hobgoblin");
        hurt.Hp = 100;
        sim.AddStatus(hurt, "slow", StatusKind.AttackSpeed, -300, 1000, sim.Unit("cow", 1));
        var r = sim.Run();
        int tick = Fight.V("priest", "interval");
        Assert.Contains(r.Events, e => e.Tick == tick && e.Type == "heal" && e.Ability == "priest" && e.Dst == hurt.Id && e.Amount == Fight.V("priest", "heal"));
        Assert.Contains(r.Events, e => e.Tick == tick && e.Type == "status_remove" && e.Status == "slow" && e.Dst == hurt.Id);
    }

    [Fact]
    public void Commanders_help_only_allies_near_them()
    {
        var sim = Fight.Sim(new CombatSetup(1)
            .Add(0, "duradel", 1, 0, 0).Add(0, "nieve", 1, 1, 0).Add(0, "thief", 1, 2, 0).Add(0, "druid", 1, 6, 3)
            .Team(1, "cow"));
        Assert.Equal(Fight.V("commander", "damage_pm"), sim.StatBonus(sim.Unit("thief"), StatKind.DamageAmpPm));
        Assert.Equal(sim.Unit("thief").Armor + Fight.V("commander", "resist"), sim.EffectiveArmor(sim.Unit("thief")));
        Assert.Equal(0, sim.StatBonus(sim.Unit("druid"), StatKind.DamageAmpPm));
    }

    [Fact]
    public void Beasts_are_bigger_and_cleave()
    {
        var sim = Fight.Sim(new CombatSetup(1).Add(0, "khazard_scorpion", 2, 3, 0).Add(0, "basilisk", 2, 4, 0)
            .Add(1, "moss_giant", 1, 2, 0).Add(1, "cyclops", 1, 3, 0).Add(1, "hobgoblin", 1, 4, 0));
        var b = sim.Unit("basilisk");
        int before = b.MaxHp;
        var r = sim.Run();
        Assert.Equal(before + Pm.Of(before, Fight.V("beast", "hp_pm")), b.MaxHp);
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "beast");
    }

    [Fact]
    public void Slayers_deal_more_to_bigger_enemies()
    {
        int Damage(string target)
        {
            var sim = Fight.Sim(new CombatSetup(1).Team(0, "duradel", "turael").Team(1, target));
            var big = sim.Unit(target, 1);
            return sim.DealDamage(sim.Unit("duradel"), big, 100, DamageKind.True, DamageSource.Trait, null);
        }
        Assert.Equal(100, Damage("thief"));
        Assert.Equal(100 + Fight.V("slayer", "damage_pm") / 10, Damage("giant_mole"));
    }

    // ---------------- Kin ----------------

    [Fact]
    public void Humans_take_less_damage()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "thief", "druid", "barbarian").Team(1, "cow"));
        Assert.Equal(1000 - Fight.V("human", "reduction_pm"), 10 * sim.DealDamage(null, sim.Unit("thief"), 100, DamageKind.True, DamageSource.Trait, null));
    }

    [Fact]
    public void Demons_attacks_burn()
    {
        var r = Run(new CombatSetup(1).Team(0, "bloodveld", "blood_reaver").Add(1, "cow", 3, 0, 0));
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "demon" && e.Kind == "magic");
    }

    [Fact]
    public void Goblinoids_get_angry_when_one_dies()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "hobgoblin", "goblin_priest").Team(1, "cow"));
        var hob = sim.Unit("hobgoblin");
        Assert.Equal(0, sim.StatBonus(hob, StatKind.AttackSpeedPm));
        sim.DealDamage(null, sim.Unit("goblin_priest"), 99999, DamageKind.True, DamageSource.Trait, null);
        Assert.Equal(Fight.V("goblinoid", "attack_speed_pm"), sim.StatBonus(hob, StatKind.AttackSpeedPm));
    }

    [Fact]
    public void Giants_are_bigger_and_stand_firm_at_first()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "cyclops", "moss_giant").Team(1, "cow"));
        sim.Run();
        var giant = sim.Unit("moss_giant");
        Assert.True(giant.MaxHp > giant.Def.Stats.Hp + Fight.V("brute", "team_hp") + Fight.V("brute", "brute_hp"));
        Assert.Equal(Fight.V("giant", "steady_ticks"), giant.SteadyUntil);

        var fresh = Fight.Sim(new CombatSetup(1).Team(0, "cyclops").Team(1, "cow"));
        var u = fresh.Unit("cyclops");
        u.SteadyUntil = 100;
        var at = u.Pos;
        fresh.AddStatus(u, "stun", StatusKind.Stun, 0, 20, fresh.Unit("cow", 1));
        fresh.Push(u, new Hex(0, 9), 2);
        Assert.False(u.IsStunned);
        Assert.Equal(at, u.Pos);
    }

    [Fact]
    public void Melee_attacks_miss_winged_units_at_first()
    {
        var r = Run(new CombatSetup(1).Team(0, "armadyl_warrior", "flight_kilisa").Add(1, "goblin", 3, 0, 0).Add(1, "thief", 3, 1, 0));
        int airborne = Fight.V("winged", "airborne_ticks");
        var winged = r.Units.Where(u => u.Team == 0).Select(u => u.Id).ToHashSet();
        var early = r.Events.Where(e => e.Type == "damage" && e.Ability == null && winged.Contains(e.Dst!.Value) && e.Tick < airborne).ToList();
        Assert.NotEmpty(early);
        Assert.All(early, e => Assert.Equal(0, e.Amount));
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == null && winged.Contains(e.Dst!.Value) && e.Amount > 0);
    }

    [Fact]
    public void Undead_hits_slow()
    {
        var r = Run(new CombatSetup(1).Team(0, "skeleton", "torag").Add(1, "moss_giant", 2, 0, 0));
        Assert.Contains(r.Events, e => e.Type == "status_add" && e.Status == "slow" && e.Amount == -Fight.V("undead", "slow_pm"));
    }

    [Fact]
    public void Four_undead_also_weaken_what_they_hit()
    {
        CombatEvent? Chill(params string[] team) => Run(new CombatSetup(1).Team(0, team).Add(1, "moss_giant", 3, 0, 0)).Events.FirstOrDefault(e => e.Type == "status_add" && e.Status == "grave_chill");
        Assert.Null(Chill("skeleton", "torag"));
        Assert.Equal(-Fight.V("undead", "weaken_pm", 2), Chill("skeleton", "torag", "verac", "guthan")!.Amount);
    }

    [Fact]
    public void One_mahjarrat_is_enough()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "azzanadra").Team(1, "cow"));
        sim.Run();
        var a = sim.Unit("azzanadra");
        Assert.Equal(a.Def.Stats.Hp + Pm.Of(a.Def.Stats.Hp, Fight.V("mahjarrat", "power_pm")), a.MaxHp);
        Assert.Equal(Fight.V("mahjarrat", "power_pm"), sim.StatBonus(a, StatKind.AbilityPowerPm));
    }
}

public class GodPowerTests
{
    [Fact]
    public void Saradomin_strikes_the_healthiest_enemy_once()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "hobgoblin", "cyclops").Team(1, "cyclops", "hobgoblin").WithGod(0, "saradomin"));
        var bolts = sim.Run().Events.Where(e => e.Type == "damage" && e.Ability == "saradomin").ToList();
        Assert.Equal(TestData.Data.God("saradomin")!.Values.Get("at_tick", 0), Assert.Single(bolts).Tick);
    }

    [Fact]
    public void Zamorak_speeds_everyone_up_per_enemy_killed()
    {
        var sim = Fight.Sim(new CombatSetup(1).Team(0, "hobgoblin").Team(1, "cow", "goblin").WithGod(0, "zamorak"));
        sim.DealDamage(null, sim.Unit("goblin", 1), 99999, DamageKind.True, DamageSource.Trait, null);
        Assert.Equal(TestData.Data.God("zamorak")!.Values.Get("attack_speed_pm", 0), sim.StatBonus(sim.Unit("hobgoblin"), StatKind.AttackSpeedPm));
        Assert.Equal(0, sim.StatBonus(sim.Unit("cow", 1), StatKind.AttackSpeedPm));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Bandos_shields_the_front_row(int team)
    {
        var r = Fight.Sim(new CombatSetup(1).Add(team, "hobgoblin", 1, 3, 0).Add(team, "skeleton", 1, 3, 1).Team(1 - team, "cow").WithGod(team, "bandos")).Run();
        var shield = Assert.Single(r.Events, e => e.Type == "shield" && e.Status == "bandos");
        Assert.Equal("hobgoblin", r.Units[shield.Dst!.Value - 1].Def.Id);
    }

    [Fact]
    public void Zaros_raises_only_the_first_to_fall()
    {
        var r = Fight.Sim(new CombatSetup(1).Team(0, "thief", "druid", "barbarian").Add(1, "king_black_dragon", 3, 3, 0).WithGod(0, "zaros")).Run();
        Assert.Single(r.Events, e => e.Type == "spawn" && e.Kind == "shade");
    }

    [Fact]
    public void Armadyl_makes_the_first_attacks_miss()
    {
        var r = Fight.Sim(new CombatSetup(1).Team(0, "hobgoblin").Team(1, "cow").WithGod(0, "armadyl")).Run();
        var hits = r.Events.Where(e => e.Type == "damage" && e.Dst == 1 && e.Ability == null).ToList();
        int misses = TestData.Data.God("armadyl")!.Values.Get("attacks", 0);
        Assert.All(hits.Take(misses), e => Assert.Equal(0, e.Amount));
        Assert.All(hits.Skip(misses), e => Assert.True(e.Amount > 0));
    }
}
