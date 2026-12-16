using System;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Items
{
    /// <summary>Safer for a moment after casting.</summary>
    public sealed class StaffOfTheDead : ItemEffect
    {
        public override string Id => "staff_of_the_dead";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster == Holder(t)) sim.AddStatus(caster, Id, StatusKind.DamageReduction, t.V("reduction_pm"), t.V("duration"), caster);
        }
    }

    /// <summary>Faster attacks for a moment after casting.</summary>
    public sealed class HarmonisedStaff : ItemEffect
    {
        public override string Id => "harmonised_staff";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster == Holder(t)) sim.AddStatus(caster, Id, StatusKind.AttackSpeed, t.V("attack_speed_pm"), t.V("duration"), caster);
        }
    }

    /// <summary>Attacks give more mana.</summary>
    public sealed class EldritchStaff : ItemEffect
    {
        public override string Id => "eldritch_staff";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker == Holder(t)) sim.AddMana(attacker, t.V("mana"), Id);
        }
    }

    /// <summary>Stronger spells for the neighbours.</summary>
    public sealed class AncestralRobes : ItemEffect
    {
        public override string Id => "ancestral_robes";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.AbilityPowerPm) return 0;
            var holder = Holder(t);
            return u != holder && u.Team == t.Team && holder.Alive && Hex.Distance(u.Pos, holder.Pos) == 1 ? t.V("ability_power_pm") : 0;
        }
    }

    /// <summary>Ability damage heals.</summary>
    public sealed class SanguinestiStaff : ItemEffect
    {
        public override string Id => "sanguinesti_staff";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (info.Source == Holder(t) && info.From == DamageSource.Ability) HealHolder(sim, t, Pm.Of(info.FinalAmount, t.V("heal_pm")));
        }
    }

    /// <summary>All spell power counts for more.</summary>
    public sealed class TumekensShadow : ItemEffect
    {
        public override string Id => "tumekens_shadow";
        public override void OnCombatStart(CombatSim sim, ActiveEffect t) => Holder(t).AddBonus(StatKind.AbilityPowerScalePm, t.V("more_pm"));
    }

    /// <summary>Sometimes a cast is free.</summary>
    public sealed class KodaiWand : ItemEffect
    {
        public override string Id => "kodai_wand";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster == Holder(t) && sim.Rng.ChancePm(t.V("chance_pm"))) sim.AddMana(caster, caster.ManaMax, Id);
        }
    }

    /// <summary>The ability can deal critical hits and sets fire to whoever it hurts.</summary>
    public sealed class TomeOfFire : ItemEffect
    {
        public override string Id => "tome_of_fire";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Source == Holder(t) && hit.From == DamageSource.Ability) hit.CanCrit = true;
        }

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (info.Source == Holder(t) && info.From == DamageSource.Ability)
                sim.AddStatus(info.Target, Id, StatusKind.Bleed, t.V("damage"), t.V("duration"), info.Source);
        }
    }

    /// <summary>Every cast makes the next one hit harder.</summary>
    public sealed class OccultNecklace : ItemEffect
    {
        public override string Id => "occult_necklace";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster == Holder(t)) t.Count = Math.Min(t.V("max"), t.Count + 1);
        }

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Source == Holder(t) && hit.From == DamageSource.Ability) hit.BonusPm += t.Count * t.V("damage_pm");
        }
    }
}
