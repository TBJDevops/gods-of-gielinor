using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Pantheon.Common;
using Pantheon.Sim.Net;

namespace Pantheon.Server;

/// <summary>
/// Match mode (<c>--match</c>): the platform starts this process for one match, with the config on standard input.
/// It plays the match, reports the result and exits: 0 = reported, 1 = the match or the report failed, 2 = bad config,
/// 3 = couldn't listen on the port.
/// </summary>
public static class MatchApp
{
    private static readonly TimeSpan ReportFor = TimeSpan.FromMinutes(20);

    public static async Task<int> Run(string? dataDir)
    {
        MatchConfig config;
        try
        {
            var line = await Task.Run(Console.In.ReadLine).WaitAsync(TimeSpan.FromSeconds(10));
            config = JsonSerializer.Deserialize<MatchConfig>(line ?? "", Wire.Json) ?? throw new JsonException("empty");
        }
        catch (Exception e) when (e is JsonException or TimeoutException)
        {
            Console.Error.WriteLine("--match needs the match config as one line of JSON on standard input");
            return 2;
        }

        var limits = new SocketLimits();
        await using var app = Build(config, dataDir, limits);
        var host = app.Services.GetRequiredService<MatchHost>();
        var log = app.Services.GetRequiredService<ILogger<MatchHost>>();
        try { await app.StartAsync(); }
        catch (IOException e)
        {
            log.LogError("match {Match} can't listen on port {Port}: {Error}", config.MatchId, config.Port, e.Message);
            return 3;
        }
        log.LogInformation("match {Match} on port {Port} with {Humans} humans", config.MatchId, config.Port, config.Seats.Count);

        var stopping = new TaskCompletionSource();
        using var onStop = app.Lifetime.ApplicationStopping.Register(() =>
        {
            host.CloseAll(CloseCodes.GoingAway, "server stopping");
            stopping.TrySetResult();
        });
        var first = await Task.WhenAny(host.Finished, stopping.Task, Task.Delay(TimeSpan.FromMinutes(config.MaxMinutes)));
        bool reported = false;
        if (first == host.Finished)
        {
            if (host.Finished.IsCompletedSuccessfully) reported = await Report(config, host.Finished.Result, stopping.Task, log);
            else log.LogError(host.Finished.Exception, "match {Match} broke", config.MatchId);
        }
        else log.LogWarning("match {Match} ended early: {Why}", config.MatchId, first == stopping.Task ? "told to stop" : "took too long");

        // Players may look at the final screen for a moment; a lost connection can still come back for the placements.
        if (reported)
            for (int i = 0; i < 50 && host.Connected > 0 && !stopping.Task.IsCompleted; i++) await Task.Delay(100);
        host.CloseAll(reported ? CloseCodes.Finished : CloseCodes.GoingAway, reported ? "finished" : "match ended");
        await app.StopAsync();

        using var me = Process.GetCurrentProcess();
        log.LogInformation("match {Match} done: reported={Reported} minutes={Minutes} cpu_ms={Cpu} peak_mb={Peak}", config.MatchId, reported,
            Math.Round((DateTime.Now - me.StartTime).TotalMinutes, 1), (long)me.TotalProcessorTime.TotalMilliseconds, me.PeakWorkingSet64 >> 20);
        return reported ? 0 : 1;
    }

    public static WebApplication Build(MatchConfig config, string? dataDir, SocketLimits limits)
    {
        var builder = ServerApp.NewBuilder($"http://{config.Bind}:{config.Port}", limits);
        builder.Services.AddSingleton(ServerApp.LoadData(dataDir)).AddSingleton(config).AddSingleton<MatchHost>();
        var app = builder.Build();
        app.UseClientAddress(config.TrustedProxies);
        var host = app.Services.GetRequiredService<MatchHost>();
        // The match id lets the platform check that this is the process it started. Not reachable from outside: the proxy
        // passes on nothing but the socket.
        app.MapGet("/healthz", () => Results.Json(
            new { status = host.IsHealthy ? "ok" : "stuck", match_id = config.MatchId, phase = host.Phase, connected = host.Connected },
            statusCode: host.IsHealthy ? 200 : 503));
        app.MapGameSocket(limits, host.Join);
        return app;
    }

    /// <summary>Sends the signed result until the platform takes it, waiting longer after each failure.
    /// The platform counts a match once, so sending it twice is harmless.</summary>
    internal static async Task<bool> Report(MatchConfig config, MatchResult result, Task stopping, ILogger log)
    {
        var key = Convert.FromBase64String(config.Key);
        var body = JsonSerializer.SerializeToUtf8Bytes(result, Wire.Json);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var clock = Stopwatch.StartNew();
        for (int wait = 500; ; wait = Math.Min(wait * 2, 30000))
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, config.ResultUrl) { Content = new ByteArrayContent(body) };
                request.Content.Headers.ContentType = new("application/json");
                request.Headers.Add(RequestSignature.Header, RequestSignature.Create(key, config.MatchId, body, DateTimeOffset.UtcNow));
                using var response = await http.SendAsync(request);
                if (response.IsSuccessStatusCode) return true;
                log.LogWarning("result of {Match} answered with {Status}", config.MatchId, (int)response.StatusCode);
                if ((int)response.StatusCode is >= 400 and < 500 and not 408 and not 429) return false; // it won't change its mind
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                log.LogWarning("result of {Match} not delivered: {Error}", config.MatchId, e.Message);
            }
            if (clock.Elapsed > ReportFor || await Task.WhenAny(stopping, Task.Delay(wait)) == stopping)
            {
                // The result itself is logged, so it isn't lost for good.
                log.LogError("result of {Match} given up: {Result}", config.MatchId, Encoding.UTF8.GetString(body));
                return false;
            }
        }
    }
}
