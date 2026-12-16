using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Pantheon.Common;

namespace Pantheon.Platform;

/// <summary>A match to start. Its players are already chosen; bots take the seats that are left.</summary>
/// <param name="Ranked">False: the result changes nobody's rating.</param>
public sealed record MatchRequest(string MatchId, List<MatchSeat> Seats, bool Ranked = true)
{
    /// <summary>For each seat a number that friends who came together share; 0 = alone.</summary>
    public IReadOnlyList<int>? Parties { get; init; }
}

/// <summary>Starts match servers somewhere. Today that is a process on this machine; see "Growing" in docs/09-hosting.md.</summary>
public interface IMatchAllocator
{
    /// <summary>False when full or draining: players keep waiting in the queue.</summary>
    bool HasCapacity { get; }
    int Running { get; }
    /// <summary>No new matches, e.g. before maintenance.</summary>
    bool Draining { get; set; }
    /// <summary>Memory and processor time of the matches running now, all together.</summary>
    (long memoryBytes, double cpuSeconds) Usage();

    /// <summary>Starts a match and waits until players can join. Returns the address to give them.
    /// Throws <see cref="MatchStartException"/> if it didn't work out; nothing is left behind then.</summary>
    Task<string> Start(MatchRequest request);
}

public sealed class MatchStartException : Exception
{
    public MatchStartException(string message) : base(message) { }
}

/// <summary>
/// One Pantheon.Server process per match, on a free port from the configured range. Each process gets its config and its
/// own key on standard input. Watches every process: ends those that hang or take too long, and marks a match as failed
/// when its process is gone without a result. After a restart it takes over the matches that are still running.
/// </summary>
public sealed class ProcessMatchAllocator : IMatchAllocator, IHostedService
{
    private const int MissedChecksAllowed = 3;
    /// <summary>The match server's exit code for "couldn't listen on the port" (see MatchApp).</summary>
    private const int PortTakenExitCode = 3;

    private sealed class Match
    {
        public required string Id;
        public int Port;
        public Process? Process;
        public DateTimeOffset Deadline;
    }

    private readonly PlatformOptions _options;
    private readonly Store _store;
    private readonly PlatformKeys _keys;
    private readonly Metrics _metrics;
    private readonly ILogger _log;
    private readonly string _server, _dataDir;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly ConcurrentDictionary<string, Match> _matches = new();
    private readonly ConcurrentDictionary<string, Task> _watching = new();
    private readonly object _lock = new();
    private readonly CancellationTokenSource _stopping = new();
    private int _starting;

    public ProcessMatchAllocator(PlatformOptions options, GameFiles files, Store store, PlatformKeys keys, Metrics metrics, ILogger<ProcessMatchAllocator> log)
    {
        _options = options;
        _store = store;
        _keys = keys;
        _metrics = metrics;
        _log = log;
        _dataDir = files.DataDir;
        _server = FindServer(options.MatchServerPath);
    }

    public bool Draining { get; set; }
    public int Running => _matches.Count;
    public bool HasCapacity => !Draining && !_stopping.IsCancellationRequested && _matches.Count < _options.MaxMatches;

