using System;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    // Abilities of the factions, part 1: Dragonkin, Wilderness, Varrock, Morytania, Fremennik.

    // ---------------- Dragonkin ----------------

    /// <summary>Baby Blue Dragon: grows a little with every cast.</summary>
    public sealed class GrowthSpurt : Ability
    {
        public override string Id => "growth_spurt";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            Heal(sim, caster, caster);
            int size = Math.Min(caster.Casts, caster.AbilityValue("max_growth"));
            sim.AddStatus(caster, Id, StatusKind.DamageAmp, size * caster.AbilityValue("growth_pm"), CombatRules.MaxTicks, caster);
        }
    }

    /// <summary>Rune Dragon: electricity leaps at everyone around it, and what it hits feeds a shield.</summary>
    public sealed class RunicDischarge : Ability
    {
        public override string Id => "runic_discharge";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var hit = sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), 1 - caster.Team);
            foreach (var e in hit) Hit(sim, caster, e, DamageKind.Magic);
            sim.AddShield(caster, Id, hit.Count * Power(sim, caster, "shield"), caster.AbilityValue("duration"));
        }
    }

    /// <summary>Zorgoth: fire through a whole line, which strips magic resist.</summary>
    public sealed class DragonkinFire : Ability
    {
        public override string Id => "dragonkin_fire";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            foreach (var e in sim.EnemiesInLine(caster, target.Pos))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                sim.AddStatus(e, Id, StatusKind.MrShred, caster.AbilityValue("shred_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Vorkath: one fireball into the tightest group. Standing next to it is bad, standing under it is worse.</summary>
    public sealed class DeadlyFirebomb : Ability
    {
        public override string Id => "deadly_firebomb";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = Crowd(sim, caster, 1);
            if (target == null) return;
            foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Magic, e == target ? "damage" : "splash");
        }
    }

    // ---------------- Wilderness ----------------

    /// <summary>Revenant Hellhound: a bite that leaves its prey nowhere to go.</summary>
    public sealed class TeleBlock : Ability
    {
        public override string Id => "tele_block";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            Root(sim, caster, target);
            Silence(sim, caster, target);
        }
    }

    /// <summary>Crazy Archaeologist: exploding books on random enemies.</summary>
    public sealed class RainOfKnowledge : Ability
    {
        public override string Id => "rain_of_knowledge";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int i = 0; i < caster.AbilityValue("books"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                foreach (var e in Around(sim, target, 1)) Hit(sim, caster, e, DamageKind.Magic, e == target ? "damage" : "splash");
            }
        }
    }

    /// <summary>Callisto: a roar that throws everyone around it back.</summary>
    public sealed class CallistosRoar : Ability
    {
        public override string Id => "callistos_roar";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, caster.AbilityValue("radius"), 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Slow(sim, caster, e);
                sim.Push(e, caster.Pos, caster.AbilityValue("push"));
            }
        }
    }

    /// <summary>Chaos Elemental: three bolts, three kinds of bad luck.</summary>
    public sealed class PrimalChaos : Ability
    {
        public override string Id => "primal_chaos";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            for (int bolt = 0; bolt < 3; bolt++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Magic, bolt == 2 ? "discord" : "damage");
                if (bolt == 0) sim.Teleport(target, target.Pos);
                if (bolt == 1) Weaken(sim, caster, target);
            }
        }
    }

    // ---------------- Varrock ----------------

    /// <summary>Varrock Guard: shields himself and whoever stands next to him.</summary>
    public sealed class ShieldWall : Ability
    {
        public override string Id => "shield_wall";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in Around(sim, caster, 1)) Shield(sim, caster, a);
        }
    }

    /// <summary>Aubury: sends whoever came closest off to the essence mine, on the far side of the board.</summary>
    public sealed class EssenceTeleport : Ability
    {
        public override string Id => "essence_teleport";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.NearestEnemy(caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Magic);
            sim.Teleport(target, caster.Pos);
            Stun(sim, caster, target);
        }
    }

    /// <summary>Captain Rovin: hits harder with his men around him.</summary>
    public sealed class CaptainsOrders : Ability
    {
        public override string Id => "captains_orders";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            int beside = Around(sim, caster, 1).Count - 1;
            int damage = Pm.Boost(Power(sim, caster, "damage"), beside * caster.AbilityValue("per_ally_pm"));
            sim.DealDamage(caster, target, damage, DamageKind.Physical, DamageSource.Ability, Id);
        }
    }

    /// <summary>King Roald: the crown protects all its subjects.</summary>
    public sealed class RoyalDecree : Ability
    {
        public override string Id => "royal_decree";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.Allies(caster)) Shield(sim, caster, a);
        }
    }

    // ---------------- Morytania ----------------

    /// <summary>Werewolf: tears a wound open, and tears harder at one that already bleeds.</summary>
    public sealed class Rend : Ability
    {
        public override string Id => "rend";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            int damage = Power(sim, caster, "damage");
            if (target.Has(StatusKind.Bleed)) damage = Pm.Boost(damage, caster.AbilityValue("wounded_pm"));
            sim.DealDamage(caster, target, damage, DamageKind.Physical, DamageSource.Ability, Id);
            DamageOverTime(sim, caster, target, "bleed");
        }
    }

    /// <summary>Vyrewatch: collects blood from its target for the ally who needs it most.</summary>
    public sealed class BloodTithe : Ability
    {
        public override string Id => "blood_tithe";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            int blood = Hit(sim, caster, target, DamageKind.Magic);
            foreach (var a in MostWounded(sim, caster, 1)) sim.Heal(caster, a, Pm.Of(blood, caster.AbilityValue("heal_pm")), Id);
        }
    }

    /// <summary>Vanstrom Klause: darkness takes everyone who is fighting him.</summary>
    public sealed class Darkness : Ability
    {
        public override string Id => "darkness";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            foreach (var e in sim.Enemies(caster))
            {
                if (e != target && e.Target != caster) continue;
                Hit(sim, caster, e, DamageKind.Magic);
                Stun(sim, caster, e);
            }
        }
    }

    /// <summary>Verzik Vitur: blood tornadoes that take part of what each enemy has left.</summary>
    public sealed class CrimsonTornadoes : Ability
    {
        public override string Id => "crimson_tornadoes";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int blood = 0;
            foreach (var e in sim.Enemies(caster).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).Take(caster.AbilityValue("tornadoes")).ToList())
            {
                int damage = Power(sim, caster, "damage") + Pm.Of(e.Hp, caster.AbilityValue("hp_pm"));
                blood += sim.DealDamage(caster, e, damage, DamageKind.Magic, DamageSource.Ability, Id);
            }
            sim.Heal(caster, caster, Pm.Of(blood, caster.AbilityValue("heal_pm")), Id);
        }
    }

    // ---------------- Fremennik ----------------

    /// <summary>Fremennik Warrior: a kill is glory, and glory calls for another.</summary>
    public sealed class GloryStrike : Ability
    {
        public override string Id => "glory_strike";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical);
            if (!target.Alive) caster.Mana = caster.ManaMax;
        }
    }

    /// <summary>Dagannoth: throws spines over the front line.</summary>
    public sealed class SpineVolley : Ability
    {
        public override string Id => "spine_volley";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.Enemies(caster).OrderByDescending(e => Hex.Distance(caster.Pos, e.Pos)).ThenBy(e => e.Id)
                         .Take(caster.AbilityValue("spines")).ToList())
                Hit(sim, caster, e, DamageKind.Physical);
        }
    }

    /// <summary>Koschei: in his trial nobody keeps their armour.</summary>
    public sealed class TrialOfCombat : Ability
    {
        public override string Id => "trial_of_combat";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            int strip = caster.AbilityValue("strip_pm"), ticks = caster.AbilityValue("duration");
            sim.AddStatus(target, Id, StatusKind.ArmorShred, strip, ticks, caster);
            sim.AddStatus(target, Id + "_magic", StatusKind.MrShred, strip, ticks, caster);
            Hit(sim, caster, target, DamageKind.Physical);
        }
    }

    /// <summary>Brundt the Chieftain: a toast that mends those around him, the more so for each friend lost.</summary>
    public sealed class ToastToTheFallen : Ability
    {
        public override string Id => "toast_to_the_fallen";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int fallen = sim.Units.Count(u => !u.Alive && u.Team == caster.Team && !u.IsSummon);
            int heal = Pm.Boost(Power(sim, caster, "heal"), fallen * caster.AbilityValue("per_fallen_pm"));
            foreach (var a in Around(sim, caster, caster.AbilityValue("radius"))) sim.Heal(caster, a, heal, Id);
        }
    }
}
