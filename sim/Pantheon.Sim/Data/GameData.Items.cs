using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Items;

namespace Pantheon.Sim.Data
{
    /// <summary>Items: loading and checking.</summary>
    public sealed partial class GameData
    {
        /// <summary>Empty until items.json is loaded.</summary>
        public ItemsConfig Items { get; set; } = new ItemsConfig();

        private static readonly string[] Roles = { "fighter", "caster", "tank" };

        /// <summary>What a unit is for, when giving out items: "caster" (mages and priests), "tank" (tough and slow, in front) or "fighter".</summary>
        public static string RoleOf(UnitDef u)
        {
            if (u.Classes.Contains("mage") || u.Classes.Contains("priest")) return "caster";
            return u.Stats.Range == 1 && (u.Classes.Contains("knight") || u.Classes.Contains("brute")) ? "tank" : "fighter";
        }

        private static StatKind ParseStat(string key, string where) => key switch
        {
            "hp" => StatKind.MaxHp,
            "ad" => StatKind.AttackDamage,
            "as_pm" => StatKind.AttackSpeedPm,
            "armor" => StatKind.Armor,
            "mr" => StatKind.MagicResist,
            "start_mana" => StatKind.StartMana,
            "ability_power_pm" => StatKind.AbilityPowerPm,
            "crit_pm" => StatKind.CritChancePm,
            _ => throw new FormatException($"{where}: unknown stat '{key}'"),
        };

        private static ItemsConfig ParseItems(string json, string w)
        {
            var root = AsObject(Json.Parse(json), w);
            var c = new ItemsConfig { UnitSlots = AsInt(Get(root, "unit_slots", w), w), InventorySlots = AsInt(Get(root, "inventory_slots", w), w) };
            foreach (var x in AsArray(Get(root, "items", w), w))
            {
                var o = AsObject(x, w);
                string id = AsString(Get(o, "id", w), w), where = $"{w}:{id}";
                var item = new ItemDef
                {
                    Id = id,
                    Name = AsString(Get(o, "name", where), where),
                    Kind = AsString(Get(o, "kind", where), where) switch
                    {
                        "component" => ItemKind.Component,
                        "combined" => ItemKind.Combined,
                        "symbol" => ItemKind.Symbol,
                        "sack" => ItemKind.Sack,
                        var k => throw new FormatException($"{where}: unknown item kind '{k}'"),
                    },
                    Text = o.TryGetValue("text", out var t) && t != null ? AsString(t, where) : "",
                    Domain = o.TryGetValue("domain", out var d) && d != null ? AsString(d, where) : null,
                    Values = o.TryGetValue("values", out var v) && v != null ? ReadValueTable(v, where) : new ValueTable(),
                };
                if (o.TryGetValue("recipe", out var r) && r != null)
                    foreach (var part in AsArray(r, where))
                    {
                        string component = AsString(part, where);
                        item.Recipe.Add(component);
                        item.Stats.AddRange(c.Get(component).Stats); // components come first in the file
                    }
                if (o.TryGetValue("good_on", out var roles) && roles != null)
                    foreach (var role in AsArray(roles, where)) item.GoodOn.Add(AsString(role, where));
                if (o.TryGetValue("stats", out var stats) && stats != null)
                    foreach (var kv in AsObject(stats, where).OrderBy(k => k.Key, StringComparer.Ordinal))
                        item.Stats.Add(new StatBonus(ParseStat(kv.Key, where), AsInt(kv.Value, where)));
                // Two of the same component: one entry with double the stat.
                item.Stats = item.Stats.GroupBy(s => s.Kind).Select(g => new StatBonus(g.Key, g.Sum(s => s.Value))).ToList();
                c.All.Add(item);
            }
            return c;
        }

        private void ValidateItems(List<string> errors)
        {
            foreach (var i in Items.All)
            {
                string where = $"item '{i.Id}'";
                if (Items.All.Count(x => x.Id == i.Id) > 1) errors.Add($"{where}: duplicate id");
                if (Describe.Check(i.Text, i.Values) is string bad) errors.Add($"{where}: text has {bad}");
                if (i.Kind != ItemKind.Component && i.Text == "") errors.Add($"{where}: no text");
                if (i.Kind == ItemKind.Component && i.Stats.Count != 1) errors.Add($"{where}: a component gives 1 stat");
                if (i.Kind == ItemKind.Symbol && (i.Domain == null || GodOfDomain(i.Domain) == null)) errors.Add($"{where}: needs a god's domain");
                if (i.Kind != ItemKind.Combined) continue;
                if (i.Recipe.Count != 2) errors.Add($"{where}: needs 2 components");
                if (i.GoodOn.Count == 0 || i.GoodOn.Any(r => Array.IndexOf(Roles, r) < 0)) errors.Add($"{where}: good_on needs fighter, caster or tank");
                if (ItemRegistry.Find(i.Id) == null) errors.Add($"{where}: no effect is registered");
            }
            var components = Items.Of(ItemKind.Component);
            for (int a = 0; a < components.Count; a++)
                for (int b = a; b < components.Count; b++)
                {
                    string x = components[a].Id, y = components[b].Id;
                    int made = Items.All.Count(i => i.Recipe.Count == 2 && (i.Recipe[0] == x && i.Recipe[1] == y || i.Recipe[0] == y && i.Recipe[1] == x));
                    if (made != 1) errors.Add($"items: {x} + {y} makes {made} items, expected 1");
                }
        }
    }
}
