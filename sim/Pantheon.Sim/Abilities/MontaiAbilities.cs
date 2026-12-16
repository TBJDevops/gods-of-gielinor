using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Commander Montai: an order that shields every ally.</summary>
    public sealed class HoldTheLine : Ability
    {
        public override string Id => "hold_the_line";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.Allies(caster)) Shield(sim, caster, a);
        }
    }

    /// <summary>Gnome Archer: an arrow for each of the nearest enemies.</summary>
    public sealed class SplitShot : Ability
    {
        public override string Id => "split_shot";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets"))) Hit(sim, caster, e, DamageKind.Physical);
        }
    }

    /// <summary>Terrorbird Rider: a hard peck, then hard to hit for a while.</summary>
    public sealed class PeckAndRun : Ability
    {
        public override string Id => "peck_and_run";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            sim.AddStatus(caster, Id, StatusKind.Dodge, caster.AbilityValue("dodge_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Gnome Mage: roots hold the healthiest enemy in place.</summary>
    public sealed class Entangle : Ability
    {
        public override string Id => "entangle";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = HealthiestEnemy(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            Root(sim, caster, target);
        }
    }

    /// <summary>Gnome Driver: makes nearby enemies come after him and ducks most of it.</summary>
    public sealed class Decoy : Ability
    {
        public override string Id => "decoy";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.Dodge, caster.AbilityValue("dodge_pm"), caster.AbilityValue("duration"), caster);
            Taunt(sim, caster);
        }
    }

    /// <summary>Hazelmere: heals every ally, lifts what enemies put on them and strengthens their abilities.</summary>
    public sealed class AncientWisdom : Ability
    {
        public override string Id => "ancient_wisdom";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.Allies(caster))
            {
                Heal(sim, caster, a);
                sim.Cleanse(a);
                sim.AddStatus(a, Id, StatusKind.AbilityPower, caster.AbilityValue("ability_power_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Battle Tortoise: pulls into its shell. When it falls, its crew hops off and fights on.</summary>
    public sealed class Withdraw : Ability
    {
        public override string Id => "withdraw";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Shield(sim, caster, caster);
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
        }

        private static readonly string[] Crew = { "tortoise_driver", "tortoise_archer", "tortoise_mage" };

        public override void OnDeath(CombatSim sim, CombatUnit u)
        {
            if (u.IsSummon) return; // a shade of it carries nobody
            foreach (var id in Crew)
            {
                var def = sim.Data.Unit(id);
                int pm = Pm.Of(CombatRules.StarMultiplierPm[u.StarIndex], u.AbilityValue("crew_pm"));
                sim.Summon(def, u.Star, u.Team, u.Pos, "summon", u, Pm.Of(def.Stats.Hp, pm), Pm.Of(def.Stats.AttackDamage, pm));
            }
        }
    }
}
