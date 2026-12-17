using Microsoft.Extensions.Logging.Abstractions;
using Pantheon.Common;
using Pantheon.Platform;

namespace Pantheon.Server.Tests;

public sealed class MatchmakerTests : IDisposable
{
    private sealed class FakeAllocator : IMatchAllocator
    {
        public bool HasCapacity { get; set; } = true;
        public int Running => 0;
        public bool Draining { get; set; }
        public (long, double) Usage() => (0, 0);
        public readonly List<MatchRequest> Started = new();
        public Store? Store;
        public Task Gate = Task.CompletedTask;
        public bool Fail;
        public async Task<string> Start(MatchRequest request)
        {
            Started.Add(request);
            Store!.CreateMatch(request.MatchId, request.Seats);
            await Gate;
            return Fail ? throw new MatchStartException("no") : "ws://match/" + request.MatchId;
        }
    }

    private readonly TempDir _dir = new();
    private readonly TestClock _clock = new();
    private readonly FakeAllocator _allocator = new();
    private readonly PlatformKeys _keys = new(new byte[32]);
    private readonly Store _store;
    private readonly Matchmaker _queue;
    private readonly UpdatePlan _update;

    public MatchmakerTests()
    {
        _allocator.Store = _store = Setup.NewStore(_dir, _clock);
        var options = new PlatformOptions { QueueWaitMs = 30000, QueueTimeoutMs = 20000, GameMinutes = 45 };
        _update = new UpdatePlan(options, _clock);
        _queue = new Matchmaker(options, _store, _allocator, _keys, _update, _clock, NullLogger<Matchmaker>.Instance);
    }

    public void Dispose() => _dir.Dispose();

    private (string account, string ticket) Join(string name = "P", string address = "1.1.1.1")
    {
        var account = _store.CreateGuest(name).AccountId;
        return (account, _queue.Join(account, address));
    }

