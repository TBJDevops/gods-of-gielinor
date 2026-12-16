using System.Collections.Generic;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Combat
{
    /// <summary>
    /// Something that changes a whole combat: a trait, a god power, a champion's kit, an item or a favor.
    /// One shared instance per id, without state of its own: what it needs to remember goes in the <see cref="ActiveEffect"/>.
    /// Hooks are called for every active effect of both teams, so each effect must check which team it belongs to.
    /// </summary>
    public abstract class CombatEffect
    {
        public abstract string Id { get; }

        /// <summary>Stat changes before the units are shown (use <see cref="CombatUnit.AddBonus"/>; nothing here may emit events).</summary>
        public virtual void OnCombatStart(CombatSim sim, ActiveEffect t) { }

        /// <summary>Opening actions such as leaps, shields or bolts (runs after every effect's OnCombatStart).</summary>
        public virtual void OnCombatOpening(CombatSim sim, ActiveEffect t) { }

        /// <summary>Every tick, before units act.</summary>
        public virtual void OnTick(CombatSim sim, ActiveEffect t) { }

        /// <summary>Extra bonus to a stat of <paramref name="u"/>, asked for whenever the stat is used.</summary>
        public virtual int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) => 0;

        /// <summary>Extra per-mille damage <paramref name="src"/> deals to this particular target.</summary>
        public virtual int DamageBonusAgainst(CombatSim sim, ActiveEffect t, CombatUnit src, CombatUnit dst) => 0;

        /// <summary>Before any damage with a source is worked out: change how this hit works. Called once per hit.</summary>
        public virtual void ModifyHit(CombatSim sim, ActiveEffect t, Hit hit) { }

        /// <summary>True if this basic attack misses.</summary>
        public virtual bool BlocksAttack(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target) => false;

        /// <summary>After a basic attack hit (not when it missed).</summary>
        public virtual void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target) { }

        /// <summary>After a basic attack missed (dodged, or out of reach).</summary>
        public virtual void OnAttackMissed(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target) { }

        public virtual void OnCast(CombatSim sim, ActiveEffect t, CombatUnit caster) { }

        public virtual void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info) { }

        public virtual void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer) { }
    }

    /// <summary>A <see cref="CombatEffect"/> working for one team in one combat, with its numbers.</summary>
    public sealed class ActiveEffect
    {
        public CombatEffect Behavior { get; }
        public int Team { get; }
        /// <summary>1-based: breakpoints reached for traits, champion tier for kits.</summary>
        public int Tier { get; }
        /// <summary>The units it is about, in ID order: a trait's members, or the one unit that carries it. Empty = the whole team.</summary>
        public IReadOnlyList<CombatUnit> Members { get; }

        /// <summary>A unit this effect is keeping an eye on (e.g. who was challenged).</summary>
        public CombatUnit? Mark;
        /// <summary>Simple on/off memory for the effect as a whole.</summary>
        public bool Used;
        /// <summary>A number for the effect as a whole (attacks so far, stacks).</summary>
        public int Count;

        private readonly ValueTable _values;
        private readonly Dictionary<int, int> _counters = new Dictionary<int, int>();

        public ActiveEffect(CombatEffect behavior, ValueTable values, int team, int tier, IReadOnlyList<CombatUnit> members)
        {
            Behavior = behavior;
            _values = values;
            Team = team;
            Tier = tier;
            Members = members;
        }

        /// <summary>A number from /data for the current tier.</summary>
        public int V(string key) => _values.Get(key, Tier - 1);
        /// <summary>Entry <paramref name="i"/> of a list.</summary>
        public int V(string key, int i) => _values.Get(key, i);
        public int Entries(string key) => _values.Has(key) ? _values.Length(key) : 0;

        /// <summary>A counter per unit, starting at 0 (looked up by unit, never iterated).</summary>
        public int CounterOf(CombatUnit u) => _counters.TryGetValue(u.Id, out int n) ? n : 0;

        public int Increase(CombatUnit u) => _counters[u.Id] = CounterOf(u) + 1;

        /// <summary>True for a unit of this team that has the effect's own trait.</summary>
        public bool Covers(CombatUnit u) => u.Team == Team && u.HasTrait(Behavior.Id);

        /// <summary>True once every <paramref name="ticks"/> ticks.</summary>
        public static bool Every(CombatSim sim, int ticks) => ticks > 0 && sim.Tick % ticks == 0;
    }
}
