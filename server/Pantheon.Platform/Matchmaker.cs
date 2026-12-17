using Pantheon.Common;

namespace Pantheon.Platform;

/// <summary>A player's place in the queue, and later the way into their match.</summary>
public sealed class Ticket
{
    public const string Searching = "searching", Ready = "ready", Failed = "failed";

    public string Id = "";
    public string AccountId = "";
    public string Address = "";
    /// <summary>Players with the same group (a party) get into the same match. A player alone is their own group.</summary>
    public string Group = "";
    public int Rating;
    /// <summary>Only the party plays, with bots, at once, and the ranking doesn't change.</summary>
    public bool Private;
    public string Status = Searching;
    /// <summary>Taken out of the queue; its match is being started. The player still sees "searching".</summary>
    public bool Starting;
    /// <summary>How many players it starts with, once it is starting.</summary>
    public int Players;
    public DateTimeOffset Created, LastSeen;
    public string? Url, JoinToken;
}

/// <param name="StartsInMs">Until the match starts if nobody else comes; 0 = it is being started, or waits for a free server.</param>
public sealed record TicketStatus(string Status, int Players, long WaitedMs, string? Url, string? JoinToken, long StartsInMs = 0);

/// <summary>Somebody who queues. The address only matters for the limits.</summary>
public sealed record QueuePlayer(string Account, string Address);

/// <summary>
/// The queue. Whoever has waited longest goes first, with those waiting who are closest to them in rating. A match starts with
/// 8 players, or with whoever is there once the first has waited long enough; bots fill the rest. Parties stay together.
/// It lives in memory: after a restart the client gets unknown_ticket and queues again.
/// </summary>
public sealed class Matchmaker : BackgroundService
{
    public const int SeatsPerMatch = 8;
    /// <summary>Somebody knocked out early may play again while that match goes on, but not endlessly.</summary>
    private const int MaxMatchesPerAccount = 3;
    private static readonly TimeSpan KeepDone = TimeSpan.FromMinutes(2);

    private readonly PlatformOptions _options;
    private readonly Store _store;
    private readonly IMatchAllocator _allocator;
    private readonly PlatformKeys _keys;
    private readonly UpdatePlan _update;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly Dictionary<string, Ticket> _tickets = new();
    /// <summary>Match → where its players came from. Forgotten on a restart, which is fine for a limit.</summary>
    private readonly Dictionary<string, HashSet<string>> _addresses = new();
    private readonly object _lock = new();

    public Matchmaker(PlatformOptions options, Store store, IMatchAllocator allocator, PlatformKeys keys, UpdatePlan update, TimeProvider time, ILogger<Matchmaker> log)
    {
        _options = options;
        _store = store;
        _allocator = allocator;
        _keys = keys;
        _update = update;
        _time = time;
        _log = log;
    }

    public int Queued { get { lock (_lock) return Waiting().Count; } }

    /// <summary>Somebody started searching, found a match or stopped. Called outside the lock.</summary>
    public event Action<string>? Changed;

    /// <summary>The ticket this account is searching with, or null.</summary>
    public string? TicketOf(string account) { lock (_lock) return Searching(account)?.Id; }

    /// <summary>Joins the queue alone. Asking again while waiting gives the same ticket, also one that the party's leader made.</summary>
    public string Join(string account, string address) => Join(new[] { new QueuePlayer(account, address) }, false);

