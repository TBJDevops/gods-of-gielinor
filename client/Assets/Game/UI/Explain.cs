using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// Turns /data into sentences for the interface. The sentences themselves are in /data (see Sim/Data/Describe.cs); this adds
    /// colour to the numbers, and lists the raw values for anything that has no text yet.
    /// </summary>
    public static class Explain
    {
        private const string Lit = "#ffff00", Dim = "#9f9585";

        /// <summary>Traits to show: those that do something. Kin without an effect stay hidden.</summary>
        public static bool Shown(TraitDef t) => t.HasValues || t.TierTexts.Count > 0 || t.Type != TraitType.Kin;

        public static string AbilityName(UnitDef u) =>
            u.Ability.Name.Length > 0 ? u.Ability.Name : Hud.Cap(u.Ability.Id.Replace('_', ' '));

        public static bool HasAbility(UnitDef u) => u.Ability.Id.Length > 0 && u.Ability.Id != "none";

        /// <summary>What the ability does, with each star's number and the current star's lit up.</summary>
        public static string Ability(UnitDef u, int star) =>
            u.Ability.Text.Length > 0 ? Fill(u.Ability.Text, u.Ability.Values, star - 1, true) : Raw(u.Ability.Values, star - 1, true);

        /// <summary>What a trait is about. A number that grows with the breakpoints is shown for each, the current one lit up.</summary>
        public static string About(TraitDef t, int tier = 0) => Fill(t.Text, t.Values, Math.Max(0, tier - 1), true);

        /// <summary>What one breakpoint gives (1-based).</summary>
        public static string Tier(TraitDef t, int tier, bool lit = true) =>
            t.TierTexts.Count > 0 ? Fill(t.TierTexts[Math.Min(tier, t.TierTexts.Count) - 1], t.Values, tier - 1, false, lit)
            : t.HasValues ? Raw(t.Values, tier - 1, false, lit) : "No description yet.";

        /// <summary>Fills in the numbers one by one, so they can be coloured.</summary>
        internal static string Fill(string text, ValueTable values, int index, bool perStar, bool lit = true)
        {
            var sb = new StringBuilder();
            int at = 0;
            while (at < text.Length)
            {
                int open = text.IndexOf('{', at), close = open < 0 ? -1 : text.IndexOf('}', open);
                if (close < 0) break;
                sb.Append(text, at, open - at);
                sb.Append(Number(text.Substring(open, close - open + 1), values, index, perStar, lit));
                at = close + 1;
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        private static string Number(string token, ValueTable values, int index, bool perStar, bool lit)
        {
            string shown;
            try { shown = Describe.Fill(token, values, perStar ? -1 : index); }
            catch (KeyNotFoundException) { return "?"; }
            if (!lit) return shown;
            string unit = shown.EndsWith("%") ? "%" : shown.EndsWith(" s") ? " s" : "";
            var each = shown.Substring(0, shown.Length - unit.Length).Split('/');
            if (each.Length == 1) return $"<color={Lit}>{shown}</color>";
            return string.Join($"<color={Dim}>/</color>", each.Select((n, i) => i == Math.Min(index, each.Length - 1) ? $"<color={Lit}>{n}</color>" : $"<color={Dim}>{n}</color>")) + $"<color={Lit}>{unit}</color>";
        }

        /// <summary>"Damage 160/240/360, duration 4 s": for data without a text.</summary>
        private static string Raw(ValueTable values, int index, bool perStar, bool lit = true)
        {
            var parts = new List<string>();
            foreach (var key in values.Keys)
            {
                if (!perStar && values.Get(key, index) == 0) continue;
                bool share = key.Contains("_pm"), time = key.EndsWith("_ticks") || key == "duration";
                var name = key.Replace("_ticks", "").Replace("_pm", "").Replace('_', ' ');
                parts.Add(name + " " + Number("{" + key + (share ? "%" : time ? " s" : "") + "}", values, index, perStar, lit));
            }
            return parts.Count == 0 ? "No description yet." : Hud.Cap(string.Join(", ", parts)) + ".";
        }

        /// <summary>What a god does for their followers in every fight, or null.</summary>
        public static string Power(GameData data, string god) =>
            data.God(god) is GodDef g && g.Text.Length > 0 ? Fill(g.Text, g.Values, 0, false) : null;

        /// <summary>What only this champion does, with each rank's number and the current one's lit up; or null.</summary>
        public static string Kit(ChampionDef c, int tier) => c.KitText.Length > 0 ? Fill(c.KitText, c.KitValues, tier - 1, true) : null;

        // ---------------- items and favors ----------------

        public static string Item(ItemDef i) => Fill(i.Text, i.Values, 0, false);
        public static string Favor(FavorDef f) => Fill(f.Text, f.Values, 0, false);

        public static string ItemKindName(ItemDef i) =>
            i.Kind == ItemKind.Component ? "Component" : i.Kind == ItemKind.Combined ? "Item" : i.Kind == ItemKind.Symbol ? "God symbol" : "Supplies";

        public static ItemDef FindItem(GameData data, string id) => id == null ? null : data.Items.Find(id);
        public static FavorDef FindFavor(GameData data, string id) => data.Favors.All.Find(f => f.Id == id);

        public static string Task(ChampionDef c, string id) =>
            c.SlayerTasks.FirstOrDefault(t => t.Id == id) is SlayerTaskDef task && task.Text.Length > 0 ? Describe.Task(task) : Hud.Cap(id.Replace('_', ' '));

        /// <summary>The name behind an id in the combat log: a trait, a god, a champion, or an ability of the unit.</summary>
        public static string NameOf(GameData data, string id, UnitDef caster = null)
        {
            if (string.IsNullOrEmpty(id)) return "";
            if (caster != null && caster.Ability.Id == id) return AbilityName(caster);
            if (data.HasTrait(id)) return data.Trait(id).Name;
            if (data.God(id) is GodDef g) return g.Name;
            if (FindItem(data, id) is ItemDef item) return item.Name;
            if (FindFavor(data, id) is FavorDef favor) return favor.Name;
            return data.Champions.FirstOrDefault(c => c.Id == id) is ChampionDef champion ? (champion.KitName.Length > 0 ? champion.KitName : champion.Name) : Hud.Cap(id.Replace('_', ' '));
        }

        // ---------------- units ----------------

        public static int Health(UnitDef u, int star) => Pm.Of(u.Stats.Hp, CombatRules.StarMultiplierPm[Math.Clamp(star, 1, 3) - 1]);
        public static int Damage(UnitDef u, int star) => Pm.Of(u.Stats.AttackDamage, CombatRules.StarMultiplierPm[Math.Clamp(star, 1, 3) - 1]);

        /// <summary>Share of damage that armour or magic resistance takes off, in percent.</summary>
        public static int Blocked(int resist) => 100 - 100 * 100 / (100 + Math.Max(0, resist));

        private static readonly Dictionary<string, string> Roles = new Dictionary<string, string>
        {
            ["priest"] = "Healer", ["mage"] = "Caster", ["commander"] = "Leader", ["ranger"] = "Marksman",
            ["rogue"] = "Assassin", ["knight"] = "Tank", ["brute"] = "Bruiser", ["beast"] = "Bruiser",
            ["berserker"] = "Fighter",
        };

        /// <summary>What the unit is for, in plain words, from its class and range.</summary>
        public static string Role(UnitDef u)
        {
            string role = null;
            foreach (var c in u.Classes) if (role == null) Roles.TryGetValue(c, out role);
            if (role == null) role = u.Stats.Range >= 3 ? "Marksman" : u.Stats.Armor >= 40 ? "Tank" : "Fighter";
            return role + (u.Stats.Range >= 3 ? ", fights from the back" : u.Stats.Range == 2 ? ", fights from the second row" : ", fights up close");
        }

        public static string Origin(GameData data, UnitDef u)
        {
            switch (u.Category)
            {
                case UnitCategory.God: return Hud.Cap(data.GodOfUnit(u));
                case UnitCategory.Hero: return "Champion";
                case UnitCategory.Follower:
                    var c = data.Champions.FirstOrDefault(x => x.Followers.Any(f => f.Contains(u.Id)));
                    return c == null ? "Follower" : "Follower of " + c.Name;
                case UnitCategory.Creep: return "Monster";
                default: return Units.Look.FactionOf(u) is string f && data.HasTrait(f) ? data.Trait(f).Name : "Neutral";
            }
        }

        public static string TraitKind(TraitDef t) =>
            t.God != null ? "Trait of " + Hud.Cap(t.God) : Units.Look.FactionColor(t.Id) != null ? "Faction" : t.Type == TraitType.Kin ? "Kin" : "Class";
    }
}
