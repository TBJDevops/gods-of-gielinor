using System;
using System.Collections.Generic;
using System.Linq;

namespace Pantheon.Sim.Data
{
    /// <summary>Number table where each key maps to one value per index (per star for abilities, per tier for traits).
    /// A single value in JSON applies to every index.</summary>
    public sealed class ValueTable
    {
        private readonly Dictionary<string, int[]> _values = new Dictionary<string, int[]>(StringComparer.Ordinal);

        public IEnumerable<string> Keys => _values.Keys;

        public void Set(string key, int[] values) => _values[key] = values;

        public bool Has(string key) => _values.ContainsKey(key);

        /// <summary>Value at a 0-based index (star-1 or tier-1). Clamps to the last entry.</summary>
        public int Get(string key, int index)
        {
            if (!_values.TryGetValue(key, out var arr))
                throw new KeyNotFoundException($"Missing value '{key}'");
            if (arr.Length == 0) throw new InvalidOperationException($"Value '{key}' is empty");
            if (index < 0) index = 0;
            return arr[Math.Min(index, arr.Length - 1)];
        }

        public int Length(string key) => _values.TryGetValue(key, out var arr) ? arr.Length : 0;
    }

    public sealed class UnitStats
    {
        public int Hp;
        public int AttackDamage;
        /// <summary>Attacks per second in per-mille (650 = 0.65 attacks/s).</summary>
        public int AttackSpeedPm;
        /// <summary>Ticks from the start of a swing until it lands (or the arrow leaves). Heavy units wind up longer.</summary>
        public int Windup;
        public int Armor;
        public int MagicResist;
        public int Range;
        public int ManaStart;
        public int ManaMax;
    }

    public sealed class AbilityDef
    {
        public string Id = "";
        public string Name = "";
        /// <summary>What it does, for players. Numbers come from <see cref="Values"/>: see <see cref="Describe"/>.</summary>
        public string Text = "";
        public ValueTable Values = new ValueTable();
    }

    /// <summary>Where a unit comes from. Only God, Neutral and Follower units appear in shops.</summary>
    public enum UnitCategory { God, Neutral, Follower, Hero, Creep }

    public sealed class UnitDef
    {
        public string Id = "";
        public string Name = "";
        public UnitCategory Category = UnitCategory.God;
        public int Cost;
        /// <summary>Index in <see cref="GameData.Units"/> (used for fast, deterministic pool arrays).</summary>
        public int Index;
        public List<string> Domains = new List<string>();
        public List<string> Classes = new List<string>();
        public string? Kin;
        /// <summary>The people or place it belongs to (docs/13-factions.md). Only neutral units have one, in place of a kin.</summary>
        public string? Faction;
        /// <summary>How it fights: stab, slash, crush, claws, bite, lash, bow, magic or breath. Shown to players.</summary>
        public string AttackStyle = "";
        public UnitStats Stats = new UnitStats();
        public AbilityDef Ability = new AbilityDef();
        /// <summary>The data file this unit came from (for error messages).</summary>
        public string Source = "";

        /// <summary>Domains, then classes, then kin, then faction.</summary>
        public IEnumerable<string> AllTraits()
        {
            foreach (var d in Domains) yield return d;
            foreach (var c in Classes) yield return c;
            if (Kin != null) yield return Kin;
            if (Faction != null) yield return Faction;
        }
    }

    public enum TraitType { Domain, Class, Kin, Faction }

    public sealed class TraitDef
    {
        public string Id = "";
        public string Name = "";
        public TraitType Type;
        /// <summary>For domains: the god this domain belongs to (e.g. "saradomin").</summary>
        public string? God;
        public List<int> Breakpoints = new List<int>();
        /// <summary>One line on what the trait is about, for players.</summary>
        public string Text = "";
        /// <summary>What each breakpoint gives, in order. Numbers come from <see cref="Values"/>: see <see cref="Describe"/>.</summary>
        public List<string> TierTexts = new List<string>();
        public ValueTable Values = new ValueTable();
        public bool HasValues;

