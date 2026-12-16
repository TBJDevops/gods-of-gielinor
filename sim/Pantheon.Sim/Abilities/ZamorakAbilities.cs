using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    /// <summary>Bloodveld: attacks faster for a while, more when below half HP.</summary>
    public sealed class BloodFrenzy : Ability
    {
        public override string Id => "blood_frenzy";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int bonus = caster.AbilityValue("attack_speed_pm");
            if (caster.Hp * 2 < caster.MaxHp) bonus = Pm.Of(bonus, caster.AbilityValue("low_hp_multiplier_pm"));
            sim.AddStatus(caster, Id, StatusKind.AttackSpeed, bonus, caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Zamorak Ranger: arrows at random enemies (uses the combat RNG).</summary>
    public sealed class UnholyVolley : Ability
    {
        public override string Id => "unholy_volley";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("arrows"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target != null) Hit(sim, caster, target, DamageKind.Physical);
            }
        }
    }

    /// <summary>Imp: a strike on its target that always crits.</summary>
    public sealed class ImpAmbush : Ability
    {
        public override string Id => "imp_ambush";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            Hit(sim, caster, target, DamageKind.Physical, forceCrit: true);
        }
    }

    /// <summary>Monk of Zamorak: heals the most wounded ally and makes it attack faster.</summary>
    public sealed class DarkPrayer : Ability
    {
        public override string Id => "dark_prayer";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, 1))
            {
                Heal(sim, caster, a);
                sim.AddStatus(a, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Zakl'n Gritch: bolts hit the target and enemies next to it, and make them bleed.</summary>
    public sealed class DemonicBarrage : Ability
    {
        public override string Id => "demonic_barrage";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                DamageOverTime(sim, caster, e, "bleed");
            }
        }
    }

    /// <summary>Tstanon Karlak: allies near him gain damage and lifesteal.</summary>
    public sealed class InfernalCommand : Ability
    {
        public override string Id => "infernal_command";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int ticks = caster.AbilityValue("duration");
            foreach (var a in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), caster.Team))
            {
                sim.AddStatus(a, Id + "_damage", StatusKind.DamageAmp, caster.AbilityValue("damage_pm"), ticks, caster);
                sim.AddStatus(a, Id + "_lifesteal", StatusKind.Lifesteal, caster.AbilityValue("lifesteal_pm"), ticks, caster);
            }
        }
    }

    /// <summary>Balfrug Kreeyath: fireballs at random enemies that leave them burning.</summary>
    public sealed class Hellfire : Ability
    {
        public override string Id => "hellfire";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("fireballs"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Magic);
                DamageOverTime(sim, caster, target, "burn");
            }
        }
    }

    /// <summary>K'ril Tsutsaroth: a smash that goes through any defence and leaves nothing to pray with.</summary>
    public sealed class PrayerSmash : Ability
    {
        public override string Id => "prayer_smash";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;

            foreach (var e in Around(sim, target, 1))
            {
                Hit(sim, caster, e, DamageKind.True);
                e.Mana = Pm.Of(e.Mana, 1000 - caster.AbilityValue("drain_pm"));
                sim.AddStatus(e, "heal_cut", StatusKind.HealCut, caster.AbilityValue("heal_cut_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }
}
