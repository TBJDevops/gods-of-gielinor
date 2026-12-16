using Pantheon.Sim.Abilities;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Tests;

/// <summary>Rules the whole roster has to follow (docs 02 and 03), and the champions' kits.</summary>
public class RosterTests
{
    private static readonly GameData Data = TestData.Data;

    [Fact]
    public void Every_god_has_eight_units_spread_over_the_costs()
    {
        Assert.Equal(new[] { "armadyl", "bandos", "saradomin", "zamorak", "zaros" }, Data.PlayableGods());
        foreach (var god in Data.PlayableGods())
            Assert.Equal(new[] { 1, 1, 2, 2, 3, 3, 4, 5 },
                Data.Units.Where(u => u.Category == UnitCategory.God && Data.GodOfUnit(u) == god).Select(u => u.Cost).OrderBy(c => c));
    }

    [Fact]
    public void Every_gods_units_can_hold_a_line_deal_damage_and_support()
    {
        foreach (var god in Data.PlayableGods())
        {
            var units = Data.Units.Where(u => u.Category == UnitCategory.God && Data.GodOfUnit(u) == god).ToList();
            Assert.Contains(units, u => u.Classes.Any(c => c is "knight" or "brute"));
            Assert.Contains(units, u => u.Classes.Contains("priest"));
            Assert.Contains(units, u => u.Classes.Any(c => c is "mage" or "ranger" or "rogue" or "berserker"));
        }
    }

    [Fact]
    public void Every_god_has_two_champions_with_six_followers_each()
    {
        foreach (var god in Data.PlayableGods()) Assert.True(Data.Champions.Count(c => c.Links.Contains(god)) >= 2, god);
        foreach (var c in Data.Champions)
        {
            Assert.Equal(new[] { 2, 2, 2 }, c.Followers.Select(t => t.Count));
            Assert.True(ChampionKits.Exists(c.Id));
            Assert.DoesNotContain("{", Describe.Kit(c));
        }
    }

    [Fact]
    public void Every_trait_on_a_unit_works_and_says_so()
    {
        foreach (var id in Data.Units.SelectMany(u => u.AllTraits()).Distinct())
        {
            var t = Data.Trait(id);
            Assert.True(TraitRegistry.Exists(id), id);
            Assert.NotEqual("", t.Text);
            Assert.DoesNotContain("{", Describe.Fill(t.Text, t.Values, 0));
            for (int tier = 1; tier <= t.Breakpoints.Count; tier++) Assert.NotEqual("", Describe.TraitTier(t, tier));
        }
        Assert.All(Data.Traits, t => Assert.Contains(Data.Units, u => u.AllTraits().Contains(t.Id)));
    }

    [Fact]
    public void Every_ability_and_god_power_has_a_name_and_a_text()
    {
        foreach (var u in Data.Units.Where(u => u.Ability.Id != "none"))
        {
            Assert.NotEqual("", u.Ability.Name);
            Assert.NotEqual("", u.Ability.Text);
            Assert.DoesNotContain("{", Describe.Ability(u));
            Assert.True(AbilityRegistry.Exists(u.Ability.Id));
        }
        Assert.All(Data.PlayableGods(), g => Assert.NotEqual("", Describe.Power(Data.God(g)!)));
    }

    /// <summary>With some patron and champion, the top breakpoint fits on a full board (the hero always takes a slot).</summary>
    [Fact]
    public void Every_breakpoint_is_reachable()
    {
        int slots = Data.Economy!.MaxLevel;
        foreach (var t in Data.Traits)
        {
            int best = 0;
            foreach (var c in Data.Champions)
            {
                var hero = Data.Unit(c.HeroUnit);
                int others = Data.Units.Count(u => u.AllTraits().Contains(t.Id) && ((u.Category == UnitCategory.Neutral && (u.Faction == null || t.Type == TraitType.Faction))
                    || (u.Category == UnitCategory.God && c.Links.Contains(Data.GodOfUnit(u)!))
                    || c.Followers.Any(tier => tier.Contains(u.Id))));
                best = Math.Max(best, Math.Min(slots - 1, others) + (hero.AllTraits().Contains(t.Id) ? 1 : 0));
            }
            Assert.True(best >= t.Breakpoints[^1], $"{t.Id}: at most {best} of {t.Breakpoints[^1]}");
        }
    }

    /// <summary>The table at the end of docs/03-roster.md is right.</summary>
    [Fact]
    public void Class_coverage_table_matches_the_data()
    {
        var doc = File.ReadAllLines(Path.Combine(TestData.RepoRoot, "docs", "03-roster.md"));
        foreach (var t in Data.Traits.Where(t => t.Type == TraitType.Class))
        {
            int Of(params UnitCategory[] from) => Data.Units.Count(u => from.Contains(u.Category) && u.Classes.Contains(t.Id));
            int god = Of(UnitCategory.God), neutral = Of(UnitCategory.Neutral), champion = Of(UnitCategory.Hero, UnitCategory.Follower);
            string row = $"| {t.Name} | {god} | {neutral} | {champion} | {god + neutral + champion} |";
            Assert.True(doc.Contains(row), "docs/03-roster.md should have: " + row);
        }
    }

