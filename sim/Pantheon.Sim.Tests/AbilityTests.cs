using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Tests;

public class AbilityTests
{
    /// <summary>A fight in which the caster has a full mana bar from the start, against a small crowd.</summary>
    private static CombatSim Sim(string caster, int star = 1, params string[] enemies)
    {
        var setup = new CombatSetup(5);
        setup.Teams[0].Add(new Placement(caster, star, 3, 0).With(StatKind.StartMana, 9999));
        setup.Add(0, "moss_giant", 1, 2, 0);
        if (enemies.Length == 0) enemies = new[] { "moss_giant", "cyclops", "corporeal_beast" };
        for (int i = 0; i < enemies.Length; i++) setup.Add(1, enemies[i], 1, 2 + i, 0);
        return Fight.Sim(setup);
    }

    private static List<CombatEvent> During(CombatResult r, string ability)
    {
        int at = r.Events.FindIndex(e => e.Type == "cast" && e.Ability == ability);
        Assert.True(at >= 0, ability + " was never cast");
        return r.Events.Skip(at + 1).TakeWhile(e => e.Tick == r.Events[at].Tick && e.Type != "cast" && e.Type != "attack").ToList();
    }

    public static IEnumerable<object[]> Casters() => TestData.Data.Units.Where(u => u.Ability.Id != "none" && u.Ability.Id != "fixture").Select(u => new object[] { u.Id });

    [Theory]
    [MemberData(nameof(Casters))]
    public void Every_ability_does_something_when_cast(string id)
    {
        for (int star = 1; star <= 3; star++)
        {
            var sim = Sim(id, star);
            sim.Units.Last(u => u.Team == 0).Hp /= 2; // someone to heal
            var during = During(sim.Run(), TestData.Data.Unit(id).Ability.Id);
            Assert.Contains(during, e => e.Type is "damage" or "heal" or "shield" or "status_add");
        }
    }

    [Fact]
    public void Imp_ambush_always_crits()
    {
        var r = Sim("imp", 3).Run();
        Assert.All(r.Events.Where(e => e.Type == "damage" && e.Ability == "imp_ambush"), e => Assert.True(e.Crit));
    }

    [Fact]
    public void Holy_shield_bursts_when_broken()
    {
        var r = Fight.Sim(new CombatSetup(5).Add(0, "saradomin_knight", 1, 3, 0).Add(1, "bloodveld", 3, 3, 0)).Run();
        Assert.Contains(r.Events, e => e.Type == "shield" && e.Status == "holy_shield");
        Assert.Contains(r.Events, e => e.Type == "damage" && e.Ability == "holy_shield");
    }

    [Theory]
    [InlineData("justiciar_zachariah", "stun")]
    [InlineData("glacies", "root")]
    [InlineData("glacies", "slow")]
    [InlineData("wingman_skree", "silence")]
    [InlineData("hobgoblin", "taunt")]
    [InlineData("growler", "weaken")]
    [InlineData("ork_warrior", "sunder")]
    [InlineData("sergeant_steelwill", "vulnerable")]
    [InlineData("mercenary_mage", "mr_shred")]
    [InlineData("kril_tsutsaroth", "heal_cut")]
    [InlineData("fumus", "poison")]
    [InlineData("balfrug_kreeyath", "burn")]
    [InlineData("zakln_gritch", "bleed")]
    public void Harmful_effects_have_their_usual_names(string id, string status)
    {
        // Close enough for the ones that only reach what is next to them.
        var setup = new CombatSetup(5).Add(0, id, 1, 3, 0).Add(0, "moss_giant", 1, 2, 0).Add(1, "corporeal_beast", 1, 3, 0).Add(1, "cyclops", 1, 2, 0);
        var r = Fight.Sim(setup).Run();
        Assert.Contains(r.Events, e => e.Type == "status_add" && e.Status == status);
    }

    // ---------------- What the statuses do ----------------

    private static (CombatSim sim, CombatUnit a, CombatUnit b) Duel(string a = "thief", string b = "moss_giant", int rowB = 0)
    {
        var sim = Fight.Sim(new CombatSetup(3).Add(0, a, 1, 3, 0).Add(1, b, 1, 3, rowB));
        return (sim, sim.Units[0], sim.Units[1]);
    }

