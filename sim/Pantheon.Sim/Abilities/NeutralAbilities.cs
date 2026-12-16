using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Druid: a potion for the most wounded ally: HP and mana.</summary>
    public sealed class HerbalBrew : Ability
    {
        public override string Id => "herbal_brew";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, 1))
            {
                Heal(sim, caster, a);
                if (a != caster) a.Mana = System.Math.Min(a.ManaMax, a.Mana + caster.AbilityValue("mana"));
            }
        }
    }

    /// <summary>Thief: stabs his target and takes its mana.</summary>
    public sealed class Pickpocket : Ability
    {
        public override string Id => "pickpocket";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            int stolen = System.Math.Min(target.Mana, caster.AbilityValue("mana"));
            target.Mana -= stolen;
            caster.Mana += stolen;
        }
    }

    /// <summary>Skeleton: pulls itself together: HP and armor.</summary>
    public sealed class Reassemble : Ability
    {
        public override string Id => "reassemble";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Heal(sim, caster, caster);
            sim.AddStatus(caster, Id, StatusKind.Armor, caster.AbilityValue("armor"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Barbarian: attacks faster and heals from his hits for a while.</summary>
    public sealed class BattleRage : Ability
    {
        public override string Id => "battle_rage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int ticks = caster.AbilityValue("duration");
            sim.AddStatus(caster, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), ticks, caster);
            sim.AddStatus(caster, Id + "_lifesteal", StatusKind.Lifesteal, caster.AbilityValue("lifesteal_pm"), ticks, caster);
        }
    }

    /// <summary>Moss Giant: hits its target and everyone next to it, and the moss grows back.</summary>
    public sealed class MossySlam : Ability
    {
        public override string Id => "mossy_slam";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Physical);
            sim.Heal(caster, caster, Pm.Of(caster.MaxHp, caster.AbilityValue("heal_pm")), Id);
        }
    }

    /// <summary>Duradel: a magic dart that hits the healthiest enemy for part of its own HP.</summary>
    public sealed class SlayersDart : Ability
    {
        public override string Id => "slayers_dart";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = HealthiestEnemy(sim, caster);
            if (target == null) return;
            int damage = Power(sim, caster, "damage") + Pm.Of(target.MaxHp, caster.AbilityValue("hp_pm"));
            sim.DealDamage(caster, target, damage, DamageKind.Magic, DamageSource.Ability, Id);
        }
    }

    /// <summary>Wise Old Man: lightning that jumps from enemy to enemy.</summary>
    public sealed class OldTricks : Ability
    {
        public override string Id => "old_tricks";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var hit = new System.Collections.Generic.List<CombatUnit>();
            var next = CurrentOrNearest(sim, caster);
            for (int i = 0; i <= caster.AbilityValue("jumps") && next != null; i++)
            {
                Hit(sim, caster, next, DamageKind.Magic);
                hit.Add(next);
                next = CombatSim.ClosestTo(next.Pos, sim.Enemies(caster).Where(e => !hit.Contains(e)));
            }
        }
    }

    /// <summary>Corporeal Beast: dark energy drains the nearest enemies while little can hurt it.</summary>
    public sealed class DarkCore : Ability
    {
        public override string Id => "dark_core";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int drained = 0;
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets"))) drained += Hit(sim, caster, e, DamageKind.Magic);
            sim.Heal(caster, caster, Pm.Of(drained, caster.AbilityValue("heal_pm")), Id);
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
        }
    }
}
