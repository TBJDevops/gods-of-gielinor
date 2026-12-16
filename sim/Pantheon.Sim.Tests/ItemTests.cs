using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Tests;

/// <summary>What each item does in a fight. Rules around items (inventory, loot, exchange) are in ItemRulesTests.</summary>
public class ItemTests
{
    private static readonly GameData Data = TestData.Data;
    private const string Holder = "zaros_warrior", Enemy = "mercenary_axeman";

    public static TheoryData<string> CombinedIds
    {
        get { var d = new TheoryData<string>(); foreach (var i in Data.Items.Of(ItemKind.Combined)) d.Add(i.Id); return d; }
    }

    private static int V(string item, string key) => Data.Items.Get(item).Values.Get(key, 0);

    /// <summary>One holder against some enemies standing side by side in front of it. Nobody crits by chance.</summary>
    private static (CombatSim sim, CombatUnit holder, CombatUnit enemy) Duel(string item, int copies = 1, string holder = Holder, string enemy = Enemy, int enemies = 1, ulong seed = 1)
    {
        var setup = new CombatSetup(seed).Add(0, holder, 1, 3, 0);
        for (int i = 0; i < copies; i++) setup.Teams[0][0].Items.Add(Data.Items.Get(item));
        for (int i = 0; i < enemies; i++) setup.Add(1, enemy, 1, 3 - i, 0);
        var sim = new CombatSim(Data, setup);
        foreach (var u in sim.Units) u.CritChancePm = -100000;
        return (sim, sim.Unit(holder), sim.Units.First(u => u.Team == 1));
    }

    /// <summary>A basic attack's damage right now, without waiting for one.</summary>
    private static int Strike(CombatSim sim, CombatUnit by, CombatUnit on) =>
        sim.DealDamage(by, on, 100, DamageKind.Physical, DamageSource.Attack, null);

    private static CombatResult RunTough(CombatSim sim, int hp = 100000)
    {
        foreach (var u in sim.Units) u.MaxHp = u.Hp = hp;
        return sim.Run();
    }

    // ---------------- All of them ----------------

    [Fact]
    public void Every_pair_of_components_makes_exactly_one_item()
    {
        var parts = Data.Items.Of(ItemKind.Component);
        Assert.Equal(8, parts.Count);
        var made = new HashSet<string>();
        for (int a = 0; a < parts.Count; a++)
            for (int b = a; b < parts.Count; b++)
            {
                Assert.Same(Data.Items.Combine(parts[a], parts[b]), Data.Items.Combine(parts[b], parts[a]));
                Assert.True(made.Add(Data.Items.Combine(parts[a], parts[b])!.Id));
            }
        Assert.Equal(36, made.Count);
        Assert.Null(Data.Items.Combine(parts[0], Data.Items.Get("abyssal_whip")));
    }

    [Theory]
    [MemberData(nameof(CombinedIds))]
    public void Every_item_has_a_text_and_the_stats_of_its_components(string id)
    {
        var item = Data.Items.Get(id);
        Assert.DoesNotContain("{", Describe.Item(item));
        Assert.NotEqual("", Describe.Stats(item));
        Assert.Equal(item.Recipe.Sum(r => Data.Items.Get(r).Stats.Sum(s => s.Value)), item.Stats.Sum(s => s.Value));
    }

    /// <summary>Two of the item on one unit, holders that win and holders that fall, melee and ranged and casters: always the same log.</summary>
    [Theory]
    [MemberData(nameof(CombinedIds))]
    public void Every_item_works_twice_on_a_unit_on_a_dying_one_and_always_the_same(string id)
    {
        CombatResult Run(int weak)
        {
            var setup = new CombatSetup(9)
                .Add(0, "guthan", weak, 3, 0).Add(0, "saradomin_ranger", weak, 2, 3).Add(0, "armadyl_mage", weak, 4, 3)
                .Add(1, "gargoyle", 2, 3, 0).Add(1, "mercenary_mage", 2, 2, 3).Add(1, "zamorak_ranger", 2, 4, 3).Add(1, "thief", 2, 5, 0);
            foreach (var p in setup.Teams[0]) { p.Items.Add(Data.Items.Get(id)); p.Items.Add(Data.Items.Get(id)); }
            setup.Teams[1][1].Items.Add(Data.Items.Get(id));
            return new CombatSim(Data, setup).Run();
        }
        Assert.Equal(Run(1).ToJsonLines(), Run(1).ToJsonLines());
        Assert.Contains(Run(1).Events, e => e.Type == "death" && Run(1).Units[e.Dst!.Value - 1].Team == 0);
        var spawn = Run(3).Events.First(e => e.Type == "spawn" && e.Unit == "guthan");
        Assert.Equal(new List<string> { id, id }, spawn.Items);
    }

