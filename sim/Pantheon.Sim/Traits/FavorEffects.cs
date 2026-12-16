using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Traits
{
    // The part of divine favors that works during a fight (the rest is in GameLoop/Favors.cs). Numbers are in favors.json.

    /// <summary>The first ally to fall gives the others new strength.</summary>
    public sealed class SecondWind : CombatEffect
    {
        public override string Id => "second_wind";

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (t.Used || victim.Team != t.Team || victim.IsSummon) return;
            t.Used = true;
            sim.Emit(new CombatEvent { Type = "trait_proc", Team = t.Team, Trait = Id, Dst = victim.Id });
            foreach (var u in sim.EnemiesOfTeam(1 - t.Team)) sim.Heal(null, u, Pm.Of(u.MaxHp, t.V("heal_pm")), Id);
        }
    }

    /// <summary>Every cast heals the ally who needs it most.</summary>
    public sealed class PrayerGroup : CombatEffect
    {
        public override string Id => "prayer_group";

        public override void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster)
        {
            if (caster.Team != t.Team) return;
            var weakest = sim.Allies(caster).OrderBy(u => u.HpPm).ThenBy(u => u.Id).FirstOrDefault();
            if (weakest != null) sim.Heal(caster, weakest, Pm.Of(weakest.MaxHp, t.V("heal_pm")), Id);
        }
    }
}
