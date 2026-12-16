using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Pantheon.Client.Net;
using Pantheon.Common;
using Pantheon.LoadTest;
using Pantheon.Platform;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>Matches on game hosts: many in one process, hosts that come, go and break.</summary>
public class HostTests
{
    private const string Key = "a-key-for-tests-that-is-long-enough-0123456789";

    /// <summary>A host in this process, as <c>Pantheon.Server --host</c> runs it.</summary>
    private sealed class TestHost : IAsyncDisposable
    {
        public required WebApplication App;
        public GameHost Host => App.Services.GetRequiredService<GameHost>();

        public static async Task<TestHost> Start(TestPlatform platform, string key = Key, int max = 20)
        {
            int port = Setup.FreePort();
            var app = HostApp.Build(new GameHostOptions { PlatformUrl = platform.InternalUrl, Key = key, Port = port, PublicUrl = $"ws://127.0.0.1:{port}/m/{{match}}/ws", MaxMatches = max }, Setup.DataDir);
            await app.StartAsync();
            return new TestHost { App = app };
        }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
        }
    }

    private static CancellationToken After(int seconds) => new CancellationTokenSource(TimeSpan.FromSeconds(seconds)).Token;

    private static Task<TestPlatform> Platform(TempDir? dir = null) => TestPlatform.Start(dir, o => { o.HostKey = Key; o.QueueWaitMs = 100; o.MaxMatchesPerAddress = 100; o.GuestsPerHourPerAddress = 100; o.MatchStartTimeoutMs = 5000; });

    private static HostMatchAllocator Hosts(TestPlatform p) => (HostMatchAllocator)p.Allocator;

    private static async Task<T> Ok<T>(Task<PlatformResult<T>> call)
    {
        var r = await call;
        Assert.True(r.Ok, r.Error);
        return r.Value;
    }

    private static async Task<(PlatformClient client, MatchTicket ticket)> Queue(TestPlatform platform, string name)
    {
        var client = platform.Client();
        await Ok(client.CreateAccount(name));
        return (client, await Ok(client.FindMatch(_ => { }, After(30))));
    }

    [Fact]
    public async Task Several_matches_run_on_two_hosts_and_pay_their_players()
    {
        await using var platform = await Platform();
        await using var a = await TestHost.Start(platform);
        await using var b = await TestHost.Start(platform);
        await TestPlatform.WaitUntil(() => Hosts(platform).Hosts == 2, "both hosts have reported");

        var players = new List<(PlatformClient client, MatchTicket ticket)>();
        for (int i = 0; i < 4; i++) players.Add(await Queue(platform, "Player " + i)); // one after the other: a match each
        Assert.Equal(4, players.Select(p => p.ticket.Url).Distinct().Count());
        Assert.Equal((2, 2), (a.Host.Running, b.Host.Running)); // shared out evenly

        var playing = players.Select((p, i) => new SimulatedPlayer(p.ticket, "x", hurry: true, seed: i)).ToList();
        await Task.WhenAll(playing.Select(p => p.Play(After(90))));
        Assert.All(playing, p => Assert.NotNull(p.GameOver));
        await TestPlatform.WaitUntil(() => platform.Allocator.Running == 0, "all matches are over");
        foreach (var (client, _) in players)
        {
            var profile = await Ok(client.GetProfile());
            Assert.Equal(1, profile.Games);
            Assert.Equal(0, profile.RatedGames); // alone against bots says nothing about strength
        }
        playing.ForEach(p => p.Dispose());
    }

    [Fact]
    public async Task A_host_that_stops_plays_its_matches_to_the_end_and_gets_no_new_ones()
    {
        await using var platform = await Platform();
        await using var old = await TestHost.Start(platform);
        await TestPlatform.WaitUntil(() => platform.Allocator.HasCapacity, "the host has reported");
        var (_, ticket) = await Queue(platform, "First");
        using var first = new SimulatedPlayer(ticket, "x", hurry: true, seed: 1);
        await first.Play(After(30), until: () => first.Combats >= 1);

        var draining = old.Host.Drain(TimeSpan.FromMinutes(2));
        await TestPlatform.WaitUntil(() => !platform.Allocator.HasCapacity, "the platform knows");
        await using var next = await TestHost.Start(platform);
        await TestPlatform.WaitUntil(() => platform.Allocator.HasCapacity, "the new host has reported");
        await Queue(platform, "Second");
        Assert.Equal((1, 1), (old.Host.Running, next.Host.Running));

        await first.Play(After(90));
        Assert.NotNull(first.GameOver);
        await draining.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(0, old.Host.Running);
    }

    [Fact]
    public async Task Matches_go_on_while_the_platform_restarts()
    {
        using var dir = new TempDir();
        var first = await Platform(dir);
        await using var host = await TestHost.Start(first);
        await TestPlatform.WaitUntil(() => first.Allocator.HasCapacity, "the host has reported");
        var store = new MemoryTokenStore();
        var client = first.Client(store);
        await Ok(client.CreateAccount("Patient"));
        using var player = new SimulatedPlayer(await Ok(client.FindMatch(_ => { }, After(30))), "x", hurry: true, seed: 1);
        await player.Play(After(30), until: () => player.Combats >= 1);
        var (port, internalPort) = (first.Options.Port, first.Options.InternalPort);
        await first.DisposeAsync();
        Assert.Equal(1, host.Host.Running);

        await using var second = await TestPlatform.Start(dir, o => { o.HostKey = Key; o.Port = port; o.InternalPort = internalPort; });
        await TestPlatform.WaitUntil(() => second.Allocator.Running == 1, "the host tells the new platform what it runs");
        await player.Play(After(90));
        Assert.NotNull(player.GameOver);
        await TestPlatform.WaitUntil(() => second.Allocator.Running == 0, "the match is over");
        Assert.Equal(1, (await Ok(second.Client(store).GetProfile())).Games);
    }

    [Fact]
    public async Task Only_a_host_with_the_key_is_heard()
    {
        await using var platform = await Platform();
        await using var stranger = await TestHost.Start(platform, key: "another-key-that-is-also-long-enough-012345");
        using var http = new HttpClient();
        var report = new HostReport { HostId = "h1", PublicUrl = "ws://evil/{match}", Protocol = Protocol.Version, MaxMatches = 1000 };
        using var none = await http.PostAsJsonAsync(platform.InternalUrl + "/internal/hosts/sync", report, Wire.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        using var outside = await http.PostAsJsonAsync(platform.Url + "/internal/hosts/sync", report, Wire.Json);
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        using var drain = await http.PostAsync(platform.InternalUrl + "/admin/drain", null);
        Assert.Equal(HttpStatusCode.Unauthorized, drain.StatusCode);
        Assert.False(platform.Allocator.HasCapacity);
        Assert.Equal(0, Hosts(platform).Hosts);
    }

    [Fact]
    public async Task A_lost_host_takes_its_matches_along_and_nobody_is_stuck()
    {
        using var dir = new TempDir();
        var clock = new TestClock();
        var store = Setup.NewStore(dir, clock);
        var hosts = new HostMatchAllocator(new PlatformOptions { HostKey = Key, MatchStartTimeoutMs = 300 }, store, new PlatformKeys(new byte[32]), new Metrics(), clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<HostMatchAllocator>.Instance);
        var account = store.CreateGuest("A").AccountId;
        List<MatchSeat> Seats() => new() { new MatchSeat(0, account, "A", Setup.Look, "duel_arena") };
        HostReport Report(params string[] running) => new() { HostId = "h", PublicUrl = "ws://h/{match}", Protocol = Protocol.Version, MaxMatches = 2, Running = running.ToList() };

        // Nobody picks it up: the players are told, and nothing is left behind.
        _ = hosts.Sync(Report(), default);
        await Assert.ThrowsAsync<MatchStartException>(() => hosts.Start(new MatchRequest("m1", Seats())));
        Assert.Empty(store.RunningMatches());
        Assert.Equal(0, hosts.Running);

        var starting = hosts.Start(new MatchRequest("m2", Seats()));
        var orders = await hosts.Sync(Report(), default);
        Assert.Equal("m2", Assert.Single(orders.Start).MatchId);
        _ = hosts.Sync(Report("m2"), default);
        Assert.Equal("ws://h/m2", await starting);

        clock.Advance(TimeSpan.FromSeconds(60));
        hosts.Check();
        Assert.Single(store.MatchesOf(account)); // only quiet: the match goes on
        Assert.False(hosts.HasCapacity);         // but it gets no new ones
        clock.Advance(TimeSpan.FromSeconds(60));
        hosts.Check();
        Assert.Empty(store.MatchesOf(account));
        Assert.Equal(0, hosts.Running);

        // Another version of the rules: never.
        var other = Report();
        other.Protocol++;
        _ = hosts.Sync(other, default);
        Assert.False(hosts.HasCapacity);
    }
}
