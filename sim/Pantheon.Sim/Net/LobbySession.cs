using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Net
{
    public sealed class LobbyOptions
    {
        public int Seats = 8;
        public int PatronPickMs = 20000;
        public int PlanningMs = 60000;
        public int Stage1PlanningMs = 40000;
        /// <summary>Extra time after the longest combat's playback before the next planning phase.</summary>
        public int CombatGraceMs = 2000;
        /// <summary>Playback speed the server assumes when timing the combat phase (50 = real time at 20 ticks/s).</summary>
        public int MsPerTick = 50;
        /// <summary>How long the game keeps its normal pace for humans who lost their connection. Once every human has been
        /// gone this long, the bots play the rest out at once. 0 = nobody can come back, so there's nothing to wait for.</summary>
        public int ReconnectGraceMs = 0;
        /// <summary>How long an eliminated human has to say whether they want to watch the rest; until then the game isn't rushed to its end.</summary>
        public int WatchDecisionMs = 30000;
        /// <summary>Planning time when only bots are left and somebody watches.</summary>
        public int WatchedPlanningMs = 8000;
        /// <summary>Looks and boards come from accounts: set_look and set_arena are refused.</summary>
        public bool CosmeticsLocked = false;
        /// <summary>Extra planning time in a round that offers a favor.</summary>
        public int FavorMs = 10000;
        /// <summary>Grand Exchange: time for a group with a human in it.</summary>
        public int ExchangeTurnMs = 14000;
        /// <summary>A bot makes its choice between these two times, so it can be followed; a group of bots is done when the slowest is.</summary>
        public int ExchangeBotMinMs = 2500;
        public int ExchangeBotTurnMs = 5500;
    }

    /// <summary>
    /// One lobby, independent of the transport. The WebSocket server and Unity's single-player mode both drive it:
    /// they pass in messages (<see cref="Receive"/>) and the current time (<see cref="Tick"/>), and it calls each seat's
    /// send callback with outgoing JSON. Not thread-safe: the caller serialises access (one lock per lobby).
    /// Empty seats are filled with bots when the lobby starts. While a human is disconnected a bot covers their seat;
    /// <see cref="Reconnect"/> hands it back.
    /// </summary>
    public sealed partial class LobbySession
    {
        private sealed class Seat
        {
            public int Id;
            public string Name = "";
            /// <summary>Belongs to a human, even while a bot covers it.</summary>
            public bool Human;
            /// <summary>A bot is playing it right now.</summary>
            public bool IsBot;
            public Bot? Bot;
            public Action<string>? Send;
            public bool Ready;
            public string? Arena;
            public PlayerLook Look = null!;
            public long AwaySince;
            /// <summary>Set when the player is out: was the human still playing?</summary>
            public bool? Stayed;
            /// <summary>The seat whose board or fight this human looks at; -1 = their own.</summary>
            public int Watching = -1;
            /// <summary>An eliminated human has asked to go on watching, so the game keeps its normal pace.</summary>
            public bool Stays;
            /// <summary>Until when an eliminated human may still decide that.</summary>
            public long DecideBy;
            /// <summary>Fights sent on request in this round.</summary>
            public int FightsSent;
            /// <summary>Grand Exchange: when a bot in this seat makes its choice.</summary>
            public long PicksAt;
        }

        public string Id { get; }
        public Game Game { get; }
        public string Phase { get; private set; } = "waiting";
        public bool Started { get; private set; }
        public bool IsFinished => Phase == SessionPhases.Finished;
        public int HumanCount => _seats.Count(s => !s.IsBot);
        public int OpenSeats => _options.Seats - _seats.Count;

        private readonly GameData _data;
        private readonly LobbyOptions _options;
        private readonly ulong _seed;
        private readonly List<Seat> _seats = new List<Seat>();
        private long _deadline, _combatStart;
        private RoundRecord? _lastRound;

        public LobbySession(string id, GameData data, ulong seed, LobbyOptions? options = null)
        {
            Id = id;
            _data = data;
            _seed = seed;
            _options = options ?? new LobbyOptions();
            Game = new Game(data, seed, _options.Seats);
        }

        /// <summary>Adds a human before the lobby starts. Returns their seat, or -1 if the lobby is full or started.</summary>
        public int AddHuman(string name, Action<string> send, PlayerLook? look = null, string? arena = null)
        {
            int id = ReserveSeat(name, look, arena);
            if (id < 0) return -1;
            _seats[id].IsBot = false;
            _seats[id].Bot = null;
            _seats[id].Send = send;
            return id;
        }

        /// <summary>Keeps a seat for a human who hasn't connected yet. A bot plays it until <see cref="Reconnect"/>.
        /// Returns the seat, or -1 if the lobby is full or started.</summary>
        public int ReserveSeat(string name, PlayerLook? look = null, string? arena = null)
        {
            if (Started || OpenSeats <= 0) return -1;
            int id = _seats.Count;
            _seats.Add(new Seat
            {
                Id = id, Name = name, Human = true, IsBot = true, Bot = CoverBot(id),
                Arena = arena ?? DefaultArena, Look = look ?? PlayerLook.Default(_data.Cosmetics),
            });
            return id;
        }

        /// <summary>Fills empty seats with bots and begins the patron pick.</summary>
        public void Start(long nowMs)
        {
            if (Started) return;
            Started = true;
            while (_seats.Count < _options.Seats)
            {
                int id = _seats.Count;
                _seats.Add(new Seat { Id = id, Name = $"Bot {id + 1}", IsBot = true, Bot = new Bot(id, _seed), Arena = BotArena(id), Look = PlayerLook.ForBot(_data.Cosmetics, id, PublicNumber) });
            }
            foreach (var s in _seats) s.AwaySince = nowMs;
            foreach (var s in Humans) SendWelcome(s);

            foreach (var s in _seats.Where(s => !s.Human)) s.Bot!.PickPatron(Game);
            Phase = SessionPhases.PatronPick;
            _deadline = nowMs + _options.PatronPickMs;
            Broadcast(ServerMessages.Phase(Phase, null, _options.PatronPickMs, _data.PlayableGods()));
        }

        public void Receive(int seatId, string json, long nowMs)
        {
            if (seatId < 0 || seatId >= _seats.Count || _seats[seatId].IsBot) return;
            var seat = _seats[seatId];
            var msg = ClientMessage.TryParse(json);
            if (msg == null) { seat.Send!(ServerMessages.Error("Message must be a JSON object with a \"type\"")); return; }

            if (msg.Type == MessageTypes.Ready)
            {
                seat.Ready = true;
                seat.Send!(ServerMessages.Ack(msg.Seq, ActionError.None));
                Tick(nowMs);
                return;
            }

            if (msg.Type == MessageTypes.Watch)
            {
                seat.Send!(ServerMessages.Ack(msg.Seq, Watch(seat, msg.Int("seat"), nowMs) ? null : ProtocolErrors.NotAllowed));
                return;
            }

            if (_options.CosmeticsLocked && (msg.Type == MessageTypes.SetArena || msg.Type == MessageTypes.SetLook))
            {
                seat.Send!(ServerMessages.Ack(msg.Seq, ProtocolErrors.NotAllowed));
                return;
            }

            if (msg.Type == MessageTypes.SetLook)
            {
                var look = PlayerLook.From(msg);
                bool known = look.IsKnown(_data.Cosmetics);
                if (known) seat.Look = look;
                seat.Send!(ServerMessages.Ack(msg.Seq, known ? null : ProtocolErrors.UnknownLook));
                return;
            }

            if (msg.Type == MessageTypes.SetArena)
            {
                // Cosmetic only. Ownership isn't checked: without a platform, unlocks live in the player's own profile.
                var arena = msg.Str("id") ?? "";
                bool known = _data.Boards.Find(arena) != null;
                if (known) seat.Arena = arena;
                seat.Send!(ServerMessages.Ack(msg.Seq, known ? ActionError.None : ActionError.UnknownArena));
                return;
            }

            ActionError result;
            switch (msg.Type)
            {
                case MessageTypes.PickPatron:
                    result = Game.PickPatron(seatId, msg.Str("god") ?? "");
                    break;
                case MessageTypes.PickChampion: result = Planning(() => Game.PickChampion(seatId, msg.Str("id") ?? "")); break;
                case MessageTypes.Buy: result = Shopping(() => Game.Buy(seatId, msg.Int("slot"))); break;
                case MessageTypes.Sell: result = Shopping(() => Game.Sell(seatId, msg.Int("unit"))); break;
                case MessageTypes.Reroll: result = Shopping(() => Game.Reroll(seatId)); break;
                case MessageTypes.BuyXp: result = Shopping(() => Game.BuyXp(seatId)); break;
                case MessageTypes.Place: result = Planning(() => Game.PlaceOnBoard(seatId, msg.Int("unit"), msg.Int("col"), msg.Int("row"))); break;
                case MessageTypes.Bench: result = Shopping(() => Game.MoveToBench(seatId, msg.Int("unit"), msg.Int("slot"))); break;
                default:
                    var item = ReceiveItems(seatId, msg, nowMs);
                    if (item != null) { result = item.Value; break; }
                    seat.Send!(ServerMessages.Error($"Unknown message type '{msg.Type}'"));
                    return;
            }
            seat.Send!(ServerMessages.Ack(msg.Seq, result));
            if (result == ActionError.None && Game.Phase == GamePhase.Planning)
            {
                SendState(seat);
                foreach (var s in Humans) if (s.Watching == seatId && s != seat) SendState(s); // they see the board change
            }
            Tick(nowMs);
        }

        /// <summary>A human's connection is gone: a bot covers their seat. It acts only when a phase ends, so a short drop
        /// costs the player nothing.</summary>
        public void Disconnect(int seatId, long nowMs = 0)
        {
            if (seatId < 0 || seatId >= _seats.Count || _seats[seatId].IsBot) return;
            var seat = _seats[seatId];
            seat.IsBot = true;
            seat.Send = null;
            seat.Bot = CoverBot(seatId);
            seat.AwaySince = nowMs;
        }

        /// <summary>A human is back, or connected for the first time to a reserved seat: they get their seat and everything
        /// they need to carry on. Replaces the seat's connection if it still had one. False if the seat isn't a human's.</summary>
        public bool Reconnect(int seatId, Action<string> send, long nowMs)
        {
            if (seatId < 0 || seatId >= _seats.Count || !_seats[seatId].Human) return false;
            var seat = _seats[seatId];
            seat.IsBot = false;
            seat.Bot = null;
            seat.Ready = false;
            seat.Send = send;
            if (!Started) return true; // Start sends the welcome

            SendWelcome(seat);
            int left = (int)Math.Max(0, _deadline - nowMs);
            switch (Phase)
            {
                case SessionPhases.PatronPick:
                    send(ServerMessages.Phase(Phase, null, left, _data.PlayableGods()));
                    SendState(seat); // shows whether the patron is picked already
                    break;
                case SessionPhases.Planning:
                    send(ServerMessages.Phase(Phase, Game, left));
                    SendState(seat);
                    break;
                case SessionPhases.Exchange:
                    send(ServerMessages.Phase(Phase, Game, left));
                    SendState(seat);
                    send(ServerMessages.Exchange(Game.Exchange!, false, left));
                    break;
                case SessionPhases.Combat:
                    send(ServerMessages.Phase(Phase, Game, left, round: _lastRound));
                    SendState(seat);
                    SendCombat(seat, nowMs);
                    break;
                case SessionPhases.Finished:
                    send(ServerMessages.Phase(Phase, Game, 0));
                    SendState(seat);
                    send(ServerMessages.GameOver(Game, NameOf));
                    break;
            }
            return true;
        }

        /// <summary>True if the human of this seat was still playing when they were eliminated or the game ended, or had
        /// been gone for less than the reconnect grace. False for bots and for players who left.</summary>
        public bool StayedToTheEnd(int seatId) => _seats[seatId].Stayed == true;

        /// <summary>Advances phases when their deadline passes or every human still playing is ready.</summary>
        public void Tick(long nowMs)
        {
            // Loops so that a bots-only lobby (all humans gone or eliminated) runs to the end at once.
            for (int guard = 0; guard < 1000 && Started && !IsFinished; guard++)
            {
                if (Phase == SessionPhases.Exchange && BotPicks(nowMs)) continue;
                if (nowMs < _deadline && !EveryoneIsDone(nowMs)) return;

                switch (Phase)
                {
                    case SessionPhases.PatronPick:
                        foreach (var s in CoveredSeats) if (Game.Players[s.Id].Patron == null) s.Bot!.PickPatron(Game);
                        Game.StartGame();
                        BeginPlanning(nowMs);
                        break;
                    case SessionPhases.Planning:
                        EndPlanning(nowMs);
                        break;
                    case SessionPhases.Combat:
                        if (Game.Phase == GamePhase.Finished)
                        {
                            Phase = SessionPhases.Finished;
                            Broadcast(ServerMessages.Phase(Phase, Game, 0));
                            Broadcast(ServerMessages.GameOver(Game, NameOf));
                        }
                        else
                        {
                            Game.NextRound(); // only now: the fresh shop belongs to the planning phase
                            if (!BeginExchange(nowMs)) BeginPlanning(nowMs);
                        }
                        break;
                    case SessionPhases.Exchange:
                        EndExchangeTurn(nowMs);
                        break;
                }
            }
        }

        private void BeginPlanning(long nowMs)
        {
            Phase = SessionPhases.Planning;
            Game.BoardLocked = false;
            int ms = Game.Stage == 1 ? _options.Stage1PlanningMs : _options.PlanningMs;
            if (Game.AlivePlayers.Any(p => p.FavorOffer.Count > 0)) ms += _options.FavorMs;
            if (!ActiveHumans().Any() && Humans.Any()) ms = Math.Min(ms, _options.WatchedPlanningMs); // only bots left to wait for
            _deadline = nowMs + ms;
            foreach (var s in _seats) { s.Ready = false; s.FightsSent = 0; }
            foreach (var s in _seats.Where(s => !s.Human)) s.Bot!.Plan(Game);
            Broadcast(ServerMessages.Phase(Phase, Game, ms));
            foreach (var s in Humans) SendState(s);
        }

        private void EndPlanning(long nowMs)
        {
            foreach (var s in CoveredSeats) s.Bot!.Plan(Game); // as late as possible: the human may have come back
            var record = Game.Fight();
            _lastRound = record;
            foreach (var s in _seats)
                if (s.Stayed == null && Game.Players[s.Id].Placement > 0)
                    s.Stayed = s.Human && (!s.IsBot || nowMs - s.AwaySince < _options.ReconnectGraceMs);
            int maxTicks = record.Fights.Count == 0 ? 0 : record.Fights.Max(f => f.Ticks);
            int ms = maxTicks * _options.MsPerTick + _options.CombatGraceMs;
            Phase = SessionPhases.Combat;
            Game.BoardLocked = true;
            _combatStart = nowMs;
            _deadline = nowMs + ms;
            foreach (var s in _seats)
            {
                s.Ready = false;
                if (record.Eliminated.Contains(s.Id)) s.DecideBy = _deadline + _options.WatchDecisionMs;
                if (Game.Players[s.Id].Alive) s.Watching = -1; // everyone is back at their own fight
            }

            Broadcast(ServerMessages.Phase(Phase, Game, ms, round: record));
            foreach (var s in Humans) SendCombat(s, nowMs);
            Broadcast(ServerMessages.RoundResult(record));
            foreach (var s in Humans) SendState(s);
        }

        // ---------------- helpers ----------------

        private IEnumerable<Seat> Humans => _seats.Where(s => !s.IsBot && s.Send != null);

        /// <summary>Humans who are still in the game (eliminated humans may watch but don't hold up phases).</summary>
        private IEnumerable<Seat> ActiveHumans() =>
            Humans.Where(s => Game.Phase == GamePhase.PatronPick || Game.Players[s.Id].Alive);

        /// <summary>Humans' seats that a bot is playing for now.</summary>
        private IEnumerable<Seat> CoveredSeats => _seats.Where(s => s.Human && s.IsBot);

        /// <summary>Nobody needs the rest of this phase: every human still playing is ready, or there are none left and
        /// none who may still come back.</summary>
        private bool EveryoneIsDone(long nowMs)
        {
            var active = ActiveHumans().ToList();
            if (active.Count == 0)
                return !Humans.Any(s => s.Stays || nowMs < s.DecideBy) && !CoveredSeats.Any(s => nowMs - s.AwaySince < _options.ReconnectGraceMs && (Game.Phase == GamePhase.PatronPick || Game.Players[s.Id].Alive));
            if (Phase == SessionPhases.PatronPick) return active.All(s => Game.Players[s.Id].Patron != null);
            if (Phase == SessionPhases.Exchange) return false; // everyone has their turn
            return active.All(s => s.Ready);
        }

        private ActionError Planning(Func<ActionError> action) =>
            Phase == SessionPhases.Planning ? action() : ActionError.WrongPhase;

        /// <summary>The shop and the bench also work while a fight is shown: it is still this round's shop, the next one comes when
        /// planning begins. Game.BoardLocked keeps the fielded units out of it.</summary>
        private ActionError Shopping(Func<ActionError> action) =>
            Phase == SessionPhases.Planning || Phase == SessionPhases.Combat ? action() : ActionError.WrongPhase;

        private void SendWelcome(Seat seat) =>
            seat.Send!(ServerMessages.Welcome(seat.Id, Id, _seats.Select(s => (s.Id, NameOf(s.Id), s.IsBot, s.Look))));

        private void SendState(Seat s) => s.Send!(ServerMessages.State(Game, s.Id, NameOf, IsBot, ArenaOf, id => _seats[id].Look));

        /// <summary>The bot that covers a human's seat.</summary>
        private Bot CoverBot(int seat) => new Bot(seat, _seed ^ 0x5EA7UL);

        private void Broadcast(string message)
        {
            foreach (var s in Humans) s.Send!(message);
        }

        private string NameOf(int seat) => seat >= 0 && seat < _seats.Count ? _seats[seat].Name + (_seats[seat].Human && _seats[seat].IsBot ? " (bot)" : "") : "";
        private string? ArenaOf(int seat) => seat >= 0 && seat < _seats.Count ? _seats[seat].Arena : DefaultArena;
        private string? DefaultArena => _data.Boards.Boards.FirstOrDefault(b => b.Price == 0)?.Id;

        /// <summary>Picks what bots wear and bring. Made from the lobby's id, which everyone knows, and not from the seed: whoever
        /// works that out knows every shop and opponent to come.</summary>
        private ulong PublicNumber => Id.Aggregate(14695981039346656037UL, (hash, c) => unchecked((hash ^ c) * 1099511628211UL)); // FNV-1a

        /// <summary>Bots bring a board each, from their seat and the lobby's id.</summary>
        private string? BotArena(int seat)
        {
            var boards = _data.Boards.Boards.Where(b => b.Source == "").ToList();
            return boards.Count == 0 ? null : boards[(int)((PublicNumber + (ulong)seat * 3) % (ulong)boards.Count)].Id;
        }

        private bool IsBot(int seat) => seat >= 0 && seat < _seats.Count && _seats[seat].IsBot;
    }
}
