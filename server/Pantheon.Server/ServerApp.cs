using System.Threading.RateLimiting;
using Pantheon.Common;
using Pantheon.Sim.Abilities;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;
using Pantheon.Sim.Traits;

namespace Pantheon.Server;

/// <summary>
/// The server without a platform: anyone who connects can play, in public lobbies or alone (<c>solo</c>). For local play
/// and testing. GET / and /healthz are health checks, /ws is the game socket.
/// A client's first message must be {"type":"join","name":"...","solo":false}; after that it speaks the protocol in
/// <see cref="MessageTypes"/>.
/// </summary>
public static class ServerApp
{
    public static WebApplication Build(ServerOptions options)
    {
        var data = LoadData(options.DataDir);
        var builder = NewBuilder($"http://0.0.0.0:{options.Port}", options.Limits);
        builder.Services.AddSingleton(data).AddSingleton(options).AddSingleton<LobbyManager>();

        var app = builder.Build();
        var manager = app.Services.GetRequiredService<LobbyManager>();
        app.MapGet("/", () => $"Pantheon server: {manager.LobbyCount} lobbies");
        app.MapGet("/healthz", () => Results.Json(new { status = "ok", lobbies = manager.LobbyCount }));
        app.MapGameSocket(options.Limits, (join, socket) =>
        {
            var name = NameRules.Clean(join.Str("name"));
            var ticket = manager.Join(name.Length == 0 ? "Player" : name, join.Bool("solo"), socket.Send);
            if (ticket == null) socket.Close(CloseCodes.Full, "server full");
            return ticket;
        });
        return app;
    }

    // ---------------- shared with MatchApp ----------------

    internal static GameData LoadData(string? dir)
    {
        var data = GameData.LoadFromDirectory(dir ?? GameData.FindDataDirectory(AppContext.BaseDirectory));
        var problems = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
        if (problems.Count > 0) throw new InvalidOperationException("Invalid game data:\n" + string.Join("\n", problems));
        return data;
    }

    internal static WebApplicationBuilder NewBuilder(string url, SocketLimits limits)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 0; // nothing here takes a body
            k.Limits.MaxRequestHeadersTotalSize = 8 * 1024;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            k.Limits.MaxConcurrentConnections = limits.MaxConnections + 32; // some room for health checks
            k.Limits.MaxConcurrentUpgradedConnections = limits.MaxConnections;
        });
        builder.Logging.UseJsonLogs();
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(5));
        return builder;
    }

    internal static void MapGameSocket(this WebApplication app, SocketLimits limits, GameSocket.Joiner joiner) => app.MapGameSocket("/ws", limits, _ => joiner);

    /// <param name="find">Who handles the joins of this request, or null: no such match.</param>
    internal static void MapGameSocket(this WebApplication app, string path, SocketLimits limits, Func<HttpContext, GameSocket.Joiner?> find)
    {
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        var log = app.Services.GetRequiredService<ILogger<GameSocket>>();
        var open = new ConnectionLimiter(limits.MaxConnections, limits.MaxConnectionsPerAddress);
        var rate = PartitionedRateLimiter.Create<string, string>(address => RateLimitPartition.GetTokenBucketLimiter(address, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = limits.ConnectBurst, TokensPerPeriod = limits.ConnectsPerSecond, ReplenishmentPeriod = TimeSpan.FromSeconds(1), QueueLimit = 0,
        }));
        app.Map(path, async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
            var address = Hosting.AddressKey(context);
            if (!rate.AttemptAcquire(address).IsAcquired || !open.TryOpen(address)) { context.Response.StatusCode = 429; return; }
            try
            {
                // Without a match the socket is accepted all the same: only a close code tells the client not to try again.
                var joiner = find(context) ?? ((_, s) => { s.Close(CloseCodes.BadJoin, "no such match"); return null; });
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                await new GameSocket(socket, limits, log, context.RequestAborted).Run(joiner);
            }
            finally { open.Close(address); }
        });
    }
}
