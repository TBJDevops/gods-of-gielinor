using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Sim.Data;

namespace Pantheon.Client.Audio
{
    /// <summary>Hears what changed between two states of the server: bought, sold, a new star, a new item and so on.</summary>
    public static class GameSounds
    {
        /// <summary>What the player did just now. Nothing is heard for the first state of a game.</summary>
        public static void Changed(GameData data, ClientState was, ClientState now)
        {
            if (was == null || now == null || was.Seat != now.Seat) return;
            if (was.Patron == null && now.Patron != null) Sound.Play("patron", 0.6f);
            if (was.Champion == null && now.Champion != null) { Sound.Play("champion", 0.6f); return; }
            if (now.Favors.Count > was.Favors.Count) Sound.Play("favor", 0.6f);

            bool next = was.Round != now.Round; // income, experience and a new shop come on their own
            int stars = NewStar(was, now);
            if (stars >= 3) Sound.Jingle("star3");
            else if (stars == 2) Sound.Play("star2", 0.6f);
            if (now.Level > was.Level) Sound.Jingle("level_up");
            else if (!next && now.Xp > was.Xp && now.Gold < was.Gold) Sound.Play("xp", 0.4f);

            var had = Items(was);
            var has = Items(now);
            bool made = has.Any(x => Amount(had, x.Key) < x.Value && data.Items.Find(x.Key)?.Recipe.Count > 0);
            int worn = now.Units.Sum(u => u.Items.Count) - was.Units.Sum(u => u.Items.Count);
            if (made && has.Values.Sum() < had.Values.Sum()) Sound.Play("combine", 0.7f);
            else if (has.Values.Sum() > had.Values.Sum()) Sound.Play("item", 0.5f);
            else if (worn > 0) Sound.Play("equip", 0.5f);

            if (next) return;
            bool sameShop = was.Shop.Zip(now.Shop, (a, b) => b == null || a == b).All(x => x);
            if (!sameShop) Sound.Play("reroll", 0.8f);
            else if (now.Shop.Count(x => x == null) > was.Shop.Count(x => x == null) && stars == 0) Sound.Play("buy", 0.45f);
            else if (now.Gold > was.Gold && now.Units.Count < was.Units.Count) Sound.Play("sell", 0.45f);
            else if (Moved(was, now)) Sound.Play("put", 0.6f);
            if (now.ShopLocked != was.ShopLocked) Sound.Play(now.ShopLocked ? "lock" : "unlock_shop", 0.5f);
            if (NewTrait(data, was, now)) Sound.Play("trait", 0.4f);
        }

        private static int NewStar(ClientState was, ClientState now)
        {
            int best = 0;
            foreach (var u in now.Units)
                if (u.Star > 1 && u.Star > best && Count(now, u) > Count(was, u)) best = u.Star;
            return best;
        }

        private static int Count(ClientState s, OwnedUnitInfo like) => s.Units.Count(u => u.UnitId == like.UnitId && u.Star == like.Star);

        private static bool Moved(ClientState was, ClientState now) =>
            now.Units.Any(u => was.Find(u.Id) is OwnedUnitInfo old && (old.OnBoard != u.OnBoard || old.Col != u.Col || old.Row != u.Row || old.Slot != u.Slot));

        private static bool NewTrait(GameData data, ClientState was, ClientState now) =>
            now.Traits != null && now.Traits.Any(t => data.HasTrait(t.Key) && data.Trait(t.Key).TierFor(t.Value) > data.Trait(t.Key).TierFor(Amount(was.Traits, t.Key)));

        private static int Amount(Dictionary<string, int> all, string id) => all != null && all.TryGetValue(id, out int n) ? n : 0;

        private static Dictionary<string, int> Items(ClientState s) =>
            s.Inventory.Concat(s.Units.SelectMany(u => u.Items)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
    }
}
