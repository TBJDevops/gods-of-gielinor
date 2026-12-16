using Pantheon.Sim.Abilities;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Tests;

/// <summary>What is special about the faction units' abilities. Most are cast by hand on a board that stands still.</summary>
public class FactionAbilityTests
{
    private static readonly GameData Data = TestData.Data;

    private static void Cast(CombatSim sim, CombatUnit caster)
    {
        caster.Casts++;
        AbilityRegistry.Get(caster.Def.Ability.Id).Cast(sim, caster);
    }

    private static int V(string unit, string key) => Data.Unit(unit).Ability.Values.Get(key, 0);

    /// <summary>The caster in the middle of the front row; the enemies opposite, from the left.</summary>
    private static CombatSim Against(string caster, params string[] enemies) =>
        Fight.Sim(new CombatSetup(5).Add(0, caster, 1, 3, 0).Team(1, enemies));

    private static List<CombatEvent> Hits(CombatResult r, string ability) =>
        r.Events.Where(e => e.Tick == 0 && e.Type == "damage" && e.Ability == ability).ToList();

    [Fact]
    public void Baby_blue_dragon_grows_up_to_a_limit()
    {
        var sim = Against("baby_blue_dragon", "moss_giant");
        var d = sim.Unit("baby_blue_dragon");
        int most = V("baby_blue_dragon", "max_growth"), step = V("baby_blue_dragon", "growth_pm");
        for (int i = 1; i <= most + 2; i++)
        {
            Cast(sim, d);
            Assert.Equal(Math.Min(i, most) * step, sim.StatBonus(d, StatKind.DamageAmpPm));
        }
    }

    [Fact]
    public void Vorkaths_firebomb_hurts_most_where_it_lands()
    {
        var sim = Against("vorkath", "corporeal_beast", "corporeal_beast", "corporeal_beast");
        int middle = sim.Units.Single(u => u.Pos == CombatSim.ToBoard(1, 1, 0)).Id;
        Cast(sim, sim.Unit("vorkath"));
        var hits = Hits(sim.Run(), "deadly_firebomb");
        Assert.Equal(3, hits.Count);
        Assert.Equal(middle, hits.MaxBy(e => e.Amount)!.Dst);
        Assert.Equal(1, hits.Count(e => e.Amount == hits.Max(h => h.Amount)));
    }

    [Theory]
    [InlineData("aubury")]
    [InlineData("chaos_elemental")]
    public void Teleports_send_an_enemy_far_away(string caster)
    {
        var sim = Against(caster, "corporeal_beast");
        var victim = sim.Unit("corporeal_beast", 1);
        var from = caster == "aubury" ? sim.Unit(caster).Pos : victim.Pos;
        Cast(sim, sim.Unit(caster));
        var r = sim.Run();
        var e = Assert.Single(r.Events, e => e.Tick == 0 && e.Type == "teleport");
        Assert.Equal(victim.Id, e.Src);
        int farthest = Enumerable.Range(0, Board<CombatUnit>.Rows).SelectMany(row => Enumerable.Range(0, Board<CombatUnit>.Cols).Select(col => Hex.Distance(new Hex(col, row), from))).Max();
        Assert.Equal(farthest, Hex.Distance(new Hex(e.Col!.Value, e.Row!.Value), from));
    }

    [Fact]
    public void Whoever_stands_firm_is_not_teleported_or_pushed_but_can_leap()
    {
        var sim = Against("aubury", "corporeal_beast");
        var u = sim.Unit("corporeal_beast", 1);
        u.SteadyUntil = 100;
        var at = u.Pos;
        sim.Teleport(u, at);
        sim.Push(u, sim.Unit("aubury").Pos, 2);
        Assert.Equal(at, u.Pos);
        sim.Push(u, sim.Unit("aubury").Pos, 2, "leap");
        Assert.NotEqual(at, u.Pos);
    }