        /// <summary>Number of breakpoints reached by this count (0 = inactive).</summary>
        public int TierFor(int count)
        {
            int tier = 0;
            foreach (var bp in Breakpoints) if (count >= bp) tier++;
            return tier;
        }
    }

    /// <summary>A god players can serve, and what that god does for them in every combat.</summary>
    public sealed class GodDef
    {
        public string Id = "";
        public string Name = "";
        /// <summary>The god's power, for players. Numbers come from <see cref="Values"/>: see <see cref="Describe"/>.</summary>
        public string Text = "";
        public ValueTable Values = new ValueTable();
    }

    public sealed class SlayerTaskDef
    {
        public string Id = "";
        /// <summary>The task, for players; "{count}" is <see cref="Count"/>.</summary>
        public string Text = "";
        /// <summary>How many it takes (kills, Slayers on the board); 0 if unused.</summary>
        public int Count;
    }

    public sealed class ChampionDef
    {
        public string Id = "";
        public string Name = "";
        /// <summary>The two gods this champion links.</summary>
        public List<string> Links = new List<string>();
        public string HeroUnit = "";
        /// <summary>Follower unit IDs per tier: index 0 = Novice, 1 = Veteran, 2 = Master.</summary>
        public List<List<string>> Followers = new List<List<string>>();

        // What only this champion does. Behavior is in GameLoop/ChampionKits.cs and Traits/ChampionEffects.cs.
        public string KitName = "";
        /// <summary>The kit, for players. Numbers come from <see cref="KitValues"/> (one per tier): see <see cref="Describe"/>.</summary>
        public string KitText = "";
        public ValueTable KitValues = new ValueTable();
        /// <summary>Vannaka's tasks (empty for everyone else).</summary>
        public List<SlayerTaskDef> SlayerTasks = new List<SlayerTaskDef>();

        /// <summary>The other god of the pair, given one of them.</summary>
        public string OtherLink(string god) => Links[0] == god ? Links[1] : Links[0];
    }

    /// <summary>Shop source weights (relative).</summary>
    public sealed class SourceWeights
    {
        public int Patron, Linked, Followers, Neutral, Factions;
    }

    /// <summary>Game-loop numbers from data/economy.json.</summary>
    public sealed class EconomyConfig
    {
        public int Players;
        public int StartHp;
        public int[] FirstRoundsIncome = new int[0];
        public int BaseIncome;
        public int InterestPerGold;
        public int InterestMax;
        /// <summary>Indexed by streak length (capped at the last entry).</summary>
        public int[] StreakBonus = new int[0];
        public int PvpWinGold;
        public int RerollCost;
        public int XpCost;
        public int XpPerBuy;
        public int PassiveXp;
        /// <summary>XP needed to go from level i+1 to i+2.</summary>
        public int[] XpToNext = new int[0];
        public int MaxLevel;
        public int BenchSize;
        public int ShopSize;
        /// <summary>[level-1][cost-1] in whole percents.</summary>
        public int[][] ShopOddsPct = new int[0][];
        /// <summary>Shared pool copies per cost (index cost-1).</summary>
        public int[] PoolCopies = new int[0];
        public int FollowerCopies;
        /// <summary>Indexed by stage-1 (capped at the last entry).</summary>
        public int[] StageDamage = new int[0];
        public int Stage1Rounds;
        public int RoundsPerStage;
        public int MaxStage;
        /// <summary>How many factions each game draws; only their units are in its shops.</summary>
        public int FactionsPerGame;
        /// <summary>Each different unit of a faction a player has makes that faction's units this many times likelier on top (2: 1x, 3x, 5x...).</summary>
        public int FactionLoyalty;
        public SourceWeights SourceWeightsEarly = new SourceWeights();
        public SourceWeights SourceWeightsLate = new SourceWeights();
        public int ChampionOfferStage;
        public int ChampionOfferCount;
        public int RenownPerCombat;
        public int RenownPerWin;
        public int RenownPerThreeStar;
        public int RenownForVeteran;
        public int RenownForMaster;

