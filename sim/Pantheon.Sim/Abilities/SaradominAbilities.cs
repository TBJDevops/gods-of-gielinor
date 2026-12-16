using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Knight of Saradomin: gains a shield; when it breaks, smites adjacent enemies.</summary>
    public sealed class HolyShield : Ability
    {
        public override string Id => "holy_shield";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Shield(sim, caster, caster, onBreak: s =>
            {
                if (!caster.Alive) return;
                foreach (var e in s.UnitsNear(caster.Pos, 1, 1 - caster.Team)) Hit(s, caster, e, DamageKind.Magic, "burst_damage");
            });
        }
    }

    /// <summary>Saradomin Ranger: a holy arrow at the farthest enemy.</summary>
    public sealed class BlessedArrow : Ability
    {
        public override string Id => "blessed_arrow";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.FarthestEnemy(caster);
            if (target != null) Hit(sim, caster, target, DamageKind.Magic);
        }
    }

    /// <summary>Saradomin Priest: calls lightning on the tightest group of enemies.</summary>
    public sealed class SaradominStrike : Ability
    {
        public override string Id => "saradomin_strike";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var center = Crowd(sim, caster, 1);
            if (center == null) return;
            foreach (var e in Around(sim, center, 1)) Hit(sim, caster, e, DamageKind.Magic);
        }
    }

    /// <summary>Starlight: charges the enemy with the least HP and smites every enemy around him.</summary>
    public sealed class UnicornCharge : Ability
    {
        public override string Id => "unicorn_charge";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = LowestHpEnemy(sim, caster);
            if (target == null) return;
            sim.JumpNextTo(caster, target, "dash");
            caster.Target = target;
            foreach (var e in sim.UnitsNear(caster.Pos, 1, target.Team)) Hit(sim, caster, e, DamageKind.Magic);
        }
    }

    /// <summary>Justiciar Zachariah: a shockwave that stuns his target and enemies next to it.</summary>
    public sealed class ZealotsSlam : Ability
    {
        public override string Id => "zealots_slam";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Stun(sim, caster, e);
            }
        }
    }

    /// <summary>Abbot Langley: heals the most wounded allies and blesses their weapons.</summary>
    public sealed class MonasteryBlessing : Ability
    {
        public override string Id => "monastery_blessing";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, caster.AbilityValue("targets")))
            {
                Heal(sim, caster, a);
                sim.AddStatus(a, Id, StatusKind.OnHitMagic, Power(sim, caster, "on_hit_damage"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Growler: a magic roar that hurts a group and takes the fight out of it.</summary>
    public sealed class HolyRoar : Ability
    {
        public override string Id => "holy_roar";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, caster.AbilityValue("radius")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Weaken(sim, caster, e);
            }
        }
    }

    /// <summary>Commander Zilyana: lightning on every enemy around her, healing for allies there.</summary>
    public sealed class LightOfSaradomin : Ability
    {
        public override string Id => "light_of_saradomin";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int radius = caster.AbilityValue("radius");
            foreach (var e in sim.UnitsNear(caster.Pos, radius, 1 - caster.Team)) Hit(sim, caster, e, DamageKind.Magic);
            foreach (var a in sim.UnitsNear(caster.Pos, radius, caster.Team)) Heal(sim, caster, a);
        }
    }
}