    public (long memoryBytes, double cpuSeconds) Usage()
    {
        long memory = 0;
        double cpu = 0;
        foreach (var match in _matches.Values)
        {
            try
            {
                match.Process?.Refresh();
                memory += match.Process?.WorkingSet64 ?? 0;
                cpu += match.Process?.TotalProcessorTime.TotalSeconds ?? 0;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // just ended
        }
        return (memory, cpu);
    }

    // ---------------- starting ----------------

    public async Task<string> Start(MatchRequest request)
    {
        var match = new Match { Id = request.MatchId, Deadline = Deadline(DateTimeOffset.UtcNow) };
        lock (_lock) // reserves the place before the first await
        {
            if (!HasCapacity) throw new MatchStartException("no capacity");
            _matches[match.Id] = match;
            _starting++;
        }
        try
        {
            _store.CreateMatch(match.Id, request.Seats, request.Ranked, request.Parties);
            // Another program may take the port between our check and the server's own try: then try the next one.
            for (int attempt = 1; ; attempt++)
            {
                ReservePort(match);
                try { await StartProcess(match, request); break; }
                catch (MatchStartException e) when (attempt < 3 && match.Process is { HasExited: true, ExitCode: PortTakenExitCode })
                {
                    _log.LogWarning("match {Match}: {Error}; trying another port", match.Id, e.Message);
                }
            }
            var url = _options.MatchPublicUrl.Replace("{port}", match.Port.ToString());
            _store.SetMatchProcess(match.Id, url, match.Port, match.Process!.Id, StartedAt(match.Process));
            _metrics.MatchesStarted.Add();
            _log.LogInformation("match {Match} started: pid {Pid}, port {Port}, {Humans} humans", match.Id, match.Process.Id, match.Port, request.Seats.Count);
            _watching[match.Id] = Watch(match);
            return url;
        }
        catch (Exception e)
        {
            Kill(match);
            _matches.TryRemove(match.Id, out _);
            _store.FailMatch(match.Id);
            _metrics.MatchesFailed.Add();
            _log.LogError("match {Match} didn't start: {Error}", match.Id, e.Message);
            throw e as MatchStartException ?? new MatchStartException(e.Message);
        }
        finally { Interlocked.Decrement(ref _starting); }
    }

    private async Task StartProcess(Match match, MatchRequest request)
    {
        var config = new MatchConfig
        {
            MatchId = match.Id,
            Key = Convert.ToBase64String(_keys.ForMatch(match.Id)),
            Seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)), // must be unpredictable: it decides every shop
            Port = match.Port,
            Bind = _options.MatchBind,
            Seats = request.Seats,
            ResultUrl = $"http://{Reachable(_options.InternalBind)}:{_options.InternalPort}/internal/matches/{match.Id}/result",
            Lobby = _options.Timings.ToLobbyOptions(),
            JoinWaitMs = _options.MatchJoinWaitMs,
            MaxMinutes = _options.MatchMaxMinutes,
            TrustedProxies = _options.TrustedProxies,
        };

        bool dll = _server.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        // Standard output is inherited, not piped: the logs go where the platform's go, also after the platform restarts.
        var start = new ProcessStartInfo(dll ? "dotnet" : _server)
        {
            RedirectStandardInput = true, UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(_server)!,
        };
        if (dll) start.ArgumentList.Add(_server);
        foreach (var arg in new[] { "--match", "--data", _dataDir }) start.ArgumentList.Add(arg);
        foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("Platform__", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(name);
        start.Environment["DOTNET_GCHeapHardLimit"] = ((long)_options.MatchHeapMb << 20).ToString("x");

        try { match.Process = Process.Start(start) ?? throw new MatchStartException("can't run the match server"); }
        catch (Win32Exception e) { throw new MatchStartException("can't run the match server: " + e.Message); }
        try
        {
            await match.Process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(config, Wire.Json));
            match.Process.StandardInput.Close();
        }
        catch (IOException) { } // it died already; noticed below