    [Fact]
    public void Equal_boards_with_different_items_give_different_fights_that_replay_exactly()
    {
        string Run(string item) => Duel(item, 1).sim.Run().ToJsonLines();
        Assert.Equal(Run("abyssal_whip"), Run("abyssal_whip"));
        Assert.NotEqual(Run("abyssal_whip"), Run("twisted_bow"));
    }

    [Fact]
    public void Components_and_items_add_their_stats()
    {
        var plain = Duel("grimy_herb_sack").holder;
        Assert.Equal(plain.AttackDamage + 12, Duel("dragon_dagger").holder.AttackDamage);
        Assert.Equal(plain.MaxHp + 180, Duel("shark").holder.Hp);
        Assert.Equal(plain.Mana + 12, Duel("prayer_potion").holder.Mana);
        var (sim, holder, _) = Duel("abyssal_whip");
        Assert.Equal(plain.AttackDamage + 12, holder.AttackDamage);
        Assert.Equal(Pm.Boost(holder.AttackSpeedPm, 120), sim.EffectiveAttackSpeed(holder));
    }

    [Fact]
    public void A_symbol_makes_its_holder_count_for_the_domain()
    {
        var setup = new CombatSetup(1).Team(0, "guardian_of_armadyl", "cyclops").Team(1, "thief");
        Assert.Null(new CombatSim(Data, setup).Run().Events.FirstOrDefault(e => e.Type == "trait_active" && e.Trait == "tempest"));
        setup.Teams[0][1].Items.Add(Data.Items.Get("symbol_of_armadyl"));
        Assert.Contains(new CombatSim(Data, setup).Run().Events, e => e.Type == "trait_active" && e.Trait == "tempest" && e.Team == 0 && e.Count == 2);
    }

    // ---------------- Weapons ----------------

    [Fact]
    public void Armadyl_godsword_makes_every_fourth_attack_heavy()
    {
        var (sim, holder, enemy) = Duel("armadyl_godsword");
        enemy.MaxHp = enemy.Hp = 100000;
        var hits = Enumerable.Range(0, 8).Select(_ => Strike(sim, holder, enemy)).ToList();
        Assert.Equal(hits[0], hits[2]);
        Assert.InRange(hits[3], hits[0] * 2, hits[0] * 5 / 2);
        Assert.Equal(hits[3], hits[7]);
    }

    [Fact]
    public void Abyssal_whip_speeds_up_on_one_target_and_starts_over_on_another()
    {
        var (sim, holder, enemy) = Duel("abyssal_whip", enemies: 2);
        var r = RunTough(sim);
        var swings = r.Events.Where(e => e.Type == "attack" && e.Src == holder.Id).ToList();
        Assert.True(swings[12].Tick - swings[11].Tick < swings[2].Tick - swings[1].Tick);
        int full = sim.EffectiveAttackSpeed(holder);
        Assert.Equal(Pm.Boost(holder.AttackSpeedPm, 120 + V("abyssal_whip", "max") * V("abyssal_whip", "attack_speed_pm")), full);
        holder.Target = sim.Units.First(u => u.Team == 1 && u != holder.Target);
        Assert.True(sim.EffectiveAttackSpeed(holder) < full);
    }

    [Fact]
    public void Bandos_godsword_wears_armor_down_to_a_limit()
    {
        var (sim, holder, enemy) = Duel("bandos_godsword");
        enemy.Armor = 100;
        RunTough(sim);
        Assert.Equal(100 - V("bandos_godsword", "armor") * V("bandos_godsword", "max"), sim.EffectiveArmor(enemy));
    }

    [Fact]
    public void Voidwaker_ignores_magic_resist_every_third_attack()
    {
        var (sim, holder, enemy) = Duel("voidwaker");
        enemy.MagicResist = 500;
        var r = RunTough(sim);
        int attacks = r.Events.Count(e => e.Type == "damage" && e.Src == holder.Id && e.Kind == "physical");
        var bonus = r.Events.Where(e => e.Type == "damage" && e.Ability == "voidwaker").ToList();
        Assert.Equal(attacks / V("voidwaker", "attacks"), bonus.Count);
        Assert.All(bonus, e => Assert.Equal(Pm.Of(holder.AttackDamage, V("voidwaker", "damage_pm")), e.Amount));
    }

