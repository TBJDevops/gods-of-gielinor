using System;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Items
{
    /// <summary>Every few attacks, one that hits far harder.</summary>
    public sealed class ArmadylGodsword : ItemEffect
    {
        public override string Id => "armadyl_godsword";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (IsAttackBy(Holder(t), hit) && ++t.Count % t.V("attacks") == 0) hit.BonusPm += t.V("damage_pm") - 1000;
        }
    }

    /// <summary>Attacks faster and faster while it stays on one target.</summary>
    public sealed class AbyssalWhip : ItemEffect
    {
        public override string Id => "abyssal_whip";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker != Holder(t)) return;
            if (t.Mark != target) { t.Mark = target; t.Count = 0; }
            t.Count = Math.Min(t.V("max"), t.Count + 1);
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.AttackSpeedPm && u == Holder(t) && t.Mark == u.Target ? t.Count * t.V("attack_speed_pm") : 0;
    }

    /// <summary>Attacks wear down armor.</summary>
    public sealed class BandosGodsword : ItemEffect
    {
        public override string Id => "bandos_godsword";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker != Holder(t)) return;
            int lost = target.Statuses.Find(s => s.Id == Id)?.Value ?? 0;
            sim.AddStatus(target, Id, StatusKind.Armor, Math.Max(-t.V("max") * t.V("armor"), lost - t.V("armor")), t.V("duration"), attacker);
        }
    }

    /// <summary>Every few attacks, extra magic damage that nothing resists.</summary>
    public sealed class Voidwaker : ItemEffect
    {
        public override string Id => "voidwaker";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker != Holder(t) || ++t.Count % t.V("attacks") != 0) return;
            int damage = Pm.Of(sim.EffectiveAttackDamage(attacker), t.V("damage_pm"));
            sim.DealDamage(attacker, target, damage, DamageKind.Magic, DamageSource.Item, Id);
        }

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Source == Holder(t) && hit.Ability == Id) hit.IgnoreResistPm = 1000;
        }
    }

    /// <summary>Hits harder the closer its wielder is to death.</summary>
    public sealed class DharoksGreataxe : ItemEffect
    {
        public override string Id => "dharoks_greataxe";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (IsAttackBy(Holder(t), hit)) hit.BonusPm += Pm.Of(1000 - hit.Source.HpPm, t.V("damage_pm"));
        }
    }

    /// <summary>Every few attacks, health and mana.</summary>
    public sealed class SaradominGodsword : ItemEffect
    {
        public override string Id => "saradomin_godsword";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker != Holder(t) || ++t.Count % t.V("attacks") != 0) return;
            HealHolder(sim, t, Pm.Of(attacker.MaxHp, t.V("heal_pm")));
            sim.AddMana(attacker, t.V("mana"), Id);
        }
    }

    /// <summary>Critical hits find the gaps in the armor.</summary>
    public sealed class OsmumtensFang : ItemEffect
    {
        public override string Id => "osmumtens_fang";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.CritDamagePm && u == Holder(t) ? t.V("damage_pm") * CombatRules.BaseCritDamagePm / 1000 : 0;

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (hit.Source == Holder(t) && hit.Kind == DamageKind.Physical) hit.CritIgnoreResistPm += t.V("ignore_pm");
        }
    }

    /// <summary>Attacks may envenom.</summary>
    public sealed class ToxicBlowpipe : ItemEffect
    {
        public override string Id => "toxic_blowpipe";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker == Holder(t) && sim.Rng.ChancePm(t.V("chance_pm")))
                sim.AddStatus(target, "venom", StatusKind.Venom, t.V("damage"), t.V("duration"), attacker);
        }
    }

    /// <summary>The longer the fight, the faster and tougher its holder.</summary>
    public sealed class CrystalBow : ItemEffect
    {
        public override string Id => "crystal_bow";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (u != Holder(t) || (kind != StatKind.AttackSpeedPm && kind != StatKind.Armor)) return 0;
            int stacks = Math.Min(t.V("max"), sim.Tick / t.V("period"));
            return stacks * t.V(kind == StatKind.Armor ? "armor" : "attack_speed_pm");
        }
    }

    /// <summary>Made for magical targets.</summary>
    public sealed class TwistedBow : ItemEffect
    {
        public override string Id => "twisted_bow";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (IsAttackBy(Holder(t), hit)) hit.BonusPm += Math.Min(t.V("max_pm"), sim.EffectiveMagicResist(hit.Target) * t.V("per_mr_pm"));
        }
    }

    /// <summary>Critical hits send a second bolt to somebody else.</summary>
    public sealed class ZaryteCrossbow : ItemEffect
    {
        public override string Id => "zaryte_crossbow";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            var holder = Holder(t);
            if (!info.Crit || !IsAttackBy(holder, info)) return;
            var other = CombatSim.ClosestTo(info.Target.Pos, sim.Enemies(holder).Where(e => e != info.Target));
            if (other == null) return;
            Show(sim, t, other);
            sim.DealDamage(holder, other, Pm.Of(info.RawAmount, t.V("damage_pm")), info.Kind, DamageSource.Item, Id, forceCrit: true);
        }
    }

    /// <summary>Attacks slow the target's attacks.</summary>
    public sealed class ToragsHammers : ItemEffect
    {
        public override string Id => "torags_hammers";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker == Holder(t)) sim.AddStatus(target, Id, StatusKind.AttackSpeed, -t.V("slow_pm"), t.V("duration"), attacker);
        }
    }

    /// <summary>Some attacks go straight through armor and shields.</summary>
    public sealed class VeracsFlail : ItemEffect
    {
        public override string Id => "veracs_flail";

        public override void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit)
        {
            if (!IsAttackBy(Holder(t), hit) || !sim.Rng.ChancePm(t.V("chance_pm"))) return;
            hit.IgnoreResistPm = 1000;
            hit.IgnoreShields = true;
        }
    }

    /// <summary>Some attacks heal for all their damage.</summary>
    public sealed class GuthansWarspear : ItemEffect
    {
        public override string Id => "guthans_warspear";

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (IsAttackBy(Holder(t), info) && sim.Rng.ChancePm(t.V("chance_pm"))) HealHolder(sim, t, info.FinalAmount);
        }
    }

    /// <summary>A wide swing: up to two enemies beside the target are hit as well, the second one less.</summary>
    public sealed class ScytheOfVitur : ItemEffect
    {
        public override string Id => "scythe_of_vitur";

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (attacker != Holder(t)) return;
            int damage = sim.EffectiveAttackDamage(attacker);
            var beside = sim.UnitsNear(target.Pos, 1, 1 - attacker.Team).Where(e => e != target)
                .OrderBy(e => Hex.Distance(attacker.Pos, e.Pos)).ThenBy(e => e.Id).Take(2).ToList();
            for (int i = 0; i < beside.Count; i++)
                sim.DealDamage(attacker, beside[i], Pm.Of(damage, t.V(i == 0 ? "first_pm" : "second_pm")), DamageKind.Physical, DamageSource.Item, Id);
        }
    }
}
