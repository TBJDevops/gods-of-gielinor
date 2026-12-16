using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Vannaka: cuts through his target and every enemy next to it.</summary>
    public sealed class SlayersCleave : Ability
    {
        public override string Id => "slayers_cleave";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Physical);
        }
    }

    /// <summary>Basilisk: hits its target and stuns it briefly.</summary>
    public sealed class PetrifyingGaze : Ability
    {
        public override string Id => "petrifying_gaze";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Magic);
            Stun(sim, caster, target);
        }
    }

    /// <summary>Turael: heals the most wounded ally and shields it.</summary>
    public sealed class SlayerSupplies : Ability
    {
        public override string Id => "slayer_supplies";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, 1))
            {
                Heal(sim, caster, a);
                Shield(sim, caster, a);
            }
        }
    }

    /// <summary>Gargoyle: shields itself for a share of its max HP.</summary>
    public sealed class StoneSkin : Ability
    {
        public override string Id => "stone_skin";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddShield(caster, Id, Pm.Of(caster.MaxHp, caster.AbilityValue("shield_pm")), caster.AbilityValue("duration"));
        }
    }

    /// <summary>Nieve: allies near her attack faster.</summary>
    public sealed class SlayerTactics : Ability
    {
        public override string Id => "slayer_tactics";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), caster.Team))
                sim.AddStatus(a, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Aberrant Spectre: a stench that hits hard and lingers.</summary>
    public sealed class FoulStench : Ability
    {
        public override string Id => "foul_stench";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Magic);
            DamageOverTime(sim, caster, target, "spectre_stench", "bleed");
        }
    }

    /// <summary>Dark Beast: charges the farthest enemy and stuns everyone it lands next to.</summary>
    public sealed class BeastCharge : Ability
    {
        public override string Id => "beast_charge";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.FarthestEnemy(caster);
            if (target == null) return;
            sim.JumpNextTo(caster, target, "dash");
            caster.Target = target;
            foreach (var e in sim.UnitsNear(caster.Pos, 1, target.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Stun(sim, caster, e);
            }
        }
    }
}
