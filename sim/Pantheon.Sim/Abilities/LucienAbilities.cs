using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Lucien: drains his target and everyone next to it with the stolen staff.</summary>
    public sealed class StaffOfArmadyl : Ability
    {
        public override string Id => "staff_of_armadyl";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            int drained = 0;
            foreach (var e in Around(sim, target, 1)) drained += Hit(sim, caster, e, DamageKind.Magic);
            sim.Heal(caster, caster, Pm.Of(drained, caster.AbilityValue("heal_pm")), Id);
        }
    }

    /// <summary>Mercenary Axeman: hits twice as hard once his target is below half HP.</summary>
    public sealed class DirtyFighting : Ability
    {
        public override string Id => "dirty_fighting";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            int damage = Power(sim, caster, "damage");
            sim.DealDamage(caster, target, target.Hp * 2 < target.MaxHp ? damage * 2 : damage, DamageKind.Physical, DamageSource.Ability, Id);
        }
    }

    /// <summary>Mercenary Mage: a hex that breaks down the magic resist of his target and those next to it.</summary>
    public sealed class Enfeeble : Ability
    {
        public override string Id => "enfeeble";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                sim.AddStatus(e, "mr_shred", StatusKind.MrShred, caster.AbilityValue("shred_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Fire Warrior of Lesarkus: wraps himself in fire that burns whoever is close.</summary>
    public sealed class WallOfFire : Ability
    {
        public override string Id => "wall_of_fire";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Shield(sim, caster, caster);
            foreach (var e in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), 1 - caster.Team)) DamageOverTime(sim, caster, e, "burn");
        }
    }

    /// <summary>Movario: silences the enemy closest to casting and takes its mana.</summary>
    public sealed class StolenSecrets : Ability
    {
        public override string Id => "stolen_secrets";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.Enemies(caster).OrderByDescending(e => Pm.MulDiv(e.Mana, 1000, e.ManaMax)).ThenBy(e => e.Id).FirstOrDefault();
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            Silence(sim, caster, target);
            int stolen = System.Math.Min(target.Mana, caster.AbilityValue("mana"));
            target.Mana -= stolen;
            caster.Mana += stolen;
        }
    }

    /// <summary>Elite Black Knight: a big shield, and nearby enemies have to get through it.</summary>
    public sealed class BlackGuard : Ability
    {
        public override string Id => "black_guard";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Shield(sim, caster, caster);
            Taunt(sim, caster);
        }
    }

    /// <summary>Tormented Demon: fire on a group while its shield turns most damage away.</summary>
    public sealed class TormentedFire : Ability
    {
        public override string Id => "tormented_fire";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Magic);
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
        }
    }
}
