using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Pantheon.Client.Net;
using Pantheon.Common;
using Pantheon.LoadTest;
using Pantheon.Platform;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>End to end: the platform starts real match processes and the client's own code plays in them.</summary>
public class PlatformMatchTests
{
    private static CancellationToken After(int seconds) => new CancellationTokenSource(TimeSpan.FromSeconds(seconds)).Token;

    private static async Task<T> Ok<T>(Task<PlatformResult<T>> call)
    {
        var r = await call;
        Assert.True(r.Ok, r.Error);
        return r.Value;
    }

    [Fact]
    public async Task Players_queue_play_a_whole_match_and_are_paid_once()
    {
        await using var platform = await TestPlatform.Start();
        var clients = Enumerable.Range(0, 3).Select(_ => platform.Client()).ToList();
        for (int i = 0; i < clients.Count; i++) await Ok(clients[i].CreateAccount("Player " + i));

        var progress = new List<QueueProgress>();
        var tickets = await Task.WhenAll(clients.Select(c => Ok(c.FindMatch(p => { lock (progress) progress.Add(p); }, After(30)))));
        Assert.Single(tickets.Select(t => t.Url).Distinct()); // all in one match
        Assert.NotEmpty(progress);
        Assert.Equal(1, platform.Allocator.Running);
        // While it runs, a player whose game crashed can find the way back.
        Assert.Equal(tickets[0].Url, (await Ok(clients[0].CurrentMatch())).Url);

        var players = tickets.Select((t, i) => new SimulatedPlayer(t, "ignored", hurry: true, seed: i)).ToList();
        // One of them loses the connection in the middle and gets back in by itself.
        async Task PlayWithDrop(SimulatedPlayer p)
        {
            await p.Play(After(60), until: () => p.Combats >= 2);
            p.Connection.BreakForTesting();
            await p.Play(After(60));
        }
        await Task.WhenAll(players[0].Play(After(60)), PlayWithDrop(players[1]), players[2].Play(After(60)));

        Assert.All(players, p => Assert.NotNull(p.GameOver));
        Assert.Equal(1, players[0].Welcomes);
        Assert.Equal(2, players[1].Welcomes);
        Assert.Equal("welcome,phase,state", string.Join(",", players[1].Seen.Skip(players[1].Seen.LastIndexOf("welcome")).Take(3)));
        await TestPlatform.WaitUntil(() => platform.Allocator.Running == 0, "the match process ends by itself");
        await TestPlatform.WaitUntil(() => players.All(p => p.Connection.State == LinkState.Finished), "the connections know it's over");
        Assert.All(players, p => Assert.False(p.Connection.IsClosed)); // the final screen isn't an error

        for (int i = 0; i < players.Count; i++)
        {
            var mine = ((List<object?>)players[i].GameOver!["placements"]!).Cast<Dictionary<string, object?>>().Single(p => (long)p["seat"]! == players[i].Seat);
            Assert.Equal("Player " + i, mine["name"]);
            var profile = await Ok(clients[i].GetProfile());
            Assert.Equal((long)mine["points"]!, profile.Points);
            Assert.True(profile.Points > 0);
            Assert.Equal(1, profile.Games);
            var match = Assert.Single(profile.History);
            Assert.Equal((long)mine["placement"]!, match.Placement);
            Assert.Equal(mine["patron"], match.Patron);
        }
        Assert.Null(await Ok(clients[0].CurrentMatch()));
        players.ForEach(p => p.Dispose());
    }

    [Fact]
    public async Task A_match_survives_a_restart_of_the_platform()
    {
        using var dir = new TempDir();
        var store = new MemoryTokenStore();
        SimulatedPlayer player;
        int port, internalPort;
        await using (var first = await TestPlatform.Start(dir, o => o.KeepMatchesOnExit = true))
        {
            (port, internalPort) = (first.Options.Port, first.Options.InternalPort);
            using var client = first.Client(store);
            await Ok(client.CreateAccount("Survivor"));
            player = new SimulatedPlayer(await Ok(client.FindMatch(_ => { }, After(30))), "x", hurry: true);
            await player.Play(After(30), until: () => player.Combats >= 1);
        }
        await player.Play(After(60)); // the game goes on without the platform, and its result waits
        Assert.NotNull(player.GameOver);
        await using var second = await TestPlatform.Start(dir, o => (o.Port, o.InternalPort) = (port, internalPort));
        Assert.Equal(1, second.Allocator.Running); // taken over
        await TestPlatform.WaitUntil(() => second.Allocator.Running == 0, "the match reports and ends", 40);
        using var again = second.Client(store);
        Assert.Equal(1, (await Ok(again.GetProfile())).Games);
        player.Dispose();
    }

