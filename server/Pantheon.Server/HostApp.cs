using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using Pantheon.Common;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server;

/// <summary>
/// Settings of a game host, from the environment (<c>Host__MaxMatches=200</c>). On Railway the port and the public address
/// come from PORT and RAILWAY_PUBLIC_DOMAIN. See docs/15-multiplayer.md.
/// </summary>
public sealed class GameHostOptions
{
    /// <summary>The platform's internal address, e.g. http://platform.railway.internal:5101</summary>
    public string PlatformUrl { get; set; } = "http://127.0.0.1:5101";
    /// <summary>The same long random text as the platform's Platform__HostKey. A secret.</summary>
    public string Key { get; set; } = "";
    public string Bind { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5200;
    /// <summary>Where players reach this host; {match} becomes the match's id.</summary>
    public string PublicUrl { get; set; } = "";
    public string Region { get; set; } = "";
    public int MaxMatches { get; set; } = 300;
    /// <summary>Players from one home or school.</summary>
    public int MaxConnectionsPerAddress { get; set; } = 40;
    /// <summary>Told to stop, the host plays its matches to the end for up to this long. The hosting platform must wait as long.</summary>
    public int DrainMinutes { get; set; } = 45;
    /// <summary>Networks whose X-Forwarded-For is believed, besides loopback (CIDR).</summary>
    public List<string> TrustedProxies { get; set; } = new();
    /// <summary>A header in which the edge in front puts the client's address (Railway: X-Real-IP). Only behind such an edge.</summary>
    public string AddressHeader { get; set; } = "";

    public static GameHostOptions FromEnvironment()
    {
        var o = new ConfigurationBuilder().AddEnvironmentVariables().Build().GetSection("Host")
            .Get<GameHostOptions>(b => b.ErrorOnUnknownConfiguration = true) ?? new GameHostOptions();
        if (int.TryParse(Environment.GetEnvironmentVariable("PORT"), out int port)) o.Port = port;
        if (o.PublicUrl == "" && Environment.GetEnvironmentVariable("RAILWAY_PUBLIC_DOMAIN") is { Length: > 0 } domain) o.PublicUrl = $"wss://{domain}/m/{{match}}/ws";
        if (o.PublicUrl == "") o.PublicUrl = $"ws://127.0.0.1:{o.Port}/m/{{match}}/ws";
        if (o.Region == "") o.Region = Environment.GetEnvironmentVariable("RAILWAY_REPLICA_REGION") ?? "";
        if (o.Key.Length < HostSync.MinKeyLength) throw new InvalidOperationException($"Host__Key must be the platform's key, at least {HostSync.MinKeyLength} characters");
        return o;
    }
}

/// <summary>
/// Host mode (<c>--host</c>): one process that runs many matches at once. It only makes outgoing calls to the platform:
/// it reports what it runs and gets new matches in the answer. So a host can stand anywhere, and more hosts are more room.
/// One broken match ends alone; only a crash of the whole process would take the others along.
/// </summary>
public static class HostApp
{
    public static async Task<int> Run(string? dataDir)
    {
        var options = GameHostOptions.FromEnvironment();
        await using var app = Build(options, dataDir);
        var host = app.Services.GetRequiredService<GameHost>();
        var log = app.Services.GetRequiredService<ILogger<GameHost>>();
        var told = new TaskCompletionSource();
        // Being told to stop starts the draining instead of closing everything at once.
        void Told(PosixSignalContext c) { c.Cancel = true; told.TrySetResult(); }
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Told);
        using var ctrlC = PosixSignalRegistration.Create(PosixSignal.SIGINT, Told);
        await app.StartAsync();
        log.LogInformation("host {Host} on port {Port} for up to {Max} matches, players use {Url}", host.Id, options.Port, options.MaxMatches, options.PublicUrl);
        await told.Task;
        log.LogInformation("draining: {Running} matches are played to the end", host.Running);
        await host.Drain(TimeSpan.FromMinutes(options.DrainMinutes));
        await app.StopAsync();
        return 0;
    }

    public static WebApplication Build(GameHostOptions options, string? dataDir)
    {
        // Every player needs one connection; a few more for reconnecting and watching.
        var limits = new SocketLimits { MaxConnections = options.MaxMatches * 10 + 100, MaxConnectionsPerAddress = options.MaxConnectionsPerAddress, ConnectBurst = options.MaxConnectionsPerAddress };
        string bind = options.Bind.Contains(':') ? $"[{options.Bind}]" : options.Bind;
        var builder = ServerApp.NewBuilder($"http://{bind}:{options.Port}", limits);
        builder.Services.AddSingleton(ServerApp.LoadData(dataDir)).AddSingleton(options).AddSingleton<GameHost>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<GameHost>());
        var app = builder.Build();
        app.UseClientAddress(options.TrustedProxies);
        app.UseAddressHeader(options.AddressHeader);
        var host = app.Services.GetRequiredService<GameHost>();
        app.MapGet("/healthz", () => Results.Json(new { status = "ok", matches = host.Running }));
        app.MapGameSocket("/m/{match}/ws", limits, context => host.Find(context.Request.RouteValues["match"] as string));
        return app;
    }
}

