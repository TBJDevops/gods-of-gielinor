using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Pantheon.Client.Net;
using Pantheon.Platform;

namespace Pantheon.Server.Tests;

/// <summary>A real platform on free local ports, with quick matches in real processes.</summary>
public sealed class TestPlatform : IAsyncDisposable
{
    private readonly TempDir _dir;
    private readonly bool _ownsDir;
    private WebApplication _app = null!;

    public PlatformOptions Options { get; }
    public string Url => $"http://127.0.0.1:{Options.Port}";
    public string InternalUrl => $"http://127.0.0.1:{Options.InternalPort}";
    public Store Store => _app.Services.GetRequiredService<Store>();
    public IMatchAllocator Allocator => _app.Services.GetRequiredService<IMatchAllocator>();

    private TestPlatform(TempDir? dir, Action<PlatformOptions>? change)
    {
        _ownsDir = dir == null;
        _dir = dir ?? new TempDir();
        int matchPort = Math.Min(Setup.FreePort(), 65000);
        Options = new PlatformOptions
        {
            Port = Setup.FreePort(), InternalPort = Setup.FreePort(), StateDir = _dir.Path, GameDataDir = Setup.DataDir, MatchPortMin = matchPort, MatchPortMax = matchPort + 20,
            QueueWaitMs = 600, MatchHealthEveryMs = 300, MatchJoinWaitMs = 5000,
            Timings = new MatchTimings { PatronPickMs = 3000, Stage1PlanningMs = 3000, PlanningMs = 3000, CombatGraceMs = 5, ExchangeTurnMs = 3000, ExchangeBotTurnMs = 100, MsPerTick = 0, ReconnectGraceMs = 5000, WatchDecisionMs = 0 },
        };
        change?.Invoke(Options);
    }

    public static async Task<TestPlatform> Start(TempDir? dir = null, Action<PlatformOptions>? change = null)
    {
        var p = new TestPlatform(dir, change);
        p._app = PlatformApp.Build(p.Options);
        await p._app.StartAsync();
        return p;
    }

    public PlatformClient Client(ITokenStore? store = null) => new(Url, store ?? new MemoryTokenStore(), retryMs: 50);

    public static async Task WaitUntil(Func<bool> condition, string what, int seconds = 20)
    {
        for (var clock = Stopwatch.StartNew(); !condition();)
        {
            if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException(what);
            await Task.Delay(20);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        if (_ownsDir) _dir.Dispose();
    }
}
