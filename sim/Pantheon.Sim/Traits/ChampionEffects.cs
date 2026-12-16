using System.Linq;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Traits
{
    // The part of a champion's kit that works in combat. The id is the champion's; numbers are under "kit" in champions.json.
    // What a kit does between fights is in GameLoop/ChampionKits.cs.

    /// <summary>General Khazard challenges the toughest enemy: it must fight him, and he hits it harder. When it falls, the next one.</summary>
    public sealed class KhazardChallenge : CombatEffect
    {
        public override string Id => "general_khazard";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t) => Challenge(sim, t);

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (t.Mark == null || !t.Mark.Alive) Challenge(sim, t);
        }

        private void Challenge(CombatSim sim, ActiveEffect t)
        {
            var hero = t.Members[0];
            if (!hero.Alive) return;
            t.Mark = sim.Enemies(hero).OrderByDescending(e => e.MaxHp).ThenBy(e => e.Id).FirstOrDefault();
            if (t.Mark == null) return;
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = hero.Id, Dst = t.Mark.Id });
            sim.AddStatus(t.Mark, "taunt", StatusKind.Taunt, 0, t.V("taunt_ticks"), hero);
        }

        public override int DamageBonusAgainst(CombatSim sim, ActiveEffect t, CombatUnit src, CombatUnit dst) =>
            src == t.Members[0] && dst == t.Mark ? t.V("damage_pm") : 0;
    }

    /// <summary>While Commander Montai stands, his ballista fires at the healthiest enemy.</summary>
    public sealed class MontaiBallista : CombatEffect
    {
        public override string Id => "commander_montai";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            var hero = t.Members[0];
            if (!hero.Alive || !ActiveEffect.Every(sim, t.V("interval"))) return;
            var target = sim.Enemies(hero).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();
            if (target == null) return;
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Src = hero.Id, Dst = target.Id });
            sim.DealDamage(hero, target, t.V("damage"), DamageKind.Physical, DamageSource.Trait, "ballista");
        }
    }
}
