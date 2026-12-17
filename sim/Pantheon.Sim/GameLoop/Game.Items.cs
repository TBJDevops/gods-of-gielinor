using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>What one player got from a monster round.</summary>
    public sealed class LootRecord
    {
        public int PlayerId;
        public List<ItemDef> Items = new List<ItemDef>();
        public int Gold;
        public List<UnitDef> Units = new List<UnitDef>();
        public UnitDef? Unit => Units.FirstOrDefault();
        /// <summary>Beat the boss, and got more for it.</summary>
        public bool Slain;
        /// <summary>Also has a finished item to choose, when planning begins.</summary>
        public bool Choice;
    }

    /// <summary>One offer in the Grand Exchange: an item and the unit that comes with it.</summary>
    public sealed class ExchangeSlot
    {
        public ItemDef Item = null!;
        public UnitDef? Unit;
        /// <summary>The player who took it, or -1.</summary>
        public int TakenBy = -1;
    }

    /// <summary>The Grand Exchange while it is open: a shared row, picked from in groups, the least healthy players first.</summary>
    public sealed class ExchangeState
    {
        public List<ExchangeSlot> Slots = new List<ExchangeSlot>();
        public List<List<int>> Groups = new List<List<int>>();
        /// <summary>Index of the group whose turn it is.</summary>
        public int Turn;

        public bool HasPicked(int playerId) => Slots.Any(s => s.TakenBy == playerId);
        /// <summary>Players who may pick right now.</summary>
        public List<int> Waiting => Groups[Turn].Where(id => !HasPicked(id)).ToList();
    }

    // Items: inventory, combining, loot and the Grand Exchange. Rules: docs/11-items-and-favors.md.
    public sealed partial class Game
    {
        /// <summary>Set while players watch a fight (it is over for the game itself):
        /// units on the board can't be given items until it's over, bench units can.</summary>
        public bool BoardLocked { get; set; }

        /// <summary>Null when it isn't open. It opens at the start of a round, before that round's planning.</summary>
        public ExchangeState? Exchange { get; private set; }

        /// <summary>How many items a unit can hold. Units lent by a story hold none: they would leave with them.</summary>
        public int ItemSlots(Player p, OwnedUnit u) => u.IsGuest ? 0 : Data.Items.UnitSlots + (u.IsHero ? p.ExtraHeroItemSlots : 0);

        // =====================================================================
        // Actions
        // =====================================================================

        /// <summary>Gives a unit an item from the inventory. A component combines with one the unit already holds; a sack empties the unit.</summary>
        public ActionError Equip(int playerId, int itemSlot, int instanceId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (itemSlot < 0 || itemSlot >= p.Inventory.Count) return ActionError.InvalidSlot;
            var u = p.Find(instanceId);
            if (u == null) return ActionError.UnknownUnit;
            if (BoardLocked && u.OnBoard) return ActionError.UnitIsFighting;
            var item = p.Inventory[itemSlot];
            if (item.Kind == ItemKind.Sack) return UseSack(playerId, instanceId);

            int held = item.Kind == ItemKind.Component ? u.Items.FindIndex(i => i.Kind == ItemKind.Component) : -1;
            if (held >= 0)
            {
                u.Items[held] = Data.Items.Combine(u.Items[held], item)!;
            }
            else
            {
                if (item.Domain != null && u.HasTrait(item.Domain)) return ActionError.AlreadyHasDomain;
                if (u.Items.Count >= ItemSlots(p, u)) return ActionError.ItemSlotsFull;
                u.Items.Add(item);
            }
            p.Inventory.RemoveAt(itemSlot);
            return ActionError.None;
        }

        /// <summary>Makes an item out of two components in the inventory. It takes the first one's place.</summary>
        public ActionError Combine(int playerId, int slotA, int slotB)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (slotA < 0 || slotA >= p.Inventory.Count || slotB < 0 || slotB >= p.Inventory.Count || slotA == slotB) return ActionError.InvalidSlot;
            var made = Data.Items.Combine(p.Inventory[slotA], p.Inventory[slotB]);
            if (made == null) return ActionError.NotCombinable;
            p.Inventory[slotA] = made;
            p.Inventory.RemoveAt(slotB);
            return ActionError.None;
        }

        /// <summary>Uses a herb sack: everything the unit holds goes back to the inventory.</summary>
        public ActionError UseSack(int playerId, int instanceId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var u = p.Find(instanceId);
            if (u == null) return ActionError.UnknownUnit;
            if (BoardLocked && u.OnBoard) return ActionError.UnitIsFighting;
            int sack = p.Inventory.FindIndex(i => i.Kind == ItemKind.Sack);
            if (sack < 0) return ActionError.NoSack;
            if (u.Items.Count == 0) return ActionError.NothingToTakeOff;
            if (p.Inventory.Count - 1 + u.Items.Count > Data.Items.InventorySlots) return ActionError.InventoryFull;
            p.Inventory.RemoveAt(sack);
            TakeItemsBack(p, u);
            return ActionError.None;
        }

        /// <summary>Takes one offer from the Grand Exchange, on the player's turn.</summary>
        public ActionError PickExchange(int playerId, int slot)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (Exchange == null) return ActionError.WrongPhase;
            if (Exchange.HasPicked(playerId)) return ActionError.AlreadyChosen;
            if (!Exchange.Waiting.Contains(playerId)) return ActionError.NotYourTurn;
            if (slot < 0 || slot >= Exchange.Slots.Count) return ActionError.InvalidSlot;
            if (Exchange.Slots[slot].TakenBy >= 0) return ActionError.AlreadyTaken;
            TakeFromExchange(p, Exchange.Slots[slot]);
            if (Exchange.Waiting.Count == 0) NextExchangeTurn();
            return ActionError.None;
        }

        // =====================================================================
        // Giving and returning items
        // =====================================================================

        /// <summary>Items are never lost: what doesn't fit in the inventory's slots still goes in, and has to be used up first.</summary>
        internal void GiveItem(Player p, ItemDef item) => p.Inventory.Add(item);

        private static void TakeItemsBack(Player p, OwnedUnit u)
        {
            p.Inventory.AddRange(u.Items);
            u.Items.Clear();
        }

        /// <summary>When copies merge, the one that stays gets as much as it can hold. The rest, and any second loose component
        /// (what to make of it is up to the player), goes to the inventory.</summary>
        private void MoveItems(Player p, OwnedUnit from, OwnedUnit to)
        {
            foreach (var item in from.Items)
            {
                bool fits = to.Items.Count < ItemSlots(p, to)
                    && (item.Kind != ItemKind.Component || to.Items.All(i => i.Kind != ItemKind.Component))
                    && (item.Domain == null || !to.HasTrait(item.Domain));
                if (fits) to.Items.Add(item);
                else p.Inventory.Add(item);
            }
            from.Items.Clear();
        }

        /// <summary>A random component. Each player draws from their own bag with two of each, so nobody is stuck with six of the same.</summary>
        public ItemDef DrawComponent(Player p)
        {
            if (p.ComponentBag.Count == 0)
                for (int i = 0; i < 2; i++) p.ComponentBag.AddRange(Data.Items.Of(ItemKind.Component));
            int pick = _rng.NextInt(p.ComponentBag.Count);
            var item = p.ComponentBag[pick];
            p.ComponentBag.RemoveAt(pick);
            return item;
        }

        /// <summary>Some different random items of a kind.</summary>
        internal List<ItemDef> RandomItems(ItemKind kind, int count)
        {
            var from = Data.Items.Of(kind);
            var picked = new List<ItemDef>();
            while (picked.Count < count)
            {
                if (from.Count == 0) from = Data.Items.Of(kind);
                int i = _rng.NextInt(from.Count);
                picked.Add(from[i]);
                from.RemoveAt(i);
            }
            return picked;
        }

        /// <summary>A random shop unit within a cost range that still has copies, or null. Nothing is taken from the pool yet.</summary>
        internal UnitDef? RandomPoolUnit(int minCost, int maxCost, int copies = 1)
        {
            var options = Data.Units.Where(u => (u.Category == UnitCategory.God || u.Category == UnitCategory.Neutral)
                && u.Cost >= minCost && u.Cost <= maxCost && _pool[u.Index] >= copies).ToList();
            return options.Count == 0 ? null : options[_rng.NextInt(options.Count)];
        }

        // =====================================================================
        // Loot
        // =====================================================================

        /// <summary>What a monster round leaves behind. Everyone gets the same amount and the same kind of extra.</summary>
        private void DropLoot(RoundRecord record)
        {
            var drop = Data.Loot.ForRound(RoundName);
            if (drop == null) return;
            var extras = Data.Loot.Extras.Where(e => Stage >= e.MinStage).ToList();
            LootExtra? extra = null;
            if (drop.Extra && extras.Count > 0)
            {
                int roll = _rng.NextInt(extras.Sum(e => e.Weight));
                foreach (var e in extras)
                {
                    extra = e;
                    if (roll < e.Weight) break;
                    roll -= e.Weight;
                }
            }
            foreach (var p in AlivePlayers.Where(p => p.Hp > 0))
            {
                var loot = new LootRecord { PlayerId = p.Id };
                Take(p, drop, loot);
                if (drop.Slain != null && record.Fights.Any(f => f.PlayerA == p.Id && f.Winner == p.Id))
                {
                    loot.Slain = true;
                    Take(p, drop.Slain, loot);
                }
                switch (extra?.Id)
                {
                    case "gold": loot.Gold += extra.Amount; break;
                    case "unit": FindUnit(p, loot, 0, 0); break;
                    case "component": loot.Items.Add(DrawComponent(p)); break;
                    case "sack": loot.Items.AddRange(RandomItems(ItemKind.Sack, 1)); break;
                    case "symbol": loot.Items.AddRange(RandomItems(ItemKind.Symbol, 1)); break;
                }
                foreach (var item in loot.Items) GiveItem(p, item);
                p.Gold += loot.Gold;
                record.Loot.Add(loot);
            }
        }

        private void Take(Player p, LootRound drop, LootRecord loot)
        {
            for (int i = 0; i < drop.Components; i++) loot.Items.Add(DrawComponent(p));
            if (drop.Combined > 0) loot.Items.AddRange(RandomItems(ItemKind.Combined, drop.Combined));
            if (drop.Choose > 0) { p.ItemOffers.Add(RandomItems(ItemKind.Combined, drop.Choose)); loot.Choice = true; }
            loot.Gold += drop.Gold;
            for (int i = 0; i < drop.Units; i++) FindUnit(p, loot, drop.UnitMinCost, drop.UnitMaxCost);
        }

        private void FindUnit(Player p, LootRecord loot, int minCost, int maxCost)
        {
            var unit = maxCost > 0 ? RandomPoolUnit(minCost, maxCost) : RandomPoolUnit(System.Math.Min(Stage, 3), System.Math.Min(Stage + 1, 4));
            if (unit == null) return;
            loot.Units.Add(unit);
            GiveUnit(p, unit);
        }

        // =====================================================================
        // Grand Exchange
        // =====================================================================

        private void OpenExchange()
        {
            var cfg = Data.Loot.Exchange;
            if (cfg == null || Stage < cfg.FirstStage || RoundInStage != cfg.RoundInStage || Data.Items.All.Count == 0) return;
            bool full = Stage >= cfg.CombinedFromStage;
            var ex = new ExchangeState();
            foreach (var item in RandomItems(full ? ItemKind.Combined : ItemKind.Component, cfg.Slots))
            {
                var unit = RandomPoolUnit(System.Math.Min(Stage - 1, 3), System.Math.Min(Stage, 4));
                if (unit != null) _pool[unit.Index]--;
                ex.Slots.Add(new ExchangeSlot { Item = item, Unit = unit });
            }
            // The least healthy first; equally healthy players in random order.
            var order = AlivePlayers.Select(p => (p.Id, p.Hp, luck: _rng.NextInt(1000))).OrderBy(x => x.Hp).ThenBy(x => x.luck).ThenBy(x => x.Id).Select(x => x.Id).ToList();
            for (int i = 0; i < order.Count; i += cfg.GroupSize) ex.Groups.Add(order.Skip(i).Take(cfg.GroupSize).ToList());
            Exchange = ex;
        }

        /// <summary>Time is up for the group whose turn it is: whoever hasn't picked gets a random offer.</summary>
        public void EndExchangeTurn()
        {
            if (Exchange == null) return;
            foreach (int id in Exchange.Waiting)
            {
                var free = Exchange.Slots.Where(s => s.TakenBy < 0).ToList();
                TakeFromExchange(_players[id], free[_rng.NextInt(free.Count)]);
            }
            NextExchangeTurn();
        }

        private void TakeFromExchange(Player p, ExchangeSlot slot)
        {
            slot.TakenBy = p.Id;
            GiveItem(p, slot.Item);
            if (slot.Unit == null) return;
            _pool[slot.Unit.Index]++; // it was set aside when the row was dealt
            GiveUnit(p, slot.Unit);
        }

        private void NextExchangeTurn()
        {
            if (++Exchange!.Turn < Exchange.Groups.Count) return;
            foreach (var s in Exchange.Slots)
                if (s.TakenBy < 0 && s.Unit != null) _pool[s.Unit.Index]++;
            LastExchange = Exchange;
            Exchange = null;
        }

        /// <summary>The last one that closed, so everyone can be shown who took what.</summary>
        public ExchangeState? LastExchange { get; private set; }
    }
}
