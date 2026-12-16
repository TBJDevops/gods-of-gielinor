using System.Linq;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Net
{
    /// <summary>Visiting other players: their board while planning, their fight during combat. Eliminated humans may stay
    /// for the rest of the game this way.</summary>
    public sealed partial class LobbySession
    {
        /// <summary>A fight is a long message; nobody needs to open more of them in one round.</summary>
        private const int MaxFightsPerRound = 24;

        private bool Watch(Seat seat, int target, long nowMs)
        {
            if (Phase == SessionPhases.PatronPick || Phase == SessionPhases.Finished || !Started) return false;
            if (target < 0 || target == seat.Id) target = -1;
            else if (target >= _seats.Count || !WasInRound(target)) return false;
            if (Phase == SessionPhases.Combat && ++seat.FightsSent > MaxFightsPerRound) return false;
            seat.Watching = target;
            if (!Game.Players[seat.Id].Alive) seat.Stays = true;
            if (Phase == SessionPhases.Combat) SendCombat(seat, nowMs);
            else SendState(seat);
            return true;
        }

        private bool WasInRound(int seat) => Game.Players[seat].Alive || Phase == SessionPhases.Combat && FightOf(seat) != null;

        private FightRecord? FightOf(int seat) => _lastRound?.Fights.FirstOrDefault(f => f.PlayerA == seat || (f.PlayerB == seat && !f.Ghost));

        /// <summary>The fight a human looks at: the one they asked for, else their own, else (eliminated) that of the healthiest player.</summary>
        private void SendCombat(Seat s, long nowMs)
        {
            int seat = s.Watching >= 0 && FightOf(s.Watching) != null ? s.Watching : s.Id;
            if (FightOf(seat) == null && s.Stays)
                seat = Game.AlivePlayers.OrderByDescending(p => p.Hp).ThenBy(p => p.Id).Select(p => p.Id).DefaultIfEmpty(seat).First();
            var fight = FightOf(seat);
            if (fight != null) s.Send!(ServerMessages.Combat(_lastRound!, fight, seat, ArenaOf, (int)(nowMs - _combatStart)));
        }
    }
}
