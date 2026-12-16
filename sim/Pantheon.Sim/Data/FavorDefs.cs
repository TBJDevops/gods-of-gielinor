using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Data
{
    public enum FavorTier { Steel, Rune, Dragon }

    /// <summary>One divine favor from data/favors.json: something good for the rest of the game.</summary>
    public sealed class FavorDef
    {
        public string Id = "";
        public string Name = "";
        public FavorTier Tier;
        /// <summary>The <see cref="Favor"/> that makes it work. Usually the id; the trait drills share one.</summary>
        public string Effect = "";
        /// <summary>The trait it is about, if any.</summary>
        public string? Trait;
        /// <summary>First stage it can be offered in.</summary>
        public int MinStage;
        public string Text = "";
        public ValueTable Values = new ValueTable();

        public int V(string key) => Values.Get(key, 0);
        public override string ToString() => Id;
    }

    public sealed class FavorsConfig
    {
        /// <summary>Rounds that offer a favor, with the weight of each tier (steel, rune, dragon).</summary>
        public Dictionary<string, int[]> Offers = new Dictionary<string, int[]>(StringComparer.Ordinal);
        public int Choices;
        /// <summary>Rerolls of an offer per player per game.</summary>
        public int Rerolls;
        public List<FavorDef> All = new List<FavorDef>();

        public FavorDef Get(string id) => All.Find(f => f.Id == id) ?? throw new KeyNotFoundException($"Unknown favor '{id}'");
    }

    /// <summary>Favors: loading and checking.</summary>
    public sealed partial class GameData
    {
        /// <summary>Empty until favors.json is loaded: then none are offered.</summary>
        public FavorsConfig Favors { get; set; } = new FavorsConfig();

        private static FavorsConfig ParseFavors(string json, string w)
        {
            var root = AsObject(Json.Parse(json), w);
            var c = new FavorsConfig { Choices = AsInt(Get(root, "choices", w), w), Rerolls = AsInt(Get(root, "rerolls", w), w) };
            foreach (var x in AsArray(Get(root, "offers", w), w))
            {
                var o = AsObject(x, w);
                c.Offers.Add(AsString(Get(o, "round", w), w), AsArray(Get(o, "weights", w), w).Select(n => AsInt(n, w)).ToArray());
            }
            foreach (var x in AsArray(Get(root, "favors", w), w))
            {
                var o = AsObject(x, w);
                string id = AsString(Get(o, "id", w), w), where = $"{w}:{id}";
                string Text(string key, string fallback) => o.TryGetValue(key, out var t) && t != null ? AsString(t, where) : fallback;
                c.All.Add(new FavorDef
                {
                    Id = id,
                    Name = AsString(Get(o, "name", where), where),
                    Tier = AsString(Get(o, "tier", where), where) switch
                    {
                        "steel" => FavorTier.Steel,
                        "rune" => FavorTier.Rune,
                        "dragon" => FavorTier.Dragon,
                        var t => throw new FormatException($"{where}: unknown tier '{t}'"),
                    },
                    Effect = Text("effect", id),
                    Trait = Text("trait", "") == "" ? null : Text("trait", ""),
                    MinStage = o.TryGetValue("min_stage", out var m) && m != null ? AsInt(m, where) : 0,
                    Text = AsString(Get(o, "text", where), where),
                    Values = o.TryGetValue("values", out var v) && v != null ? ReadValueTable(v, where) : new ValueTable(),
                });
            }
            return c;
        }

        private void ValidateFavors(List<string> errors)
        {
            foreach (var f in Favors.All)
            {
                string where = $"favor '{f.Id}'";
                if (Favors.All.Count(x => x.Id == f.Id) > 1) errors.Add($"{where}: duplicate id");
                if (!FavorRegistry.Exists(f.Effect)) errors.Add($"{where}: no behavior '{f.Effect}' is registered");
                if (f.Trait != null && !HasTrait(f.Trait)) errors.Add($"{where}: unknown trait '{f.Trait}'");
                if (Describe.Check(f.Text, f.Values) is string bad) errors.Add($"{where}: text has {bad}");
            }
            foreach (var weights in Favors.Offers.Values)
                if (weights.Length != 3 || weights.Any(x => x < 0) || weights.Sum() <= 0) errors.Add("favors: an offer needs a weight for each of the 3 tiers");
        }
    }
}
