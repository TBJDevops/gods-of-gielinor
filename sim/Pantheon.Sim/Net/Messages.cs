using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Net
{
    /// <summary>
    /// The wire protocol. Every message is one JSON object with a "type".
    /// Client → server: join, pick_patron, pick_champion, buy, sell, reroll, buy_xp, place, bench, ready, set_arena, set_look, ping,
    ///   equip, combine, use_sack, pick_favor, reroll_favors, pick_item, exchange_pick, lock.
    ///   Each may carry "seq"; the server answers with ack {seq, ok, error}.
    /// Server → client: welcome, phase, state, exchange, combat, round_result, game_over, ack, error, pong.
    /// join may carry "token" (required by a server the platform started); joining again with it is a reconnect.
    /// ping and pong only keep the socket alive: the transport answers them, a lobby never sees them.
    /// Shared by the server, the Unity client and single-player, so the two sides can't drift.
    /// </summary>
    public static class MessageTypes
    {
        // Client → server
        public const string Join = "join";
        public const string PickPatron = "pick_patron";
        public const string PickChampion = "pick_champion";
        public const string Buy = "buy";
        public const string Sell = "sell";
        public const string Reroll = "reroll";
        public const string BuyXp = "buy_xp";
        public const string Place = "place";
        public const string Bench = "bench";
        public const string Ready = "ready";
        /// <summary>The cosmetic board (data/boards.json) this player brings: {"id"}. Allowed at any time.</summary>
        public const string SetArena = "set_arena";
        /// <summary>The player's avatar: {"icon","frame","backdrop","title"}. Refused where an account decides the look.</summary>
        public const string SetLook = "set_look";
        public const string Ping = "ping";
        /// <summary>Look at another player's board or fight: {"seat"}, -1 = back to one's own. An eliminated player who sends it stays to watch.</summary>
        public const string Watch = "watch";

        // Items and favors (docs/11-items-and-favors.md, "Protocol")
        public const string Equip = "equip";
        public const string Combine = "combine";
        public const string UseSack = "use_sack";
        public const string PickFavor = "pick_favor";
        public const string RerollFavors = "reroll_favors";
        public const string PickItem = "pick_item";
        public const string ExchangePick = "exchange_pick";
        public const string Lock = "lock";

        // Server → client
        public const string Exchange = "exchange";
        public const string Welcome = "welcome";
        public const string Phase = "phase";
        public const string State = "state";
        public const string Combat = "combat";
        public const string RoundResult = "round_result";
        public const string GameOver = "game_over";
        public const string Ack = "ack";
        public const string Error = "error";
        public const string Pong = "pong";
    }

    public static class Protocol
    {
        /// <summary>Raise this when a client of before can't play with this server any more (messages, or rules it shows from
        /// /data). The platform then asks older clients to update, and gives matches only to hosts of the same version.</summary>
        public const int Version = 2;
        /// <summary>The HTTP header in which a client tells its version when it queues.</summary>
        public const string Header = "X-Pantheon-Protocol";

        /// <summary>Whether a game of this release ("0.8.2") is older than the newest one. One that doesn't say what it is counts as
        /// old; if nobody knows the newest, nothing is.</summary>
        public static bool IsOlder(string? release, string? newest) =>
            System.Version.TryParse(newest, out var now) && !(System.Version.TryParse(release, out var mine) && mine >= now);
    }

    /// <summary>Names for ranges of the online rating, after the game's metals.</summary>
    public static class Ranks
    {
        public const int Start = 1000;
        /// <summary>The lowest rating of each, best last.</summary>
        public static readonly (string id, int from)[] All =
        {
            ("bronze", 0), ("iron", 900), ("steel", 1000), ("mithril", 1100), ("adamant", 1225), ("rune", 1375), ("dragon", 1550),
        };

        public static string Of(int rating)
        {
            string id = All[0].id;
            foreach (var r in All) if (rating >= r.from) id = r.id;
            return id;
        }
    }

    /// <summary>Why the server closed a socket (WebSocket close codes). The client uses them to decide whether to reconnect.</summary>
    public static class CloseCodes
    {
        /// <summary>The match is over; nothing more will come.</summary>
        public const int Finished = 1000;
        /// <summary>The server is going away (shutdown).</summary>
        public const int GoingAway = 1001;
        /// <summary>The first message wasn't a valid join, or the token is wrong, expired or for another match.</summary>
        public const int BadJoin = 4001;
        /// <summary>The same seat was joined from another connection.</summary>
        public const int Replaced = 4002;
        /// <summary>The client read too slowly and its queue ran full. Reconnecting gives it a fresh snapshot.</summary>
        public const int TooSlow = 4003;
        /// <summary>Too many messages.</summary>
        public const int RateLimited = 4004;
        /// <summary>Nothing was heard from the client for too long.</summary>
        public const int Idle = 4005;
        /// <summary>No free seat or connection slot.</summary>
        public const int Full = 4006;
        /// <summary>Joined too often in a short time. Waiting a little helps.</summary>
        public const int TryLater = 4007;

        /// <summary>True if joining again can't help.</summary>
        public static bool IsFinal(int code) => code == Finished || code == BadJoin || code == Replaced || code == RateLimited;
    }

    /// <summary>Ack error codes that don't come from the game's rules (those are <see cref="ActionError"/>).</summary>
    public static class ProtocolErrors
    {
        public const string NotAllowed = "not_allowed";
        public const string UnknownLook = "unknown_look";
    }

    /// <summary>Phases a lobby moves through, as sent in "phase" messages.</summary>
    public static class SessionPhases
    {
        public const string PatronPick = "patron_pick";
        public const string Planning = "planning";
        public const string Combat = "combat";
        public const string Exchange = "exchange";
        public const string Finished = "finished";
    }

    /// <summary>A parsed client message with typed accessors.</summary>
    public sealed class ClientMessage
    {
        private readonly Dictionary<string, object?> _fields;
        public string Type { get; }
        public int? Seq { get; }

        private ClientMessage(Dictionary<string, object?> fields)
        {
            _fields = fields;
            Type = fields.TryGetValue("type", out var t) && t is string s ? s : "";
            Seq = fields.TryGetValue("seq", out var q) && q is long l ? (int)l : (int?)null;
        }

        /// <summary>Parses a message, or returns null if it isn't a JSON object with a type.</summary>
        public static ClientMessage? TryParse(string json)
        {
            try
            {
                if (Json.Parse(json, MaxDepth) is Dictionary<string, object?> o && o.TryGetValue("type", out var t) && t is string)
                    return new ClientMessage(o);
            }
            catch (FormatException) { }
            catch (OverflowException) { } // a number too big for a long
            return null;
        }

        /// <summary>Client messages are nearly flat.</summary>
        private const int MaxDepth = 8;

        public int Int(string key, int fallback = -1) =>
            _fields.TryGetValue(key, out var v) && v is long l && l >= int.MinValue && l <= int.MaxValue ? (int)l : fallback;

        public string? Str(string key) => _fields.TryGetValue(key, out var v) ? v as string : null;

        public bool Bool(string key) => _fields.TryGetValue(key, out var v) && v is bool b && b;
    }

    /// <summary>Builds server → client messages.</summary>
    public static partial class ServerMessages
    {
        public static string Welcome(int seat, string lobbyId, IEnumerable<(int seat, string name, bool bot, PlayerLook look)> seats)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.Welcome).Prop("seat", seat).Prop("lobby", lobbyId).Arr("seats");
            foreach (var s in seats)
            {
                w.Obj().Prop("seat", s.seat).Prop("name", s.name).Prop("bot", s.bot);
                s.look.WriteTo(w);
                w.End();
            }
            return w.End().End().ToString();
        }

        public static string Ack(int? seq, ActionError error) => Ack(seq, error == ActionError.None ? null : ErrorCode(error));

        /// <param name="error">An error code, or null for success.</param>
        public static string Ack(int? seq, string? error)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.Ack);
            if (seq.HasValue) w.Prop("seq", seq.Value);
            w.Prop("ok", error == null);
            if (error != null) w.Prop("error", error);
            return w.End().ToString();
        }

        public static string Error(string message) =>
            new JsonWriter().Obj().Prop("type", MessageTypes.Error).Prop("message", message).End().ToString();

        /// <summary>snake_case error code for an ActionError (e.g. NotEnoughGold → "not_enough_gold").</summary>
        public static string ErrorCode(ActionError e)
        {
            var name = e.ToString();
            var chars = new List<char>();
            for (int i = 0; i < name.Length; i++)
            {
                if (char.IsUpper(name[i]) && i > 0) chars.Add('_');
                chars.Add(char.ToLowerInvariant(name[i]));
            }
            return new string(chars.ToArray());
        }

        /// <param name="round">Overrides the round shown (combat is for the round just played; the game has already moved on).</param>
        public static string Phase(string phase, Game? game, int msLeft, IReadOnlyList<string>? gods = null, RoundRecord? round = null)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.Phase).Prop("phase", phase).Prop("ms_left", msLeft);
            if (round != null)
                w.Prop("round", round.Round).Prop("pve", round.Pve).Prop("boss", round.Boss);
            else if (game != null)
            {
                w.Prop("round", game.RoundName).Prop("stage", game.Stage).Prop("pve", game.IsPveRound);
                if (game.Monsters?.Boss != null && phase == SessionPhases.Planning) // a boss is seen coming
                {
                    w.Prop("boss", game.Monsters.Boss).Prop("boss_hp_pm", game.Monsters.HpPm).Prop("boss_damage_pm", game.Monsters.DamagePm).Arr("foes");
                    foreach (var u in game.Monsters.Units) w.Arr().Value(u.UnitId).Value(u.Star).Value(u.Col).Value(u.Row).End();
                    w.End();
                }
            }
            if (gods != null)
            {
                w.Arr("gods");
                foreach (var g in gods) w.Value(g);
                w.End();
            }
            return w.End().ToString();
        }

        /// <summary>Everything one player may see: their own full state, and everyone's public state.</summary>
        public static string State(Game game, int seat, Func<int, string> nameOf, Func<int, bool> isBot, Func<int, string?> arenaOf, Func<int, PlayerLook> lookOf)
        {
            var p = game.Players[seat];
            var e = game.Econ;
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.State).Prop("round", game.RoundName);
            w.Arr("factions"); // the ones in this game's pool
            foreach (var f in game.ActiveFactions) w.Value(f);
            w.End();
            w.Obj("you")
                .Prop("seat", p.Id).Prop("hp", p.Hp).Prop("gold", p.Gold).Prop("level", p.Level).Prop("xp", p.Xp)
                .Prop("xp_to_next", p.Level < e.MaxLevel ? e.XpToNext[p.Level - 1] : 0)
                .Prop("board_slots", p.BoardSlots).Prop("bench_size", e.BenchSize)
                .Prop("reroll_cost", e.RerollCost).Prop("xp_cost", e.XpCost)
                .Prop("patron", p.Patron).Prop("champion", p.Champion?.Id).Prop("tier", p.Tier).Prop("renown", p.Renown)
                .Prop("win_streak", p.WinStreak).Prop("loss_streak", p.LossStreak)
                .Prop("alive", p.Alive).Prop("placement", p.Placement).Prop("points", p.Points);
            w.Arr("shop");
            foreach (var s in p.Shop) w.Value(s?.Id);
            w.End();
            w.Arr("units");
            foreach (var u in p.Units.OrderBy(u => u.InstanceId))
            {
                w.Obj().Prop("id", u.InstanceId).Prop("unit", u.Def.Id).Prop("star", u.Star).Prop("hero", u.IsHero)
                    .Prop("board", u.OnBoard).Prop("col", u.Col).Prop("row", u.Row).Prop("slot", u.BenchSlot).Prop("item_slots", game.ItemSlots(p, u));
                if (u.IsGuest) w.Prop("guest", true); // campaign: lent by the story
                Items(w, u);
                w.End();
            }
            w.End();
            w.Arr("offer");
            foreach (var d in p.ChampionOffer) w.Value(d);
            w.End();
            w.Arr("slayer_tasks");
            foreach (var l in p.ActiveSlayerTasks) w.Value(l.Id);
            w.End();
            YourItems(w, game, p);
            w.End(); // you

            w.Arr("players");
            foreach (var o in game.Players)
            {
                w.Obj().Prop("seat", o.Id).Prop("name", nameOf(o.Id)).Prop("bot", isBot(o.Id)).Prop("arena", arenaOf(o.Id))
                    .Prop("hp", o.Hp).Prop("level", o.Level)
                    .Prop("patron", o.Id == seat || game.Phase != GamePhase.PatronPick ? o.Patron : null) // nobody sees the others' pick early
                    .Prop("champion", o.Champion?.Id)
                    .Prop("alive", o.Alive).Prop("placement", o.Placement);
                lookOf(o.Id).WriteTo(w);
                w.Arr("board");
                foreach (var u in o.Board.OrderBy(u => u.InstanceId)) w.Arr().Value(u.Def.Id).Value(u.Star).End();
                w.End();
                Scouting(w, game, o);
                w.End();
            }
            w.End();
            return w.End().ToString();
        }

        /// <summary>The combat a player took part in, with the full event log for playback. The fight is shown on the
        /// home player's arena: team 0's owner, or the player's own against creeps.</summary>
        public static string Combat(RoundRecord round, FightRecord f, int seat, Func<int, string?> arenaOf, int elapsedMs = 0)
        {
            bool isA = f.PlayerA == seat;
            int yourTeam = isA ? f.TeamOfA : 1 - f.TeamOfA;
            int opponent = isA ? f.PlayerB : f.PlayerA;
            int home = f.PlayerB < 0 || yourTeam == 0 ? seat : opponent;
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.Combat).Prop("round", round.Round)
                .Prop("your_team", yourTeam).Prop("opponent", opponent).Prop("pve", f.PlayerB < 0).Prop("ghost", f.Ghost && !isA)
                .Prop("ticks", f.Ticks).Prop("arena", arenaOf(home)).Prop("seat", seat).Prop("elapsed_ms", elapsedMs);
            w.Arr("events");
            if (f.Result != null) foreach (var ev in f.Result.Events) w.Raw(ev.ToJson());
            w.End();
            Report(w, f.Result);
            return w.End().ToString();
        }

        public static string RoundResult(RoundRecord r)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.RoundResult).Prop("round", r.Round).Prop("pve", r.Pve);
            w.Arr("fights");
            foreach (var f in r.Fights)
                w.Obj().Prop("a", f.PlayerA).Prop("b", f.PlayerB).Prop("ghost", f.Ghost).Prop("winner", f.Winner)
                    .Prop("damage_a", f.DamageToA).Prop("damage_b", f.DamageToB).End();
            w.End();
            w.Arr("eliminated");
            foreach (var id in r.Eliminated) w.Value(id);
            w.End();
            Loot(w, r);
            return w.End().ToString();
        }

        public static string GameOver(Game game, Func<int, string> nameOf)
        {
            var w = new JsonWriter().Obj().Prop("type", MessageTypes.GameOver).Arr("placements");
            foreach (var p in game.Players.OrderBy(p => p.Placement))
                w.Obj().Prop("seat", p.Id).Prop("name", nameOf(p.Id)).Prop("placement", p.Placement).Prop("patron", p.Patron).Prop("points", p.Points).End();
            return w.End().End().ToString();
        }
    }
}