    [Fact]
    public void Dharoks_greataxe_hits_harder_at_low_health()
    {
        var (sim, holder, enemy) = Duel("dharoks_greataxe");
        enemy.MaxHp = enemy.Hp = 100000;
        int healthy = Strike(sim, holder, enemy);
        holder.Hp = holder.MaxHp / 10;
        Assert.InRange(Strike(sim, holder, enemy), healthy * 17 / 10, healthy * 19 / 10);
    }

    [Fact]
    public void Saradomin_godsword_heals_and_restores_mana()
    {
        var (sim, holder, _) = Duel("saradomin_godsword");
        foreach (var u in sim.Units) u.MaxHp = 100000;
        foreach (var u in sim.Units) u.Hp = 50000;
        var r = sim.Run();
        Assert.Contains(r.Events, e => e.Type == "heal" && e.Dst == holder.Id && e.Ability == "saradomin_godsword");
        Assert.Contains(r.Events, e => e.Type == "mana" && e.Dst == holder.Id && e.Ability == "saradomin_godsword");
    }

    [Fact]
    public void Osmumtens_fang_ignores_armor_only_when_it_crits()
    {
        var (sim, holder, enemy) = Duel("osmumtens_fang");
        enemy.MaxHp = enemy.Hp = 100000;
        enemy.Armor = 100;
        Assert.Equal(50, Strike(sim, holder, enemy));
        int crit = sim.DealDamage(holder, enemy, 100, DamageKind.Physical, DamageSource.Attack, null, forceCrit: true);
        Assert.Equal(Pm.Boost(150, V("osmumtens_fang", "damage_pm")) * 100 / (100 + Pm.Of(100, 1000 - V("osmumtens_fang", "ignore_pm"))), crit);
    }

    [Fact]
    public void Toxic_blowpipe_venom_grows()
    {
        var (sim, holder, enemy) = Duel("toxic_blowpipe", holder: "saradomin_ranger");
        var bites = RunTough(sim).Events.Where(e => e.Type == "damage" && e.Ability == "venom" && e.Dst == enemy.Id).Select(e => e.Amount!.Value).ToList();
        Assert.Equal(V("toxic_blowpipe", "damage"), bites[0]);
        Assert.True(bites[1] > bites[0]);
        Assert.True(bites.Max() <= bites[0] * 3);
    }

    [Fact]
    public void Crystal_bow_grows_with_the_fight()
    {
        var (sim, holder, _) = Duel("crystal_bow");
        int armor = sim.EffectiveArmor(holder);
        RunTough(sim);
        Assert.Equal(armor + V("crystal_bow", "max") * V("crystal_bow", "armor"), sim.EffectiveArmor(holder));
    }

    [Fact]
    public void Twisted_bow_prefers_magical_targets()
    {
        var (sim, holder, enemy) = Duel("twisted_bow");
        enemy.MaxHp = enemy.Hp = 100000;
        enemy.Armor = 0;
        enemy.MagicResist = 0;
        Assert.Equal(100, Strike(sim, holder, enemy));
        enemy.MagicResist = 50;
        Assert.Equal(100 + 5 * V("twisted_bow", "per_mr_pm"), Strike(sim, holder, enemy));
        enemy.MagicResist = 10000;
        Assert.Equal(Pm.Boost(100, V("twisted_bow", "max_pm")), Strike(sim, holder, enemy));
    }

    [Fact]
    public void Zaryte_crossbow_sends_crits_on_to_somebody_else()
    {
        var (sim, holder, enemy) = Duel("zaryte_crossbow", enemies: 2);
        holder.CritChancePm = 1000;
        Strike(sim, holder, enemy);
        var second = Assert.Single(sim.Run().Events, e => e.Tick == 0 && e.Type == "damage" && e.Ability == "zaryte_crossbow");
        Assert.NotEqual(enemy.Id, second.Dst);
        var (alone, h, only) = Duel("zaryte_crossbow");
        h.CritChancePm = 1000;
        Assert.DoesNotContain(alone.Run().Events, e => e.Ability == "zaryte_crossbow");
    }

    [Fact]
    public void Torags_hammers_slow()
    {
        var (sim, _, enemy) = Duel("torags_hammers");
        RunTough(sim);
        Assert.Equal(-V("torags_hammers", "slow_pm"), enemy.Statuses.Single(s => s.Id == "torags_hammers").Value);
    }