    [Fact]
    public void Pve_rounds_have_variants_and_every_monster_is_met()
    {
        var met = Data.Pve!.Rounds.Values.Append(Data.Pve.Late).SelectMany(v => v).SelectMany(v => v).Select(u => u.UnitId).ToHashSet();
        foreach (var ch in Data.Campaigns.SelectMany(c => c.Chapters)) // campaign foes, helpers and those who join during a fight
        {
            met.UnionWith(ch.Rounds.SelectMany(r => r.Units).Select(u => u.UnitId));
            met.UnionWith(ch.Twists.SelectMany(x => x.Units.Concat(x.Options.SelectMany(o => o.Guests.Concat(o.Army)))).Select(u => u.UnitId));
        }
        met.UnionWith(new[] { "camp_pirate", "camp_scarab", "camp_damis_shadow" }); // called by others
        Assert.All(Data.Pve.Rounds.Values, v => Assert.True(v.Count >= 2));
        var summoned = new[] { DwarvesTrait.Cannon, KalphiteBarbs.Winged }; // join a fight, but aren't wild monsters
        Assert.All(Data.Units.Where(u => u.Category == UnitCategory.Creep && !summoned.Contains(u.Id)), u => Assert.Contains(u.Id, met));
    }

    // ---------------- Champion kits ----------------

    /// <summary>A game where player 0 serves the god and has the champion; nobody else has a board.</summary>
    private static Game With(string champion, int tier = 1)
    {
        var c = Data.Champion(champion);
        var g = new Game(Data, 3, 2);
        foreach (var p in g.Players) g.PickPatron(p.Id, c.Links[0]);
        g.StartGame();
        while (g.Stage < 2) g.EndPlanning();
        Assert.Equal(ActionError.None, g.PickChampion(0, champion));
        g.Players[0].Tier = tier;
        return g;
    }

    [Fact]
    public void Vannakas_tasks_make_him_stronger_for_good()
    {
        var g = With("vannaka");
        var p = g.Players[0];
        Assert.Single(p.ActiveSlayerTasks);
        Assert.All(p.Champion!.SlayerTasks, t => Assert.DoesNotContain("{", Describe.Task(t)));
        p.HeroBonusAttackDamage = 500; // sure to win
        p.HeroBonusHp = 20000;
        for (int i = 0; i < 6 && p.SlayerTasksCompleted == 0; i++) g.EndPlanning();
        Assert.True(p.SlayerTasksCompleted > 0);
        Assert.Equal(p.SlayerTasksCompleted * p.Champion.KitValues.Get("hp", 0), p.HeroBonusHp - 20000);
    }

    [Fact]
    public void Khazard_challenges_the_biggest_enemy()
    {
        var setup = new CombatSetup(1).Add(0, "general_khazard", 1, 3, 0).Team(1, "goblin", "giant_mole");
        var kit = Data.Champion("general_khazard").KitValues;
        setup.AddEffect(0, new EffectRef("general_khazard", kit, 1, setup.Teams[0][0]));
        var r = Fight.Sim(setup).Run();
        int mole = r.Units.First(u => u.Def.Id == "giant_mole").Id;
        Assert.Equal(mole, r.Events.First(e => e.Type == "status_add" && e.Status == "taunt").Dst);
        Assert.Equal(mole, r.Events.First(e => e.Type == "trait_proc" && e.Trait == "general_khazard").Dst);
    }

    [Fact]
    public void Montais_ballista_fires_on_time()
    {
        var setup = new CombatSetup(1).Add(0, "commander_montai", 1, 3, 3).Add(1, "giant_mole", 1, 3, 3);
        var kit = Data.Champion("commander_montai").KitValues;
        setup.AddEffect(0, new EffectRef("commander_montai", kit, 1, setup.Teams[0][0]));
        var shots = Fight.Sim(setup).Run().Events.Where(e => e.Type == "damage" && e.Ability == "ballista").ToList();
        Assert.NotEmpty(shots);
        Assert.All(shots, e => Assert.Equal(0, e.Tick % kit.Get("interval", 0)));
    }

    [Fact]
    public void Dharoks_chest_gives_a_follower_every_few_fights()
    {
        var g = With("dharok");
        var p = g.Players[0];
        int fights = p.Champion!.KitValues.Get("fights", 0);
        for (int i = 0; i < fights - 1; i++) { g.EndPlanning(); p.Tier = 1; }
        Assert.DoesNotContain(p.Units, u => u.Def.Category == UnitCategory.Follower);
        g.EndPlanning();
        var gift = Assert.Single(p.Units, u => u.Def.Category == UnitCategory.Follower);
        Assert.Contains(gift.Def.Id, p.Champion.Followers[0]);
        Assert.Equal(Data.Economy!.FollowerCopies, p.PrivatePool[gift.Def.Index] + 1 + p.Shop.Count(s => s == gift.Def));
    }

    [Fact]
    public void Lucien_grows_with_every_enemy_killed()
    {
        var g = With("lucien");
        var p = g.Players[0];
        while (g.RoundName != "2-6") g.EndPlanning();
        p.Tier = 1;
        int before = p.KitProgress, power = p.HeroBonusAbilityPowerPm;
        p.HeroBonusHp = 50000; // sure to beat the monsters
        p.HeroBonusAttackDamage = 500;
        g.EndPlanning();
        Assert.True(p.KitProgress > before);
        Assert.Equal((p.KitProgress - before) * p.Champion!.KitValues.Get("power_pm", p.Tier - 1), p.HeroBonusAbilityPowerPm - power);
    }
}