    [Fact]
    public void Callisto_throws_enemies_back()
    {
        var sim = Against("callisto", "moss_giant", "moss_giant", "moss_giant", "moss_giant");
        var bear = sim.Unit("callisto");
        foreach (var e in sim.Enemies(bear)) sim.JumpNextTo(e, bear, "dash");
        var near = sim.UnitsNear(bear.Pos, V("callisto", "radius"), 1);
        Assert.Equal(4, near.Count);
        var before = near.Select(u => Hex.Distance(u.Pos, bear.Pos)).ToList();
        Cast(sim, bear);
        for (int i = 0; i < near.Count; i++) Assert.True(Hex.Distance(near[i].Pos, bear.Pos) >= before[i]);
        Assert.True(near.Sum(u => Hex.Distance(u.Pos, bear.Pos)) > before.Sum()); // some may have their backs to the wall
    }

    [Fact]
    public void Captain_rovin_hits_harder_among_his_men()
    {
        int Damage(params string[] men)
        {
            var setup = new CombatSetup(5).Add(0, "captain_rovin", 1, 3, 0).Add(1, "corporeal_beast", 1, 3, 0);
            for (int i = 0; i < men.Length; i++) setup.Add(0, men[i], 1, 2 + 2 * i, 0);
            var sim = Fight.Sim(setup);
            Cast(sim, sim.Unit("captain_rovin"));
            return Hits(sim.Run(), "captains_orders")[0].Amount!.Value;
        }
        Assert.True(Damage() < Damage("moss_giant"));
        Assert.True(Damage("moss_giant") < Damage("moss_giant", "cyclops"));
    }

    [Fact]
    public void Werewolf_tears_harder_at_a_bleeding_target()
    {
        var sim = Against("werewolf", "corporeal_beast");
        Cast(sim, sim.Unit("werewolf"));
        Cast(sim, sim.Unit("werewolf"));
        var hits = Hits(sim.Run(), "rend");
        Assert.True(hits[1].Amount > hits[0].Amount);
    }

    [Fact]
    public void Vanstrom_takes_everyone_who_is_fighting_him()
    {
        var sim = Against("vanstrom_klause", "moss_giant", "cyclops", "corporeal_beast");
        var vanstrom = sim.Unit("vanstrom_klause");
        var target = vanstrom.Target = sim.Unit("moss_giant", 1);
        sim.Unit("corporeal_beast", 1).Target = vanstrom;
        Cast(sim, vanstrom);
        Assert.True(target.IsStunned);
        Assert.True(sim.Unit("corporeal_beast", 1).IsStunned);
        Assert.False(sim.Unit("cyclops", 1).IsStunned);
    }

    [Fact]
    public void Verzik_takes_more_from_the_healthy_and_heals()
    {
        var sim = Against("verzik_vitur", "corporeal_beast", "thief");
        var verzik = sim.Unit("verzik_vitur");
        int hp = verzik.Hp /= 2;
        Cast(sim, verzik);
        Assert.True(verzik.Hp > hp);
        var hits = Hits(sim.Run(), "crimson_tornadoes");
        Assert.Equal(sim.Unit("corporeal_beast", 1).Id, hits[0].Dst); // the healthiest first
    }

    [Fact]
    public void A_fremennik_kill_readies_the_next_strike()
    {
        var sim = Against("fremennik_warrior", "thief", "corporeal_beast");
        var warrior = sim.Unit("fremennik_warrior");
        warrior.Mana = 0;
        warrior.Target = sim.Unit("corporeal_beast", 1);
        Cast(sim, warrior);
        Assert.Equal(0, warrior.Mana);
        warrior.Target = sim.Unit("thief", 1);
        warrior.Target.Hp = 1;
        Cast(sim, warrior);
        Assert.Equal(warrior.ManaMax, warrior.Mana);
    }

    [Fact]
    public void Koscheis_trial_leaves_nobody_in_armour()
    {
        var sim = Against("koschei", "corporeal_beast");
        var target = sim.Unit("corporeal_beast", 1);
        int armor = sim.EffectiveArmor(target), magic = sim.EffectiveMagicResist(target);
        Cast(sim, sim.Unit("koschei"));
        Assert.True(sim.EffectiveArmor(target) < armor);
        Assert.True(sim.EffectiveMagicResist(target) < magic);
    }

