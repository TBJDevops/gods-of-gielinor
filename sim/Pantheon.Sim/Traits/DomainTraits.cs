using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    /// <summary>Saradomin. Ability damage from Holy Light units chains to nearby enemies; tier 2 shreds MR; tier 3 opens with bolts.</summary>
    public sealed class HolyLightTrait : TraitBehavior
    {
        public override string Id => "holy_light";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            int damage = t.V("opening_bolt_damage");
            int targets = t.V("opening_bolt_targets");
            if (damage <= 0 || targets <= 0) return;
            var victims = sim.EnemiesOfTeam(t.Team).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).Take(targets).ToList();
            foreach (var v in victims)
            {
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = v.Id });
                sim.DealDamage(null, v, damage, DamageKind.Magic, DamageSource.Trait, Id);
            }
        }

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            var src = info.Source;
            if (src == null || src.Team != t.Team || info.From != DamageSource.Ability) return;
            if (!src.HasTrait(Id) || src.ChainedThisCast) return;
            src.ChainedThisCast = true;

            int chainDamage = Pm.Of(info.RawAmount, t.V("chain_damage_pm"));
            int shred = t.V("mr_shred_pm");
            var targets = sim.EnemiesOfTeam(t.Team)
                .Where(e => e != info.Target)
                .OrderBy(e => Hex.Distance(info.Target.Pos, e.Pos)).ThenBy(e => e.Id)
                .Take(t.V("chains"))
                .ToList();
            foreach (var e in targets)
            {
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = src.Id, Dst = e.Id });
                sim.DealDamage(src, e, chainDamage, DamageKind.Magic, DamageSource.Chain, Id);
                if (shred > 0) sim.AddStatus(e, "holy_light_shred", StatusKind.MrShred, shred, t.V("mr_shred_ticks"), src);
            }
        }
    }

    /// <summary>Zamorak. Takedowns give stacks of attack speed and lifesteal; tier 2 adds damage at max stacks; tier 3 shares takedowns.</summary>
    public sealed class ChaosTrait : TraitBehavior
    {
        public override string Id => "chaos";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (u.Team != t.Team || !u.HasTrait(Id) || u.ChaosStacks == 0) return 0;
            switch (kind)
            {
                case StatKind.AttackSpeedPm: return u.ChaosStacks * t.V("attack_speed_pm_per_stack");
                case StatKind.LifestealPm: return u.ChaosStacks * t.V("lifesteal_pm_per_stack");
                case StatKind.DamageAmpPm: return u.ChaosStacks >= t.V("max_stacks") ? t.V("max_stack_damage_pm") : 0;
                default: return 0;
            }
        }

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (killer == null || killer.Team != t.Team || victim.Team == t.Team) return;
            if (t.V("team_takedowns") > 0)
            {
                foreach (var m in t.Members) if (m.Alive) AddStack(sim, t, m);
            }
            else if (killer.HasTrait(Id) && killer.Alive)
            {
                AddStack(sim, t, killer);
            }
        }

        private void AddStack(CombatSim sim, ActiveEffect t, CombatUnit u)
        {
            if (u.ChaosStacks >= t.V("max_stacks")) return;
            u.ChaosStacks++;
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = u.Id, Count = u.ChaosStacks });
        }
    }

    /// <summary>Bandos. Warfare units carry a shield that grows back; tier 2 stuns whoever breaks it; tier 3 shields everyone.</summary>
    public sealed class WarfareTrait : TraitBehavior
    {
        public override string Id => "warfare";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            foreach (var u in sim.EnemiesOfTeam(1 - t.Team))
            {
                bool member = u.HasTrait(Id);
                sim.AddShield(u, Id, t.V(member ? "shield" : "ally_shield"), CombatRules.MaxTicks, member ? OnBreak(t, u) : null);
            }
        }

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            foreach (var m in t.Members)
            {
                if (!m.Alive) continue;
                int left = m.Shields.Find(s => s.Id == Id)?.Amount ?? 0;
                sim.AddShield(m, Id, System.Math.Min(t.V("shield"), left + t.V("regrow")), CombatRules.MaxTicks, OnBreak(t, m));
            }
        }

        /// <summary>The first time a unit's shield breaks, enemies next to it are thrown back and stunned.</summary>
        private static System.Action<CombatSim>? OnBreak(ActiveEffect t, CombatUnit u)
        {
            int stun = t.V("stun_ticks");
            if (stun <= 0 || t.CounterOf(u) > 0) return null;
            return sim =>
            {
                if (!u.Alive) return;
                t.Increase(u);
                sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = "warfare", Src = u.Id });
                foreach (var e in sim.UnitsNear(u.Pos, 1, 1 - u.Team))
                {
                    sim.Push(e, u.Pos, 1);
                    sim.AddStatus(e, "stun", StatusKind.Stun, 0, stun, u);
                }
            };
        }
    }

    /// <summary>Zaros. Shadow units rise once as shades; tier 3 raises every other ally too.</summary>
    public sealed class ShadowTrait : TraitBehavior
    {
        public override string Id => "shadow";

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (victim.Team == t.Team) Raise(sim, victim, t.V(victim.HasTrait(Id) ? "shade_pm" : "ally_pm"));
        }

        /// <summary>A fallen unit rises once where it fell, with a share of its HP and damage.</summary>
        public static bool Raise(CombatSim sim, CombatUnit victim, int statsPm)
        {
            if (victim.IsSummon || victim.HasRisen || statsPm <= 0) return false;
            var shade = sim.Summon(victim.Def, victim.Star, victim.Team, victim.Pos, "shade", victim,
                Pm.Of(victim.MaxHp, statsPm), Pm.Of(victim.AttackDamage, statsPm));
            if (shade == null) return false;
            victim.HasRisen = true;
            shade.Armor = victim.Armor;
            shade.MagicResist = victim.MagicResist;
            return true;
        }
    }

    /// <summary>Armadyl. Every few attacks a cutting wind hits the target and the enemies next to it.</summary>
    public sealed class TempestTrait : TraitBehavior
    {
        public override string Id => "tempest";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (!t.Covers(attacker) || t.Increase(attacker) % t.V("attacks") != 0) return;
            int damage = Pm.Of(attacker.AttackDamage, t.V("wind_pm"));
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = attacker.Id, Dst = target.Id });
            foreach (var e in sim.UnitsNear(target.Pos, 1, target.Team))
                sim.DealDamage(attacker, e, e == target ? damage : damage / 2, DamageKind.Magic, DamageSource.Trait, Id);
        }
    }
}
