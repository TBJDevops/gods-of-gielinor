using System.Diagnostics;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server;

public sealed class ServerOptions
{
    public int Port = 5080;
    public string? DataDir;
    /// <summary>How long a lobby waits for more humans before bots fill the empty seats.</summary>
    public int FillWaitMs = 15000;
    public int TickMs = 100;
    public int MaxLobbies = 200;
    public LobbyOptions Lobby = new();
    public SocketLimits Limits = new();
}

/// <summary>
/// Owns every lobby of a server without a platform (local play and testing; see docs/09-hosting.md). Humans join the newest open lobby (or a private one with <c>solo</c>);
/// a background loop ticks lobbies, starts them when full or when the fill wait runs out, and drops finished ones.
/// Each lobby has its own lock: the socket handlers and the tick loop never touch a lobby at the same time.
/// </summary>
public sealed class LobbyManager : IDisposable
{
    internal sealed class Entry
    {
        public required LobbySession Session;
        public readonly object Lock = new();
        public long FillDeadline;
    }

    private readonly GameData _data;
    private readonly ServerOptions _options;
    private readonly List<Entry> _lobbies = new();
    private readonly object _listLock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Timer _timer;
    private readonly ILogger _log;
    private int _nextLobby = 1;
    private int _ticking;

    public LobbyManager(GameData data, ServerOptions options, ILogger<LobbyManager> log)
    {
        _data = data;
        _log = log;
        _options = options;
        _timer = new Timer(_ => TickAll(), null, options.TickMs, options.TickMs);
    }

    public long Now => _clock.ElapsedMilliseconds;

    public int LobbyCount { get { lock (_listLock) return _lobbies.Count; } }

    /// <summary>A joined human: send messages with <see cref="Receive"/>, and call <see cref="Leave"/> on disconnect.</summary>
    public sealed class Ticket : IGameSeat
    {
        internal Ticket(LobbyManager owner, Entry entry, int seat) { Owner = owner; Entry = entry; Seat = seat; }
        internal readonly LobbyManager Owner;
        internal readonly Entry Entry;
        public readonly int Seat;
        public string LobbyId => Entry.Session.Id;
        public void Receive(string json) => Owner.Receive(this, json);
        public void Leave() => Owner.Leave(this);
    }

    /// <summary>Null if the server is full.</summary>
    public Ticket? Join(string name, bool solo, Action<string> send)
    {
        lock (_listLock)
        {
            Entry? entry = null;
            if (!solo)
                entry = _lobbies.LastOrDefault(e => { lock (e.Lock) return !e.Session.Started && e.Session.OpenSeats > 0 && e.FillDeadline > 0; });
            if (entry == null)
            {
                if (_lobbies.Count >= _options.MaxLobbies) return null;
                var seed = (ulong)Random.Shared.NextInt64(1, long.MaxValue); // the server picks seeds; the sim itself only uses them
                entry = new Entry
                {
                    Session = new LobbySession($"L{_nextLobby++}", _data, seed, _options.Lobby),
                    FillDeadline = solo ? 0 : Now + _options.FillWaitMs,
                };
                _lobbies.Add(entry);
            }
            lock (entry.Lock)
            {
                int seat = entry.Session.AddHuman(name, send);
                if (solo || entry.Session.OpenSeats == 0) entry.Session.Start(Now);
                return new Ticket(this, entry, seat);
            }
        }
    }

    private void Receive(Ticket t, string json)
    {
        lock (t.Entry.Lock) t.Entry.Session.Receive(t.Seat, json, Now);
    }

    private void Leave(Ticket t)
    {
        lock (t.Entry.Lock) t.Entry.Session.Disconnect(t.Seat, Now);
    }

    private void TickAll()
    {
        if (Interlocked.Exchange(ref _ticking, 1) == 1) return; // the last tick is still running
        try { TickLobbies(); }
        finally { Volatile.Write(ref _ticking, 0); }
    }

    private void TickLobbies()
    {
        Entry[] entries;
        lock (_listLock) entries = _lobbies.ToArray();
        long now = Now;
        var done = new List<Entry>();
        foreach (var e in entries)
        {
            try
            {
                lock (e.Lock)
                {
                    var s = e.Session;
                    if (!s.Started)
                    {
                        if (s.HumanCount == 0) done.Add(e);                 // everyone left before it began
                        else if (now >= e.FillDeadline) s.Start(now);      // bots take the empty seats
                    }
                    else
                    {
                        s.Tick(now);
                        if (s.IsFinished) done.Add(e);
                    }
                }
            }
            catch (Exception ex)
            {
                // One broken lobby must not stop the others.
                _log.LogError(ex, "lobby {Lobby} failed", e.Session.Id);
                done.Add(e);
            }
        }
        if (done.Count > 0)
            lock (_listLock) foreach (var e in done) _lobbies.Remove(e);
    }

    public void Dispose() => _timer.Dispose();
}
