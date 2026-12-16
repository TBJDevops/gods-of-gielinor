using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>General Khazard: dark magic on his target and everyone next to it, weakening them.</summary>
    public sealed class WarlordsFury : Ability
    {
        public override string Id => "warlords_fury";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Weaken(sim, caster, e);
            }
        }
    }

    /// <summary>Khazard Trooper: shields himself and allies next to him.</summary>
    public sealed class CloseRanks : Ability
    {
        public override string Id => "close_ranks";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.UnitsNear(caster.Pos, 1, caster.Team)) Shield(sim, caster, a);
        }
    }

    /// <summary>Khazard Scorpion: a sting whose venom does most of the work.</summary>
    public sealed class VenomousSting : Ability
    {
        public override string Id => "venomous_sting";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            DamageOverTime(sim, caster, target, "poison");
        }
    }

    /// <summary>Khazard Ogre: bats its target away and leaves it dazed.</summary>
    public sealed class ClubSwing : Ability
    {
        public override string Id => "club_swing";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            sim.Push(target, caster.Pos, caster.AbilityValue("push"));
            Stun(sim, caster, target);
        }
    }

    /// <summary>Khazard Warlord: strikes his target, which gives allies around him heart.</summary>
    public sealed class RallyingBlow : Ability
    {
        public override string Id => "rallying_blow";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical);
            foreach (var a in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), caster.Team)) Heal(sim, caster, a);
        }
    }

    /// <summary>Bouncer: pounces on the enemy with the least HP and tears it open.</summary>
    public sealed class SavagePounce : Ability
    {
        public override string Id => "savage_pounce";
        public override bool FromAnywhere => true;

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = LowestHpEnemy(sim, caster);
            if (target == null) return;
            sim.JumpNextTo(caster, target, "dash");
            caster.Target = target;
            Hit(sim, caster, target, DamageKind.Physical);
            DamageOverTime(sim, caster, target, "bleed");
        }
    }

    /// <summary>Hazeel: takes life from a wide group of enemies and shares it with every ally.</summary>
    public sealed class HazeelsRite : Ability
    {
        public override string Id => "hazeels_rite";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var center = Crowd(sim, caster, caster.AbilityValue("radius"));
            if (center == null) return;
            foreach (var e in Around(sim, center, caster.AbilityValue("radius"))) Hit(sim, caster, e, DamageKind.Magic);
            foreach (var a in sim.Allies(caster)) Heal(sim, caster, a);
        }
    }
}