    [Fact]
    public async Task A_killed_match_counts_for_nobody_and_the_player_can_play_again()
    {
        await using var platform = await TestPlatform.Start();
        using var client = platform.Client();
        await Ok(client.CreateAccount("A"));
        var ticket = await Ok(client.FindMatch(_ => { }, After(30)));
        using (var player = new SimulatedPlayer(ticket, "x", hurry: false))
        {
            await player.Play(After(30), until: () => player.Seat >= 0);
            Process.GetProcessById(platform.Store.RunningMatches().Single().ProcessId).Kill();
            await TestPlatform.WaitUntil(() => platform.Allocator.Running == 0, "the allocator notices");
        }
        Assert.Empty(platform.Store.RunningMatches());
        Assert.Equal(0, (await Ok(client.GetProfile())).Games);
        await Ok(client.FindMatch(_ => { }, After(30)));
    }

    // ---------------- allocator failures ----------------

    private static MatchRequest Request(TestPlatform p) =>
        new("m" + Store.RandomId(), new List<MatchSeat> { new(0, p.Store.CreateGuest("A").AccountId, "A", Setup.Look, "duel_arena") });

    private static async Task AssertNotStarted(TestPlatform p, string reason)
    {
        var e = await Assert.ThrowsAsync<MatchStartException>(() => p.Allocator.Start(Request(p)));
        Assert.Contains(reason, e.Message);
        Assert.Equal(0, p.Allocator.Running);
        Assert.Empty(p.Store.RunningMatches());
    }

    [Fact]
    public async Task A_match_server_that_crashes_on_start_is_reported()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("broken.dll"), "not a program");
        await using var p = await TestPlatform.Start(change: o => o.MatchServerPath = dir.File("broken.dll"));
        await AssertNotStarted(p, "exited with code");
    }

    [Fact]
    public async Task A_match_server_that_does_not_answer_is_ended()
    {
        await using var p = await TestPlatform.Start(change: o => { o.MatchStartTimeoutMs = 500; o.MatchServerPath = typeof(HangingServer).Assembly.Location; });
        await AssertNotStarted(p, "didn't answer in time");
    }

    [Fact]
    public async Task Without_a_free_port_nothing_starts()
    {
        var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        int port = ((IPEndPoint)taken.LocalEndpoint).Port;
        await using var p = await TestPlatform.Start(change: o => o.MatchPortMin = o.MatchPortMax = port);
        await AssertNotStarted(p, "no free port");
        taken.Stop();
    }

    [Fact]
    public async Task The_number_of_matches_is_limited_and_stopping_ends_them()
    {
        int pid;
        await using (var p = await TestPlatform.Start(change: o => o.MaxMatches = 1))
        {
            await p.Allocator.Start(Request(p));
            Assert.False(p.Allocator.HasCapacity);
            var e = await Assert.ThrowsAsync<MatchStartException>(() => p.Allocator.Start(Request(p)));
            Assert.Contains("no capacity", e.Message);
            pid = p.Store.RunningMatches().Single().ProcessId;
            Assert.True(p.Allocator.Usage().memoryBytes > 0);
        }
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(pid));
    }

    [Fact]
    public async Task A_match_past_its_time_is_ended()
    {
        // The match server's own limit would be one minute; the platform's backstop (25 minutes more) is in the past.
        await using var p = await TestPlatform.Start(change: o => { o.MatchMaxMinutes = 1; o.MatchHealthEveryMs = 100; });
        ((ProcessMatchAllocator)p.Allocator).ReportMinutes = -2;
        await p.Allocator.Start(Request(p));
        await TestPlatform.WaitUntil(() => p.Allocator.Running == 0, "it is ended");
        Assert.Empty(p.Store.RunningMatches());
    }

    [Fact]
    public async Task If_nobody_joins_the_match_ends_without_counting()
    {
        // Long enough for the platform to see the match alive first, as with the real settings.
        await using var p = await TestPlatform.Start(change: o => o.MatchJoinWaitMs = 3000);
        var request = Request(p);
        await p.Allocator.Start(request);
        await TestPlatform.WaitUntil(() => p.Allocator.Running == 0, "it ends early", 15);
        Assert.Equal(0, p.Store.GetProfile(request.Seats[0].AccountId)!.Games);
    }
}