    /// <summary>Queues a party, all or nobody. Returns the first one's ticket.</summary>
    public string Join(IReadOnlyList<QueuePlayer> players, bool isPrivate)
    {
        if (_allocator.Draining || _update.Closed) throw new ApiError(503, "maintenance");
        if (players.Count is < 1 or > SeatsPerMatch) throw new ApiError(400, "bad_request");
        bool busy = players.Any(p => _store.MatchesOf(p.Account).Count >= MaxMatchesPerAccount);
        var ratings = players.Select(p => _store.RatingOf(p.Account)).ToList();
        var running = _store.RunningMatches().Select(m => m.Id).ToHashSet();
        string first;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (players.Count == 1 && !isPrivate && Searching(players[0].Account) is { } mine) { mine.LastSeen = now; return mine.Id; }
            foreach (var match in _addresses.Keys.Where(m => !running.Contains(m)).ToList()) _addresses.Remove(match);
            foreach (var p in players)
            {
                if (_addresses.Values.Count(a => a.Contains(p.Address)) >= _options.MaxMatchesPerAddress) busy = true;
                if (busy) throw new ApiError(409, "too_many_matches");
                if (_tickets.Values.Count(t => t.Status == Ticket.Searching && t.Address == p.Address) >= _options.MaxQueuedPerAddress) throw new ApiError(429, "rate_limited");
            }
            foreach (var p in players) if (Searching(p.Account) is { } old) _tickets.Remove(old.Id); // the party's search replaces their own
            var group = "g" + Store.RandomId();
            var tickets = players.Select((p, i) => new Ticket
            {
                Id = "t" + Store.RandomId(), AccountId = p.Account, Address = p.Address, Group = group, Private = isPrivate, Rating = ratings[i], Created = now, LastSeen = now,
            }).ToList();
            foreach (var t in tickets) _tickets[t.Id] = t;
            first = tickets[0].Id;
        }
        foreach (var p in players) Changed?.Invoke(p.Account);
        return first;
    }

    public TicketStatus Get(string account, string id)
    {
        lock (_lock)
        {
            var t = Find(account, id);
            var now = t.LastSeen = _time.GetUtcNow();
            var waiting = Waiting();
            int players = t.Players > 0 ? t.Players : t.Private ? waiting.Count(w => w.Group == t.Group) : Math.Clamp(waiting.Count(w => !w.Private), 1, SeatsPerMatch);
            var oldest = waiting.Find(w => !w.Private);
            long left = t.Status != Ticket.Searching || t.Starting || t.Private || oldest == null ? 0 : Math.Max(0, _options.QueueWaitMs - (long)(now - oldest.Created).TotalMilliseconds);
            return new TicketStatus(t.Status, players, (long)(now - t.Created).TotalMilliseconds, t.Url, t.JoinToken, left);
        }
    }

    /// <summary>Leaves the queue; a party stops searching together. If the match is being started already, a bot plays the seat
    /// and it doesn't count for this player.</summary>
    public void Leave(string account, string id)
    {
        List<string> gone;
        lock (_lock)
        {
            var t = Find(account, id);
            var group = t.Status == Ticket.Searching && !t.Starting ? _tickets.Values.Where(o => o.Group == t.Group).ToList() : new List<Ticket> { t };
            foreach (var o in group) _tickets.Remove(o.Id);
            gone = group.Select(o => o.AccountId).ToList();
        }
        foreach (var a in gone) Changed?.Invoke(a);
    }

    /// <summary>Ends whatever search this account is in.</summary>
    public void LeaveAny(string account)
    {
        string? id;
        lock (_lock) id = Searching(account) is { Starting: false } t ? t.Id : null;
        if (id == null) return;
        try { Leave(account, id); } catch (ApiError) { } // it has just ended
    }

    /// <summary>The way back into the newest match that is still going, e.g. after the game was restarted. Null if there is none.</summary>
    public TicketStatus? Current(string account)
    {
        foreach (var (match, url, seat) in _store.MatchesOf(account))
            if (url != "") return new TicketStatus(Ticket.Ready, 0, 0, url, NewJoinToken(match, seat, account));
        return null;
    }

    private Ticket? Searching(string account) => _tickets.Values.FirstOrDefault(t => t.AccountId == account && t.Status == Ticket.Searching);

    /// <summary>Somebody else's ticket looks the same as one that doesn't exist.</summary>
    private Ticket Find(string account, string id) =>
        _tickets.TryGetValue(id, out var t) && t.AccountId == account ? t : throw new ApiError(404, "unknown_ticket");

    private List<Ticket> Waiting() => _tickets.Values.Where(t => t.Status == Ticket.Searching && !t.Starting).OrderBy(t => t.Created).ToList();

    /// <summary>Drops tickets nobody asks about any more and starts the matches that are due. Returns their starts.</summary>
    public List<Task> Tick()
    {
        var starts = new List<Task>();
        var dropped = new List<string>();
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            foreach (var t in _tickets.Values.Where(t => !t.Starting).ToList())
                if (now - t.LastSeen > (t.Status == Ticket.Searching ? TimeSpan.FromMilliseconds(_options.QueueTimeoutMs) : KeepDone))
                {
                    _tickets.Remove(t.Id);
                    if (t.Status == Ticket.Searching) dropped.Add(t.AccountId);
                }

            // Too late for a game before the update: they ask again, and are told why.
            if (_update.Closed)
                foreach (var t in Waiting())
                {
                    _tickets.Remove(t.Id);
                    dropped.Add(t.AccountId);
                }

            var groups = Waiting().GroupBy(t => t.Group).Select(g => g.ToList()).ToList(); // oldest first
            foreach (var g in groups.Where(g => g[0].Private).ToList())
            {
                groups.Remove(g);
                if (_allocator.HasCapacity) Begin(g, false);
            }
            while (groups.Count > 0 && _allocator.HasCapacity)
            {
                var match = Pick(groups);
                if (match.Count < SeatsPerMatch && (now - groups[0][0].Created).TotalMilliseconds < _options.QueueWaitMs) break;
                groups.RemoveAll(g => match.Contains(g[0]));
                Begin(match, match.Select(t => t.Group).Distinct().Count() > 1 || match.Count == 1); // a party alone with bots plays for fun
            }

            void Begin(List<Ticket> players, bool ranked)
            {
                foreach (var t in players) { t.Starting = true; t.Players = players.Count; }
                starts.Add(StartMatch(players, ranked));
            }
        }
        foreach (var a in dropped) Changed?.Invoke(a);
        return starts;
    }

    /// <summary>The group that has waited longest, and then whoever is closest in rating and still fits.</summary>
    private static List<Ticket> Pick(List<List<Ticket>> groups)
    {
        var match = new List<Ticket>(groups[0]);
        double rating = groups[0].Average(t => t.Rating);
        foreach (var g in groups.Skip(1).OrderBy(g => Math.Abs(g.Average(t => t.Rating) - rating)).ThenBy(g => g[0].Created))
            if (match.Count + g.Count <= SeatsPerMatch) match.AddRange(g);
        return match;
    }

    private async Task StartMatch(List<Ticket> group, bool ranked)
    {
        var id = "m" + Store.RandomId();
        string? url = null;
        try
        {
            var seats = group.Select((t, i) =>
            {
                var p = _store.GetProfile(t.AccountId) ?? throw new MatchStartException("an account is gone");
                return new MatchSeat(i, p.AccountId, p.Name, p.Look, p.Board);
            }).ToList();
            var together = group.GroupBy(t => t.Group).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            var parties = group.Select(t => together.IndexOf(t.Group) + 1).ToList();
            url = await _allocator.Start(new MatchRequest(id, seats, ranked) { Parties = parties });
        }
        catch (MatchStartException) { } // logged by the allocator; the players are told below
        catch (Exception e) { _log.LogError(e, "starting match {Match} failed", id); }

        lock (_lock)
            for (int i = 0; i < group.Count; i++)
            {
                var t = group[i];
                t.Starting = false;
                t.LastSeen = _time.GetUtcNow();
                t.Status = url != null ? Ticket.Ready : Ticket.Failed;
                if (url == null) continue;
                t.Url = url;
                t.JoinToken = NewJoinToken(id, i, t.AccountId);
                if (i == 0) _addresses[id] = group.Select(x => x.Address).ToHashSet();
            }
        foreach (var t in group) Changed?.Invoke(t.AccountId);
    }

    /// <summary>Good for the whole match, because reconnecting uses it again. Useless for any other match.</summary>
    private string NewJoinToken(string match, int seat, string account) =>
        SignedToken.Create(_keys.ForMatch(match), JoinClaims.Purpose, new JoinClaims(match, seat, account), _time.GetUtcNow().AddMinutes(_options.MatchMaxMinutes + 5));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try { Tick(); }
                catch (Exception e) { _log.LogError(e, "matchmaking failed"); }
            }
        }
        catch (OperationCanceledException) { }
    }
}