/// <summary>The matches of one host, and its conversation with the platform.</summary>
public sealed class GameHost : BackgroundService
{
    private sealed class Entry
    {
        public required MatchHost Match;
        public readonly TaskCompletionSource Stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly GameData _data;
    private readonly GameHostOptions _options;
    private readonly ILoggerFactory _logs;
    private readonly ILogger _log;
    private readonly ConcurrentDictionary<string, Entry> _matches = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMilliseconds(HostSync.WaitMs + 10000) };
    private volatile bool _draining;

    public string Id { get; } = "h" + Guid.NewGuid().ToString("n")[..16];
    public int Running => _matches.Count;

    public GameHost(GameData data, GameHostOptions options, ILoggerFactory logs)
    {
        _data = data;
        _options = options;
        _logs = logs;
        _log = logs.CreateLogger<GameHost>();
        _http.DefaultRequestHeaders.Add(HostSync.Header, options.Key);
    }

    public GameSocket.Joiner? Find(string? match) => match != null && _matches.TryGetValue(match, out var e) ? e.Match.Join : null;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        int wait = 500;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var response = await _http.PostAsJsonAsync(_options.PlatformUrl.TrimEnd('/') + "/internal/hosts/sync", Report(), Wire.Json, ct);
                response.EnsureSuccessStatusCode();
                var orders = await response.Content.ReadFromJsonAsync<HostOrders>(Wire.Json, ct) ?? new HostOrders();
                foreach (var config in orders.Start) Start(config);
                foreach (var id in orders.Stop) if (_matches.TryGetValue(id, out var e)) e.Stop.TrySetResult();
                wait = 500;
                continue; // the platform has waited already
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                // Matches go on without the platform; their results wait.
                _log.LogWarning("the platform doesn't answer: {Error}", e.Message);
            }
            try { await Task.Delay(wait, ct); }
            catch (OperationCanceledException) { return; }
            wait = Math.Min(wait * 2, 5000);
        }
    }

    private HostReport Report()
    {
        using var me = Process.GetCurrentProcess();
        return new HostReport
        {
            HostId = Id, PublicUrl = _options.PublicUrl, Region = _options.Region, Protocol = Protocol.Version, MaxMatches = _options.MaxMatches,
            Draining = _draining, Running = _matches.Keys.ToList(), MemoryBytes = me.WorkingSet64, CpuMs = (long)me.TotalProcessorTime.TotalMilliseconds,
        };
    }

    private void Start(MatchConfig config)
    {
        if (_draining || _matches.ContainsKey(config.MatchId)) return; // the platform repeats an order until it sees the match
        try
        {
            config.ResultUrl = $"{_options.PlatformUrl.TrimEnd('/')}/internal/matches/{config.MatchId}/result";
            var entry = new Entry { Match = new MatchHost(_data, config, _logs.CreateLogger<MatchHost>()) };
            _matches[config.MatchId] = entry;
            _ = Run(config, entry);
            _log.LogInformation("match {Match} started with {Humans} humans; {Running} running", config.MatchId, config.Seats.Count, _matches.Count);
        }
        catch (Exception e) { _log.LogError(e, "match {Match} can't be started", config.MatchId); } // the platform gives up on it
    }

    private async Task Run(MatchConfig config, Entry entry)
    {
        var host = entry.Match;
        try
        {
            var first = await Task.WhenAny(host.Finished, entry.Stop.Task, Task.Delay(TimeSpan.FromMinutes(config.MaxMinutes)));
            bool reported = false;
            if (first == host.Finished && host.Finished.IsCompletedSuccessfully)
                reported = await MatchApp.Report(config, host.Finished.Result, entry.Stop.Task, _log);
            else if (first == host.Finished) _log.LogError(host.Finished.Exception, "match {Match} broke", config.MatchId);
            else _log.LogWarning("match {Match} ended early", config.MatchId);

            // Players may look at the final screen for a moment; a lost connection can still come back for the placements.
            if (reported) for (int i = 0; i < 50 && host.Connected > 0; i++) await Task.Delay(100);
            host.CloseAll(reported ? CloseCodes.Finished : CloseCodes.GoingAway, reported ? "finished" : "match ended");
        }
        catch (Exception e) { _log.LogError(e, "match {Match} broke", config.MatchId); }
        finally
        {
            _matches.TryRemove(config.MatchId, out _);
            host.Dispose();
        }
    }

    /// <summary>Takes no new matches and waits for the running ones.</summary>
    public async Task Drain(TimeSpan atMost)
    {
        _draining = true;
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < atMost; await Task.Delay(200))
        {
            if (_matches.IsEmpty) return;
        }
        _log.LogError("{Running} matches didn't finish in time", _matches.Count);
        foreach (var e in _matches.Values) e.Stop.TrySetResult();
        await Task.Delay(500);
    }

    public override void Dispose()
    {
        foreach (var e in _matches.Values) e.Match.CloseAll(CloseCodes.GoingAway, "server stopping");
        _http.Dispose();
        base.Dispose();
    }
}
