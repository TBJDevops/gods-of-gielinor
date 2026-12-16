using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    // What each patron god does in every combat. The id is the god's; numbers are under "gods" in traits.json.

    /// <summary>Once per combat, lightning strikes the healthiest enemy for a share of its max HP.</summary>
    public sealed class SaradominPower : CombatEffect
    {
        public override string Id => "saradomin";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (sim.Tick != t.V("at_tick")) return;
            var target = sim.EnemiesOfTeam(t.Team).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();
            if (target == null) return;
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = target.Id });
            sim.DealDamage(null, target, Pm.Of(target.MaxHp, t.V("damage_pm")), DamageKind.True, DamageSource.Trait, Id);
        }
    }

    /// <summary>The whole team attacks faster for every enemy that has fallen.</summary>
    public sealed class ZamorakPower : CombatEffect
    {
        public override string Id => "zamorak";

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (kind != StatKind.AttackSpeedPm || u.Team != t.Team) return 0;
            int fallen = 0;
            foreach (var x in sim.Units) if (x.Team != t.Team && !x.Alive && !x.IsSummon) fallen++;
            return fallen * t.V("attack_speed_pm");
        }
    }

    /// <summary>The front row starts with a shield.</summary>
    public sealed class BandosPower : CombatEffect
    {
        public override string Id => "bandos";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            int front = CombatSim.ToBoard(t.Team, 0, 0).Row;
            foreach (var u in sim.EnemiesOfTeam(1 - t.Team))
                if (u.Pos.Row == front)
                    sim.AddShield(u, Id, Pm.Of(u.MaxHp, t.V("shield_pm")) + (u.Shields.Find(s => s.Id == Id)?.Amount ?? 0), CombatRules.MaxTicks); // on top of a first one (Wrath)
        }
    }

    /// <summary>The first ally to fall rises as a shade.</summary>
    public sealed class ZarosPower : CombatEffect
    {
        public override string Id => "zaros";

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (t.Used || victim.Team != t.Team) return;
            t.Used = ShadowTrait.Raise(sim, victim, t.V("shade_pm"));
        }
    }

    /// <summary>The first attacks against each ally miss.</summary>
    public sealed class ArmadylPower : CombatEffect
    {
        public override string Id => "armadyl";

        public override bool BlocksAttack(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target) =>
            target.Team == t.Team && !target.IsSummon && t.CounterOf(target) < t.V("attacks") && t.Increase(target) > 0;
    }
}