    [Fact]
    public void Brundts_toast_is_stronger_for_the_fallen()
    {
        int Healed(bool loss)
        {
            var sim = Fight.Sim(new CombatSetup(5).Add(0, "brundt", 1, 3, 0).Add(0, "thief", 1, 0, 0).Add(1, "corporeal_beast", 1, 3, 0));
            if (loss) sim.DealDamage(null, sim.Unit("thief"), 99999, DamageKind.True, DamageSource.SuddenDeath, null);
            var brundt = sim.Unit("brundt");
            int hp = brundt.Hp = 1;
            Cast(sim, brundt);
            return brundt.Hp - hp;
        }
        Assert.Equal(Pm.Boost(Healed(false), V("brundt", "per_fallen_pm")), Healed(true));
    }

    [Fact]
    public void Locust_rider_hops_away_from_enemies_close_by()
    {
        var sim = Fight.Sim(new CombatSetup(5).Add(0, "locust_rider", 1, 3, 0).Add(1, "moss_giant", 1, 3, 0));
        var rider = sim.Unit("locust_rider");
        var giant = sim.Unit("moss_giant", 1);
        while (Hex.Distance(rider.Pos, giant.Pos) > 1) sim.JumpNextTo(giant, rider, "dash");
        Cast(sim, rider);
        Assert.Equal(1 + V("locust_rider", "hop"), Hex.Distance(rider.Pos, giant.Pos));
        Assert.True(giant.Has(StatusKind.HealCut));
        sim.JumpNextTo(giant, rider, "dash");
        sim.AddStatus(rider, "root", StatusKind.Root, 0, 100, giant);
        var held = rider.Pos;
        Cast(sim, rider);
        Assert.Equal(held, rider.Pos);
    }

    [Fact]
    public void The_kalphite_queen_takes_wing_once()
    {
        for (int star = 1; star <= 3; star++)
        {
            var sim = Fight.Sim(new CombatSetup(5).Add(0, "kalphite_queen", star, 3, 0).Add(1, "corporeal_beast", 3, 3, 0));
            var queen = sim.Unit("kalphite_queen");
            sim.DealDamage(sim.Unit("corporeal_beast", 1), queen, 99999, DamageKind.True, DamageSource.Attack, null);
            Assert.False(queen.Alive);
            var winged = sim.Unit(KalphiteBarbs.Winged);
            Assert.True(winged.IsSummon && winged.Has(StatusKind.Airborne));
            Assert.Equal(Pm.Of(queen.MaxHp, queen.AbilityValue("second_form_pm")), winged.MaxHp);
            Assert.Equal((star, queen.AttackDamage), (winged.Star, winged.AttackDamage));
            sim.DealDamage(null, winged, 99999, DamageKind.True, DamageSource.SuddenDeath, null);
            var r = sim.Run();
            Assert.Equal(1, r.Winner);
            var spawn = Assert.Single(r.Events, e => e.Type == "spawn" && e.Unit == KalphiteBarbs.Winged && e.Kind == "summon");
            Assert.Equal((winged.Id, queen.Id), (spawn.Src ?? 0, spawn.Dst ?? 0));
        }
    }

    [Fact]
    public void The_obsidian_ring_comes_back()
    {
        var sim = Against("tzhaar_xil", "corporeal_beast");
        Cast(sim, sim.Unit("tzhaar_xil"));
        Assert.Equal(2, Hits(sim.Run(), "obsidian_ring").Count);
    }

    [Fact]
    public void Jad_takes_turns()
    {
        var sim = Against("tztok_jad", "corporeal_beast");
        var target = sim.Unit("corporeal_beast", 1);
        Cast(sim, sim.Unit("tztok_jad"));
        Assert.False(target.IsStunned);
        Cast(sim, sim.Unit("tztok_jad"));
        Assert.True(target.IsStunned);
        Cast(sim, sim.Unit("tztok_jad"));
        Assert.Equal(new[] { "magic", "physical", "magic" }, Hits(sim.Run(), "jads_wrath").Select(e => e.Kind));
    }

