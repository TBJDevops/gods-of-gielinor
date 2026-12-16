using System.Globalization;
using System.Text;

namespace Pantheon.Sim.Combat
{
    /// <summary>
    /// One entry in the combat event log. The client plays these back; it never simulates combat itself.
    /// Types: spawn, trait_active, move, leap, dash, push, teleport, attack, cast, damage, heal, shield, shield_end,
    /// status_add, status_remove, trait_proc, item_proc, mana, death, combat_end.
    /// A spawn with a "kind" joins during the fight: "shade" (a fallen unit risen again) or "summon"; "dst" is the unit it
    /// came from. A push or teleport moves "src" against its will. Damage with amount 0 is an attack that missed. A shield's amount is
    /// what was added to it. A trait_proc of kind "gold" earned "team" that "amount" of gold ("src" made the kill).
    /// A spawn lists the unit's "items". An item_proc is a one-off effect of "src"'s item ("ability"),
    /// on "dst" if there is one; mana is mana from items and favors.
    /// </summary>
    public sealed class CombatEvent
    {
        public int Tick;
        public string Type = "";
        public int? Src;
        public int? Dst;
        public string? Unit;
        public int? Team;
        public int? Star;
        public int? Col;
        public int? Row;
        public int? Amount;
        public int? Shielded;
        public string? Kind;
        public bool? Crit;
        public string? Ability;
        public string? Status;
        public string? Trait;
        public System.Collections.Generic.List<string>? Items;
        public int? Count;
        public int? Tier;
        public int? Winner;
        /// <summary>On attacks: ticks until the swing lands or the missile leaves, then ticks the missile flies.</summary>
        public int? Windup;
        public int? Travel;

        /// <summary>Single-line JSON with a fixed field order (golden replay files depend on it).</summary>
        public string ToJson()
        {
            var sb = new StringBuilder(96);
            sb.Append("{\"t\":").Append(Tick.ToString(CultureInfo.InvariantCulture));
            Str(sb, "type", Type);
            Int(sb, "src", Src);
            Int(sb, "dst", Dst);
            Str(sb, "unit", Unit);
            Int(sb, "team", Team);
            Int(sb, "star", Star);
            Int(sb, "col", Col);
            Int(sb, "row", Row);
            Int(sb, "amount", Amount);
            Int(sb, "shielded", Shielded);
            Str(sb, "kind", Kind);
            if (Crit.HasValue) sb.Append(",\"crit\":").Append(Crit.Value ? "true" : "false");
            Str(sb, "ability", Ability);
            Str(sb, "status", Status);
            Str(sb, "trait", Trait);
            Int(sb, "count", Count);
            Int(sb, "tier", Tier);
            Int(sb, "winner", Winner);
            Int(sb, "windup", Windup);
            Int(sb, "travel", Travel);
            if (Items != null) sb.Append(",\"items\":[\"").Append(string.Join("\",\"", Items)).Append("\"]");
            sb.Append('}');
            return sb.ToString();
        }

        private static void Int(StringBuilder sb, string key, int? v)
        {
            if (v.HasValue) sb.Append(",\"").Append(key).Append("\":").Append(v.Value.ToString(CultureInfo.InvariantCulture));
        }

        // IDs are snake_case ASCII, so no escaping is needed beyond quotes and backslashes.
        private static void Str(StringBuilder sb, string key, string? v)
        {
            if (v == null) return;
            sb.Append(",\"").Append(key).Append("\":\"").Append(v.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
        }
    }
}
