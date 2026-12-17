using System;
using Pantheon.Sim.Combat;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Data
{
    /// <summary>All loaded content. Built from the JSON files in /data.</summary>
    public sealed partial class GameData
    {
        private static readonly string[] AttackStyles = { "stab", "slash", "crush", "claws", "bite", "lash", "bow", "magic", "breath" };

        private readonly Dictionary<string, UnitDef> _units = new Dictionary<string, UnitDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, TraitDef> _traits = new Dictionary<string, TraitDef>(StringComparer.Ordinal);

        /// <summary>Units in load order (files sorted by name, then file order).</summary>
        public List<UnitDef> Units { get; } = new List<UnitDef>();
        public List<TraitDef> Traits { get; } = new List<TraitDef>();
        public List<ChampionDef> Champions { get; } = new List<ChampionDef>();
        public List<GodDef> Gods { get; } = new List<GodDef>();
        /// <summary>Null until economy.json is loaded (combat-only tests don't need it).</summary>
        public EconomyConfig? Economy { get; set; }
        public PveConfig? Pve { get; set; }
        public BoardsConfig Boards { get; set; } = new BoardsConfig();
        public CosmeticsConfig Cosmetics { get; set; } = new CosmeticsConfig();
        /// <summary>Single-player storylines (data/campaigns), in menu order.</summary>
        public List<Campaign.CampaignDef> Campaigns { get; } = new List<Campaign.CampaignDef>();

        public ChampionDef Champion(string id) =>
            Champions.Find(d => d.Id == id) ?? throw new KeyNotFoundException($"Unknown champion '{id}'");

        /// <summary>A god's name and power, or null (combat-only tests may have none).</summary>
        public GodDef? God(string id) => Gods.Find(g => g.Id == id);

        /// <summary>The god a domain belongs to, or null.</summary>
        public string? GodOfDomain(string domainId) => HasTrait(domainId) ? Trait(domainId).God : null;

        /// <summary>For God-category units: the god whose units these are (from the first domain).</summary>
        public string? GodOfUnit(UnitDef u) =>
            u.Category == UnitCategory.God && u.Domains.Count > 0 ? GodOfDomain(u.Domains[0]) : null;

        /// <summary>Gods that have at least one shop unit (the gods a player can pick as patron).</summary>
        public List<string> PlayableGods() =>
            Units.Where(u => u.Category == UnitCategory.God).Select(GodOfUnit).Where(g => g != null)
                 .Select(g => g!).Distinct(StringComparer.Ordinal).OrderBy(g => g, StringComparer.Ordinal).ToList();

        /// <summary>Every faction that has units, by id. Each game draws some of them (<see cref="Game.ActiveFactions"/>).</summary>
        public List<string> Factions() =>
            Units.Where(u => u.Faction != null).Select(u => u.Faction!).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal).ToList();

        public UnitDef Unit(string id) =>
            _units.TryGetValue(id, out var u) ? u : throw new KeyNotFoundException($"Unknown unit '{id}'");

        public TraitDef Trait(string id) =>
            _traits.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"Unknown trait '{id}'");

        public bool HasUnit(string id) => _units.ContainsKey(id);
        public bool HasTrait(string id) => _traits.ContainsKey(id);

        // ---------- Loading ----------

        /// <summary>Loads data/traits.json and every data/units/*.json.</summary>
        public static GameData LoadFromDirectory(string dataDir)
        {
            var data = new GameData();
            data.AddTraitsJson(File.ReadAllText(Path.Combine(dataDir, "traits.json")), "traits.json");
            var unitFiles = Directory.GetFiles(Path.Combine(dataDir, "units"), "*.json")
                .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal);
            foreach (var file in unitFiles)
                data.AddUnitsJson(File.ReadAllText(file), "units/" + Path.GetFileName(file));
            string Optional(string name) => Path.Combine(dataDir, name);
            if (File.Exists(Optional("champions.json"))) data.AddChampionsJson(File.ReadAllText(Optional("champions.json")), "champions.json");
            if (File.Exists(Optional("economy.json"))) data.Economy = ParseEconomy(File.ReadAllText(Optional("economy.json")), "economy.json");
            if (File.Exists(Optional("pve.json"))) data.Pve = ParsePve(File.ReadAllText(Optional("pve.json")), "pve.json");
            if (File.Exists(Optional("boards.json"))) data.Boards = ParseBoards(File.ReadAllText(Optional("boards.json")), "boards.json");
            if (File.Exists(Optional("cosmetics.json"))) data.Cosmetics = ParseCosmetics(File.ReadAllText(Optional("cosmetics.json")), "cosmetics.json");
            if (File.Exists(Optional("items.json"))) data.Items = ParseItems(File.ReadAllText(Optional("items.json")), "items.json");
            if (File.Exists(Optional("loot.json"))) data.Loot = ParseLoot(File.ReadAllText(Optional("loot.json")), "loot.json");
            if (File.Exists(Optional("favors.json"))) data.Favors = ParseFavors(File.ReadAllText(Optional("favors.json")), "favors.json");
            if (Directory.Exists(Optional("campaigns")))
                data.Campaigns.AddRange(Directory.GetFiles(Optional("campaigns"), "*.json").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
                    .Select(f => Campaign.CampaignLoader.Parse(File.ReadAllText(f), data, "campaigns/" + Path.GetFileName(f))).OrderBy(c => c.Order));
            return data;
        }

        /// <summary>Walks up from <paramref name="startDir"/> until it finds a folder containing data/traits.json.</summary>
        public static string FindDataDirectory(string startDir)
        {
            var dir = new DirectoryInfo(startDir);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "data");
                if (File.Exists(Path.Combine(candidate, "traits.json"))) return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException($"No data/traits.json found above '{startDir}'");
        }

        public void AddTraitsJson(string json, string source)
        {
            var root = AsObject(Json.Parse(json), source);
            foreach (var item in AsArray(Get(root, "traits", source), source))
            {
                var o = AsObject(item, source);
                var t = new TraitDef
                {
                    Id = AsString(Get(o, "id", source), source),
                    Name = o.TryGetValue("name", out var n) && n is string ns ? ns : "",
                    Type = ParseTraitType(AsString(Get(o, "type", source), source), source),
                    God = o.TryGetValue("god", out var g) && g is string gs ? gs : null,
                };
                foreach (var bp in AsArray(Get(o, "breakpoints", source), source)) t.Breakpoints.Add(AsInt(bp, source));
                if (o.TryGetValue("text", out var text) && text != null) t.Text = AsString(text, source);
                if (o.TryGetValue("tiers", out var tiers) && tiers != null)
                    foreach (var line in AsArray(tiers, source)) t.TierTexts.Add(AsString(line, source));
                if (o.TryGetValue("values", out var vals) && vals != null)
                {
                    t.Values = ReadValueTable(vals, $"{source}:{t.Id}");
                    t.HasValues = true;
                }
                if (_traits.ContainsKey(t.Id)) throw new FormatException($"{source}: duplicate trait '{t.Id}'");
                _traits[t.Id] = t;
                Traits.Add(t);
            }
            if (root.TryGetValue("gods", out var gods) && gods != null)
                foreach (var item in AsArray(gods, source))
                {
                    var o = AsObject(item, source);
                    Gods.Add(new GodDef
                    {
                        Id = AsString(Get(o, "id", source), source),
                        Name = AsString(Get(o, "name", source), source),
                        Text = AsString(Get(o, "text", source), source),
                        Values = ReadValueTable(Get(o, "values", source), source),
                    });
                }
        }

        public void AddUnitsJson(string json, string source)
        {
            var root = AsObject(Json.Parse(json), source);
            foreach (var item in AsArray(Get(root, "units", source), source))
            {
                var o = AsObject(item, source);
                var u = new UnitDef
                {
                    Id = AsString(Get(o, "id", source), source),
                    Name = AsString(Get(o, "name", source), source),
                    Cost = AsInt(Get(o, "cost", source), source),
                    Category = o.TryGetValue("category", out var cat) && cat != null
                        ? ParseCategory(AsString(cat, source), source)
                        : UnitCategory.God,
                    Source = source,
                };
                string where = $"{source}:{u.Id}";
                foreach (var d in AsArray(Get(o, "domains", where), where)) u.Domains.Add(AsString(d, where));
                foreach (var c in AsArray(Get(o, "classes", where), where)) u.Classes.Add(AsString(c, where));
                if (o.TryGetValue("kin", out var kin) && kin != null) u.Kin = AsString(kin, where);
                if (o.TryGetValue("faction", out var faction) && faction != null) u.Faction = AsString(faction, where);

                u.AttackStyle = AsString(Get(o, "attack_style", where), where);
                var s = AsObject(Get(o, "stats", where), where);
                u.Stats = new UnitStats
                {
                    Hp = AsInt(Get(s, "hp", where), where),
                    AttackDamage = AsInt(Get(s, "ad", where), where),
                    AttackSpeedPm = AsInt(Get(s, "as", where), where),
                    Windup = AsInt(Get(s, "windup", where), where),
                    Armor = AsInt(Get(s, "armor", where), where),
                    MagicResist = AsInt(Get(s, "mr", where), where),
                    Range = AsInt(Get(s, "range", where), where),
                    ManaStart = AsInt(Get(s, "mana_start", where), where),
                    ManaMax = AsInt(Get(s, "mana_max", where), where),
                };

                var a = AsObject(Get(o, "ability", where), where);
                u.Ability = new AbilityDef
                {
                    Id = AsString(Get(a, "id", where), where),
                    Name = a.TryGetValue("name", out var an) && an != null ? AsString(an, where) : "",
                    Text = a.TryGetValue("text", out var at) && at != null ? AsString(at, where) : "",
                    Values = a.TryGetValue("values", out var av) && av != null
                        ? ReadValueTable(av, where + ":ability")
                        : new ValueTable(),
                };

                if (_units.ContainsKey(u.Id)) throw new FormatException($"{source}: duplicate unit '{u.Id}'");
                _units[u.Id] = u;
                u.Index = Units.Count;
                Units.Add(u);
            }
        }

        public void AddChampionsJson(string json, string source)
        {
            var root = AsObject(Json.Parse(json), source);
            foreach (var item in AsArray(Get(root, "champions", source), source))
            {
                var o = AsObject(item, source);
                var d = new ChampionDef
                {
                    Id = AsString(Get(o, "id", source), source),
                    Name = AsString(Get(o, "name", source), source),
                    HeroUnit = AsString(Get(o, "hero_unit", source), source),
                };
                string where = $"{source}:{d.Id}";
                foreach (var l in AsArray(Get(o, "links", where), where)) d.Links.Add(AsString(l, where));
                var f = AsObject(Get(o, "followers", where), where);
                foreach (var tier in new[] { "novice", "veteran", "master" })
                    d.Followers.Add(AsArray(Get(f, tier, where), where).Select(x => AsString(x, where)).ToList());
                var kit = AsObject(Get(o, "kit", where), where);
                d.KitName = AsString(Get(kit, "name", where), where);
                d.KitText = AsString(Get(kit, "text", where), where);
                d.KitValues = ReadValueTable(Get(kit, "values", where), where + ":kit");
                if (o.TryGetValue("slayer_tasks", out var tasks) && tasks != null)
                    foreach (var l in AsArray(tasks, where))
                    {
                        var lo = AsObject(l, where);
                        d.SlayerTasks.Add(new SlayerTaskDef
                        {
                            Id = AsString(Get(lo, "id", where), where),
                            Text = AsString(Get(lo, "text", where), where),
                            Count = lo.TryGetValue("count", out var c) && c != null ? AsInt(c, where) : 0,
                        });
                    }
                Champions.Add(d);
            }
        }

        private static EconomyConfig ParseEconomy(string json, string w)
        {
            var o = AsObject(Json.Parse(json), w);
            int I(string k) => AsInt(Get(o, k, w), w);
            int[] A(string k) => AsArray(Get(o, k, w), w).Select(x => AsInt(x, w)).ToArray();
            SourceWeights SW(string k)
            {
                var so = AsObject(Get(o, k, w), w);
                return new SourceWeights
                {
                    Patron = AsInt(Get(so, "patron", w), w),
                    Linked = AsInt(Get(so, "linked", w), w),
                    Followers = AsInt(Get(so, "followers", w), w),
                    Neutral = AsInt(Get(so, "neutral", w), w),
                    Factions = AsInt(Get(so, "factions", w), w),
                };
            }
            return new EconomyConfig
            {
                Players = I("players"),
                StartHp = I("start_hp"),
                FirstRoundsIncome = A("first_rounds_income"),
                BaseIncome = I("base_income"),
                InterestPerGold = I("interest_per_gold"),
                InterestMax = I("interest_max"),
                StreakBonus = A("streak_bonus"),
                PvpWinGold = I("pvp_win_gold"),
                RerollCost = I("reroll_cost"),
                XpCost = I("xp_cost"),
                XpPerBuy = I("xp_per_buy"),
                PassiveXp = I("passive_xp"),
                XpToNext = A("xp_to_next"),
                MaxLevel = I("max_level"),
                BenchSize = I("bench_size"),
                ShopSize = I("shop_size"),
                ShopOddsPct = AsArray(Get(o, "shop_odds_pct", w), w)
                    .Select(row => AsArray(row, w).Select(x => AsInt(x, w)).ToArray()).ToArray(),
                PoolCopies = A("pool_copies"),
                FollowerCopies = I("follower_copies"),
                StageDamage = A("stage_damage"),
                Stage1Rounds = I("stage1_rounds"),
                RoundsPerStage = I("rounds_per_stage"),
                MaxStage = I("max_stage"),
                FactionsPerGame = I("factions_per_game"),
                FactionLoyalty = I("faction_loyalty"),
                SourceWeightsEarly = SW("source_weights_early"),
                SourceWeightsLate = SW("source_weights"),
                ChampionOfferStage = I("champion_offer_stage"),
                ChampionOfferCount = I("champion_offer_count"),
                RenownPerCombat = I("renown_per_combat"),
                RenownPerWin = I("renown_per_win"),
                RenownPerThreeStar = I("renown_per_three_star"),
                RenownForVeteran = I("renown_for_veteran"),
                RenownForMaster = I("renown_for_master"),
            };
        }

        private static PveConfig ParsePve(string json, string w)
        {
            var o = AsObject(Json.Parse(json), w);
            PveGroup Group(object? arr) => new PveGroup { Units = AsArray(arr, w).Select(x =>
            {
                var a = AsArray(x, w);
                if (a.Count != 4) throw new FormatException($"{w}: PvE unit must be [id, star, col, row]");
                return new PveUnit { UnitId = AsString(a[0], w), Star = AsInt(a[1], w), Col = AsInt(a[2], w), Row = AsInt(a[3], w) };
            }).ToList() };
            var pve = new PveConfig { GoldPerKill = AsInt(Get(o, "gold_per_kill", w), w), Late = AsArray(Get(o, "late", w), w).Select(Group).ToList() };
            foreach (var r in AsArray(Get(o, "rounds", w), w))
            {
                var ro = AsObject(r, w);
                string name = AsString(Get(ro, "round", w), w);
                if (!pve.Rounds.TryGetValue(name, out var variants)) pve.Rounds[name] = variants = new List<PveGroup>();
                var group = Group(Get(ro, "units", w));
                if (ro.TryGetValue("boss", out var boss)) group.Boss = AsString(boss, w);
                if (ro.TryGetValue("hp_pm", out var hp)) group.HpPm = AsInt(hp, w);
                if (ro.TryGetValue("damage_pm", out var damage)) group.DamagePm = AsInt(damage, w);
                variants.Add(group);
            }
            return pve;
        }

        private static BoardsConfig ParseBoards(string json, string w)
        {
            var o = AsObject(Json.Parse(json), w);
            var c = new BoardsConfig
            {
                WinPoints = AsInt(Get(o, "win_points", w), w),
                PlacementPoints = AsArray(Get(o, "placement_points", w), w).Select(x => AsInt(x, w)).ToArray(),
            };
            foreach (var item in AsArray(Get(o, "boards", w), w))
            {
                var b = AsObject(item, w);
                c.Boards.Add(new BoardDef { Id = AsString(Get(b, "id", w), w), Name = AsString(Get(b, "name", w), w), Price = Price(b, w), Source = Source(b, w) });
            }
            return c;
        }

        private static string Source(Dictionary<string, object?> o, string w) =>
            o.TryGetValue("source", out var s) && s != null ? AsString(s, w) : "";
        /// <summary>Things with another source than points can't be bought: no amount of points is enough.</summary>
        private static int Price(Dictionary<string, object?> o, string w) =>
            Source(o, w) != "" ? int.MaxValue : AsInt(Get(o, "price", w), w);

        private static CosmeticsConfig ParseCosmetics(string json, string w)
        {
            var o = AsObject(Json.Parse(json), w);
            List<CosmeticDef> List(string key) => AsArray(Get(o, key, w), w).Select(x =>
            {
                var c = AsObject(x, w);
                return new CosmeticDef
                {
                    Id = AsString(Get(c, "id", w), w), Name = AsString(Get(c, "name", w), w), Price = Price(c, w), Source = Source(c, w),
                    Value = c.TryGetValue("value", out var v) && v != null ? AsString(v, w) : "",
                };
            }).ToList();
            return new CosmeticsConfig { Icons = List("icons"), Frames = List("frames"), Backdrops = List("backdrops"), Titles = List("titles") };
        }

        // ---------- Validation ----------

        /// <summary>Checks cross-references and value shapes. Returns human-readable problems (empty = valid).
        /// <paramref name="abilityExists"/> and <paramref name="traitBehaviorExists"/> come from the sim registries.</summary>
        public List<string> Validate(Func<string, bool> abilityExists, Func<string, bool> traitBehaviorExists)
        {
            var errors = new List<string>();
            foreach (var t in Traits)
            {
                if (t.Breakpoints.Count == 0) errors.Add($"trait '{t.Id}': no breakpoints");
                for (int i = 1; i < t.Breakpoints.Count; i++)
                    if (t.Breakpoints[i] <= t.Breakpoints[i - 1]) errors.Add($"trait '{t.Id}': breakpoints must increase");
                if (t.Text == "") errors.Add($"trait '{t.Id}': no text");
                if (Describe.Check(t.Text, t.Values) is string badText) errors.Add($"trait '{t.Id}': text has {badText}");
                if (t.TierTexts.Count != t.Breakpoints.Count)
                    errors.Add($"trait '{t.Id}': needs one 'tiers' text per breakpoint");
                foreach (var line in t.TierTexts)
                    if (Describe.Check(line, t.Values) is string bad) errors.Add($"trait '{t.Id}': text has {bad}");
                if (!traitBehaviorExists(t.Id)) errors.Add($"trait '{t.Id}': no behavior is registered");
                if (t.HasValues)
                    foreach (var key in t.Values.Keys)
                    {
                        int len = t.Values.Length(key);
                        if (len != 1 && len != t.Breakpoints.Count)
                            errors.Add($"trait '{t.Id}': value '{key}' has {len} entries, expected 1 or {t.Breakpoints.Count}");
                    }
            }
            foreach (var u in Units)
            {
                string where = $"unit '{u.Id}' ({u.Source})";
                if (u.Cost < 1 || u.Cost > 5) errors.Add($"{where}: cost must be 1-5");
                switch (u.Category)
                {
                    case UnitCategory.God:
                        if (u.Domains.Count != 1) errors.Add($"{where}: god units need exactly 1 domain");
                        else if (GodOfUnit(u) == null) errors.Add($"{where}: domain '{u.Domains[0]}' has no god");
                        break;
                    case UnitCategory.Neutral:
                        if (u.Domains.Count != 0) errors.Add($"{where}: neutral units have no domain");
                        break;
                    case UnitCategory.Follower:
                    case UnitCategory.Hero:
                        if (u.Domains.Count != 2) errors.Add($"{where}: followers and heroes need 2 domains");
                        break;
                    case UnitCategory.Creep:
                        if (u.Domains.Count != 0 || u.Classes.Count != 0 || u.Kin != null) errors.Add($"{where}: creeps have no traits");
                        break;
                }
                if (u.Faction != null && (u.Category != UnitCategory.Neutral || u.Kin != null)) errors.Add($"{where}: only neutral units without a kin have a faction");
                if (u.Category != UnitCategory.Creep && (u.Classes.Count < 1 || u.Classes.Count > 2))
                    errors.Add($"{where}: needs 1 or 2 classes");
                foreach (var tid in u.AllTraits())
                {
                    if (!HasTrait(tid)) { errors.Add($"{where}: unknown trait '{tid}'"); continue; }
                    var t = Trait(tid);
                    bool inDomains = u.Domains.Contains(tid), inClasses = u.Classes.Contains(tid), isKin = u.Kin == tid, isFaction = u.Faction == tid;
                    if (inDomains && t.Type != TraitType.Domain) errors.Add($"{where}: '{tid}' is not a domain");
                    if (inClasses && t.Type != TraitType.Class) errors.Add($"{where}: '{tid}' is not a class");
                    if (isKin && t.Type != TraitType.Kin) errors.Add($"{where}: '{tid}' is not a kin");
                    if (isFaction && t.Type != TraitType.Faction) errors.Add($"{where}: '{tid}' is not a faction");
                }
                var s = u.Stats;
                if (s.Hp <= 0 || s.AttackDamage < 0 || s.AttackSpeedPm <= 0 || s.Range < 1 || s.ManaMax <= 0)
                    errors.Add($"{where}: stats out of range");
                if (Array.IndexOf(AttackStyles, u.AttackStyle) < 0) errors.Add($"{where}: unknown attack_style '{u.AttackStyle}'");
                if (s.Windup < 1 || s.Windup * s.AttackSpeedPm > CombatRules.AttackThreshold / 2) errors.Add($"{where}: windup must be 1 tick to half an attack");
                if (s.ManaStart < 0 || s.ManaStart > s.ManaMax) errors.Add($"{where}: mana_start must be 0..mana_max");
                if (!abilityExists(u.Ability.Id)) errors.Add($"{where}: ability '{u.Ability.Id}' is not registered");
                if (u.Ability.Id != "none" && (u.Ability.Name == "" || u.Ability.Text == "")) errors.Add($"{where}: ability needs a name and a text");
                if (Describe.Check(u.Ability.Text, u.Ability.Values) is string problem) errors.Add($"{where}: ability text has {problem}");
                foreach (var key in u.Ability.Values.Keys)
                {
                    int len = u.Ability.Values.Length(key);
                    if (len != 1 && len != 3) errors.Add($"{where}: ability value '{key}' needs 1 or 3 entries (per star)");
                }
            }
            foreach (var g in Gods)
            {
                if (!EffectRegistry.Exists(g.Id)) errors.Add($"god '{g.Id}': no power is registered");
                if (Describe.Check(g.Text, g.Values) is string bad) errors.Add($"god '{g.Id}': text has {bad}");
            }
            foreach (var god in PlayableGods())
            {
                if (God(god) == null) errors.Add($"god '{god}': has units but no entry under 'gods'");
                if (Champions.Count > 0 && Champions.Count(c => c.Links.Contains(god)) < 2) errors.Add($"god '{god}': needs at least 2 champions");
            }
            foreach (var d in Champions)
            {
                string where = $"champion '{d.Id}'";
                if (d.Links.Count != 2 || d.Links[0] == d.Links[1]) errors.Add($"{where}: needs 2 different linked gods");
                if (!HasUnit(d.HeroUnit) || Unit(d.HeroUnit).Category != UnitCategory.Hero)
                    errors.Add($"{where}: hero_unit '{d.HeroUnit}' must be a hero-category unit");
                var linkedDomains = new HashSet<string>(Traits.Where(t => t.God != null && d.Links.Contains(t.God)).Select(t => t.Id));
                for (int tier = 0; tier < d.Followers.Count; tier++)
                    foreach (var f in d.Followers[tier])
                    {
                        if (!HasUnit(f)) { errors.Add($"{where}: unknown follower '{f}'"); continue; }
                        var fu = Unit(f);
                        if (fu.Category != UnitCategory.Follower) errors.Add($"{where}: '{f}' is not a follower-category unit");
                        if (!fu.Domains.All(linkedDomains.Contains)) errors.Add($"{where}: follower '{f}' must have the linked gods' domains");
                    }
                if (!ChampionKits.Exists(d.Id)) errors.Add($"{where}: no kit is registered");
                if (d.KitName == "" || d.KitText == "") errors.Add($"{where}: kit needs a name and a text");
                if (Describe.Check(d.KitText, d.KitValues) is string badKit) errors.Add($"{where}: kit text has {badKit}");
                foreach (var l in d.SlayerTasks)
                    if (!VannakaKit.KnowsTask(l.Id)) errors.Add($"{where}: unknown task '{l.Id}'");
            }
            if (Economy != null)
            {
                var e = Economy;
                if (e.ShopOddsPct.Length != e.MaxLevel) errors.Add($"economy: shop_odds_pct needs {e.MaxLevel} rows");
                for (int i = 0; i < e.ShopOddsPct.Length; i++)
                    if (e.ShopOddsPct[i].Length != 5 || e.ShopOddsPct[i].Sum() != 100)
                        errors.Add($"economy: shop odds for level {i + 1} must be 5 numbers summing to 100");
                if (e.XpToNext.Length != e.MaxLevel - 1) errors.Add($"economy: xp_to_next needs {e.MaxLevel - 1} entries");
                if (e.FactionLoyalty < 0) errors.Add("economy: faction_loyalty can't be negative");
                if (e.PoolCopies.Length != 5) errors.Add("economy: pool_copies needs 5 entries");
            }
            if (Pve != null)
            {
                foreach (var group in Pve.All)
                {
                    foreach (var pu in group.Units)
                        if (!HasUnit(pu.UnitId)) errors.Add($"pve: unknown unit '{pu.UnitId}'");
                    if (group.Boss != null && group.Units.Count(u => u.UnitId == group.Boss) != 1) errors.Add($"pve: the boss '{group.Boss}' must be one of its round's units, once");
                    if (group.HpPm < 100 || group.DamagePm < 100) errors.Add("pve: hp_pm and damage_pm are per mille (1000 = normal) and at least 100");
                }
                foreach (var r in Pve.Rounds.OrderBy(r => r.Key, StringComparer.Ordinal))
                    if (r.Value.Any(v => (v.Boss != null) != (r.Value[0].Boss != null))) errors.Add($"pve: every version of {r.Key} must have a boss, or none");
            }
            if (Boards.Boards.Count > 0)
            {
                if (!Boards.Boards.Any(b => b.Price == 0)) errors.Add("boards: one board must be free");
                if (Boards.Boards.Any(b => b.Price < 0)) errors.Add("boards: prices can't be negative");
                if (Boards.Boards.Select(b => b.Id).Distinct().Count() != Boards.Boards.Count) errors.Add("boards: duplicate id");
                if (Economy != null && Boards.PlacementPoints.Length != Economy.Players) errors.Add($"boards: placement_points needs {Economy.Players} entries");
            }
            ValidateItems(errors);
            ValidateLoot(errors);
            ValidateFavors(errors);
            foreach (var slot in new[] { "icon", "frame", "backdrop", "title" })
            {
                var list = Cosmetics.Slot(slot);
                if (list.Count == 0) continue;
                if (!list.Any(c => c.Price == 0)) errors.Add($"cosmetics: one {slot} must be free");
                if (list.Any(c => c.Price < 0)) errors.Add($"cosmetics: {slot} prices can't be negative");
                if (list.Select(c => c.Id).Distinct().Count() != list.Count) errors.Add($"cosmetics: duplicate {slot} id");
                if (slot == "icon") foreach (var c in list) if (!HasUnit(c.Value)) errors.Add($"cosmetics: icon '{c.Id}' shows unknown unit '{c.Value}'");
            }
            foreach (var c in Campaigns) errors.AddRange(Campaign.CampaignLoader.Validate(c, this));
            return errors;
        }

        // ---------- JSON helpers ----------

        internal static ValueTable ReadValueTable(object? node, string where)
        {
            var table = new ValueTable();
            foreach (var kv in AsObject(node, where).OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value is List<object?> list) table.Set(kv.Key, list.Select(x => AsInt(x, where)).ToArray());
                else table.Set(kv.Key, new[] { AsInt(kv.Value, where) });
            }
            return table;
        }

        private static UnitCategory ParseCategory(string s, string where) => s switch
        {
            "god" => UnitCategory.God,
            "neutral" => UnitCategory.Neutral,
            "follower" => UnitCategory.Follower,
            "hero" => UnitCategory.Hero,
            "creep" => UnitCategory.Creep,
            _ => throw new FormatException($"{where}: unknown unit category '{s}'"),
        };

        private static TraitType ParseTraitType(string s, string where) => s switch
        {
            "domain" => TraitType.Domain,
            "class" => TraitType.Class,
            "kin" => TraitType.Kin,
            "faction" => TraitType.Faction,
            _ => throw new FormatException($"{where}: unknown trait type '{s}'"),
        };

        internal static object? Get(Dictionary<string, object?> o, string key, string where) =>
            o.TryGetValue(key, out var v) ? v : throw new FormatException($"{where}: missing '{key}'");

        internal static Dictionary<string, object?> AsObject(object? v, string where) =>
            v as Dictionary<string, object?> ?? throw new FormatException($"{where}: expected an object");

        internal static List<object?> AsArray(object? v, string where) =>
            v as List<object?> ?? throw new FormatException($"{where}: expected an array");

        internal static string AsString(object? v, string where) =>
            v as string ?? throw new FormatException($"{where}: expected a string");

        internal static int AsInt(object? v, string where)
        {
            if (v is long l && l >= int.MinValue && l <= int.MaxValue) return (int)l;
            throw new FormatException($"{where}: expected an integer");
        }
    }
}