        /// <summary>A copy whose plain numbers can be changed (the lists are shared: replace them, don't edit them).</summary>
        public EconomyConfig Copy() => (EconomyConfig)MemberwiseClone();
    }

    /// <summary>A board (cosmetic: where your games are played), unlocked with points.</summary>
    public sealed class BoardDef
    {
        /// <summary>"campaign": a campaign reward that points can't buy (its price is int.MaxValue). Empty: sold for points.</summary>
        public string Source = "";
        public string Id = "";
        public string Name = "";
        /// <summary>Points to unlock it; 0 = everyone has it.</summary>
        public int Price;
    }

    /// <summary>Boards and the points that unlock them, from data/boards.json.</summary>
    public sealed class BoardsConfig
    {
        public int WinPoints;
        /// <summary>Indexed by final place - 1.</summary>
        public int[] PlacementPoints = new int[0];
        public List<BoardDef> Boards = new List<BoardDef>();

        public BoardDef? Find(string id) => Boards.Find(b => b.Id == id);
        public int ForPlacement(int place) => place >= 1 && place <= PlacementPoints.Length ? PlacementPoints[place - 1] : 0;
    }

    /// <summary>One choice for a player's avatar (data/cosmetics.json). Cosmetics never affect combat.</summary>
    public sealed class CosmeticDef
    {
        /// <summary>See <see cref="BoardDef.Source"/>.</summary>
        public string Source = "";
        public string Id = "";
        public string Name = "";
        /// <summary>Points to unlock it; 0 = everyone has it.</summary>
        public int Price;
        /// <summary>Icons: the unit whose portrait it shows. Frames and backdrops: "#rrggbb". Titles: empty.</summary>
        public string Value = "";
    }

    public sealed class CosmeticsConfig
    {
        public List<CosmeticDef> Icons = new List<CosmeticDef>();
        public List<CosmeticDef> Frames = new List<CosmeticDef>();
        public List<CosmeticDef> Backdrops = new List<CosmeticDef>();
        public List<CosmeticDef> Titles = new List<CosmeticDef>();

        /// <summary>The list for a slot: "icon", "frame", "backdrop" or "title".</summary>
        public List<CosmeticDef> Slot(string slot) => slot switch
        {
            "icon" => Icons, "frame" => Frames, "backdrop" => Backdrops, "title" => Titles, _ => new List<CosmeticDef>(),
        };
    }

    public sealed class PveUnit
    {
        public string UnitId = "";
        public int Star, Col, Row;
        /// <summary>What it carries (campaign foes and starting units).</summary>
        public List<ItemDef> Items = new List<ItemDef>();
    }

    /// <summary>The monsters of one round. With a boss, the round is a boss round: announced beforehand, and with loot of its own.</summary>
    public sealed class PveGroup
    {
        public List<PveUnit> Units = new List<PveUnit>();
        /// <summary>Which of the units is the boss, or null.</summary>
        public string? Boss;
        /// <summary>The boss's health, and its damage and ability power, compared with its normal stats.</summary>
        public int HpPm = 1000, DamagePm = 1000;
    }

    /// <summary>Monster rounds from data/pve.json.</summary>
    public sealed class PveConfig
    {
        public int GoldPerKill;
        /// <summary>Variants per round name ("2-6"): one of them is met.</summary>
        public Dictionary<string, List<PveGroup>> Rounds = new Dictionary<string, List<PveGroup>>(StringComparer.Ordinal);
        /// <summary>Variants for x-6 rounds with no explicit entry.</summary>
        public List<PveGroup> Late = new List<PveGroup>();

        public List<PveGroup> ForRound(string round) => Rounds.TryGetValue(round, out var variants) ? variants : Late;
        public IEnumerable<PveGroup> All => Rounds.OrderBy(r => r.Key, StringComparer.Ordinal).SelectMany(r => r.Value).Concat(Late);
        /// <summary>Is this a boss round? Every version of a round is one, or none.</summary>
        public bool IsBossRound(string round) => Rounds.TryGetValue(round, out var variants) && variants[0].Boss != null;
    }
}
