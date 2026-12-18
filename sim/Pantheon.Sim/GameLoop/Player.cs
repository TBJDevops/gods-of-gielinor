using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>A unit a player owns, on their bench or board.</summary>
    public sealed class OwnedUnit
    {
        public int InstanceId;
        public UnitDef Def;
        public int Star = 1;
        public bool IsHero;
        /// <summary>Lent by a campaign chapter: takes no board slot, can't be sold or benched.</summary>
        public bool IsGuest;
        public bool IsFixed => IsHero || IsGuest;

        public bool OnBoard;
        /// <summary>Bench slot 0..BenchSize-1 when not on the board.</summary>
        public int BenchSlot = -1;
        /// <summary>Board position in the player's own coordinates (row 0 = front) when on the board.</summary>
        public int Col, Row;

        public readonly List<ItemDef> Items = new List<ItemDef>();

        /// <summary>Its own traits and the domain of a god symbol it holds.</summary>
        public bool HasTrait(string traitId) => Def.AllTraits().Contains(traitId) || Items.Any(i => i.Domain == traitId);

        public OwnedUnit(int instanceId, UnitDef def) { InstanceId = instanceId; Def = def; }

        /// <summary>How many 1-star copies this unit is made of (1, 3 or 9).</summary>
        public int Copies => Star == 1 ? 1 : Star == 2 ? 3 : 9;

        public override string ToString() => $"{Def.Id}{new string('*', Star)}";
    }

    public sealed class Player
    {
        public int Id;
        public string? Patron;
        public int Hp;
        public int Gold;
        public int Level = 1;
        public int Xp;
        public bool Alive = true;
        /// <summary>Final placement 1..N, 0 while still playing.</summary>
        public int Placement;
        /// <summary>Board at elimination or game end, e.g. "saradomin_knight*2" (for stats).</summary>
        public List<(string unitId, int star)> FinalBoard = new List<(string, int)>();
        /// <summary>The items on that board, with the unit that held each.</summary>
        public List<(string unitId, string itemId)> FinalItems = new List<(string, string)>();
        /// <summary>Round in which the player was eliminated or the game ended.</summary>
        public string FinalRound = "";

        public readonly List<OwnedUnit> Units = new List<OwnedUnit>();
        /// <summary>Shop slots; null = empty or bought.</summary>
        public UnitDef?[] Shop = new UnitDef?[0];

        // Items (see Game.Items.cs)
        public readonly List<ItemDef> Inventory = new List<ItemDef>();
        /// <summary>The components this player's loot still draws from.</summary>
        public readonly List<ItemDef> ComponentBag = new List<ItemDef>();
        public int ExtraHeroItemSlots;

        // Favors (see Game.Favors.cs)
        public readonly List<OwnedFavor> Favors = new List<OwnedFavor>();
        /// <summary>The favors to pick one from; empty when there is nothing to pick.</summary>
        public readonly List<FavorDef> FavorOffer = new List<FavorDef>();
        public int FavorRerolls;
        /// <summary>Items a favor lets the player choose from, oldest choice first.</summary>
        public readonly List<List<ItemDef>> ItemOffers = new List<List<ItemDef>>();
        public int FreeRerolls, ExtraInterest, ExtraBoardSlots;
        /// <summary>1 = the god's normal power, 2 = the stronger one; and how many times it works.</summary>
        public int GodPowerTier = 1, GodPowerCount = 1;

        /// <summary>The shop stays as it is for the next round.</summary>
        public bool ShopLocked;

        /// <summary>Gold won in this round's fights (kills, wins, loot, traits, favors); paid when the next round begins.</summary>
        public int PendingGold;

        public int WinStreak;
        public int LossStreak;
        public int? LastOpponent;

        /// <summary>Points earned this game (they unlock boards; see data/boards.json). Never spent in a game.</summary>
        public int Points;

        // Champion
        public List<string> ChampionOffer = new List<string>();
        public ChampionDef? Champion;
        /// <summary>0 = no champion, 1 = Novice, 2 = Veteran, 3 = Master.</summary>
        public int Tier;
        public int Renown;
        /// <summary>Copies left of each follower, indexed by <see cref="UnitDef.Index"/>.</summary>
        public int[] PrivatePool = new int[0];

        // What the champion's kit keeps track of (see ChampionKits)
        /// <summary>Vannaka's tasks this round.</summary>
        public List<SlayerTaskDef> ActiveSlayerTasks = new List<SlayerTaskDef>();
        public int SlayerTasksCompleted;
        /// <summary>Dharok: fights since the last chest. Lucien: enemies fallen so far.</summary>
        public int KitProgress;
        /// <summary>What the champion has earned for the rest of the game.</summary>
        public int HeroBonusHp, HeroBonusAttackDamage, HeroBonusAbilityPowerPm;

        public IEnumerable<OwnedUnit> Board => Units.Where(u => u.OnBoard);
        public IEnumerable<OwnedUnit> Bench => Units.Where(u => !u.OnBoard);
        public int BoardCount => Units.Count(u => u.OnBoard);
        public int BenchCount => Units.Count(u => !u.OnBoard);
        public int GuestSlots;
        /// <summary>One per level (the champion hero uses one), and one from a favor.</summary>
        public int BoardSlots => Level + ExtraBoardSlots + GuestSlots;

        /// <summary>How many different units count for a trait, with god symbols and trait drills, as it will be in a fight.</summary>
        public int TraitCount(IEnumerable<OwnedUnit> units, string traitId)
        {
            int count = units.Where(u => u.HasTrait(traitId)).Select(u => u.Def).Distinct().Count();
            return count == 0 ? 0 : count + Favors.Where(f => f.Def.Effect == "trait_drill" && f.Def.Trait == traitId).Sum(f => f.V("count"));
        }
        public OwnedUnit? Hero => Units.FirstOrDefault(u => u.IsHero);

        /// <summary>How many different units of a faction the player has, on the board or the bench.</summary>
        public int FactionUnits(string faction) => Units.Where(u => u.Def.Faction == faction).Select(u => u.Def).Distinct().Count();

        public OwnedUnit? Find(int instanceId) => Units.FirstOrDefault(u => u.InstanceId == instanceId);
        public OwnedUnit? AtBoard(int col, int row) => Units.FirstOrDefault(u => u.OnBoard && u.Col == col && u.Row == row);

        public override string ToString() => $"P{Id} ({Patron ?? "?"}{(Champion != null ? "+" + Champion.Id : "")}) HP {Hp} Gold {Gold} Lv {Level}";
    }
}
