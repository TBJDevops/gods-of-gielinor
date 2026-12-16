using System.Diagnostics;
using Pantheon.Common;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server;

/// <summary>
/// The one match of a server started by the platform. Seats belong to accounts; a join token proves which one.
/// Joining again with the same token takes the seat back (reconnect), from a bot or from an older connection.
/// </summary>
public sealed class MatchHost : IDisposable
{
    /// <summary>A player may join this often at once, and once every 2 seconds after that.</summary>
    public const int JoinBurst = 10;

    private readonly MatchConfig _config;
    private readonly byte[] _key;
    private readonly ILogger _log;
    private readonly LobbySession _session;
    private readonly GameSocket?[] _sockets;
    private readonly bool[] _joined;
    private readonly TokenBucket[] _joins;
    private readonly object _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Timer _timer;
    private readonly TaskCompletionSource<MatchResult> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _lastTick;

    public MatchHost(GameData data, MatchConfig config, ILogger<MatchHost> log)
    {
        _config = config;
        _log = log;
        _key = Convert.FromBase64String(config.Key);
        config.Lobby.CosmeticsLocked = true;
        _session = new LobbySession(config.MatchId, data, config.Seed, config.Lobby);
        for (int i = 0; i < config.Seats.Count; i++)
        {
            var s = config.Seats[i];
            if (s.Seat != i || _session.ReserveSeat(s.Name, s.Look, s.Board) != i) throw new ArgumentException("Seats must be numbered from 0 and fit the lobby");
        }
        _sockets = new GameSocket?[config.Seats.Count];
        _joined = new bool[config.Seats.Count];
        _joins = config.Seats.Select(_ => new TokenBucket(0.5, JoinBurst, Now)).ToArray();
        _timer = new Timer(_ => Tick(), null, 100, 100);
    }

    /// <summary>The result, once the game is over. Fails if the game itself broke.</summary>
    public Task<MatchResult> Finished => _finished.Task;

    /// <summary>False if the game loop has stopped moving; the platform then ends this process.</summary>
    public bool IsHealthy => _clock.ElapsedMilliseconds - Volatile.Read(ref _lastTick) < 20000;

    public string Phase => _session.Phase;
    public int Connected => _sockets.Count(s => s != null);

    public IGameSeat? Join(ClientMessage join, GameSocket socket)
    {
        var claims = SignedToken.TryRead<JoinClaims>(_key, JoinClaims.Purpose, join.Str("token"), DateTimeOffset.UtcNow);
        if (claims == null || claims.Match != _config.MatchId || claims.Seat < 0 || claims.Seat >= _sockets.Length
            || _config.Seats[claims.Seat].AccountId != claims.Account)
        {
            socket.Close(CloseCodes.BadJoin, "bad token");
            return null;
        }
        lock (_lock)
        {
            int seat = claims.Seat;
            // Every join is answered with the whole state and the current fight.
            if (!_joins[seat].TryTake(Now)) { socket.Close(CloseCodes.TryLater, "joined too often"); return null; }
            _sockets[seat]?.Close(CloseCodes.Replaced, "joined from another connection", dropQueue: true);
            _sockets[seat] = socket;
            _log.LogInformation("match {Match}: seat {Seat} {What}", _config.MatchId, seat, _joined[seat] ? "reconnected" : "joined");
            _joined[seat] = true;
            _session.Reconnect(seat, socket.Send, Now);
            return new Seat(this, seat, socket);
        }
    }

    private long Now => _clock.ElapsedMilliseconds;

    private sealed class Seat : IGameSeat
    {
        private readonly MatchHost _host;
        private readonly int _seat;
        private readonly GameSocket _socket;
        public Seat(MatchHost host, int seat, GameSocket socket) { _host = host; _seat = seat; _socket = socket; }

        public void Receive(string json)
        {
            lock (_host._lock)
            {
                if (_host._sockets[_seat] != _socket) return; // replaced by a newer connection
                _host._session.Receive(_seat, json, _host.Now);
                _host.CheckFinished();
            }
        }

        public void Leave()
        {
            lock (_host._lock)
            {
                if (_host._sockets[_seat] != _socket) return;
                _host._sockets[_seat] = null;
                _host._log.LogInformation("match {Match}: seat {Seat} disconnected", _host._config.MatchId, _seat);
                _host._session.Disconnect(_seat, _host.Now);
            }
        }
    }

    private void Tick()
    {
        if (!Monitor.TryEnter(_lock)) return; // a message is being handled, or the last tick is still running
        try
        {
            if (_finished.Task.IsCompleted) return;
            if (!_session.Started)
            {
                bool waited = Now >= _config.JoinWaitMs;
                if (waited && _joined.All(j => !j))
                {
                    _log.LogInformation("match {Match}: nobody joined", _config.MatchId);
                    _finished.TrySetResult(Result());
                    return;
                }
                if (waited || _joined.All(j => j)) _session.Start(Now);
            }
            else _session.Tick(Now);
            CheckFinished();
        }
        catch (Exception e) { _finished.TrySetException(e); }
        finally
        {
            Volatile.Write(ref _lastTick, Now);
            Monitor.Exit(_lock);
        }
    }

    private void CheckFinished()
    {
        if (_session.IsFinished) _finished.TrySetResult(Result());
    }

    private MatchResult Result() => new(_config.MatchId, _config.Seats.Select((s, i) =>
    {
        var p = _session.Game.Players[i];
        return new SeatResult(i, s.AccountId, p.Placement, p.Patron, p.Champion?.Id, p.Points, _joined[i], _session.StayedToTheEnd(i));
    }).ToList());

    public void CloseAll(int code, string reason)
    {
        lock (_lock) foreach (var s in _sockets) s?.Close(code, reason);
    }

    public void Dispose() => _timer.Dispose();
}
