using System.Security.Cryptography;
using System.Text;
using Pantheon.Common;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

/// <summary>
/// Gives matches to game hosts (<c>Pantheon.Server --host</c>), each of which runs many at once. The hosts call here
/// (<see cref="Sync"/>), never the other way round: a new host only needs this address and the key, and is used as soon as
/// it reports. After a restart the running matches are known again from the hosts' reports.
/// </summary>
public sealed class HostMatchAllocator : BackgroundService, IMatchAllocator
{
    private sealed class Host
    {
        public HostReport Report = new();
        public DateTimeOffset Seen;
        /// <summary>Set when there is something to pick up, which ends the host's waiting.</summary>
        public TaskCompletionSource Wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Match
    {
        public required string Id;
        public required string HostId;
        public DateTimeOffset Created;
        /// <summary>Sent to the host until it lists the match as running.</summary>
        public MatchConfig? Config;
        public readonly TaskCompletionSource<bool> Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Gets no new matches after this much silence. Hosts report every 4 seconds at least.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(12);
    /// <summary>Its matches are lost after this much. Long enough for a short break of the network, as the matches go on.</summary>
    private static readonly TimeSpan Dead = TimeSpan.FromSeconds(90);

    private readonly PlatformOptions _options;
    private readonly Store _store;
    private readonly PlatformKeys _keys;
    private readonly Metrics _metrics;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly Dictionary<string, Host> _hosts = new();
    private readonly Dictionary<string, Match> _matches = new();
    private readonly object _lock = new();
    private readonly DateTimeOffset _born;
    private bool _orphansDone;

    public HostMatchAllocator(PlatformOptions options, Store store, PlatformKeys keys, Metrics metrics, TimeProvider time, ILogger<HostMatchAllocator> log)
    {
        if (options.HostKey.Length < HostSync.MinKeyLength) throw new InvalidOperationException($"Platform__HostKey must be at least {HostSync.MinKeyLength} random characters");
        _options = options;
        _store = store;
        _keys = keys;
        _metrics = metrics;
        _time = time;
        _log = log;
        _born = time.GetUtcNow();
    }

    public bool Draining { get; set; }
    public int Running { get { lock (_lock) return _matches.Count; } }
    public int Hosts { get { lock (_lock) return _hosts.Values.Count(h => _time.GetUtcNow() - h.Seen < Quiet); } }
    public bool HasCapacity { get { lock (_lock) return !Draining && Best() != null; } }

    public (long memoryBytes, double cpuSeconds) Usage()
    {
        lock (_lock) return (_hosts.Values.Sum(h => h.Report.MemoryBytes), _hosts.Values.Sum(h => h.Report.CpuMs) / 1000.0);
    }

    public bool IsHost(string? key) =>
        key != null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(key)), SHA256.HashData(Encoding.UTF8.GetBytes(_options.HostKey)));

    private int LoadOf(string host) => _matches.Values.Count(m => m.HostId == host);

    /// <summary>The emptiest host with room, by share of its size.</summary>
    private (string id, Host host)? Best()
    {
        var now = _time.GetUtcNow();
        (string, Host)? best = null;
        double least = 1;
        foreach (var (id, h) in _hosts)
        {
            if (h.Report.Draining || h.Report.Protocol != Protocol.Version || now - h.Seen > Quiet || h.Report.MaxMatches <= 0) continue;
            double load = LoadOf(id) / (double)h.Report.MaxMatches;
            if (load < least) (best, least) = ((id, h), load);
        }
        return best;
    }

