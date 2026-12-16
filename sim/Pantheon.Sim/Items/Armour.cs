using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Items
{
    /// <summary>Wounded, its wearer fights faster.</summary>
    public sealed class BerserkerRing : ItemEffect
    {
        public override string Id => "berserker_ring";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.AttackSpeedPm && u == Holder(t) && u.HpPm < t.V("below_pm") ? t.V("attack_speed_pm") : 0;
    }

    /// <summary>Cover against everyone who isn't right there.</summary>
    public sealed class DinhsBulwark : ItemEffect
    {
        public override string Id => "dinhs_bulwark";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Target == Holder(t) && Hex.Distance(hit.Source.Pos, hit.Target.Pos) > 1) hit.ReductionPm += t.V("reduction_pm");
        }
    }

    /// <summary>Less damage from everything.</summary>
    public sealed class JusticiarArmour : ItemEffect
    {
        public override string Id => "justiciar_armour";
        public override void OnCombatStart(CombatSim sim, ActiveEffect t) => Holder(t).AddBonus(StatKind.DamageReductionPm, t.V("reduction_pm"));
    }

    /// <summary>A shield with every cast.</summary>
    public sealed class ArcaneSpiritShield : ItemEffect
    {
        public override string Id => "arcane_spirit_shield";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster == Holder(t)) sim.AddShield(caster, Id, Pm.Of(caster.MaxHp, t.V("shield_pm")), t.V("duration"));
        }
    }

    /// <summary>Softens most hits.</summary>
    public sealed class ElysianSpiritShield : ItemEffect
    {
        public override string Id => "elysian_spirit_shield";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Target == Holder(t) && sim.Rng.ChancePm(t.V("chance_pm"))) hit.ReductionPm += t.V("reduction_pm");
        }
    }

    /// <summary>Turns magic damage into mana.</summary>
    public sealed class SpectralSpiritShield : ItemEffect
    {
        public override string Id => "spectral_spirit_shield";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (info.Target == Holder(t) && info.Kind == DamageKind.Magic) sim.AddMana(info.Target, t.V("mana"), Id);
        }
    }

    /// <summary>Once: away from danger, back to where the fight began.</summary>
    public sealed class RingOfLife : ItemEffect
    {
        public override string Id => "ring_of_life";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            var holder = Holder(t);
            if (t.Used || info.Target != holder || !holder.Alive || holder.HpPm >= t.V("below_pm")) return;
            t.Used = true;
            Show(sim, t);
            sim.AddStatus(holder, Id, StatusKind.Untargetable, 0, t.V("duration"), holder);
            sim.ReturnToStart(holder);
        }
    }

    /// <summary>Whoever hits its wearer up close may be envenomed.</summary>
    public sealed class SerpentineHelm : ItemEffect
    {
        public override string Id => "serpentine_helm";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (target == Holder(t) && Hex.Distance(attacker.Pos, target.Pos) <= 1 && sim.Rng.ChancePm(t.V("chance_pm")))
                sim.AddStatus(attacker, "venom", StatusKind.Venom, t.V("damage"), t.V("duration"), target);
        }
    }

    /// <summary>A sip every second.</summary>
    public sealed class SaradominBrew : ItemEffect
    {
        public override string Id => "saradomin_brew";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (ActiveEffect.Every(sim, CombatRules.TicksPerSecond)) HealHolder(sim, t, Pm.Of(Holder(t).MaxHp, t.V("heal_pm")));
        }
    }

    /// <summary>Once: a large heal when it's nearly over.</summary>
    public sealed class PhoenixNecklace : ItemEffect
    {
        public override string Id => "phoenix_necklace";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            var holder = Holder(t);
            if (t.Used || info.Target != holder || !holder.Alive || holder.HpPm >= t.V("below_pm")) return;
            t.Used = true;
            Show(sim, t);
            HealHolder(sim, t, Pm.Of(holder.MaxHp, t.V("heal_pm")));
        }
    }

    /// <summary>Some attacks heal for part of their damage.</summary>
    public sealed class AmuletOfBloodFury : ItemEffect
    {
        public override string Id => "amulet_of_blood_fury";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (IsAttackBy(Holder(t), info) && sim.Rng.ChancePm(t.V("chance_pm"))) HealHolder(sim, t, Pm.Of(info.FinalAmount, t.V("heal_pm")));
        }
    }

    /// <summary>Mana every second.</summary>
    public sealed class SuperRestore : ItemEffect
    {
        public override string Id => "super_restore";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (ActiveEffect.Every(sim, CombatRules.TicksPerSecond)) sim.AddMana(Holder(t), t.V("mana"), Id);
        }
    }
}