    [Fact]
    public void Rooted_units_do_not_move()
    {
        var (sim, a, b) = Duel();
        sim.AddStatus(a, "root", StatusKind.Root, 0, 60, b);
        Assert.All(sim.Run().Events.Where(e => e.Type is "move" or "dash" or "leap" && e.Src == a.Id), e => Assert.True(e.Tick >= 60));
    }

    [Fact]
    public void Silenced_units_do_not_cast()
    {
        var (sim, a, b) = Duel("fumus");
        a.Mana = a.ManaMax;
        sim.AddStatus(a, "silence", StatusKind.Silence, 0, 40, b);
        Assert.Equal(40, sim.Run().Events.First(e => e.Type == "cast" && e.Src == a.Id).Tick);
    }

    [Fact]
    public void Taunted_units_go_for_the_taunter()
    {
        var sim = Fight.Sim(new CombatSetup(3).Add(0, "fumus", 1, 3, 0).Add(1, "cyclops", 1, 3, 0).Add(1, "moss_giant", 1, 0, 3));
        var far = sim.Unit("moss_giant", 1);
        sim.AddStatus(sim.Units[0], "taunt", StatusKind.Taunt, 0, 400, far);
        Assert.Equal(far.Id, sim.Run().Events.First(e => e.Type == "attack" && e.Src == 1).Dst);
    }

    [Fact]
    public void Sunder_shred_and_heal_cut_take_their_share()
    {
        var (sim, a, b) = Duel();
        sim.AddStatus(b, "sunder", StatusKind.ArmorShred, 500, 40, a);
        sim.AddStatus(b, "mr_shred", StatusKind.MrShred, 1000, 40, a);
        sim.AddStatus(b, "heal_cut", StatusKind.HealCut, 500, 40, a);
        Assert.Equal(b.Armor / 2, sim.EffectiveArmor(b));
        Assert.Equal(0, sim.EffectiveMagicResist(b));
        b.Hp = 100;
        Assert.Equal(50, sim.Heal(null, b, 100, null));
        sim.Cleanse(b);
        Assert.Empty(b.Statuses);
    }

    [Fact]
    public void Dodging_shows_as_zero_damage()
    {
        var (sim, a, _) = Duel("thief", "goblin");
        a.AddBonus(StatKind.DodgePm, 1000); // capped below certainty
        var hits = sim.Run().Events.Where(e => e.Type == "damage" && e.Dst == a.Id && e.Ability == null).ToList();
        Assert.Contains(hits, e => e.Amount == 0);
    }

    [Fact]
    public void A_push_moves_units_away_over_free_ground_only()
    {
        var (sim, a, b) = Duel();
        int row = b.Pos.Row;
        sim.Push(b, new Hex(b.Pos.Col, row - 1), 2);
        var push = sim.Run().Events.First(e => e.Type == "push");
        Assert.Equal(b.Id, push.Src);
        Assert.Equal(row + 2, push.Row);
    }

    [Fact]
    public void A_line_hits_what_stands_behind_the_target_and_nothing_beside_it()
    {
        var sim = Fight.Sim(new CombatSetup(3).Add(0, "armadyl_ranger", 1, 3, 0)
            .Add(1, "cyclops", 1, 3, 0).Add(1, "moss_giant", 1, 3, 2).Add(1, "cow", 1, 0, 2).Add(1, "goblin", 1, 6, 2));
        var shooter = sim.Units[0];
        var first = sim.Unit("cyclops", 1);
        var line = sim.EnemiesInLine(shooter, first.Pos);
        Assert.Contains(first, line);
        Assert.Contains(sim.Unit("moss_giant", 1), line);
        Assert.DoesNotContain(sim.Unit("cow", 1), line);
        Assert.DoesNotContain(sim.Unit("goblin", 1), line);
    }

    // ---------------- Abilities with a twist ----------------

