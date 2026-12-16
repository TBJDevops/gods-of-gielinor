using System.Linq;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Zarosian Warrior: takes much less damage for a while.</summary>
    public sealed class DeathlessWard : Ability
    {
        public override string Id => "deathless_ward";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Blood Reaver: bites its target and heals for all of it.</summary>
    public sealed class BloodBite : Ability
    {
        public override string Id => "blood_bite";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            int dealt = Hit(sim, caster, target, DamageKind.Magic);
            sim.Heal(caster, caster, dealt, Id);
        }
    }

    /// <summary>Fumus: choking smoke that poisons a group.</summary>
    public sealed class SmokeBarrage : Ability
    {
        public override string Id => "smoke_barrage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                DamageOverTime(sim, caster, e, "poison");
            }
        }
    }

    /// <summary>Umbra: shadows hit the strongest attacker and sap its strength.</summary>
    public sealed class ShadowBarrage : Ability
    {
        public override string Id => "shadow_barrage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.Enemies(caster).OrderByDescending(e => e.AttackDamage).ThenBy(e => e.Id).FirstOrDefault();
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            Weaken(sim, caster, target);
        }
    }

    /// <summary>Cruor: drains a group and gives the blood to his most wounded allies.</summary>
    public sealed class BloodBarrage : Ability
    {
        public override string Id => "blood_barrage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Magic);
            foreach (var a in MostWounded(sim, caster, caster.AbilityValue("targets"))) Heal(sim, caster, a);
        }
    }

    /// <summary>Glacies: freezes a group where it stands and slows its attacks.</summary>
    public sealed class IceBarrage : Ability
    {
        public override string Id => "ice_barrage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Root(sim, caster, e);
                Slow(sim, caster, e);
            }
        }
    }

    /// <summary>Azzanadra: strikes the healthiest enemy, and ends it if little is left.</summary>
    public sealed class JudgementOfZaros : Ability
    {
        public override string Id => "judgement_of_zaros";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = HealthiestEnemy(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            if (target.Alive && target.HpPm < caster.AbilityValue("execute_pm"))
                sim.DealDamage(caster, target, target.Hp + target.Shields.Sum(s => s.Amount), DamageKind.True, DamageSource.Ability, Id);
        }
    }

    /// <summary>Nex: smoke, shadow, blood and ice, one after the other.</summary>
    public sealed class AncientMagicks : Ability
    {
        public override string Id => "ancient_magicks";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets")))
            {
                int dealt = Hit(sim, caster, e, DamageKind.Magic);
                switch ((caster.Casts - 1) % 4)
                {
                    case 0: DamageOverTime(sim, caster, e, "poison"); break;
                    case 1: Weaken(sim, caster, e); break;
                    case 2: sim.Heal(caster, caster, dealt, Id); break;
                    default: Stun(sim, caster, e); break;
                }
            }
        }
    }
}
