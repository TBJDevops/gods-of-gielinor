using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    // How bots handle favors, items and the Grand Exchange.
    public sealed partial class Bot
    {
        // ---------------- Favors ----------------

        /// <summary>Mostly a matter of taste, but a drill that completes a trait and a bonus for units it has many of come first.</summary>
        private void PickFavor(Game g, Player p)
        {
            var best = p.FavorOffer.OrderByDescending(f => _rng.NextInt(10) + FavorBonus(g, p, f)).First();
            g.PickFavor(PlayerId, best.Id);
        }

        private static int FavorBonus(Game g, Player p, FavorDef f)
        {
            var board = p.Board.ToList();
            switch (f.Effect)
            {
                case "trait_drill":
                    int n = p.TraitCount(board, f.Trait!);
                    var t = g.Data.Trait(f.Trait!);
                    return t.TierFor(n + 1) > t.TierFor(n) ? 8 : -4;
                case "back_line": return board.Count(u => PreferredRow(u.Def) == 3) * 2 - 3;
                case "front_line": return board.Count(u => PreferredRow(u.Def) == 0) * 2 - 4;
                case "small_but_quick": return board.Count(u => u.Def.Cost <= f.V("cost")) - 3;
                case "heavy_hitters": return board.Count(u => u.Def.Stats.AttackSpeedPm <= f.V("slow_pm")) * 2 - 4;
                default: return 0;
            }
        }

        // ---------------- Items ----------------

        /// <summary>Takes the offer it likes best when it's its turn.</summary>
        public void PickFromExchange(Game g)
        {
            if (g.Exchange == null || !g.Exchange.Waiting.Contains(PlayerId)) return;
            var p = g.Players[PlayerId];
            var slots = g.Exchange.Slots;
            int best = Enumerable.Range(0, slots.Count).Where(i => slots[i].TakenBy < 0)
                .OrderByDescending(i => Worth(g, p, slots[i].Item) * 2 + (slots[i].Unit != null ? Score(g, p, slots[i].Unit!) : 0)).ThenBy(i => i).First();
            g.PickExchange(PlayerId, best);
        }

        private ItemDef BestItem(Game g, Player p, List<ItemDef> items) => items.OrderByDescending(i => Worth(g, p, i)).First();

        /// <summary>How much an item would do for the player: for a component, the best thing it makes with one they have.</summary>
        private int Worth(Game g, Player p, ItemDef item)
        {
            if (item.Kind == ItemKind.Component)
                return p.Inventory.Select(i => g.Data.Items.Combine(i, item)).Where(i => i != null).Select(i => Worth(g, p, i!)).DefaultIfEmpty(5).Max();
            var holder = BestHolder(g, p, item, out int worth);
            return holder == null ? 0 : worth;
        }

        /// <summary>Makes the best items it can out of its components and gives them to the units they suit.</summary>
        private void UseItems(Game g, Player p)
        {
            while (true)
            {
                (int a, int b) pick = (-1, -1);
                int best = 0;
                for (int i = 0; i < p.Inventory.Count; i++)
                    for (int j = i + 1; j < p.Inventory.Count; j++)
                    {
                        var made = g.Data.Items.Combine(p.Inventory[i], p.Inventory[j]);
                        int worth = made == null ? 0 : Worth(g, p, made);
                        if (worth > best) { best = worth; pick = (i, j); }
                    }
                if (pick.a < 0 || g.Combine(PlayerId, pick.a, pick.b) != ActionError.None) break;
            }

            for (int i = p.Inventory.Count - 1; i >= 0; i--)
            {
                var item = p.Inventory[i];
                if (item.Kind != ItemKind.Combined && item.Kind != ItemKind.Symbol) continue;
                var holder = BestHolder(g, p, item, out _);
                if (holder != null) g.Equip(PlayerId, i, holder.InstanceId);
            }

            // Items stuck on someone who no longer fights: a herb sack, or selling them, brings the items back for the next round.
            foreach (var u in p.Bench.Where(u => u.Items.Count > 0).OrderBy(u => u.InstanceId).ToList())
                if (g.UseSack(PlayerId, u.InstanceId) != ActionError.None && p.BoardCount >= p.BoardSlots && CopiesOwned(p, u.Def) <= u.Copies)
                    g.Sell(PlayerId, u.InstanceId);
        }

        /// <summary>The unit on the board that would do most with an item, or null if nobody can use it.</summary>
        private OwnedUnit? BestHolder(Game g, Player p, ItemDef item, out int worth)
        {
            OwnedUnit? best = null;
            worth = 0;
            var board = p.Board.OrderBy(u => u.InstanceId).ToList();
            foreach (var u in board)
            {
                if (u.Items.Count >= g.ItemSlots(p, u) || u.Items.Contains(item)) continue;
                int w = Power(g, p, u) - (u.IsHero ? 1000 : 0);
                if (item.Kind == ItemKind.Symbol)
                {
                    if (u.HasTrait(item.Domain!)) continue;
                    int before = TraitValue(g, p, board);
                    u.Items.Add(item);
                    w += (TraitValue(g, p, board) - before) * 2;
                    u.Items.RemoveAt(u.Items.Count - 1);
                }
                else
                {
                    int rank = item.GoodOn.IndexOf(GameData.RoleOf(u.Def));
                    w = Pm.Of(w, rank == 0 ? 1000 : rank == 1 ? 850 : 350);
                }
                if (w > worth) { worth = w; best = u; }
            }
            return best;
        }
    }
}