    [Fact]
    public async Task Eight_players_start_at_once_and_each_gets_a_seat()
    {
        var players = Enumerable.Range(0, 9).Select(i => Join("P" + i)).ToList();
        await Task.WhenAll(_queue.Tick());
        var match = Assert.Single(_allocator.Started);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => "P" + i), match.Seats.Select(s => s.Name)); // first come, first served
        for (int i = 0; i < 8; i++)
        {
            var status = _queue.Get(players[i].account, players[i].ticket);
            Assert.Equal("ready", status.Status);
            Assert.Equal("ws://match/" + match.MatchId, status.Url);
            var claims = SignedToken.TryRead<JoinClaims>(_keys.ForMatch(match.MatchId), JoinClaims.Purpose, status.JoinToken, _clock.GetUtcNow());
            Assert.Equal(new JoinClaims(match.MatchId, i, players[i].account), claims);
        }
        Assert.Equal("searching", _queue.Get(players[8].account, players[8].ticket).Status);
    }

    [Fact]
    public async Task A_few_players_start_after_the_wait()
    {
        var (a, ticket) = Join();
        Join();
        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal((2, 15000L), (_queue.Get(a, ticket).Players, _queue.Get(a, ticket).WaitedMs));
        Assert.Equal(15000L, _queue.Get(a, ticket).StartsInMs); // the first one waits 30 s at most
        Assert.Empty(_queue.Tick());
        _clock.Advance(TimeSpan.FromSeconds(15));
        _queue.Get(a, ticket); // the other one has stopped asking
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(_queue.Tick());
        Assert.Single(Assert.Single(_allocator.Started).Seats);
    }

    [Fact]
    public void Asking_twice_gives_the_same_ticket_and_others_cannot_see_it()
    {
        var (a, ticket) = Join();
        Assert.Equal(ticket, _queue.Join(a, "1.1.1.1"));
        var b = _store.CreateGuest("B").AccountId;
        Assert.Equal("unknown_ticket", Assert.Throws<ApiError>(() => _queue.Get(b, ticket)).Code);
        Assert.Equal("unknown_ticket", Assert.Throws<ApiError>(() => _queue.Leave(b, ticket)).Code);
        _queue.Leave(a, ticket);
        Assert.Equal(0, _queue.Queued);
        Assert.Equal("unknown_ticket", Assert.Throws<ApiError>(() => _queue.Get(a, ticket)).Code);
    }

    [Fact]
    public async Task Without_capacity_players_keep_waiting()
    {
        var (a, ticket) = Join();
        _allocator.HasCapacity = false;
        for (int i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(15));
            Assert.Equal("searching", _queue.Get(a, ticket).Status);
            Assert.Empty(_queue.Tick());
        }
        _allocator.HasCapacity = true;
        await Task.WhenAll(_queue.Tick());
        Assert.Equal("ready", _queue.Get(a, ticket).Status);
    }

    [Fact]
    public async Task A_match_that_does_not_start_fails_the_ticket_and_the_player_can_queue_again()
    {
        var (a, ticket) = Join();
        _allocator.Fail = true;
        _clock.Advance(TimeSpan.FromSeconds(19));
        _queue.Get(a, ticket);
        _clock.Advance(TimeSpan.FromSeconds(12));
        await Task.WhenAll(_queue.Tick());
        Assert.Equal("failed", _queue.Get(a, ticket).Status);
        Assert.NotEqual(ticket, _queue.Join(a, "1.1.1.1"));
    }

    [Fact]
    public void Players_are_not_put_into_two_matches_while_one_starts()
    {
        var gate = new TaskCompletionSource();
        _allocator.Gate = gate.Task;
        var players = Enumerable.Range(0, 8).Select(_ => Join()).ToList();
        Assert.Single(_queue.Tick());
        Assert.Empty(_queue.Tick());
        Assert.Equal("searching", _queue.Get(players[0].account, players[0].ticket).Status);
        Assert.Equal(players[0].ticket, _queue.Join(players[0].account, "1.1.1.1"));
        gate.SetResult();
        Assert.Single(_allocator.Started);
    }

    [Fact]
    public async Task One_address_cannot_take_up_every_match()
    {
        for (int i = 0; i < 4; i++)
        {
            var (account, ticket) = Join();
            _clock.Advance(TimeSpan.FromSeconds(19));
            _queue.Get(account, ticket);
            _clock.Advance(TimeSpan.FromSeconds(12));
            await Task.WhenAll(_queue.Tick());
        }
        Assert.Equal(4, _allocator.Started.Count);
        Assert.Equal("too_many_matches", Assert.Throws<ApiError>(() => Join()).Code);
        Join(address: "2.2.2.2");
        _store.FailMatch(_allocator.Started[0].MatchId);
        Join();
    }

    [Fact]
    public void Queueing_is_limited()
    {
        for (int i = 0; i < 16; i++) Join();
        Assert.Equal("rate_limited", Assert.Throws<ApiError>(() => Join()).Code);
        Join(address: "2.2.2.2");

        var busy = _store.CreateGuest("B").AccountId;
        for (int i = 0; i < 3; i++) Setup.PlayMatch(_store, "m" + i, (busy, 1, 0, true));
        Assert.Equal("too_many_matches", Assert.Throws<ApiError>(() => _queue.Join(busy, "3.3.3.3")).Code);

        _allocator.Draining = true;
        Assert.Equal("maintenance", Assert.Throws<ApiError>(() => Join(address: "4.4.4.4")).Code);
    }

    [Fact]
    public void No_match_starts_that_would_still_run_when_the_server_is_updated()
    {
        _update.Set(TimeSpan.FromMinutes(46));
        var (a, ticket) = Join();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Empty(_queue.Tick());
        Assert.Equal("searching", _queue.Get(a, ticket).Status); // still time for a game
        _clock.Advance(TimeSpan.FromSeconds(51));
        _queue.Get(a, ticket);
        Assert.True(_update.Closed);
        Assert.Empty(_queue.Tick());
        Assert.Empty(_allocator.Started);
        Assert.Equal("unknown_ticket", Assert.Throws<ApiError>(() => _queue.Get(a, ticket)).Code); // the game then asks again…
        Assert.Equal("maintenance", Assert.Throws<ApiError>(() => _queue.Join(a, "1.1.1.1")).Code); // …and is told

        _clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(TimeSpan.Zero, _update.Left); // late: nothing starts until it has happened
        Assert.True(_update.Closed);
        _update.Cancel();
        Assert.Null(_update.Left);
        _queue.Join(a, "1.1.1.1");
    }
}
