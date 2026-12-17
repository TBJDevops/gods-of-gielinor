using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Net
{
    // Items, favors, the shop lock and the Grand Exchange phase. Messages: docs/11-items-and-favors.md, "Protocol".
    public sealed partial class LobbySession
    {
        /// <summary>Handles the messages about items and favors. Null if it isn't one of them.</summary>
        private ActionError? ReceiveItems(int seatId, ClientMessage msg, long nowMs)
        {
            switch (msg.Type)
            {
                // Also while a fight is shown: Game.BoardLocked then keeps the fielded units out of it.
                case MessageTypes.Equip: return AnyTime(() => Game.Equip(seatId, msg.Int("item"), msg.Int("unit")));
                case MessageTypes.Combine: return AnyTime(() => Game.Combine(seatId, msg.Int("a"), msg.Int("b")));
                case MessageTypes.UseSack: return AnyTime(() => Game.UseSack(seatId, msg.Int("unit")));

                case MessageTypes.PickFavor: return Planning(() => Game.PickFavor(seatId, msg.Str("id") ?? ""));
                case MessageTypes.RerollFavors: return Planning(() => Game.RerollFavors(seatId));
                case MessageTypes.PickItem: return Planning(() => Game.PickItem(seatId, msg.Str("id") ?? ""));
                case MessageTypes.Lock: return Shopping(() => Game.LockShop(seatId, msg.Bool("locked")));

                case MessageTypes.ExchangePick:
                    if (Phase != SessionPhases.Exchange || Game.Exchange == null) return ActionError.WrongPhase;
                    int turn = Game.Exchange.Turn;
                    var result = Game.PickExchange(seatId, msg.Int("slot"));
                    if (result != ActionError.None) return result;
                    if (Game.Exchange == null || Game.Exchange.Turn != turn) NextExchangeTurn(nowMs);
                    else BroadcastExchange(nowMs);
                    return result;

                default: return null;
            }
        }

        private ActionError AnyTime(System.Func<ActionError> action) =>
            Phase == SessionPhases.Planning || Phase == SessionPhases.Combat || Phase == SessionPhases.Exchange ? action() : ActionError.WrongPhase;

        /// <summary>The Grand Exchange comes before the planning of its round. False if it isn't open.</summary>
        private bool BeginExchange(long nowMs)
        {
            if (Game.Exchange == null) return false;
            Phase = SessionPhases.Exchange;
            foreach (var s in _seats) s.Ready = false;
            foreach (var s in Humans) SendState(s);
            StartExchangeTurn(nowMs);
            return true;
        }

        private void StartExchangeTurn(long nowMs)
        {
            var waiting = Game.Exchange!.Waiting;
            bool human = waiting.Any(id => !_seats[id].IsBot);
            int last = human ? System.Math.Min(_options.ExchangeBotTurnMs, _options.ExchangeTurnMs / 2) : _options.ExchangeBotTurnMs;
            int first = System.Math.Min(_options.ExchangeBotMinMs, last);
            int ms = human ? _options.ExchangeTurnMs : last;
            _deadline = nowMs + ms;
            foreach (int id in waiting) // a human who leaves now isn't replaced before their time is up
                _seats[id].PicksAt = _seats[id].IsBot ? nowMs + first + (int)((PublicNumber / 7 + (ulong)(id * 977 + Game.RoundNumber * 613)) % (ulong)(last - first + 1)) : _deadline;
            Broadcast(ServerMessages.Phase(Phase, Game, ms));
            BroadcastExchange(nowMs);
        }

        /// <summary>Time is up: bots make their choice now, humans who didn't get a random offer.</summary>
        private void EndExchangeTurn(long nowMs)
        {
            int turn = Game.Exchange!.Turn;
            BotsPick(Game.Exchange.Waiting);
            if (Game.Exchange != null && Game.Exchange.Turn == turn) Game.EndExchangeTurn();
            NextExchangeTurn(nowMs);
        }

        private void NextExchangeTurn(long nowMs)
        {
            foreach (var s in Humans) SendState(s);
            if (Game.Exchange != null) { StartExchangeTurn(nowMs); return; }
            BroadcastExchange(nowMs);
            BeginPlanning(nowMs);
        }

        /// <summary>Bots whose moment has come make their choice. True if that ended the turn.</summary>
        private bool BotPicks(long nowMs)
        {
            var ex = Game.Exchange!;
            int turn = ex.Turn;
            bool picked = false;
            foreach (int id in ex.Waiting)
            {
                if (!_seats[id].IsBot || nowMs < _seats[id].PicksAt) continue;
                _seats[id].Bot!.PickFromExchange(Game);
                picked = true;
            }
            if (Game.Exchange == null || Game.Exchange.Turn != turn) { NextExchangeTurn(nowMs); return true; }
            if (picked) BroadcastExchange(nowMs);
            return false;
        }

        private void BotsPick(List<int> seats)
        {
            foreach (int id in seats) if (_seats[id].IsBot) _seats[id].Bot!.PickFromExchange(Game);
        }

        private void BroadcastExchange(long nowMs) =>
            Broadcast(ServerMessages.Exchange(Game.Exchange ?? Game.LastExchange!, Game.Exchange == null, (int)System.Math.Max(0, _deadline - nowMs)));
    }
}
