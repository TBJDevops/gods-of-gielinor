using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Net
{
    // What items and favors add to the server's messages. Every field is described in docs/11-items-and-favors.md, "Protocol".
    public static partial class ServerMessages
    {
        private static void Ids(JsonWriter w, string key, IEnumerable<string> ids)
        {
            w.Arr(key);
            foreach (var id in ids) w.Value(id);
            w.End();
        }

        private static void Items(JsonWriter w, OwnedUnit u) => Ids(w, "items", u.Items.Select(i => i.Id));

        /// <summary>Extra fields of "you" in a state message.</summary>
        private static void YourItems(JsonWriter w, Game game, Player p)
        {
            Ids(w, "inventory", p.Inventory.Select(i => i.Id));
            w.Prop("inventory_slots", game.Data.Items.InventorySlots);
            Ids(w, "favors", p.Favors.Select(f => f.Def.Id));
            Ids(w, "favor_offer", p.FavorOffer.Select(f => f.Id));
            w.Prop("favor_rerolls", p.FavorRerolls);
            Ids(w, "item_offer", p.ItemOffers.Count == 0 ? Enumerable.Empty<string>() : p.ItemOffers[0].Select(i => i.Id));
            w.Prop("free_rerolls", p.FreeRerolls).Prop("shop_locked", p.ShopLocked).Prop("god_power_tier", p.GodPowerTier);
            w.Obj("next_income").Prop("base", game.Econ.BaseIncome).Prop("interest", game.Interest(p))
                .Prop("interest_max", game.Econ.InterestMax + p.ExtraInterest)
                .Prop("streak", game.StreakBonus(System.Math.Max(p.WinStreak, p.LossStreak))).End();
            Traits(w, game, p);
        }

        /// <summary>Extra fields of each entry in "players": what anyone may see when scouting.</summary>
        private static void Scouting(JsonWriter w, Game game, Player p)
        {
            w.Arr("board_units");
            foreach (var u in p.Board.OrderBy(u => u.InstanceId))
            {
                w.Obj().Prop("unit", u.Def.Id).Prop("star", u.Star).Prop("col", u.Col).Prop("row", u.Row);
                Items(w, u);
                w.End();
            }
            w.End();
            w.Prop("bench_count", p.BenchCount);
            Ids(w, "favors", p.Favors.Select(f => f.Def.Id));
            Traits(w, game, p);
        }

        /// <summary>The board's traits with symbols and drills counted: [[id, count], ...].</summary>
        private static void Traits(JsonWriter w, Game game, Player p)
        {
            w.Arr("traits");
            var board = p.Board.ToList();
            foreach (var t in game.Data.Traits)
            {
                int n = p.TraitCount(board, t.Id);
                if (n > 0) w.Arr().Value(t.Id).Value(n).End();
            }
            w.End();
        }

        public static string Exchange(ExchangeState ex, bool done, int msLeft)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.Exchange).Prop("done", done).Prop("turn", ex.Turn).Prop("ms_left", msLeft);
            w.Arr("groups");
            foreach (var g in ex.Groups)
            {
                w.Arr();
                foreach (int id in g) w.Value(id);
                w.End();
            }
            w.End();
            w.Arr("waiting");
            if (!done) foreach (int id in ex.Waiting) w.Value(id);
            w.End();
            w.Arr("slots");
            foreach (var s in ex.Slots) w.Obj().Prop("item", s.Item.Id).Prop("unit", s.Unit?.Id).Prop("taken_by", s.TakenBy).End();
            w.End();
            return w.End().ToString();
        }

        private static void Loot(JsonWriter w, RoundRecord r)
        {
            w.Arr("loot");
            foreach (var l in r.Loot)
            {
                w.Obj().Prop("seat", l.PlayerId).Prop("gold", l.Gold).Prop("unit", l.Unit?.Id).Prop("slain", l.Slain).Prop("choice", l.Choice);
                Ids(w, "units", l.Units.Select(u => u.Id));
                Ids(w, "items", l.Items.Select(i => i.Id));
                w.End();
            }
            w.End();
        }

        private static void Report(JsonWriter w, CombatResult? result)
        {
            w.Arr("report");
            if (result != null)
                foreach (var u in FightReport.Of(result))
                    w.Obj().Prop("id", u.Id).Prop("team", u.Team).Prop("unit", u.UnitId).Prop("star", u.Star)
                        .Prop("physical", u.Physical).Prop("magic", u.Magic).Prop("true", u.True)
                        .Prop("taken", u.Taken).Prop("shielded", u.Shielded).Prop("healed", u.Healed).Prop("kills", u.Kills).End();
            w.End();
        }
    }
}
