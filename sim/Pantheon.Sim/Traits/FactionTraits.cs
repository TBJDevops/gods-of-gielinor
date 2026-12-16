using System;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    // The peoples and places of Gielinor (docs/13-factions.md): one trait each, at 2 and 4 units.

    /// <summary>Dragonkin: whatever their attacks and abilities hit burns for part of its max HP.</summary>
    public sealed class DragonkinTrait : TraitBehavior
    {
        public override string Id => "dragonkin";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (info.Source == null || !t.Covers(info.Source) || (info.From != DamageSource.Attack && info.From != DamageSource.Ability)) return;
            sim.AddStatus(info.Target, "dragonfire", StatusKind.Bleed, Pm.Of(info.Target.MaxHp, t.V("burn_pm")), t.V("burn_ticks"), info.Source);
        }
    }

    /// <summary>Wilderness: skulled. More damage both ways, and what they kill may drop gold.</summary>
    public sealed class WildernessTrait : TraitBehavior
    {
        public override string Id => "wilderness";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if ((kind != StatKind.DamageAmpPm && kind != StatKind.DamageReductionPm) || !t.Covers(u)) return 0;
            return kind == StatKind.DamageAmpPm ? t.V("damage_pm") : -t.V("taken_pm");
        }

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (killer == null || !t.Covers(killer) || victim.Team == t.Team || victim.IsSummon) return;
            if (sim.Rng.ChancePm(t.V("gold_pm")))
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = killer.Id, Dst = victim.Id, Amount = 1, Kind = "gold" });
        }
    }

    /// <summary>Varrock: every ally next to a unit protects it. At 4 that goes for the whole team.</summary>
    public sealed class VarrockTrait : TraitBehavior
    {
        public override string Id => "varrock";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.DamageReductionPm || u.Team != t.Team || (t.V("whole_team") == 0 && !t.Covers(u))) return 0;
            int beside = sim.UnitsNear(u.Pos, 1, u.Team).Count - 1;
            return Math.Min(beside, t.V("max_allies")) * t.V("reduction_pm");
        }
    }

    /// <summary>Morytania: blood. They heal for part of all the damage they deal.</summary>
    public sealed class MorytaniaTrait : TraitBehavior
    {
        public override string Id => "morytania";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.LifestealPm && t.Covers(u) ? t.V("lifesteal_pm") : 0;
    }

    /// <summary>Fremennik: glory. Every enemy that falls, whoever slew it, heals them and makes them stronger.</summary>
    public sealed class FremennikTrait : TraitBehavior
    {
        public override string Id => "fremennik";

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (victim.Team == t.Team || victim.IsSummon) return;
            foreach (var u in sim.EnemiesOfTeam(1 - t.Team))
            {
                if (!t.Covers(u)) continue;
                u.AddBonus(StatKind.DamageAmpPm, t.V("damage_pm"));
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = u.Id, Count = t.Increase(u) });
                sim.Heal(u, u, Pm.Of(u.MaxHp, t.V("heal_pm")), Id);
            }
        }
    }

    /// <summary>Kharidian Desert: the heat wears every enemy down, more and more.</summary>
    public sealed class KharidianTrait : TraitBehavior
    {
        public override string Id => "kharidian";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            int weaker = Math.Min(t.V("max_pm"), sim.Tick / t.V("interval") * t.V("weaken_pm"));
            foreach (var e in sim.EnemiesOfTeam(t.Team))
                sim.AddStatus(e, "heat", StatusKind.DamageAmp, -weaker, CombatRules.MaxTicks, t.Members[0]);
        }
    }

    /// <summary>TzHaar: obsidian skin. More armor, and attacks hurt the attacker.</summary>
    public sealed class TzhaarTrait : TraitBehavior
    {
        public override string Id => "tzhaar";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            foreach (var m in t.Members) m.AddBonus(StatKind.Armor, t.V("armor"));
        }

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (info.From != DamageSource.Attack || info.Source == null || !info.Target.Alive || !t.Covers(info.Target)) return;
            sim.DealDamage(info.Target, info.Source, Pm.Of(info.FinalAmount, t.V("reflect_pm")), DamageKind.Magic, DamageSource.Trait, Id);
        }
    }

    /// <summary>Elves: their hits charge a crystal together; when it is full it fires at the healthiest enemies.</summary>
    public sealed class ElvesTrait : TraitBehavior
    {
        public override string Id => "elves";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (!t.Covers(attacker) || t.Increase(t.Members[0]) % t.V("hits") != 0) return; // counted on one unit for all of them
            foreach (var e in sim.Enemies(attacker).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).Take(t.V("shots")).ToList())
            {
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = attacker.Id, Dst = e.Id });
                sim.DealDamage(attacker, e, Pm.Of(e.MaxHp, t.V("hp_pm")), DamageKind.Magic, DamageSource.Trait, Id);
            }
        }
    }

    /// <summary>Dwarves: a cannon behind the lines, as strong as the Dwarves who built it.</summary>
    public sealed class DwarvesTrait : TraitBehavior
    {
        /// <summary>The unit that joins.</summary>
        public const string Cannon = "dwarf_cannon";

        public override string Id => "dwarves";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            int hp = t.Members.Sum(m => m.MaxHp), damage = t.Members.Sum(m => m.AttackDamage);
            var cannon = sim.Summon(sim.Data.Unit(Cannon), 1, t.Team, CombatSim.ToBoard(t.Team, 3, Board<CombatUnit>.RowsPerTeam - 1),
                "summon", t.Members[0], Pm.Of(hp, t.V("hp_pm")), Pm.Of(damage, t.V("damage_pm")));
            if (cannon != null) cannon.SteadyUntil = CombatRules.MaxTicks; // bolted to the ground
        }
    }

    /// <summary>Gnomes: small and quick. They dodge attacks, and each dodge makes them attack faster.</summary>
    public sealed class GnomesTrait : TraitBehavior
    {
        public override string Id => "gnomes";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.DodgePm && t.Covers(u) ? t.V("dodge_pm") : 0;

        public override void OnAttackMissed(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (t.Covers(target)) sim.AddStatus(target, "gnome_haste", StatusKind.AttackSpeed, t.V("attack_speed_pm"), t.V("haste_ticks"), target);
        }
    }
}
