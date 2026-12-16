using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    // Divine favors and the shop lock. Rules: docs/11-items-and-favors.md.
    public sealed partial class Game
    {
        // =====================================================================
        // Actions
        // =====================================================================

        public ActionError PickFavor(int playerId, string favorId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var f = p.FavorOffer.Find(x => x.Id == favorId);
            if (f == null) return ActionError.NotOffered;
            ChooseFavor(p, f);
            return ActionError.None;
        }

        /// <summary>Other favors of the same tier instead of the ones offered, if the player still has a reroll.</summary>
        public ActionError RerollFavors(int playerId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            if (p.FavorOffer.Count == 0) return ActionError.NotOffered;
            if (p.FavorRerolls <= 0) return ActionError.NoRerollLeft;
            p.FavorRerolls--;
            OfferFavors(p, p.FavorOffer[0].Tier, p.FavorOffer.ToList());
            return ActionError.None;
        }

        /// <summary>Takes one of the items a favor lets the player choose from (the oldest open choice).</summary>
        public ActionError PickItem(int playerId, string itemId)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            var item = p.ItemOffers.Count == 0 ? null : p.ItemOffers[0].Find(i => i.Id == itemId);
            if (item == null) return ActionError.NotOffered;
            p.ItemOffers.RemoveAt(0);
            GiveItem(p, item);
            return ActionError.None;
        }

        /// <summary>A locked shop is still there next round (slots that were bought are filled again), and then unlocks.</summary>
        public ActionError LockShop(int playerId, bool locked)
        {
            var p = Planner(playerId, out var err);
            if (p == null) return err;
            p.ShopLocked = locked;
            return ActionError.None;
        }

        // =====================================================================
        // Offers
        // =====================================================================

        /// <summary>At the start of a round that has favors: the same tier for everyone, different favors for each.</summary>
        private void OfferFavors()
        {
            if (!Data.Favors.Offers.TryGetValue(RoundName, out var weights)) return;
            int roll = _rng.NextInt(weights.Sum()), tier = 0;
            while (roll >= weights[tier]) roll -= weights[tier++];
            foreach (var p in AlivePlayers) OfferFavors(p, (FavorTier)tier, new List<FavorDef>());
        }

        internal void OfferFavors(Player p, FavorTier tier, List<FavorDef> except)
        {
            p.FavorOffer.Clear();
            var usable = Data.Favors.All.Where(f => f.Tier == tier && Stage >= f.MinStage && !except.Contains(f)
                && p.Favors.All(o => o.Def != f) && FavorRegistry.Get(f.Effect).CanUse(this, p, f)).ToList();
            while (usable.Count > 0 && p.FavorOffer.Count < Data.Favors.Choices)
            {
                // One of each effect at most, so ten trait drills don't crowd out the rest.
                var effects = usable.Select(f => f.Effect).Distinct(StringComparer.Ordinal).ToList();
                string effect = effects[_rng.NextInt(effects.Count)];
                var same = usable.Where(f => f.Effect == effect).ToList();
                p.FavorOffer.Add(same[_rng.NextInt(same.Count)]);
                usable.RemoveAll(f => f.Effect == effect);
            }
        }

        private void ChooseFavor(Player p, FavorDef f)
        {
            p.FavorOffer.Clear();
            var owned = new OwnedFavor(f, Stage);
            p.Favors.Add(owned);
            FavorRegistry.Get(f.Effect).OnPicked(this, p, owned);
        }

        /// <summary>Anyone who didn't choose gets the first thing offered.</summary>
        private void ResolveFavors(Player p)
        {
            if (p.FavorOffer.Count > 0) ChooseFavor(p, p.FavorOffer[0]);
            foreach (var offer in p.ItemOffers) GiveItem(p, offer[0]);
            p.ItemOffers.Clear();
        }

        private void EachFavor(Player p, Action<Favor, OwnedFavor> action)
        {
            foreach (var f in p.Favors) action(FavorRegistry.Get(f.Def.Effect), f);
        }

        /// <summary>A random unit of a cost that the player's own shop could show, with enough copies left. Null if there is none.</summary>
        internal UnitDef? RandomSourceUnit(Player p, int cost, int copies)
        {
            var options = Sources(p, cost).SelectMany(s => s.units).Where(u => u.copies >= copies).Select(u => u.def).ToList();
            return options.Count == 0 ? null : options[_rng.NextInt(options.Count)];
        }
    }
}