    [Fact]
    public void Veracs_flail_sometimes_goes_through_armor_and_shields()
    {
        var (sim, holder, enemy) = Duel("veracs_flail");
        enemy.MaxHp = enemy.Hp = 10000000;
        enemy.Armor = 100;
        sim.AddShield(enemy, "test", 1000000, 5000);
        var hits = Enumerable.Range(0, 400).Select(_ => { int hp = enemy.Hp; int dealt = Strike(sim, holder, enemy); return (dealt, hurt: hp - enemy.Hp); }).ToList();
        Assert.All(hits, h => Assert.True(h == (50, 0) || h == (100, 100)));
        Assert.InRange(hits.Count(h => h.hurt > 0), 60, 140); // 25% of 400
    }

    [Fact]
    public void Guthans_warspear_and_blood_fury_heal_from_attacks()
    {
        foreach (var id in new[] { "guthans_warspear", "amulet_of_blood_fury" })
        {
            var (sim, holder, enemy) = Duel(id);
            enemy.MaxHp = enemy.Hp = 10000000;
            enemy.Armor = 0;
            holder.MaxHp = 10000000;
            holder.Hp = 1;
            for (int i = 0; i < 400; i++) Strike(sim, holder, enemy);
            int each = id == "guthans_warspear" ? 100 : Pm.Of(100, V(id, "heal_pm"));
            Assert.Equal(0, (holder.Hp - 1) % each);
            Assert.InRange((holder.Hp - 1) / each, Pm.Of(400, V(id, "chance_pm")) - 40, Pm.Of(400, V(id, "chance_pm")) + 40);
        }
    }

    [Fact]
    public void Scythe_hits_up_to_two_enemies_beside_the_target()
    {
        var (sim, holder, _) = Duel("scythe_of_vitur", enemies: 4);
        var row = sim.Units.Where(u => u.Team == 1).ToList();
        foreach (var u in row) { u.MaxHp = u.Hp = 100000; u.Armor = 0; }
        var scythe = sim.ActiveEffects.Single();
        scythe.Behavior.OnAttackLanded(sim, scythe, holder, row[1]);
        var lost = row.Select(u => u.MaxHp - u.Hp).OrderByDescending(x => x).ToList();
        Assert.Equal(new[] { Pm.Of(holder.AttackDamage, V("scythe_of_vitur", "first_pm")), Pm.Of(holder.AttackDamage, V("scythe_of_vitur", "second_pm")), 0, 0 }, lost);
        Assert.Equal(0, row[1].MaxHp - row[1].Hp); // the target itself is hit by the attack
        Assert.Contains(RunTough(sim).Events, e => e.Type == "damage" && e.Ability == "scythe_of_vitur" && e.Tick > 0);
    }

    // ---------------- Magic ----------------

    [Theory]
    [InlineData("staff_of_the_dead")]
    [InlineData("harmonised_staff")]
    public void Casting_gives_a_moment_of_strength(string id)
    {
        var (sim, holder, _) = Duel(id, holder: "druid");
        var r = RunTough(sim);
        foreach (var cast in r.Events.Where(e => e.Type == "cast" && e.Src == holder.Id).Take(1))
            Assert.Contains(r.Events, e => e.Type == "status_add" && e.Status == id && e.Tick == cast.Tick && e.Dst == holder.Id);
        Assert.Contains(r.Events, e => e.Type == "status_add" && e.Status == id);
    }

    [Fact]
    public void Arcane_spirit_shield_comes_with_every_cast()
    {
        var (sim, holder, _) = Duel("arcane_spirit_shield", holder: "druid");
        var r = RunTough(sim);
        Assert.Contains(r.Events, e => e.Type == "shield" && e.Status == "arcane_spirit_shield" && e.Dst == holder.Id);
    }

    [Theory]
    [InlineData("eldritch_staff")]
    [InlineData("super_restore")]
    [InlineData("kodai_wand")]
    public void Some_items_mean_more_casts(string id)
    {
        int Casts(string item) => Enumerable.Range(1, 5).Sum(seed =>
        {
            var (sim, holder, _) = Duel(item, holder: "druid", seed: (ulong)seed);
            RunTough(sim);
            return holder.Casts;
        });
        Assert.True(Casts(id) > Casts("tumekens_shadow"));
    }

