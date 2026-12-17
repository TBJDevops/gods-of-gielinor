using System.Collections.Generic;
using System.Text;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Combat
{
    /// <summary>A flat addition to one stat, after star scaling.</summary>
    public readonly struct StatBonus
    {
        public readonly StatKind Kind;
        public readonly int Value;
        public StatBonus(StatKind kind, int value) { Kind = kind; Value = value; }
    }

    /// <summary>A unit placed on one player's half of the board, in that player's own coordinates.</summary>
    public sealed class Placement
    {
        public string UnitId;
        public int Star;
        /// <summary>0..6, as the player sees their board.</summary>
        public int Col;
        /// <summary>0 = front row (next to the enemy) .. 3 = back row.</summary>
        public int Row;
        /// <summary>Permanent bonuses this unit brings: what a champion earned . Items bring their own.</summary>
        public readonly List<StatBonus> Bonuses = new List<StatBonus>();

        public readonly List<ItemDef> Items = new List<ItemDef>();

        public Placement(string unitId, int star, int col, int row)
        {
            UnitId = unitId;
            Star = star;
            Col = col;
            Row = row;
        }

        public Placement With(StatKind kind, int value)
        {
            if (value != 0) Bonuses.Add(new StatBonus(kind, value));
            return this;
        }

        /// <summary>Changes the unit's health, and its damage and ability power, to a share of what they are (1000 = unchanged).</summary>
        public void Strengthen(UnitDef def, int hpPm, int damagePm)
        {
            int star = CombatRules.StarMultiplierPm[Star - 1];
            With(StatKind.MaxHp, Pm.Of(Pm.Of(def.Stats.Hp, star), hpPm - 1000));
            With(StatKind.AttackDamage, Pm.Of(Pm.Of(def.Stats.AttackDamage, star), damagePm - 1000));
            With(StatKind.AbilityPowerPm, damagePm - 1000);
        }
    }

    /// <summary>An effect a team brings besides its traits: its god's power or its champion's kit.</summary>
    public sealed class EffectRef
    {
        /// <summary>Id in <see cref="Traits.EffectRegistry"/>.</summary>
        public string Id;
        public ValueTable Values;
        public int Tier;
        /// <summary>The unit that carries it, or null for the whole team.</summary>
        public Placement? Holder;

        public EffectRef(string id, ValueTable values, int tier = 1, Placement? holder = null)
        {
            Id = id;
            Values = values;
            Tier = tier;
            Holder = holder;
        }
    }

    /// <summary>Everything needed to run (or replay) one combat: both boards, what each team brings, and the seed.</summary>
    public sealed class CombatSetup
    {
        public List<Placement>[] Teams = { new List<Placement>(), new List<Placement>() };
        public List<EffectRef>[] Effects = { new List<EffectRef>(), new List<EffectRef>() };
        /// <summary>Traits that count more units than there are (looked up by trait, never iterated).</summary>
        public Dictionary<string, int>[] TraitBonus = { new Dictionary<string, int>(), new Dictionary<string, int>() };
        public ulong Seed;

        public CombatSetup(ulong seed) { Seed = seed; }

        public CombatSetup Add(int team, string unitId, int star, int col, int row)
        {
            Teams[team].Add(new Placement(unitId, star, col, row));
            return this;
        }

        public CombatSetup AddEffect(int team, EffectRef effect)
        {
            Effects[team].Add(effect);
            return this;
        }
    }

    public sealed class CombatResult
    {
        /// <summary>0 or 1, or -1 for a draw.</summary>
        public int Winner;
        public int Ticks;
        public List<CombatEvent> Events = new List<CombatEvent>();
        /// <summary>Who is left standing. Shades and summons don't count.</summary>
        public List<CombatUnit> Survivors = new List<CombatUnit>();
        /// <summary>Every unit in the combat, in ID order (dead ones and summons included).</summary>
        public List<CombatUnit> Units = new List<CombatUnit>();

        /// <summary>Kills scored by <paramref name="team"/>'s units. Shades and summons don't count as kills.</summary>
        public int KillsBy(int team)
        {
            int kills = 0;
            foreach (var e in Events)
                if (e.Type == "death" && e.Src.HasValue && Units[e.Src.Value - 1].Team == team && !Units[e.Dst!.Value - 1].IsSummon) kills++;
            return kills;
        }

        /// <summary>The event log as JSON Lines ("\n" line endings on every platform).</summary>
        public string ToJsonLines()
        {
            var sb = new StringBuilder();
            foreach (var e in Events) sb.Append(e.ToJson()).Append('\n');
            return sb.ToString();
        }
    }
}
