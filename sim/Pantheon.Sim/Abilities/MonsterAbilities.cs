using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>For units without an ability: does nothing (set their mana so it never fills).</summary>
    public sealed class NoAbility : Ability
    {
        public override string Id => "none";
        public override void Cast(CombatSim sim, CombatUnit caster) { }
    }

    /// <summary>Goblin: gets angry and attacks faster.</summary>
    public sealed class GoblinRage : Ability
    {
        public override string Id => "goblin_rage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Dark Wizard: a curse that hurts and weakens his target.</summary>
    public sealed class DarkCurse : Ability
    {
        public override string Id => "dark_curse";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Magic);
            Weaken(sim, caster, target);
        }
    }

    /// <summary>Cow: kicks its target away.</summary>
    public sealed class CowKick : Ability
    {
        public override string Id => "cow_kick";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            sim.Push(target, caster.Pos, caster.AbilityValue("push"));
        }
    }

    /// <summary>Giant Rat: a bite that keeps bleeding.</summary>
    public sealed class Gnaw : Ability
    {
        public override string Id => "gnaw";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            DamageOverTime(sim, caster, target, "bleed");
        }
    }

    /// <summary>Aviansie: a gust that throws the nearest enemy back.</summary>
    public sealed class GustOfWind : Ability
    {
        public override string Id => "gust_of_wind";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Magic);
            sim.Push(target, caster.Pos, caster.AbilityValue("push"));
        }
    }

    /// <summary>Giant Spider: poison.</summary>
    public sealed class SpiderBite : Ability
    {
        public override string Id => "spider_bite";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            DamageOverTime(sim, caster, target, "poison");
        }
    }

    /// <summary>Hill Giant: pounds the ground, stunning everyone around it.</summary>
    public sealed class GroundPound : Ability
    {
        public override string Id => "ground_pound";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Stun(sim, caster, e);
            }
        }
    }

    /// <summary>Ice Troll: hurls a rock at the farthest enemy.</summary>
    public sealed class RockThrow : Ability
    {
        public override string Id => "rock_throw";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.FarthestEnemy(caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical);
            Stun(sim, caster, target);
        }
    }

    /// <summary>Lesser Demon: a fireball that sets a group alight.</summary>
    public sealed class DemonFireball : Ability
    {
        public override string Id => "demon_fireball";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                DamageOverTime(sim, caster, e, "burn");
            }
        }
    }

    /// <summary>Abyssal Demon: appears next to a random enemy and lashes out.</summary>
    public sealed class AbyssalLeap : Ability
    {
        public override string Id => "abyssal_leap";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = RandomEnemy(sim, caster);
            if (target == null) return;
            sim.JumpNextTo(caster, target, "dash");
            caster.Target = target;
            Hit(sim, caster, target, DamageKind.Physical);
        }
    }

    /// <summary>King Black Dragon: fire, poison, ice and shock, one after the other, over everyone in front of it.</summary>
    public sealed class DragonBreath : Ability
    {
        public override string Id => "dragon_breath";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, caster.AbilityValue("radius")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                switch ((caster.Casts - 1) % 4)
                {
                    case 0: DamageOverTime(sim, caster, e, "burn"); break;
                    case 1: DamageOverTime(sim, caster, e, "poison"); break;
                    case 2: Root(sim, caster, e); Slow(sim, caster, e); break;
                    default: Stun(sim, caster, e); break;
                }
            }
        }
    }

    /// <summary>Giant Mole: digs under the board and comes up among the farthest enemies.</summary>
    public sealed class Burrow : Ability
    {
        public override string Id => "burrow";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.FarthestEnemy(caster);
            if (target == null) return;
            sim.Cleanse(caster);
            sim.JumpNextTo(caster, target, "leap");
            caster.Target = target;
            foreach (var e in sim.UnitsNear(caster.Pos, 1, target.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                sim.Push(e, caster.Pos, 1);
            }
        }
    }

    /// <summary>Cerberus: three heads, each burning a random enemy and feeding on it.</summary>
    public sealed class SoulLeech : Ability
    {
        public override string Id => "soul_leech";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("heads"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                sim.Heal(caster, caster, Hit(sim, caster, target, DamageKind.Magic), Id);
                DamageOverTime(sim, caster, target, "burn");
            }
        }
    }
}
