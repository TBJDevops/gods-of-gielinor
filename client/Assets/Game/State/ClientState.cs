using System.Collections.Generic;
using Pantheon.Sim.Data;

namespace Pantheon.Client.State
{
    /// <summary>Typed access to parsed JSON (objects are Dictionary&lt;string, object&gt;, numbers are long).</summary>
    public static class J
    {
        public static Dictionary<string, object> Parse(string json) => Json.Parse(json) as Dictionary<string, object>;
        public static Dictionary<string, object> Obj(Dictionary<string, object> o, string k) =>
            o != null && o.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        public static List<object> Arr(Dictionary<string, object> o, string k) =>
            o != null && o.TryGetValue(k, out var v) && v is List<object> l ? l : new List<object>();
        public static int Int(Dictionary<string, object> o, string k, int fallback = 0) =>
            o != null && o.TryGetValue(k, out var v) && v is long l ? (int)l : fallback;
        public static string Str(Dictionary<string, object> o, string k) =>
            o != null && o.TryGetValue(k, out var v) ? v as string : null;
        public static bool Bool(Dictionary<string, object> o, string k) =>
            o != null && o.TryGetValue(k, out var v) && v is bool b && b;
        public static string Type(Dictionary<string, object> o) => Str(o, "type") ?? "";
        /// <summary>Adds the strings of an array to a list.</summary>
        public static void Ids(Dictionary<string, object> o, string k, List<string> to)
        {
            foreach (var x in Arr(o, k)) if (x is string s) to.Add(s);
        }
        /// <summary>[["knight", 2], ...] as a dictionary, or null when it isn't there.</summary>
        public static Dictionary<string, int> Counts(Dictionary<string, object> o, string k)
        {
            if (o == null || !o.ContainsKey(k)) return null;
            var d = new Dictionary<string, int>();
            foreach (var x in Arr(o, k)) if (x is List<object> pair && pair.Count == 2 && pair[0] is string id && pair[1] is long n) d[id] = (int)n;
            return d;
        }
    }

    public sealed class OwnedUnitInfo
    {
        public int Id;
        public string UnitId;
        public int Star;
        public bool Hero;
        public bool OnBoard;
        public int Col, Row, Slot;
        /// <summary>Ids of the items it holds, and how many it can hold.</summary>
        public readonly List<string> Items = new List<string>();
        public int ItemSlots = 3;
        /// <summary>Campaign: lent by the story, so it can't be sold or given items.</summary>
        public bool Guest;

        public static OwnedUnitInfo Parse(Dictionary<string, object> u)
        {
            var o = new OwnedUnitInfo
            {
                Id = J.Int(u, "id", -1), UnitId = J.Str(u, "unit"), Star = J.Int(u, "star", 1), Hero = J.Bool(u, "hero"), OnBoard = J.Bool(u, "board"),
                Col = J.Int(u, "col"), Row = J.Int(u, "row"), Slot = J.Int(u, "slot", -1), ItemSlots = J.Int(u, "item_slots", 3), Guest = J.Bool(u, "guest"),
            };
            J.Ids(u, "items", o.Items);
            return o;
        }
    }

    public sealed class PlayerInfo
    {
        public int Seat;
        public string Name;
        public bool Bot;
        public int Hp, Level, Placement;
        public string Patron, Champion, Arena;
        public bool Alive;
        /// <summary>Their avatar, or null if the server didn't send one.</summary>
        public PlayerLook Look;
        /// <summary>The units on their board: where they stand and what they hold.</summary>
        public readonly List<OwnedUnitInfo> Board = new List<OwnedUnitInfo>();
        public int BenchCount;
        public readonly List<string> Favors = new List<string>();
        /// <summary>Units per trait, with symbols and favors counted; null from a server that doesn't say.</summary>
        public Dictionary<string, int> Traits;
    }

    /// <summary>The client's mirror of what the server says about this player. Replaced whole on every "state".</summary>
    public sealed class ClientState
    {
        public string Round = "";
        public int Seat, Hp, Gold, Level, Xp, XpToNext, BoardSlots, BenchSize, RerollCost, XpCost;
        public string Patron, Champion;
        public int Tier, Renown, WinStreak, LossStreak, Placement, Points;
        public bool Alive;
        public readonly List<string> Shop = new List<string>();
        public readonly List<OwnedUnitInfo> Units = new List<OwnedUnitInfo>();
        public readonly List<string> Offer = new List<string>();
        /// <summary>The factions whose units are in this game's pool; empty if the server has none.</summary>
        public readonly List<string> Factions = new List<string>();
        public readonly List<string> SlayerTasks = new List<string>();
        public readonly List<PlayerInfo> Players = new List<PlayerInfo>();
        /// <summary>Items not on a unit, in the order the server counts them.</summary>
        public readonly List<string> Inventory = new List<string>();
        public int InventorySlots = 10;
        public readonly List<string> Favors = new List<string>();
        /// <summary>What there is to choose from right now; empty = nothing.</summary>
        public readonly List<string> FavorOffer = new List<string>(), ItemOffer = new List<string>();
        public int FavorRerolls, FreeRerolls, GodPowerTier = 1;
        public bool ShopLocked;
        /// <summary>What the next round pays if nothing changes; null from a server that doesn't say.</summary>
        public Income NextIncome;
        public Dictionary<string, int> Traits;

