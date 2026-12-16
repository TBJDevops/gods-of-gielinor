using System;
using System.Collections.Generic;
using System.Linq;

namespace Pantheon.Sim.Data
{
    /// <summary>What a monster round always leaves behind for everyone.</summary>
    public sealed class LootRound
    {
        public string Round = "";
        public int Components;
        /// <summary>Also one of <see cref="LootConfig.Extras"/>, the same kind for everyone.</summary>
        public bool Extra;
    }

    /// <summary>Something extra: "gold", "unit", "component", "sack" or "symbol".</summary>
    public sealed class LootExtra
    {
        public static readonly string[] Ids = { "gold", "unit", "component", "sack", "symbol" };
        public string Id = "";
        public int Weight;
        public int MinStage;
        public int Amount;
    }

    public sealed class ExchangeConfig
    {
        public int FirstStage;
        public int RoundInStage;
        public int Slots;
        /// <summary>How many players pick at the same time.</summary>
        public int GroupSize;
        /// <summary>From this stage on it offers finished items instead of components.</summary>
        public int CombinedFromStage;
    }

    /// <summary>Where items come from, from data/loot.json.</summary>
    public sealed class LootConfig
    {
        public List<LootRound> Rounds = new List<LootRound>();
        /// <summary>For monster rounds without an entry of their own.</summary>
        public LootRound? Late;
        public List<LootExtra> Extras = new List<LootExtra>();
        public ExchangeConfig? Exchange;

        public LootRound? ForRound(string round) => Rounds.Find(r => r.Round == round) ?? Late;
    }

    /// <summary>Loot: loading and checking.</summary>
    public sealed partial class GameData
    {
        /// <summary>Empty until loot.json is loaded: then nothing drops and the Grand Exchange stays closed.</summary>
        public LootConfig Loot { get; set; } = new LootConfig();

        private static LootConfig ParseLoot(string json, string w)
        {
            var o = AsObject(Json.Parse(json), w);
            LootRound Round(object? x, string name)
            {
                var r = AsObject(x, w);
                return new LootRound
                {
                    Round = name, Components = AsInt(Get(r, "components", w), w),
                    Extra = r.TryGetValue("extra", out var e) && e is bool b && b,
                };
            }
            var ex = AsObject(Get(o, "exchange", w), w);
            int X(string key) => AsInt(Get(ex, key, w), w);
            return new LootConfig
            {
                Rounds = AsArray(Get(o, "rounds", w), w).Select(x => Round(x, AsString(Get(AsObject(x, w), "round", w), w))).ToList(),
                Late = Round(Get(o, "late", w), ""),
                Extras = AsArray(Get(o, "extras", w), w).Select(x =>
                {
                    var e = AsObject(x, w);
                    return new LootExtra
                    {
                        Id = AsString(Get(e, "id", w), w), Weight = AsInt(Get(e, "weight", w), w), MinStage = AsInt(Get(e, "min_stage", w), w),
                        Amount = e.TryGetValue("amount", out var a) && a != null ? AsInt(a, w) : 1,
                    };
                }).ToList(),
                Exchange = new ExchangeConfig
                {
                    FirstStage = X("first_stage"), RoundInStage = X("round_in_stage"), Slots = X("slots"), GroupSize = X("group_size"),
                    CombinedFromStage = X("combined_from_stage"),
                },
            };
        }

        private void ValidateLoot(List<string> errors)
        {
            foreach (var e in Loot.Extras)
                if (Array.IndexOf(LootExtra.Ids, e.Id) < 0 || e.Weight <= 0) errors.Add($"loot: bad extra '{e.Id}'");
            var ex = Loot.Exchange;
            if (ex == null) return;
            if (ex.GroupSize < 1) errors.Add("loot: exchange group_size must be at least 1");
            if (Economy != null && ex.Slots <= Economy.Players) errors.Add("loot: the exchange needs more slots than there are players");
            if (Economy != null && ex.RoundInStage > Economy.RoundsPerStage) errors.Add("loot: the exchange's round_in_stage is past the end of a stage");
        }
    }
}
