using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Campaign
{
    /// <summary>
    /// Reads data/campaigns/*.json. Wherever a unit, champion or god is named, "a|b" means: a if this build has it, else b.
    /// So a chapter can ask for content that is still being made and works without it.
    /// </summary>
    public static class CampaignLoader
    {
        public static CampaignDef Parse(string json, GameData data, string w)
        {
            var o = GameData.AsObject(Json.Parse(json), w);
            var c = new CampaignDef
            {
                Id = Str(o, "id", w), Name = Str(o, "name", w), Era = Str(o, "era", w), God = Str(o, "god", w),
                Order = Int(o, "order", w), Intro = Str(o, "intro", w), Outro = Str(o, "outro", w),
                Lives = Int(o, "lives", w, 3), LegendLives = Int(o, "legend_lives", w, 1), RetryGold = Int(o, "retry_gold", w, 0),
            };
            foreach (var x in List(o, "speakers", w))
            {
                var s = GameData.AsObject(x, w);
                string id = Str(s, "id", w);
                c.Speakers.Add(new SpeakerDef { Id = id, Name = Str(s, "name", w), Npc = Int(s, "npc", w, 0), Portrait = Str(s, "portrait", w, Int(s, "npc", w, 0) > 0 ? "speaker_" + id : "") });
            }
            foreach (var x in List(o, "rewards", w))
            {
                var r = GameData.AsObject(x, w);
                c.Rewards.Add(new RewardDef { When = Str(r, "when", w), Chapter = Int(r, "chapter", w, 0), Slot = Str(r, "slot", w), Id = Str(r, "id", w) });
            }
            foreach (var x in List(o, "chapters", w)) c.Chapters.Add(Chapter(GameData.AsObject(x, w), data, w));
            return c;
        }

        private static ChapterDef Chapter(Dictionary<string, object?> o, GameData data, string source)
        {
            string id = Str(o, "id", source), w = source + ":" + id;
            string champion = Str(o, "champion", w, "");
            var ch = new ChapterDef
            {
                Id = id, Name = Str(o, "name", w), Goal = Str(o, "goal", w), Intro = Str(o, "intro", w), Outro = Str(o, "outro", w),
                Arena = Str(o, "arena", w),
                Patron = First(Str(o, "patron", w), data.PlayableGods().Contains, w),
                Champion = champion == "" ? null : First(champion, HasChampion, w),
                ChampionOffer = Strings(o, "champion_offer", w).Select(x => First(x, HasChampion, w)).Distinct().ToList(),
                ChampionRound = Int(o, "champion_round", w, 1), ChampionTier = Int(o, "champion_tier", w, 1),
                Level = Int(o, "level", w), Gold = Int(o, "gold", w), Income = Int(o, "income", w), Stage = Int(o, "stage", w),
                PowerPm = Int(o, "power_pm", w, 1000), LegendPm = Int(o, "legend_pm", w, 1300),
                Units = Units(o, "units", data, w), Items = Gifts(o, "items", data, w), Won = Lines(o, "won", w), Lost = Lines(o, "lost", w),
            };
            if (o.TryGetValue("favor", out var fv) && fv != null)
            {
                var f = GameData.AsObject(fv, w);
                ch.FavorRound = Int(f, "round", w);
                ch.FavorTier = Str(f, "tier", w) switch
                {
                    "steel" => FavorTier.Steel,
                    "rune" => FavorTier.Rune,
                    "dragon" => FavorTier.Dragon,
                    var t => throw new FormatException($"{w}: unknown favor tier '{t}'"),
                };
            }
            bool HasChampion(string x) => data.Champions.Exists(d => d.Id == x);

            var cho = GameData.AsObject(GameData.Get(o, "challenge", w), w);
            ch.Challenge = new ChallengeDef { Id = Str(cho, "id", w), Text = Str(cho, "text", w), Values = Table(cho, w), Subject = Str(cho, "subject", w, "") };
            foreach (var x in List(o, "twists", w)) ch.Twists.Add(ReadTwist(GameData.AsObject(x, w), data, w));
            foreach (var x in List(o, "rounds", w))
            {
                var r = GameData.AsObject(x, w);
                ch.Rounds.Add(new RoundDef
                {
                    Name = Str(r, "name", w), Boss = r.TryGetValue("boss", out var b) && b is bool bb && bb, PowerPm = Int(r, "power_pm", w, 1000),
                    Units = Units(r, "units", data, w), Before = Lines(r, "before", w), After = Lines(r, "after", w), Gold = Int(r, "gold", w, 0), Items = Gifts(r, "items", data, w),
                    Hints = List(r, "hints", w).Select(h => GameData.AsObject(h, w)).Select(h => new HintDef { Text = Str(h, "text", w), Until = Str(h, "until", w) }).ToList(),
                });
            }
            return ch;
        }

        private static TwistDef ReadTwist(Dictionary<string, object?> o, GameData data, string w)
        {
            var t = new TwistDef
            {
                Id = Str(o, "id", w), Name = Str(o, "name", w, ""), Text = Str(o, "text", w, ""), Values = Table(o, w),
                Rounds = List(o, "rounds", w).Select(x => GameData.AsInt(x, w)).ToList(),
                Units = Units(o, "units", data, w),
                Gods = Strings(o, "gods", w).Select(x => First(x, data.PlayableGods().Contains, w)).ToList(),
                Items = Strings(o, "items", w).Select(x => Item(x, data, w)).ToList(),
                Cells = List(o, "cells", w).Select(x => GameData.AsArray(x, w)).Select(x => (GameData.AsInt(x[0], w), GameData.AsInt(x[1], w))).ToList(),
            };
            string holder = Str(o, "holder", w, "");
            if (holder != "") t.Holder = First(holder, data.HasUnit, w);
            foreach (var x in List(o, "options", w))
            {
                var p = GameData.AsObject(x, w);
                string effect = Str(p, "effect", w, "");
                t.Options.Add(new TwistOption
                {
                    Id = Str(p, "id", w), Name = Str(p, "name", w), Text = Str(p, "text", w), Guests = Units(p, "guests", data, w),
                    Effect = effect == "" ? null : effect, Values = Table(p, w), Army = Units(p, "army", data, w), Gold = Int(p, "gold", w, 0),
                    Items = Gifts(p, "items", data, w),
                });
            }
            return t;
        }

        // ---------------- Small readers ----------------

        /// <summary>The first of "a|b|c" that exists.</summary>
        internal static string First(string ids, Func<string, bool> exists, string where)
        {
            foreach (var id in ids.Split('|')) if (exists(id)) return id;
            throw new FormatException($"{where}: none of '{ids}' exists");
        }

        private static List<PveUnit> Units(Dictionary<string, object?> o, string key, GameData data, string w) =>
            List(o, key, w).Select(x =>
            {
                var a = GameData.AsArray(x, w);
                if (a.Count != 4 && a.Count != 5) throw new FormatException($"{w}: a unit must be [id, star, col, row] or [id, star, col, row, [items]]");
                return new PveUnit
                {
                    UnitId = First(GameData.AsString(a[0], w), data.HasUnit, w),
                    Star = GameData.AsInt(a[1], w), Col = GameData.AsInt(a[2], w), Row = GameData.AsInt(a[3], w),
                    Items = a.Count == 5 ? GameData.AsArray(a[4], w).Select(i => Item(GameData.AsString(i, w), data, w)).ToList() : new List<ItemDef>(),
                };
            }).ToList();

        private static ItemDef Item(string id, GameData data, string w) => data.Items.Find(id) ?? throw new FormatException($"{w}: unknown item '{id}'");

        /// <summary>Item ids; "component" is a random one.</summary>
        private static List<ItemGift> Gifts(Dictionary<string, object?> o, string key, GameData data, string w) =>
            Strings(o, key, w).Select(x => new ItemGift { Item = x == "component" ? null : Item(x, data, w) }).ToList();

        private static List<LineDef> Lines(Dictionary<string, object?> o, string key, string w) =>
            List(o, key, w).Select(x =>
            {
                var a = GameData.AsArray(x, w);
                return new LineDef { Speaker = GameData.AsString(a[0], w), Text = GameData.AsString(a[1], w) };
            }).ToList();

        private static ValueTable Table(Dictionary<string, object?> o, string w) =>
            o.TryGetValue("values", out var v) && v != null ? GameData.ReadValueTable(v, w) : new ValueTable();

        private static List<object?> List(Dictionary<string, object?> o, string key, string w) =>
            o.TryGetValue(key, out var v) && v != null ? GameData.AsArray(v, w + "." + key) : new List<object?>();

        private static List<string> Strings(Dictionary<string, object?> o, string key, string w) =>
            List(o, key, w).Select(x => GameData.AsString(x, w)).ToList();

        private static string Str(Dictionary<string, object?> o, string key, string w, string? fallback = null) =>
            o.TryGetValue(key, out var v) && v != null ? GameData.AsString(v, w + "." + key)
            : fallback ?? throw new FormatException($"{w}: missing '{key}'");

        private static int Int(Dictionary<string, object?> o, string key, string w, int? fallback = null) =>
            o.TryGetValue(key, out var v) && v != null ? GameData.AsInt(v, w + "." + key)
            : fallback ?? throw new FormatException($"{w}: missing '{key}'");

        // ---------------- Validation ----------------

        /// <summary>Problems in one campaign (empty = fine).</summary>
        public static List<string> Validate(CampaignDef c, GameData data)
        {
            var errors = new List<string>();
            if (c.Chapters.Count == 0) errors.Add($"campaign '{c.Id}': no chapters");
            if (c.Chapters.Select(x => x.Id).Distinct().Count() != c.Chapters.Count) errors.Add($"campaign '{c.Id}': duplicate chapter id");
            foreach (var r in c.Rewards)
            {
                string where = $"campaign '{c.Id}' reward '{r.Id}'";
                if (r.Slot == "board") { if (data.Boards.Find(r.Id)?.Source != "campaign") errors.Add($"{where}: no campaign board with that id"); }
                else if (data.Cosmetics.Slot(r.Slot).Find(x => x.Id == r.Id)?.Source != "campaign") errors.Add($"{where}: no campaign {r.Slot} with that id");
                if (Array.IndexOf(new[] { "chapter", "finish", "all_stars", "legend" }, r.When) < 0) errors.Add($"{where}: unknown 'when' {r.When}");
                if (r.When == "chapter" && (r.Chapter < 1 || r.Chapter > c.Chapters.Count)) errors.Add($"{where}: no chapter {r.Chapter}");
            }
            foreach (var ch in c.Chapters)
            {
                string w = $"campaign '{c.Id}' chapter '{ch.Id}'";
                if (data.Boards.Find(ch.Arena) == null) errors.Add($"{w}: unknown arena '{ch.Arena}'");
                if (ch.Rounds.Count < 5 || ch.Rounds.Count > 9) errors.Add($"{w}: needs 5 to 9 rounds");
                if (ch.Rounds.Count > 0 && !ch.Rounds[ch.Rounds.Count - 1].Boss) errors.Add($"{w}: the last round must be a boss");
                if (!Challenges.Exists(ch.Challenge.Id)) errors.Add($"{w}: unknown challenge '{ch.Challenge.Id}'");
                if (data.Economy != null && (ch.Level < 1 || ch.Level > data.Economy.MaxLevel)) errors.Add($"{w}: level out of range");
                Army(ch.Units, w + " start");
                if (ch.FavorRound < 0 || ch.FavorRound > ch.Rounds.Count) errors.Add($"{w}: no round {ch.FavorRound} for the favor");
                foreach (var l in ch.Won.Concat(ch.Lost)) Line(l, w);
                for (int i = 0; i < ch.Rounds.Count; i++)
                {
                    var r = ch.Rounds[i];
                    string rw = $"{w} round {i + 1}";
                    if (r.Units.Count == 0) errors.Add($"{rw}: no foes");
                    Army(r.Units, rw);
                    foreach (var l in r.Before.Concat(r.After)) Line(l, rw);
                    foreach (var h in r.Hints) if (Array.IndexOf(HintSteps.All, h.Until) < 0) errors.Add($"{rw}: unknown hint step '{h.Until}'");
                }
                foreach (var t in ch.Twists)
                {
                    string tw = $"{w} twist '{t.Id}'";
                    if (!TwistRegistry.Exists(t.Id)) { errors.Add($"{tw}: not registered"); continue; }
                    if (t.Rounds.Any(r => r < 1 || r > ch.Rounds.Count)) errors.Add($"{tw}: no such round");
                    foreach (var key in TwistRegistry.Get(t.Id).Needs) if (!t.Values.Has(key)) errors.Add($"{tw}: needs value '{key}'");
                    foreach (var u in t.Units) if (u.Star < 1 || u.Star > 3) errors.Add($"{tw}: star must be 1-3");
                    if (t.Units.Concat(t.Options.SelectMany(x => x.Guests)).Any(u => u.Items.Count > 0)) errors.Add($"{tw}: units it brings can't carry items");
                    if (t.Id == "treasures" && t.Items.Count < 2) errors.Add($"{tw}: needs at least two items");
                    if (t.Text != "" && Describe.Check(t.Text, t.Values) is string bad) errors.Add($"{tw}: text has {bad}");
                    foreach (var op in t.Options)
                    {
                        Army(op.Army, tw + " option " + op.Id);
                        if (op.Effect != null && !EffectRegistry.Exists(op.Effect)) errors.Add($"{tw}: option '{op.Id}' has unknown effect '{op.Effect}'");
                        if (Describe.Check(op.Text, op.Values) is string badOption) errors.Add($"{tw}: option '{op.Id}' text has {badOption}");
                    }
                }

                void Army(List<PveUnit> units, string where)
                {
                    if (units.Select(u => (u.Col, u.Row)).Distinct().Count() != units.Count) errors.Add($"{where}: two units on one hex");
                    foreach (var u in units)
                    {
                        if (u.Items.Count > data.Items.UnitSlots || u.Items.Any(i => i.Kind == ItemKind.Sack)) errors.Add($"{where}: '{u.UnitId}' can't hold its items");
                        if (u.Star < 1 || u.Star > 3 || u.Col < 0 || u.Col >= Board<object>.Cols || u.Row < 0 || u.Row >= Board<object>.RowsPerTeam)
                            errors.Add($"{where}: '{u.UnitId}' is off the board or has a wrong star");
                    }
                }
                void Line(LineDef l, string where)
                {
                    if (c.Speaker(l.Speaker) == null) errors.Add($"{where}: unknown speaker '{l.Speaker}'");
                    if (l.Text.Length > 220) errors.Add($"{where}: a line by {l.Speaker} is too long ({l.Text.Length})");
                }
            }
            return errors;
        }
    }
}
