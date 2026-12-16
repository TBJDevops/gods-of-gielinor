using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Dharok: the closer he is to falling, the harder he swings.</summary>
    public sealed class WretchedStrength : Ability
    {
        public override string Id => "wretched_strength";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            int damage = Pm.Boost(Power(sim, caster, "damage"), Pm.Of(caster.AbilityValue("missing_hp_pm"), 1000 - caster.HpPm));
            sim.DealDamage(caster, target, damage, DamageKind.Physical, DamageSource.Ability, Id);
        }
    }

    /// <summary>Crypt Spider: bites its target and pins it down with web.</summary>
    public sealed class StickyWeb : Ability
    {
        public override string Id => "sticky_web";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            Root(sim, caster, target);
        }
    }

    /// <summary>Torag: twin hammers that tire out his target and everyone next to it.</summary>
    public sealed class Corruption : Ability
    {
        public override string Id => "corruption";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Slow(sim, caster, e);
            }
        }
    }

    /// <summary>Verac: his flail goes through armor, prayer and shield alike.</summary>
    public sealed class Defiler : Ability
    {
        public override string Id => "defiler";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.True);
        }
    }

    /// <summary>Karil: a burst of bolts, each taking some of the mana of his target.</summary>
    public sealed class TaintedBolts : Ability
    {
        public override string Id => "tainted_bolts";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("bolts"); i++)
            {
                var target = CurrentOrNearest(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Physical);
                target.Mana = System.Math.Max(0, target.Mana - caster.AbilityValue("mana"));
            }
        }
    }

    /// <summary>Guthan: runs every enemy in front of him through and heals for what he deals.</summary>
    public sealed class Infestation : Ability
    {
        public override string Id => "infestation";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            int dealt = 0;
            foreach (var e in sim.EnemiesInLine(caster, target.Pos).Where(e => Hex.Distance(e.Pos, caster.Pos) <= caster.AbilityValue("length")))
                dealt += Hit(sim, caster, e, DamageKind.Physical);
            sim.Heal(caster, caster, dealt, Id);
        }
    }

    /// <summary>Ahrim: blight over a wide group, sapping its strength.</summary>
    public sealed class BlightedAura : Ability
    {
        public override string Id => "blighted_aura";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var center = Crowd(sim, caster, caster.AbilityValue("radius"));
            if (center == null) return;
            foreach (var e in Around(sim, center, caster.AbilityValue("radius")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Weaken(sim, caster, e);
            }
        }
    }
}
