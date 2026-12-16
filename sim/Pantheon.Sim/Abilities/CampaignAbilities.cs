using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    // Abilities of foes and story units that only appear in the campaign (data/units/campaign.json).

    /// <summary>Shared by campaign foes: side effects that happen when the unit's data has numbers for them.</summary>
    public abstract class FoeAbility : Ability
    {
        private static readonly string[] OverTime = { "burn", "poison", "bleed" };

        protected static bool Has(CombatUnit c, string key) => c.Def.Ability.Values.Has(key);
        protected static int Opt(CombatUnit c, string key, int fallback = 0) => Has(c, key) ? c.AbilityValue(key) : fallback;

        /// <summary>Whichever of stun, root, silence, slow, weaken, sunder, burn, poison, bleed and push the data asks for.</summary>
        protected static void SideEffects(CombatSim sim, CombatUnit c, CombatUnit e)
        {
            if (Has(c, "stun_ticks")) Stun(sim, c, e);
            if (Has(c, "root_ticks")) Root(sim, c, e);
            if (Has(c, "silence_ticks")) Silence(sim, c, e);
            if (Has(c, "slow_pm")) Slow(sim, c, e);
            if (Has(c, "weaken_pm")) Weaken(sim, c, e);
            if (Has(c, "sunder_pm")) Sunder(sim, c, e);
            foreach (var dot in OverTime)
                if (Has(c, dot + "_per_second")) DamageOverTime(sim, c, e, dot);
            if (Has(c, "push")) sim.Push(e, c.Pos, c.AbilityValue("push"));
        }
    }

    public enum Aim { Target, Nearest, Random, Farthest, Weakest, Healthiest, Crowd, Around }

    /// <summary>
    /// A foe's plain attack ability: damage to whoever it aims at (and "radius" hexes around them), plus side effects.
    /// "targets" makes it hit several, "heal_pm" feeds the caster with a share of the damage.
    /// </summary>
    public sealed class FoeStrike : FoeAbility
    {
        private readonly DamageKind _kind;
        private readonly Aim _aim;
        public override string Id { get; }
        public FoeStrike(string id, DamageKind kind, Aim aim) { Id = id; _kind = kind; _aim = aim; }

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var first = new List<CombatUnit>();
            if (_aim == Aim.Around) first.AddRange(sim.UnitsNear(caster.Pos, Opt(caster, "radius", 1), 1 - caster.Team));
            else if (_aim == Aim.Nearest) first.AddRange(NearestEnemies(sim, caster, Opt(caster, "targets", 1)));
            else
                for (int i = 0; i < Opt(caster, "targets", 1); i++)
                {
                    var target = _aim switch
                    {
                        Aim.Random => RandomEnemy(sim, caster),
                        Aim.Farthest => sim.FarthestEnemy(caster),
                        Aim.Weakest => LowestHpEnemy(sim, caster),
                        Aim.Healthiest => HealthiestEnemy(sim, caster),
                        Aim.Crowd => Crowd(sim, caster, Opt(caster, "radius", 1)),
                        _ => CurrentOrNearest(sim, caster),
                    };
                    if (target != null) first.Add(target);
                }

            int radius = _aim == Aim.Around ? 0 : Opt(caster, "radius");
            foreach (var target in first)
                foreach (var e in radius > 0 ? Around(sim, target, radius) : new List<CombatUnit> { target })
                {
                    int dealt = Has(caster, "damage") ? Hit(sim, caster, e, _kind) : 0;
                    if (Has(caster, "heal_pm")) sim.Heal(caster, caster, Pm.Of(dealt, caster.AbilityValue("heal_pm")), Id);
                    if (e.Alive) SideEffects(sim, caster, e);
                }
        }
    }

    /// <summary>Calls "count" helpers to its side, never more than "max" at a time.</summary>
    public sealed class CallMinions : FoeAbility
    {
        private readonly string _unit;
        public override string Id { get; }
        public CallMinions(string id, string unit) { Id = id; _unit = unit; }

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            if (Has(caster, "damage"))
            {
                var target = CurrentOrNearest(sim, caster);
                if (target != null) Hit(sim, caster, target, DamageKind.Magic);
            }
            if (!sim.Data.HasUnit(_unit)) return;
            var def = sim.Data.Unit(_unit);
            int there = sim.Allies(caster).Count(a => a.IsSummon && a.Def == def);
            for (int i = there; i < Math.Min(caster.AbilityValue("max"), there + caster.AbilityValue("count")); i++)
                sim.Summon(def, 1, caster.Team, caster.Pos, "summon", caster, Power(sim, caster, "minion_hp"), Power(sim, caster, "minion_ad"));
        }
    }

    /// <summary>Helps its side: shields, heals or drives on everyone within "radius" hexes (the whole team without it).</summary>
    public sealed class FoeBlessing : FoeAbility
    {
        public override string Id { get; }
        public FoeBlessing(string id) { Id = id; }

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in Has(caster, "radius") ? sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), caster.Team) : sim.Allies(caster))
            {
                if (Has(caster, "shield")) Shield(sim, caster, a);
                if (Has(caster, "heal")) Heal(sim, caster, a);
                if (Has(caster, "attack_speed_pm")) sim.AddStatus(a, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
                if (Has(caster, "reduction_pm")) sim.AddStatus(a, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Stands like a wall: hits those next to it, takes less damage and makes everyone near fight it.</summary>
    public sealed class StoneGuard : FoeAbility
    {
        public override string Id => "stone_guard";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
            Taunt(sim, caster);
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team)) Hit(sim, caster, e, DamageKind.Physical);
        }
    }

    /// <summary>Torches, carts, braziers: no ability. The "fixtures" effect keeps them still.</summary>
    public sealed class Fixture : Ability
    {
        public override string Id => "fixture";
        public override void Cast(CombatSim sim, CombatUnit caster) { }
    }

    // ---------------- Bosses ----------------

    /// <summary>Melzar the Mad: a Fire Strike, then a hail of cabbages, in turn.</summary>
    public sealed class MelzarsMadness : FoeAbility
    {
        public override string Id => "melzars_madness";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            if (caster.Casts % 2 == 1)
            {
                var target = CurrentOrNearest(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Magic);
                DamageOverTime(sim, caster, target, "burn");
                return;
            }
            for (int i = 0; i < caster.AbilityValue("cabbages"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Physical, "cabbage_damage");
                Stun(sim, caster, target);
            }
        }
    }

    /// <summary>Elvarg: breathes fire in a line through her target; everyone in it burns. Next to an anti-dragon shield it does a quarter.</summary>
    public sealed class ElvargsBreath : FoeAbility
    {
        public override string Id => "elvargs_breath";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            foreach (var e in sim.EnemiesInLine(caster, target.Pos))
            {
                bool shielded = sim.UnitsNear(e.Pos, 1, e.Team).Any(u => u.Def.Id == "camp_shield_bearer");
                int damage = Power(sim, caster, "damage");
                sim.DealDamage(caster, e, shielded ? damage / 4 : damage, DamageKind.Magic, DamageSource.Ability, Id);
                if (!shielded) DamageOverTime(sim, caster, e, "burn");
            }
        }
    }

    /// <summary>Jumps next to the enemy with the least HP and strikes: the Stranger's poisoned dagger, Dessous' hunt.</summary>
    public sealed class HuntTheWeak : FoeAbility
    {
        public override string Id { get; }
        public HuntTheWeak(string id) { Id = id; }
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = LowestHpEnemy(sim, caster);
            if (target == null) return;
            sim.JumpNextTo(caster, target, "dash");
            caster.Target = target;
            int dealt = Hit(sim, caster, target, DamageKind.Physical);
            if (Has(caster, "heal_pm")) sim.Heal(caster, caster, Pm.Of(dealt, caster.AbilityValue("heal_pm")), Id);
            if (target.Alive) SideEffects(sim, caster, target);
        }
    }

    /// <summary>Damis: shadow magic on the strongest attacker, which loses mana. When his first form falls, the second takes its place.</summary>
    public sealed class DamisShadow : FoeAbility
    {
        public override string Id => "damis_shadow";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.Enemies(caster).OrderByDescending(e => e.AttackDamage).ThenBy(e => e.Id).FirstOrDefault();
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            SideEffects(sim, caster, target);
            target.Mana = Math.Max(0, target.Mana - Opt(caster, "mana_drain")); // he drains prayer in the quest
        }

        public override void OnDeath(CombatSim sim, CombatUnit fallen)
        {
            if (!Has(fallen, "second_hp_pm") || !sim.Data.HasUnit("camp_damis_shadow")) return;
            sim.Summon(sim.Data.Unit("camp_damis_shadow"), fallen.Star, fallen.Team, fallen.Pos, "summon", fallen,
                Pm.Of(fallen.MaxHp, fallen.AbilityValue("second_hp_pm")), fallen.AttackDamage);
        }
    }

    /// <summary>Lucien with the Staff of Armadyl: lightning that leaps through your ranks, and a gust that throws back whoever is close.</summary>
    public sealed class StolenStaff : FoeAbility
    {
        public override string Id => "stolen_staff";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var hit = new List<CombatUnit>();
            var at = CurrentOrNearest(sim, caster);
            int damage = Power(sim, caster, "damage");
            for (int i = 0; at != null && i < caster.AbilityValue("jumps"); i++)
            {
                hit.Add(at);
                sim.DealDamage(caster, at, damage, DamageKind.Magic, DamageSource.Ability, Id);
                damage = damage * 4 / 5;
                at = CombatSim.ClosestTo(at.Pos, sim.Enemies(caster).Where(e => !hit.Contains(e)));
            }
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team)) sim.Push(e, caster.Pos, 2);
        }
    }

    /// <summary>Surok Magis: a Fire Surge on the crowd; every third cast he drags your farthest unit to him.</summary>
    public sealed class FireSurge : FoeAbility
    {
        public override string Id => "fire_surge";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = Crowd(sim, caster, 1);
            if (target == null) return;
            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                if (e.Alive) SideEffects(sim, caster, e);
            }
            if (caster.Casts % 3 != 0) return;
            var far = sim.FarthestEnemy(caster);
            if (far != null) sim.JumpNextTo(far, caster, "dash");
        }
    }

    /// <summary>The Balance Elemental: melee, ranged and magic in turn; it takes less damage while it changes.</summary>
    public sealed class ShiftingBalance : FoeAbility
    {
        public override string Id => "shifting_balance";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
            switch ((caster.Casts - 1) % 3)
            {
                case 0: // a blow to all around it
                    foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
                    {
                        Hit(sim, caster, e, DamageKind.Physical);
                        sim.Push(e, caster.Pos, 1);
                    }
                    break;
                case 1: // shots at the back
                    for (int i = 0; i < caster.AbilityValue("targets"); i++)
                    {
                        var e = i == 0 ? sim.FarthestEnemy(caster) : RandomEnemy(sim, caster);
                        if (e != null) Hit(sim, caster, e, DamageKind.Physical);
                    }
                    break;
                default: // magic on the crowd
                    var target = Crowd(sim, caster, 1);
                    if (target == null) break;
                    foreach (var e in Around(sim, target, 1))
                    {
                        Hit(sim, caster, e, DamageKind.Magic);
                        Slow(sim, caster, e);
                    }
                    break;
            }
        }
    }

    /// <summary>Nex: what she casts depends on her phase (<see cref="BossPhasesEffect"/>).</summary>
    public sealed class WrathOfNex : FoeAbility
    {
        public override string Id => "wrath_of_nex";
        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = Crowd(sim, caster, 1);
            if (target == null) return;
            int phase = BossPhasesEffect.PhaseOf(sim, caster);
            foreach (var e in Around(sim, target, 1))
            {
                int dealt = Hit(sim, caster, e, DamageKind.Magic);
                if (phase == 2 || phase == 4) sim.Heal(caster, caster, dealt, Id); // blood, and the soul split of her last phase
                if (!e.Alive) continue;
                if (phase == 0) DamageOverTime(sim, caster, e, "poison");
                if (phase == 1) Weaken(sim, caster, e);
                if (phase == 3) { Root(sim, caster, e); Slow(sim, caster, e); }
            }
        }

        /// <summary>Her death explodes over everyone near.</summary>
        public override void OnDeath(CombatSim sim, CombatUnit fallen)
        {
            foreach (var e in sim.UnitsNear(fallen.Pos, 2, 1 - fallen.Team))
                sim.DealDamage(null, e, fallen.AbilityValue("wrath"), DamageKind.Magic, DamageSource.Ability, Id);
        }
    }

    /// <summary>The campaign's part of the ability list (added to <see cref="AbilityRegistry"/>).</summary>
    public static class CampaignAbilities
    {
        public static Ability[] All() => new Ability[]
        {
            new Fixture(),
            new StoneGuard(),
            // Plain strikes
            new FoeStrike("grave_claw", DamageKind.Physical, Aim.Target),
            new FoeStrike("bone_cleave", DamageKind.Physical, Aim.Around),
            new FoeStrike("chilling_touch", DamageKind.Magic, Aim.Target),
            new FoeStrike("cutlass_flurry", DamageKind.Physical, Aim.Target),
            new FoeStrike("swoop", DamageKind.Physical, Aim.Weakest),
            new FoeStrike("axe_spin", DamageKind.Physical, Aim.Around),
            new FoeStrike("fire_bolt", DamageKind.Magic, Aim.Crowd),
            new FoeStrike("camp_sandstorm", DamageKind.Magic, Aim.Around),
            new FoeStrike("khopesh_cut", DamageKind.Physical, Aim.Target),
            new FoeStrike("shield_bash", DamageKind.Physical, Aim.Target),
            new FoeStrike("expose_traitor", DamageKind.Magic, Aim.Healthiest),
            new FoeStrike("blood_drain", DamageKind.Magic, Aim.Target),
            new FoeStrike("frost_bite", DamageKind.Physical, Aim.Target),
            new FoeStrike("ice_shards", DamageKind.Magic, Aim.Crowd),
            new FoeStrike("cinder_breath", DamageKind.Magic, Aim.Target),
            new FoeStrike("choking_dust", DamageKind.Magic, Aim.Around),
            new FoeStrike("shadow_bolt", DamageKind.Magic, Aim.Random),
            new FoeStrike("venom_web", DamageKind.Physical, Aim.Target),
            new FoeStrike("camp_long_shot", DamageKind.Physical, Aim.Farthest),
            new FoeStrike("ogre_slam", DamageKind.Physical, Aim.Around),
            new FoeStrike("great_fireball", DamageKind.Magic, Aim.Crowd),
            // Bosses built from the same pieces
            new FoeStrike("kamils_ice", DamageKind.Magic, Aim.Healthiest),
            new FoeStrike("fareeds_fire", DamageKind.Magic, Aim.Nearest),
            new FoeStrike("wall_of_flame", DamageKind.Magic, Aim.Around),
            new FoeStrike("tormented_blast", DamageKind.Magic, Aim.Random),
            // Helpers
            new CallMinions("goblin_gang", "goblin"),
            new CallMinions("all_hands", "camp_pirate"),
            new CallMinions("scarab_call", "camp_scarab"),
            // For their own side
            new FoeBlessing("camp_shield_wall"),
            new FoeBlessing("guards_prayer"),
            new FoeBlessing("forward_march"),
            // Bosses
            new MelzarsMadness(),
            new ElvargsBreath(),
            new HuntTheWeak("poisoned_dagger"),
            new HuntTheWeak("hunt_in_the_dark"),
            new DamisShadow(),
            new StolenStaff(),
            new FireSurge(),
            new ShiftingBalance(),
            new WrathOfNex(),
        };
    }
}