    [Fact]
    public void Ancestral_robes_help_neighbours_only()
    {
        var setup = new CombatSetup(1).Add(0, "druid", 1, 3, 3).Add(0, "armadyl_mage", 1, 2, 3).Add(0, "abbot_langley", 1, 0, 3).Add(1, "thief", 1, 3, 0);
        setup.Teams[0][0].Items.Add(Data.Items.Get("ancestral_robes"));
        var sim = new CombatSim(Data, setup);
        int more = V("ancestral_robes", "ability_power_pm");
        Assert.Equal(more, sim.StatBonus(sim.Unit("armadyl_mage"), StatKind.AbilityPowerPm));
        Assert.Equal(0, sim.StatBonus(sim.Unit("abbot_langley"), StatKind.AbilityPowerPm));
        Assert.Equal(120, sim.StatBonus(sim.Unit("druid"), StatKind.AbilityPowerPm)); // only its own stats
        sim.DealDamage(null, sim.Unit("druid"), 100000, DamageKind.True, DamageSource.Trait, null);
        Assert.Equal(0, sim.StatBonus(sim.Unit("armadyl_mage"), StatKind.AbilityPowerPm));
    }

    [Fact]
    public void Sanguinesti_staff_heals_from_ability_damage()
    {
        var (sim, holder, enemy) = Duel("sanguinesti_staff");
        enemy.MaxHp = enemy.Hp = 100000;
        holder.Hp = 1;
        Strike(sim, holder, enemy);
        Assert.Equal(1, holder.Hp);
        int dealt = sim.DealDamage(holder, enemy, 500, DamageKind.Magic, DamageSource.Ability, "x");
        Assert.Equal(1 + Pm.Of(dealt, V("sanguinesti_staff", "heal_pm")), holder.Hp);
    }

    [Fact]
    public void Tumekens_shadow_multiplies_all_spell_power()
    {
        var (sim, holder, _) = Duel("tumekens_shadow");
        sim.Run();
        Assert.Equal(Pm.Boost(1000, Pm.Boost(240, V("tumekens_shadow", "more_pm"))), sim.WithAbilityPower(holder, 1000));
    }

    [Fact]
    public void Tome_of_fire_lets_abilities_crit_and_burn()
    {
        var (sim, holder, enemy) = Duel("tome_of_fire");
        enemy.MaxHp = enemy.Hp = 100000;
        holder.CritChancePm = 1000;
        enemy.MagicResist = 0;
        Assert.Equal(150, sim.DealDamage(holder, enemy, 100, DamageKind.Magic, DamageSource.Ability, "x"));
        Assert.Contains(enemy.Statuses, s => s.Id == "tome_of_fire" && s.Value == V("tome_of_fire", "damage"));
    }

    [Fact]
    public void Occult_necklace_grows_with_casts_to_a_limit()
    {
        var (sim, holder, enemy) = Duel("occult_necklace", holder: "druid");
        var r = RunTough(sim);
        Assert.True(holder.Casts > V("occult_necklace", "max"));
        enemy.MagicResist = 0;
        enemy.Statuses.Clear();
        Assert.Equal(1000 + V("occult_necklace", "max") * V("occult_necklace", "damage_pm"), sim.DealDamage(holder, enemy, 1000, DamageKind.Magic, DamageSource.Ability, "x"));
    }

    // ---------------- Armour and supplies ----------------

    [Fact]
    public void Berserker_ring_works_below_half_health()
    {
        var (sim, holder, _) = Duel("berserker_ring");
        int before = sim.EffectiveAttackSpeed(holder);
        holder.Hp = holder.MaxHp / 3;
        Assert.True(sim.EffectiveAttackSpeed(holder) > before);
    }

    [Fact]
    public void Dinhs_bulwark_only_covers_against_distant_enemies()
    {
        var (sim, holder, enemy) = Duel("dinhs_bulwark"); // two hexes apart: the armies' front rows don't touch
        Assert.True(Hex.Distance(holder.Pos, enemy.Pos) > 1);
        holder.MaxHp = holder.Hp = 100000;
        int far = Strike(sim, enemy, holder);
        sim.JumpNextTo(enemy, holder, "dash");
        int near = Strike(sim, enemy, holder);
        Assert.InRange(far, Pm.Of(near, 1000 - V("dinhs_bulwark", "reduction_pm")) - 1, Pm.Of(near, 1000 - V("dinhs_bulwark", "reduction_pm")) + 1);
    }

