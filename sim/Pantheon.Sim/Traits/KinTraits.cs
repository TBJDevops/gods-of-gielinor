using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    /// <summary>Protection prayers: Humans take less damage.</summary>
    public sealed class HumanTrait : TraitBehavior
    {
        public override string Id => "human";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.DamageReductionPm && t.Covers(u) ? t.V("reduction_pm") : 0;
    }

    /// <summary>Demons' attacks also burn for magic damage.</summary>
    public sealed class DemonTrait : TraitBehavior
    {
        public override string Id => "demon";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (t.Covers(attacker))
                sim.DealDamage(attacker, target, Pm.Of(attacker.AttackDamage, t.V("magic_pm")), DamageKind.Magic, DamageSource.OnHit, Id);
        }
    }

    /// <summary>Each Goblinoid that falls makes the others attack faster.</summary>
    public sealed class GoblinoidTrait : TraitBehavior
    {
        public override string Id => "goblinoid";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.AttackSpeedPm || !t.Covers(u)) return 0;
            int fallen = 0;
            foreach (var m in t.Members) if (!m.Alive) fallen++;
            return fallen * t.V("attack_speed_pm");
        }

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (!t.Covers(victim) || victim.IsSummon) return;
            foreach (var m in t.Members)
                if (m.Alive) sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = m.Id });
        }
    }

    /// <summary>Giants have more HP and can't be stunned or pushed at first.</summary>
    public sealed class GiantTrait : TraitBehavior
    {
        public override string Id => "giant";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members)
            {
                m.AddBonus(StatKind.MaxHp, Pm.Of(m.MaxHp, t.V("hp_pm")));
                m.SteadyUntil = t.V("steady_ticks");
            }
        }
    }

    /// <summary>Winged units start in the air, where melee attacks can't reach them.</summary>
    public sealed class WingedTrait : TraitBehavior
    {
        public override string Id => "winged";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members) sim.AddStatus(m, "airborne", StatusKind.Airborne, 0, t.V("airborne_ticks"), m);
        }
    }

    /// <summary>The touch of the Undead slows attacks.</summary>
    public sealed class UndeadTrait : TraitBehavior
    {
        public override string Id => "undead";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (!t.Covers(attacker)) return;
            sim.AddStatus(target, "slow", StatusKind.AttackSpeed, -t.V("slow_pm"), t.V("slow_ticks"), attacker);
            if (t.V("weaken_pm") > 0) sim.AddStatus(target, "grave_chill", StatusKind.DamageAmp, -t.V("weaken_pm"), t.V("slow_ticks"), attacker);
        }
    }

    /// <summary>Mahjarrat have more HP and stronger abilities. One is enough.</summary>
    public sealed class MahjarratTrait : TraitBehavior
    {
        public override string Id => "mahjarrat";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members)
            {
                m.AddBonus(StatKind.MaxHp, Pm.Of(m.MaxHp, t.V("power_pm")));
                m.AddBonus(StatKind.AbilityPowerPm, t.V("power_pm"));
            }
        }
    }
}