        var until = DateTimeOffset.UtcNow.AddMilliseconds(_options.MatchStartTimeoutMs);
        while (!await IsHealthy(match))
        {
            if (match.Process.HasExited) throw new MatchStartException($"the match server exited with code {match.Process.ExitCode}");
            if (DateTimeOffset.UtcNow > until) throw new MatchStartException("the match server didn't answer in time");
            if (_stopping.IsCancellationRequested) throw new MatchStartException("the platform is stopping");
            await Task.Delay(50);
        }
    }

    private void ReservePort(Match match)
    {
        lock (_lock)
        {
            var taken = _matches.Values.Where(m => m != match).Select(m => m.Port).ToHashSet();
            int count = _options.MatchPortMax - _options.MatchPortMin + 1;
            int first = Random.Shared.Next(count); // not the last one again at once: old clients may still be trying it
            for (int i = 0; i < count; i++)
            {
                int port = _options.MatchPortMin + (first + i) % count;
                if (taken.Contains(port) || !IsFree(port)) continue;
                match.Port = port;
                return;
            }
            throw new MatchStartException("no free port");
        }
    }

    private bool IsFree(int port)
    {
        var listener = new TcpListener(IPAddress.Parse(_options.MatchBind), port);
        try { listener.Start(); return true; }
        catch (SocketException) { return false; }
        finally { listener.Stop(); }
    }

    private static string Reachable(string bind) => bind == "0.0.0.0" ? "127.0.0.1" : bind;

    private static string FindServer(string? configured)
    {
        const string dll = "Pantheon.Server.dll";
        if (configured != null) return File.Exists(configured) ? Path.GetFullPath(configured) : throw new FileNotFoundException("MatchServerPath: no file " + configured);
        var published = Path.Combine(AppContext.BaseDirectory, "match-server", dll);
        if (File.Exists(published)) return published;
        // Running from the repo: use the build that belongs to this one.
        char slash = Path.DirectorySeparatorChar;
        var build = AppContext.BaseDirectory.Contains($"{slash}Release{slash}") ? "Release" : "Debug";
        var framework = new DirectoryInfo(AppContext.BaseDirectory).Name; // "net10.0"
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "server", "Pantheon.Server", "bin", build, framework, dll);
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Can't find the match server. Build Pantheon.Server or set Platform__MatchServerPath.");
    }

    // ---------------- watching ----------------

    private async Task Watch(Match match)
    {
        var process = match.Process!;
        try
        {
            var exited = process.WaitForExitAsync(_stopping.Token);
            int missed = 0;
            while (await Task.WhenAny(exited, Task.Delay(_options.MatchHealthEveryMs, _stopping.Token)) != exited && !_stopping.IsCancellationRequested)
            {
                missed = await IsHealthy(match) ? 0 : missed + 1;
                bool late = DateTimeOffset.UtcNow > match.Deadline;
                if (process.HasExited || (missed < MissedChecksAllowed && !late)) continue;
                _log.LogError("match {Match} is ended: {Why}", match.Id, late ? "it takes too long" : "it doesn't answer");
                Kill(match);
            }
            if (_stopping.IsCancellationRequested) return; // StopAsync decides what happens to it

            if (_store.FailMatch(match.Id))
            {
                _metrics.MatchesFailed.Add();
                _log.LogError("match {Match} ended without a result", match.Id);
            }
        }
        catch (Exception e) { _log.LogError(e, "watching match {Match} failed", match.Id); }
        _matches.TryRemove(match.Id, out _);
        _watching.TryRemove(match.Id, out _);
        process.Dispose();
    }

    /// <summary>Asks the port who it is, so another program that happens to have it doesn't count.</summary>
    private async Task<bool> IsHealthy(Match match)
    {
        try
        {
            using var response = await _http.GetAsync($"http://{Reachable(_options.MatchBind)}:{match.Port}/healthz");
            if (!response.IsSuccessStatusCode) return false;
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.TryGetProperty("match_id", out var id) && id.GetString() == match.Id;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { return false; }
    }

    private static void Kill(Match match)
    {
        try
        {
            match.Process?.Kill(entireProcessTree: true);
            match.Process?.WaitForExit(5000);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // gone already
    }

    /// <summary>A match server may spend 20 minutes trying to report, on top of the match itself.</summary>
    public int ReportMinutes { get; set; } = 25;

    /// <summary>The match server ends itself after its time; this is for when it doesn't.</summary>
    private DateTimeOffset Deadline(DateTimeOffset created) => created.AddMinutes(_options.MatchMaxMinutes + ReportMinutes);

    private static long StartedAt(Process p) => new DateTimeOffset(p.StartTime).ToUnixTimeSeconds();

    // ---------------- platform start and stop ----------------

    /// <summary>Finds the matches the previous run of the platform left behind: those that answer are watched again,
    /// the others are ended and marked as failed.</summary>
    public async Task StartAsync(CancellationToken ct)
    {
        foreach (var stored in _store.RunningMatches())
        {
            var match = new Match
            {
                Id = stored.Id, Port = stored.Port, Process = FindProcess(stored),
                Deadline = Deadline(DateTimeOffset.FromUnixTimeSeconds(stored.CreatedAt)),
            };
            if (match.Process != null && await IsHealthy(match))
            {
                _matches[match.Id] = match;
                _watching[match.Id] = Watch(match);
                _log.LogInformation("match {Match} is still running: pid {Pid}, port {Port}", match.Id, stored.ProcessId, stored.Port);
                continue;
            }
            Kill(match);
            _store.FailMatch(match.Id);
            _metrics.MatchesFailed.Add();
            _log.LogWarning("match {Match} didn't survive the restart", match.Id);
        }
    }

    /// <summary>The stored process, unless its number now belongs to another one.</summary>
    private static Process? FindProcess(StoredMatch stored)
    {
        if (stored.ProcessId == 0) return null;
        try
        {
            var p = Process.GetProcessById(stored.ProcessId);
            if (Math.Abs(StartedAt(p) - stored.ProcessStarted) <= 2) return p;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { }
        return null;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        lock (_lock) _stopping.Cancel(); // nothing can start after this
        while (Volatile.Read(ref _starting) > 0) await Task.Delay(20, CancellationToken.None); // they give up by themselves
        await Task.WhenAll(_watching.Values);
        foreach (var match in _matches.Values)
        {
            if (_options.KeepMatchesOnExit && match.Process is { HasExited: false })
            {
                _log.LogInformation("match {Match} keeps running", match.Id);
                continue;
            }
            Kill(match);
            _store.FailMatch(match.Id);
        }
    }
}