    [Fact]
    public void The_long_shot_gains_with_distance()
    {
        int Damage(int row)
        {
            var sim = Fight.Sim(new CombatSetup(5).Add(0, "iorwerth_archer", 1, 3, 0).Add(1, "corporeal_beast", 1, 3, row));
            Cast(sim, sim.Unit("iorwerth_archer"));
            return Hits(sim.Run(), "long_shot")[0].Amount!.Value;
        }
        Assert.True(Damage(0) < Damage(2));
    }

    [Theory]
    [InlineData("corporeal_beast", 2)]
    [InlineData("iorwerth_archer", 1)]
    public void The_crystal_halberd_hits_big_enemies_twice(string enemy, int hits)
    {
        var sim = Against("elf_warrior", enemy);
        Cast(sim, sim.Unit("elf_warrior"));
        var dealt = Hits(sim.Run(), "crystal_halberd");
        Assert.Equal(hits, dealt.Count(e => e.Tick == dealt[0].Tick)); // the first cast
    }

    [Theory]
    [InlineData("arianwyn")]
    [InlineData("gnome_baller")]
    public void Mana_goes_to_whoever_is_closest_to_casting(string caster)
    {
        var sim = Fight.Sim(new CombatSetup(5).Add(0, caster, 1, 3, 0).Add(0, "vorkath", 1, 1, 0).Add(0, "callisto", 1, 5, 0).Add(1, "corporeal_beast", 1, 3, 0));
        var ready = sim.Unit("callisto");
        ready.Mana = ready.ManaMax / 2;
        sim.Unit("vorkath").Mana = 0;
        int before = ready.Mana;
        Cast(sim, sim.Unit(caster));
        Assert.Equal(Math.Min(ready.ManaMax, before + V(caster, "mana")), ready.Mana);
        if (caster == "gnome_baller") Assert.Equal(0, sim.Unit("vorkath").Mana);
    }

    [Fact]
    public void A_black_guards_shield_counts_his_armour()
    {
        int Shielded(int armor)
        {
            var sim = Against("black_guard", "corporeal_beast");
            var guard = sim.Unit("black_guard");
            guard.AddBonus(StatKind.Armor, armor);
            Cast(sim, guard);
            return guard.Shields.Sum(s => s.Amount);
        }
        Assert.Equal(Pm.Of(100, V("black_guard", "armor_pm")), Shielded(100) - Shielded(0), 1.0);
    }

    [Fact]
    public void A_kebab_heals_anything_between_its_limits()
    {
        var amounts = new HashSet<int>();
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = Fight.Sim(new CombatSetup(seed).Add(0, "drunken_dwarf", 1, 3, 0).Add(0, "corporeal_beast", 1, 0, 0).Add(1, "moss_giant", 1, 3, 0));
            var ally = sim.Unit("corporeal_beast");
            int hp = ally.Hp = 1;
            Cast(sim, sim.Unit("drunken_dwarf"));
            amounts.Add(ally.Hp - hp);
            Assert.InRange(ally.Hp - hp, V("drunken_dwarf", "heal_min"), V("drunken_dwarf", "heal_max"));
        }
        Assert.True(amounts.Count > 5);
    }

    [Fact]
    public void Veldaban_has_everyone_around_him_strike()
    {
        var sim = Fight.Sim(new CombatSetup(5).Add(0, "commander_veldaban", 1, 3, 0).Add(0, "moss_giant", 1, 2, 0).Add(1, "corporeal_beast", 1, 3, 0));
        Cast(sim, sim.Unit("commander_veldaban"));
        var hits = Hits(sim.Run(), "fire_at_will");
        Assert.Equal(new[] { sim.Unit("commander_veldaban").Id, sim.Unit("moss_giant").Id }, hits.Select(e => e.Src!.Value).OrderBy(i => i));
    }
}