        public sealed class Income
        {
            public int Base, Interest, InterestMax, Streak;
            public int Total => Base + Interest + Streak;
        }

        public int BoardCount
        {
            get { int n = 0; foreach (var u in Units) if (u.OnBoard) n++; return n; }
        }

        public OwnedUnitInfo Find(int id)
        {
            foreach (var u in Units) if (u.Id == id) return u;
            return null;
        }

        public PlayerInfo Player(int seat)
        {
            foreach (var p in Players) if (p.Seat == seat) return p;
            return null;
        }

        public static ClientState Parse(Dictionary<string, object> msg)
        {
            var s = new ClientState { Round = J.Str(msg, "round") ?? "" };
            var y = J.Obj(msg, "you");
            s.Seat = J.Int(y, "seat");
            s.Hp = J.Int(y, "hp");
            s.Gold = J.Int(y, "gold");
            s.Level = J.Int(y, "level");
            s.Xp = J.Int(y, "xp");
            s.XpToNext = J.Int(y, "xp_to_next");
            s.BoardSlots = J.Int(y, "board_slots");
            s.BenchSize = J.Int(y, "bench_size");
            s.RerollCost = J.Int(y, "reroll_cost");
            s.XpCost = J.Int(y, "xp_cost");
            s.Patron = J.Str(y, "patron");
            s.Champion = J.Str(y, "champion");
            s.Tier = J.Int(y, "tier");
            s.Renown = J.Int(y, "renown");
            s.WinStreak = J.Int(y, "win_streak");
            s.LossStreak = J.Int(y, "loss_streak");
            s.Alive = J.Bool(y, "alive");
            s.Placement = J.Int(y, "placement");
            s.Points = J.Int(y, "points");
            foreach (var item in J.Arr(y, "shop")) s.Shop.Add(item as string);
            foreach (var item in J.Arr(y, "offer")) s.Offer.Add(item as string);
            foreach (var item in J.Arr(y, "slayer_tasks")) s.SlayerTasks.Add(item as string);
            foreach (var item in J.Arr(y, "units")) s.Units.Add(OwnedUnitInfo.Parse(item as Dictionary<string, object>));
            J.Ids(y, "inventory", s.Inventory);
            s.InventorySlots = J.Int(y, "inventory_slots", 10);
            J.Ids(y, "favors", s.Favors);
            J.Ids(y, "favor_offer", s.FavorOffer);
            J.Ids(y, "item_offer", s.ItemOffer);
            s.FavorRerolls = J.Int(y, "favor_rerolls");
            s.FreeRerolls = J.Int(y, "free_rerolls");
            s.ShopLocked = J.Bool(y, "shop_locked");
            s.GodPowerTier = J.Int(y, "god_power_tier", 1);
            s.Traits = J.Counts(y, "traits");
            if (J.Obj(y, "next_income") is Dictionary<string, object> pay)
                s.NextIncome = new Income { Base = J.Int(pay, "base"), Interest = J.Int(pay, "interest"), InterestMax = J.Int(pay, "interest_max"), Streak = J.Int(pay, "streak") };
            foreach (var item in J.Arr(msg, "factions")) if (item is string f) s.Factions.Add(f);
            foreach (var item in J.Arr(msg, "players"))
            {
                var p = item as Dictionary<string, object>;
                var info = new PlayerInfo
                {
                    Seat = J.Int(p, "seat"), Name = J.Str(p, "name"), Bot = J.Bool(p, "bot"), Hp = J.Int(p, "hp"),
                    Level = J.Int(p, "level"), Patron = J.Str(p, "patron"), Champion = J.Str(p, "champion"),
                    Alive = J.Bool(p, "alive"), Placement = J.Int(p, "placement"), Arena = J.Str(p, "arena"),
                    Look = PlayerLook.Parse(J.Obj(p, "look")), BenchCount = J.Int(p, "bench_count"), Traits = J.Counts(p, "traits"),
                };
                J.Ids(p, "favors", info.Favors);
                foreach (var b in J.Arr(p, "board_units")) info.Board.Add(OwnedUnitInfo.Parse(b as Dictionary<string, object>));
                if (info.Board.Count == 0)
                    foreach (var b in J.Arr(p, "board"))
                        if (b is List<object> pair && pair.Count >= 2 && pair[0] is string id && pair[1] is long star) info.Board.Add(new OwnedUnitInfo { Id = -1, UnitId = id, Star = (int)star, Col = -1 });
                s.Players.Add(info);
            }
            return s;
        }
    }
}
