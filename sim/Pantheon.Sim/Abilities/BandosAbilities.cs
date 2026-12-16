using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Hobgoblin: braces itself and dares nearby enemies to come.</summary>
    public sealed class WarCry : Ability
    {
        public override string Id => "war_cry";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.Armor, caster.AbilityValue("armor"), caster.AbilityValue("duration"), caster);
            Taunt(sim, caster);
        }
    }

    /// <summary>Goblin Priest: the Big High War God mends the most wounded ally over time.</summary>
    public sealed class GodsMercy : Ability
    {
        public override string Id => "gods_mercy";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, 1))
                sim.AddStatus(a, Id, StatusKind.Regen, Power(sim, caster, "heal_per_second"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Ork Warrior: one blow that cracks armor.</summary>
    public sealed class HeavyBlow : Ability
    {
        public override string Id => "heavy_blow";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            Sunder(sim, caster, target);
        }
    }

    /// <summary>Cyclops: stomps, hurting and slowing everyone around it.</summary>
    public sealed class CyclopsStomp : Ability
    {
        public override string Id => "cyclops_stomp";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Slow(sim, caster, e);
            }
        }
    }

    /// <summary>Sergeant Steelwill: curses the nearest enemies, who then take more damage from everyone.</summary>
    public sealed class WitheringCurse : Ability
    {
        public override string Id => "withering_curse";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                sim.AddStatus(e, "vulnerable", StatusKind.DamageReduction, -caster.AbilityValue("vulnerable_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Sergeant Strongstack: a string of blows on whoever is in front of him.</summary>
    public sealed class Flurry : Ability
    {
        public override string Id => "flurry";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("hits"); i++)
            {
                var target = CurrentOrNearest(sim, caster);
                if (target != null && Hex.Distance(target.Pos, caster.Pos) <= 2) Hit(sim, caster, target, DamageKind.Physical);
            }
        }
    }

    /// <summary>Sergeant Grimspike: a shot through every enemy in a line, slowing them.</summary>
    public sealed class SkewerShot : Ability
    {
        public override string Id => "skewer_shot";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in sim.EnemiesInLine(caster, target.Pos))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Slow(sim, caster, e);
            }
        }
    }

    /// <summary>General Graardor: slams the ground so hard that everyone around him falls over.</summary>
    public sealed class GeneralsSlam : Ability
    {
        public override string Id => "generals_slam";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Stun(sim, caster, e);
            }
        }
    }
}
