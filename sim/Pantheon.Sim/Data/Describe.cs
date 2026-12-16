using System;
using System.Collections.Generic;
using System.Text;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Data
{
    /// <summary>
    /// Fills the numbers into player-facing texts from /data, so a text can never disagree with the rules.
    /// <c>{damage}</c> is a plain number, <c>{heal_pm%}</c> a per-mille value shown as a percentage,
    /// <c>{duration s}</c> ticks shown as seconds. An index picks one star or tier; a negative index shows them all ("160/240/360").
    /// </summary>
    public static class Describe
    {
        public static string Ability(UnitDef u, int star = 0) => Fill(u.Ability.Text, u.Ability.Values, star - 1);

        /// <summary>What a trait does at one tier (1-based).</summary>
        public static string TraitTier(TraitDef t, int tier) =>
            tier < 1 || t.TierTexts.Count == 0 ? "" : Fill(t.TierTexts[Math.Min(tier, t.TierTexts.Count) - 1], t.Values, tier - 1);

        /// <summary>A champion's kit at one tier (1-3), or at every tier.</summary>
        public static string Kit(ChampionDef c, int tier = 0) => Fill(c.KitText, c.KitValues, tier - 1);

        /// <summary>What a god does in every combat. Tier 2 is the stronger version from the favor God's whisper.</summary>
        public static string Power(GodDef g, int tier = 1) => Fill(g.Text, g.Values, tier - 1);

        public static string Favor(FavorDef f) => Fill(f.Text, f.Values, 0);

        /// <summary>What an item does besides its stats ("" for components).</summary>
        public static string Item(ItemDef i) => Fill(i.Text, i.Values, 0);

        /// <summary>An item's stats, e.g. "+12 attack damage, +12% attack speed".</summary>
        public static string Stats(ItemDef i) => string.Join(", ", i.Stats.ConvertAll(s => "+" + s.Kind switch
        {
            StatKind.MaxHp => s.Value + " health",
            StatKind.AttackDamage => s.Value + " attack damage",
            StatKind.Armor => s.Value + " armor",
            StatKind.MagicResist => s.Value + " magic resist",
            StatKind.StartMana => s.Value + " starting mana",
            StatKind.AttackSpeedPm => Show(s.Value, '%') + "% attack speed",
            StatKind.AbilityPowerPm => Show(s.Value, '%') + "% spell power",
            StatKind.CritChancePm => Show(s.Value, '%') + "% critical chance",
            _ => s.Value + " " + s.Kind,
        }));

        public static string Task(SlayerTaskDef t) => t.Text.Replace("{count}", t.Count.ToString());

        public static string Fill(string text, ValueTable values, int index)
        {
            var sb = new StringBuilder();
            int at = 0;
            while (at < text.Length)
            {
                int open = text.IndexOf('{', at);
                int close = open < 0 ? -1 : text.IndexOf('}', open);
                if (close < 0) { sb.Append(text, at, text.Length - at); break; }
                sb.Append(text, at, open - at);
                Split(text.Substring(open + 1, close - open - 1), out var key, out var unit);
                if (!values.Has(key)) throw new KeyNotFoundException($"Text uses unknown value '{key}'");
                if (index >= 0) sb.Append(Show(values.Get(key, index), unit));
                else
                {
                    string? last = null;
                    bool same = true;
                    var all = new List<string>();
                    for (int i = 0; i < values.Length(key); i++)
                    {
                        var v = Show(values.Get(key, i), unit);
                        if (last != null && v != last) same = false;
                        last = v;
                        all.Add(v);
                    }
                    sb.Append(same ? last : string.Join("/", all));
                }
                if (unit == '%') sb.Append('%');
                if (unit == 's') sb.Append(" s");
                at = close + 1;
            }
            return sb.ToString();
        }

        /// <summary>Problems with a text: unknown values or an unclosed brace.</summary>
        public static string? Check(string text, ValueTable values)
        {
            int at = 0;
            while ((at = text.IndexOf('{', at)) >= 0)
            {
                int close = text.IndexOf('}', at);
                if (close < 0) return "unclosed '{'";
                Split(text.Substring(at + 1, close - at - 1), out var key, out _);
                if (!values.Has(key)) return $"unknown value '{key}'";
                at = close;
            }
            return null;
        }

        private static void Split(string token, out string key, out char unit)
        {
            unit = '\0';
            key = token;
            if (token.EndsWith("%", StringComparison.Ordinal)) { unit = '%'; key = token.Substring(0, token.Length - 1); }
            else if (token.EndsWith(" s", StringComparison.Ordinal)) { unit = 's'; key = token.Substring(0, token.Length - 2); }
        }

        // Integers only: one decimal where it isn't a whole number.
        private static string Show(int v, char unit)
        {
            if (unit == '\0') return v.ToString();
            int tenths = unit == '%' ? v : v / 2; // per-mille → tenths of a percent; ticks (20/s) → tenths of a second
            return tenths % 10 == 0 ? (tenths / 10).ToString() : (tenths / 10) + "." + Math.Abs(tenths % 10);
        }
    }
}
