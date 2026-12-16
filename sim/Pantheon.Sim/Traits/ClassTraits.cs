using System;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    /// <summary>Knights gain armor; at the top tier they also take less damage while shoulder to shoulder.</summary>
    public sealed class KnightTrait : TraitBehavior
    {
        public override string Id => "knight";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members) m.AddBonus(StatKind.Armor, t.V("armor"));
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.DamageReductionPm || !t.Covers(u) || t.V("reduction_pm") == 0) return 0;
            foreach (var m in t.Members)
                if (m != u && m.Alive && Hex.Distance(m.Pos, u.Pos) == 1) return t.V("reduction_pm");
            return 0;
        }
    }

    /// <summary>All allies gain HP; Brutes gain more.</summary>
    public sealed class BruteTrait : TraitBehavior
    {
        public override string Id => "brute";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            int teamHp = t.V("team_hp"), bruteHp = t.V("brute_hp");
            foreach (var u in sim.Units)
                if (u.Team == t.Team) u.AddBonus(StatKind.MaxHp, teamHp + (u.HasTrait(Id) ? bruteHp : 0));
        }
    }

    /// <summary>Berserkers hit harder the more HP they've lost.</summary>
    public sealed class BerserkerTrait : TraitBehavior
    {
        public override string Id => "berserker";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.DamageAmpPm && t.Covers(u) ? Pm.Of(t.V("damage_pm"), 1000 - u.HpPm) : 0;
    }

    /// <summary>Rangers gain attack speed, plus more for each hex between them and their target.</summary>
    public sealed class RangerTrait : TraitBehavior
    {
        public override string Id => "ranger";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.AttackSpeedPm || !t.Covers(u)) return 0;
            int hexes = u.Target != null && u.Target.Alive ? Math.Min(t.V("max_hexes"), Hex.Distance(u.Pos, u.Target.Pos)) : 0;
            return t.V("attack_speed_pm") + hexes * t.V("attack_speed_pm_per_hex");
        }
    }

    /// <summary>Rogues leap to the enemy backline at combat start and gain crit.</summary>
    public sealed class RogueTrait : TraitBehavior
    {
        public override string Id => "rogue";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members)
            {
                if (!m.Alive) continue;
                var target = sim.FarthestEnemy(m);
                if (target == null) return;
                sim.JumpNextTo(m, target, "leap");
                m.Target = target;
            }
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (!t.Covers(u)) return 0;
            switch (kind)
            {
                case StatKind.CritChancePm: return t.V("crit_chance_pm");
                case StatKind.CritDamagePm: return t.V("crit_damage_pm");
                default: return 0;
            }
        }
    }

    /// <summary>Everyone's abilities get stronger, Mages' most of all, and Mages cast sooner.</summary>
    public sealed class MageTrait : TraitBehavior
    {
        public override string Id => "mage";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var u in sim.Units)
            {
                if (u.Team != t.Team) continue;
                u.AddBonus(StatKind.AbilityPowerPm, t.V(u.HasTrait(Id) ? "mage_power_pm" : "team_power_pm"));
                if (u.HasTrait(Id)) u.AddBonus(StatKind.StartMana, t.V("start_mana"));
            }
        }
    }

    /// <summary>Every few seconds each Priest heals the most wounded ally and lifts what enemies put on it.</summary>
    public sealed class PriestTrait : TraitBehavior
    {
        public override string Id => "priest";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            foreach (var m in t.Members)
            {
                if (!m.Alive) continue;
                var ally = sim.Allies(m).OrderBy(a => a.HpPm).ThenBy(a => a.Id).First();
                sim.Heal(m, ally, t.V("heal"), Id);
                sim.Cleanse(ally);
            }
        }
    }

    /// <summary>Allies near a Commander deal more damage and are tougher. Standing near two doesn't count double.</summary>
    public sealed class CommanderTrait : TraitBehavior
    {
        public override string Id => "commander";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (u.Team != t.Team || (kind != StatKind.DamageAmpPm && kind != StatKind.Armor && kind != StatKind.MagicResist)) return 0;
            foreach (var m in t.Members)
                if (m.Alive && Hex.Distance(m.Pos, u.Pos) <= t.V("radius"))
                    return t.V(kind == StatKind.DamageAmpPm ? "damage_pm" : "resist");
            return 0;
        }
    }

    /// <summary>Beasts are bigger and their attacks also hurt enemies next to the target.</summary>
    public sealed class BeastTrait : TraitBehavior
    {
        public override string Id => "beast";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members) m.AddBonus(StatKind.MaxHp, Pm.Of(m.MaxHp, t.V("hp_pm")));
        }

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (!t.Covers(attacker)) return;
            int damage = Pm.Of(attacker.AttackDamage, t.V("cleave_pm"));
            foreach (var e in sim.UnitsNear(target.Pos, 1, target.Team))
                if (e != target) sim.DealDamage(attacker, e, damage, DamageKind.Physical, DamageSource.Trait, Id);
        }
    }

    /// <summary>Slayers deal more damage to enemies with more max HP than they have.</summary>
    public sealed class SlayerTrait : TraitBehavior
    {
        public override string Id => "slayer";

        public override int DamageBonusAgainst(CombatSim sim, ActiveEffect t, CombatUnit src, CombatUnit dst) =>
            t.Covers(src) && dst.MaxHp > src.MaxHp ? t.V("damage_pm") : 0;
    }
}