    public async Task<string> Start(MatchRequest request)
    {
        var match = new Match { Id = request.MatchId, HostId = "", Created = _time.GetUtcNow() };
        string url;
        lock (_lock)
        {
            if (Draining || Best() is not var (id, host)) throw new MatchStartException("no capacity");
            url = host.Report.PublicUrl.Replace("{match}", match.Id);
            match.HostId = id;
            match.Config = new MatchConfig
            {
                MatchId = match.Id, Key = Convert.ToBase64String(_keys.ForMatch(match.Id)),
                Seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)), // must be unpredictable: it decides every shop
                Seats = request.Seats, Lobby = _options.Timings.ToLobbyOptions(), JoinWaitMs = _options.MatchJoinWaitMs, MaxMinutes = _options.MatchMaxMinutes,
            };
            _matches[match.Id] = match;
            host.Wake.TrySetResult();
        }
        try
        {
            _store.CreateMatch(match.Id, request.Seats, request.Ranked, request.Parties);
            _store.SetMatchProcess(match.Id, url, 0, 0, 0);
            if (await Task.WhenAny(match.Started.Task, Task.Delay(_options.MatchStartTimeoutMs)) != match.Started.Task || !match.Started.Task.Result)
                throw new MatchStartException("host " + match.HostId + " didn't start it");
            _metrics.MatchesStarted.Add();
            _log.LogInformation("match {Match} started on {Host} with {Humans} humans", match.Id, match.HostId, request.Seats.Count);
            return url;
        }
        catch (Exception e)
        {
            lock (_lock) _matches.Remove(match.Id);
            _store.FailMatch(match.Id);
            _metrics.MatchesFailed.Add();
            _log.LogError("match {Match} didn't start: {Error}", match.Id, e.Message);
            throw e as MatchStartException ?? new MatchStartException(e.Message);
        }
    }

    /// <summary>A host's report. Answers at once if there is something to do, otherwise after a while.</summary>
    public async Task<HostOrders> Sync(HostReport report, CancellationToken ct)
    {
        Task wake;
        lock (_lock)
        {
            if (Take(report) is { } now) return now;
            wake = _hosts[report.HostId].Wake.Task;
        }
        await Task.WhenAny(wake, Task.Delay(HostSync.WaitMs, ct));
        lock (_lock)
        {
            if (!_hosts.TryGetValue(report.HostId, out var h)) return new HostOrders();
            h.Seen = _time.GetUtcNow();
            return Orders(report) ?? new HostOrders();
        }
    }

    private HostOrders? Take(HostReport report)
    {
        var now = _time.GetUtcNow();
        if (!_hosts.TryGetValue(report.HostId, out var host))
        {
            _hosts[report.HostId] = host = new Host();
            _log.LogInformation("host {Host} is here: up to {Max} matches, {Url}", report.HostId, report.MaxMatches, report.PublicUrl);
            if (report.Protocol != Protocol.Version) _log.LogWarning("host {Host} speaks protocol {Theirs}, not {Ours}: it gets no matches", report.HostId, report.Protocol, Protocol.Version);
        }
        if (report.Draining && !host.Report.Draining) _log.LogInformation("host {Host} is draining {Running} matches", report.HostId, report.Running.Count);
        host.Report = report;
        host.Seen = now;

        foreach (var id in report.Running)
        {
            // Not known after a restart of the platform.
            if (!_matches.TryGetValue(id, out var m)) { _matches[id] = m = new Match { Id = id, HostId = report.HostId, Created = now }; }
            m.Config = null;
            m.Started.TrySetResult(true);
        }
        foreach (var m in _matches.Values.Where(m => m.HostId == report.HostId && m.Config == null && !report.Running.Contains(m.Id)).ToList()) End(m, "ended without a result");
        // A host that stops before it has picked a match up won't play it.
        if (report.Draining) foreach (var m in _matches.Values.Where(m => m.HostId == report.HostId && m.Config != null)) m.Started.TrySetResult(false);
        if (report.Draining && report.Running.Count == 0) host.Seen = now - Quiet;
        return Orders(report);
    }

    private HostOrders? Orders(HostReport report)
    {
        var host = _hosts[report.HostId];
        if (host.Wake.Task.IsCompleted) host.Wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = _time.GetUtcNow() - TimeSpan.FromMinutes(_options.MatchMaxMinutes + 25);
        var orders = new HostOrders();
        foreach (var m in _matches.Values.Where(m => m.HostId == report.HostId))
            if (m.Config != null) orders.Start.Add(m.Config);
            else if (m.Created < late) orders.Stop.Add(m.Id);
        return orders.Start.Count + orders.Stop.Count > 0 ? orders : null;
    }

    /// <summary>The host is done with it. Normally its result has come before.</summary>
    private void End(Match m, string why)
    {
        _matches.Remove(m.Id);
        m.Started.TrySetResult(false);
        if (!_store.FailMatch(m.Id)) return;
        _metrics.MatchesFailed.Add();
        _log.LogError("match {Match} {Why}", m.Id, why);
    }

    /// <summary>Forgets hosts that are gone. Public for tests.</summary>
    public void Check()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            foreach (var (id, h) in _hosts.Where(h => now - h.Value.Seen > Dead).ToList())
            {
                _hosts.Remove(id);
                _log.LogWarning("host {Host} is gone", id);
                foreach (var m in _matches.Values.Where(m => m.HostId == id).ToList()) End(m, "was lost with its host");
            }
            if (_orphansDone || now - _born < Dead) return;
            // By now every living host has reported: what nobody runs didn't survive.
            _orphansDone = true;
            foreach (var stored in _store.RunningMatches().Where(s => !_matches.ContainsKey(s.Id)))
                if (_store.FailMatch(stored.Id)) { _metrics.MatchesFailed.Add(); _log.LogWarning("match {Match} was lost while the platform was away", stored.Id); }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                try { Check(); } catch (Exception e) { _log.LogError(e, "checking the hosts failed"); }
        }
        catch (OperationCanceledException) { }
    }
}