    [Fact]
    public void Nex_cycles_through_smoke_shadow_blood_and_ice()
    {
        var setup = new CombatSetup(5).Add(1, "giant_mole", 3, 3, 0).Add(1, "giant_mole", 3, 1, 0);
        setup.Teams[0].Add(new Placement("nex", 1, 3, 0).With(StatKind.MaxHp, 20000).With(StatKind.AttackSpeedPm, 1500));
        var r = Fight.Sim(setup).Run();
        var seen = r.Events.Where(e => e.Src == 1 && (e.Type == "status_add" || (e.Type == "heal" && e.Ability == "ancient_magicks")))
            .Select(e => e.Status ?? "blood").Distinct().ToList();
        Assert.Equal(new[] { "poison", "weaken", "blood", "stun" }, seen.Take(4));
    }

    [Fact]
    public void Azzanadra_finishes_what_is_nearly_dead()
    {
        var sim = Sim("azzanadra", 1, "corporeal_beast");
        var victim = sim.Unit("corporeal_beast", 1);
        victim.Hp = victim.MaxHp * 27 / 100;
        var during = During(sim.Run(), "judgement_of_zaros");
        Assert.Equal(2, during.Count(e => e.Type == "damage"));
        Assert.Contains(during, e => e.Type == "death" && e.Dst == victim.Id);
    }

    [Fact]
    public void Kilisa_dives_again_after_a_kill()
    {
        var during = During(Sim("flight_kilisa", 3, "goblin", "giant_rat", "dark_wizard").Run(), "death_from_above");
        Assert.Equal(3, during.Count(e => e.Type == "death"));
    }

    [Fact]
    public void Dharok_swings_harder_when_hurt()
    {
        int Hit(int hpPm)
        {
            var sim = Sim("dharok", 1, "corporeal_beast");
            var d = sim.Unit("dharok");
            d.Hp = Pm.Of(d.MaxHp, hpPm);
            return During(sim.Run(), "wretched_strength").First(e => e.Type == "damage").Amount!.Value;
        }
        Assert.True(Hit(100) > 2 * Hit(1000));
    }

    [Fact]
    public void The_wise_old_mans_lightning_never_hits_the_same_enemy_twice()
    {
        var hit = During(Sim("wise_old_man").Run(), "old_tricks").Where(e => e.Type == "damage").Select(e => e.Dst).ToList();
        Assert.Equal(3, hit.Count);
        Assert.Equal(3, hit.Distinct().Count());
    }

    [Fact]
    public void Stolen_mana_changes_hands()
    {
        var sim = Sim("thief", 1, "corporeal_beast");
        var victim = sim.Unit("corporeal_beast", 1);
        victim.Mana = 30;
        sim.Units[0].Target = victim;
        Abilities.AbilityRegistry.Get("pickpocket").Cast(sim, sim.Units[0]);
        Assert.True(victim.Mana < 30);
    }

    [Fact]
    public void The_tortoise_crew_fights_on()
    {
        var r = Fight.Sim(new CombatSetup(5).Add(0, "battle_tortoise", 1, 3, 0).Add(1, "king_black_dragon", 3, 3, 0)).Run();
        var crew = r.Events.Where(e => e.Type == "spawn" && e.Kind == "summon").ToList();
        Assert.Equal(new[] { "tortoise_driver", "tortoise_archer", "tortoise_mage" }, crew.Select(e => e.Unit));
        Assert.All(crew, e => Assert.Equal(1, e.Dst));
        Assert.Equal(1, r.KillsBy(1));
    }

    [Fact]
    public void Units_that_join_late_never_share_a_hex()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var pos = new Dictionary<int, Hex>();
            foreach (var e in Fight.Sim(Samples.SampleBoards.BandosVsZaros(TestData.Data, seed)).Run().Events)
            {
                if (e.Type is "spawn" or "move" or "leap" or "dash" or "push") pos[e.Src!.Value] = new Hex(e.Col!.Value, e.Row!.Value);
                if (e.Type == "death") pos.Remove(e.Dst!.Value);
                Assert.Equal(pos.Count, pos.Values.Distinct().Count());
            }
        }
    }
}