    [Fact]
    public void Justiciar_and_elysian_soften_hits()
    {
        var (sim, holder, enemy) = Duel("justiciar_armour");
        sim.Run();
        Assert.Equal(V("justiciar_armour", "reduction_pm"), sim.StatBonus(holder, StatKind.DamageReductionPm));

        var (s2, h2, e2) = Duel("elysian_spirit_shield");
        h2.MaxHp = h2.Hp = 10000000;
        h2.Armor = 0;
        var hits = Enumerable.Range(0, 400).Select(_ => Strike(s2, e2, h2)).ToList();
        Assert.Equal(new[] { Pm.Of(100, 1000 - V("elysian_spirit_shield", "reduction_pm")), 100 }, hits.Distinct().OrderBy(x => x));
        Assert.InRange(hits.Count(x => x < 100), 240, 320); // 70%
    }

    [Fact]
    public void Spectral_spirit_shield_turns_magic_damage_into_mana()
    {
        var (sim, holder, enemy) = Duel("spectral_spirit_shield");
        holder.MaxHp = holder.Hp = 1000000; // so that the damage itself gives none
        int mana = holder.Mana;
        sim.DealDamage(enemy, holder, 100, DamageKind.Physical, DamageSource.Ability, "x");
        Assert.Equal(mana, holder.Mana);
        sim.DealDamage(enemy, holder, 100, DamageKind.Magic, DamageSource.Ability, "x");
        Assert.Equal(mana + V("spectral_spirit_shield", "mana"), holder.Mana);
    }

    [Fact]
    public void Ring_of_life_takes_its_holder_home_once()
    {
        var setup = new CombatSetup(3).Add(0, "thief", 2, 3, 3).Add(1, "gargoyle", 2, 3, 0).Add(1, "cyclops", 1, 4, 0);
        setup.Teams[0][0].Items.Add(Data.Items.Get("ring_of_life"));
        var sim = new CombatSim(Data, setup);
        var holder = sim.Unit("thief");
        var r = sim.Run();
        var proc = Assert.Single(r.Events, e => e.Type == "item_proc" && e.Ability == "ring_of_life");
        var home = r.Events.First(e => e.Type == "leap" && e.Tick == proc.Tick && e.Src == holder.Id);
        Assert.Equal((holder.Start.Col, holder.Start.Row), (home.Col!.Value, home.Row!.Value));
        Assert.DoesNotContain(r.Events, e => e.Type == "attack" && e.Dst == holder.Id && e.Tick > proc.Tick && e.Tick < proc.Tick + V("ring_of_life", "duration"));
    }

    [Fact]
    public void Serpentine_helm_envenoms_melee_attackers()
    {
        var (sim, _, enemy) = Duel("serpentine_helm");
        Assert.Contains(RunTough(sim).Events, e => e.Type == "status_add" && e.Status == "venom" && e.Dst == enemy.Id);
        var (s2, _, _) = Duel("serpentine_helm", enemy: "saradomin_ranger");
        s2.Unit(Holder).Range = 0; // stays away from the archer
        Assert.DoesNotContain(RunTough(s2).Events, e => e.Status == "venom" && e.Tick < 20);
    }

    [Fact]
    public void Saradomin_brew_heals_every_second()
    {
        var (sim, holder, _) = Duel("saradomin_brew");
        holder.MaxHp = 100000;
        holder.Hp = 50000;
        var sips = sim.Run().Events.Where(e => e.Type == "heal" && e.Ability == "saradomin_brew").Take(5).ToList();
        Assert.All(sips, e => Assert.Equal(Pm.Of(holder.MaxHp, V("saradomin_brew", "heal_pm")), e.Amount));
        Assert.Equal(CombatRules.TicksPerSecond, sips[1].Tick - sips[0].Tick);
    }

    [Fact]
    public void Phoenix_necklace_heals_once_and_a_second_one_waits_its_turn()
    {
        var (sim, holder, enemy) = Duel("phoenix_necklace", copies: 2);
        holder.MaxHp = 1000;
        void Drop() { holder.Hp = 150; sim.DealDamage(enemy, holder, 1, DamageKind.True, DamageSource.Ability, "x"); }
        Drop();
        Assert.Equal(149 + V("phoenix_necklace", "heal_pm"), holder.Hp); // only one of them
        Drop();
        Assert.True(holder.Hp > 200);
        Drop();
        Assert.Equal(149, holder.Hp); // both used up
    }
}
