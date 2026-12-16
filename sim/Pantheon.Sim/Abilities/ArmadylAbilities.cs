using System.Linq;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Guardian of Armadyl: shields himself and the most wounded ally.</summary>
    public sealed class GuardiansOath : Ability
    {
        public override string Id => "guardians_oath";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Shield(sim, caster, caster);
            foreach (var a in MostWounded(sim, caster, 2).Where(a => a != caster).Take(1)) Shield(sim, caster, a);
        }
    }

    /// <summary>Aviansie Ranger: a bolt that flies through every enemy in a line.</summary>
    public sealed class PiercingBolt : Ability
    {
        public override string Id => "piercing_bolt";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in sim.EnemiesInLine(caster, target.Pos)) Hit(sim, caster, e, DamageKind.Physical);
        }
    }

    /// <summary>Aviansie Warrior: beats its wings, throwing enemies back, and is harder to hurt for a while.</summary>
    public sealed class WingBuffet : Ability
    {
        public override string Id => "wing_buffet";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                sim.Push(e, caster.Pos, 1);
            }
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Aviansie Mage: a healing wind that also speeds up attacks.</summary>
    public sealed class Updraft : Ability
    {
        public override string Id => "updraft";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, caster.AbilityValue("targets")))
            {
                Heal(sim, caster, a);
                sim.AddStatus(a, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Wingman Skree: a gale that hurts a group and drowns out its spells.</summary>
    public sealed class HowlingGale : Ability
    {
        public override string Id => "howling_gale";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var center = Crowd(sim, caster, 1);
            if (center == null) return;
            foreach (var e in Around(sim, center, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Silence(sim, caster, e);
            }
        }
    }

    /// <summary>Flight Kilisa: dives on the enemy with the least HP, and on the next one if it falls.</summary>
    public sealed class DeathFromAbove : Ability
    {
        public override string Id => "death_from_above";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("dives"); i++)
            {
                var target = LowestHpEnemy(sim, caster);
                if (target == null) return;
                sim.JumpNextTo(caster, target, "dash");
                caster.Target = target;
                Hit(sim, caster, target, DamageKind.Physical);
                if (target.Alive) return;
            }
        }
    }

    /// <summary>Flockleader Geerin: a storm of arrows at random enemies that wears down their armor.</summary>
    public sealed class FeatherStorm : Ability
    {
        public override string Id => "feather_storm";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("arrows"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Physical);
                Sunder(sim, caster, target);
            }
        }
    }

    /// <summary>Kree'arra: a whirlwind in the middle of the enemy that throws everyone back.</summary>
    public sealed class Whirlwind : Ability
    {
        public override string Id => "whirlwind";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var center = Crowd(sim, caster, caster.AbilityValue("radius"));
            if (center == null) return;
            foreach (var e in Around(sim, center, caster.AbilityValue("radius")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                sim.Push(e, caster.Pos, caster.AbilityValue("push"));
            }
        }
    }
}
