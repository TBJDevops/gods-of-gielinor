using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Pantheon.Common;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>A raw socket for tests that must break the rules, which the client's own code can't.</summary>
public sealed class RawClient : IDisposable
{
    private readonly ClientWebSocket _socket = new();

    public static async Task<RawClient> Connect(string url)
    {
        var c = new RawClient();
        await c._socket.ConnectAsync(new Uri(url), CancellationToken.None);
        return c;
    }

    public Task Send(string text) => _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>The next message of a type; fails after 10 s.</summary>
    public async Task<Dictionary<string, object?>> WaitFor(string type)
    {
        while (true)
        {
            var text = await Next() ?? throw new InvalidOperationException($"closed with {(int?)_socket.CloseStatus} while waiting for {type}");
            var m = (Dictionary<string, object?>)Json.Parse(text)!;
            if ((string)m["type"]! == type) return m;
        }
    }

    /// <summary>Reads until the server closes the socket. Returns the close code.</summary>
    public async Task<int> WaitForClose()
    {
        while (await Next() != null) { }
        return (int)_socket.CloseStatus!;
    }

    private async Task<string?> Next()
    {
        using var timeout = new CancellationTokenSource(10000);
        var buffer = new byte[1 << 16];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await _socket.ReceiveAsync(buffer, timeout.Token);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                if (_socket.State == WebSocketState.CloseReceived) await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", timeout.Token);
                return null;
            }
            ms.Write(buffer, 0, r.Count);
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    public void Dispose() => _socket.Dispose();
}

/// <summary>A match server in this process: tokens, reconnecting and limits.</summary>
public sealed class MatchServerTests : IAsyncLifetime
{
    private static readonly byte[] Key = new byte[32];
    private readonly SocketLimits _limits = new() { HandshakeMs = 1500, IdleMs = 3000, MessagesPerSecond = 5, MessageBurst = 20, MaxConnectionsPerAddress = 6, ConnectBurst = 15 };
    private WebApplication _app = null!;
    private MatchHost _host = null!;
    private string _url = "";

    public async Task InitializeAsync()
    {
        int port = Setup.FreePort();
        _app = MatchApp.Build(new MatchConfig
        {
            MatchId = "m1", Key = Convert.ToBase64String(Key), Seed = 5, Port = port, JoinWaitMs = 60000,
            Seats = { new(0, "a0", "Alice", Setup.Look, "kbd_lair"), new(1, "a1", "Bob", Setup.Look, "duel_arena") },
            Lobby = new LobbyOptions { ReconnectGraceMs = 60000 },
        }, Setup.DataDir, _limits);
        await _app.StartAsync();
        _host = _app.Services.GetRequiredService<MatchHost>();
        _url = $"ws://127.0.0.1:{port}/ws";
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private static string Join(int seat, string account = "", string match = "m1", byte[]? key = null, int minutes = 5)
    {
        var claims = new JoinClaims(match, seat, account == "" ? "a" + seat : account);
        var token = SignedToken.Create(key ?? Key, JoinClaims.Purpose, claims, DateTimeOffset.UtcNow.AddMinutes(minutes));
        return new JsonWriter().Obj().Prop("type", "join").Prop("name", "Hacker").Prop("token", token).End().ToString();
    }

    [Fact]
    public async Task Only_valid_tokens_get_in()
    {
        foreach (var join in new[]
        {
            "{\"type\":\"join\",\"name\":\"x\"}", "{\"type\":\"join\",\"token\":\"abc.def\"}", Join(0, match: "m2"), Join(0, account: "a1"),
            Join(5), Join(-1), Join(0, minutes: -1), Join(0, key: Enumerable.Repeat((byte)1, 32).ToArray()),
        })
        {
            using var c = await RawClient.Connect(_url);
            await c.Send(join);
            Assert.Equal(CloseCodes.BadJoin, await c.WaitForClose());
        }
        Assert.Equal(0, _host.Connected);
    }

    [Fact]
    public async Task The_match_starts_when_everyone_is_there_and_a_second_connection_takes_the_seat()
    {
        using var a = await RawClient.Connect(_url);
        using var b = await RawClient.Connect(_url);
        await a.Send(Join(0));
        await Task.Delay(300);
        Assert.Equal("waiting", _host.Phase);
        await b.Send(Join(1));
        var seats = ((List<object?>)(await a.WaitFor("welcome"))["seats"]!).Cast<Dictionary<string, object?>>().ToList();
        Assert.Equal("Alice", seats[0]["name"]); // from the platform, not from the join
        Assert.Equal("imp", ((Dictionary<string, object?>)seats[0]["look"]!)["icon"]);
        await a.Send("{\"type\":\"set_look\",\"icon\":\"imp\",\"frame\":\"bronze\",\"backdrop\":\"stone\",\"title\":\"godsworn\",\"seq\":1}");
        Assert.Equal("not_allowed", (await a.WaitFor("ack"))["error"]);

        using var again = await RawClient.Connect(_url);
        await again.Send(Join(0));
        Assert.Equal(0L, (await again.WaitFor("welcome"))["seat"]);
        Assert.Equal("patron_pick", (await again.WaitFor("phase"))["phase"]);
        Assert.Equal(CloseCodes.Replaced, await a.WaitForClose());
        await Task.Delay(100);
        Assert.Equal(2, _host.Connected); // the old connection's end didn't take the seat away again
        await again.Send("{\"type\":\"pick_patron\",\"god\":\"saradomin\",\"seq\":2}");
        Assert.Equal(true, (await again.WaitFor("ack"))["ok"]);
    }

    [Fact]
    public async Task A_silent_connection_is_closed()
    {
        using var c = await RawClient.Connect(_url);
        await c.Send("{\"type\":\"ping\"}"); // pings alone don't count as joining
        Assert.Equal(CloseCodes.BadJoin, await c.WaitForClose());

        using var joined = await RawClient.Connect(_url);
        await joined.Send(Join(0));
        await joined.Send("{\"type\":\"ping\"}");
        await joined.WaitFor("pong");
        Assert.Equal(CloseCodes.Idle, await joined.WaitForClose());
    }

    [Fact]
    public async Task A_flood_is_cut_off()
    {
        using var c = await RawClient.Connect(_url);
        await c.Send(Join(0));
        for (int i = 0; i < 30; i++) await c.Send("{\"type\":\"reroll\"}");
        Assert.Equal(CloseCodes.RateLimited, await c.WaitForClose());
    }

    [Fact]
    public async Task A_huge_message_is_refused()
    {
        using var c = await RawClient.Connect(_url);
        await c.Send(new string('x', _limits.MaxMessageBytes + 1));
        Assert.Equal((int)WebSocketCloseStatus.MessageTooBig, await c.WaitForClose());
    }

    [Fact]
    public async Task One_address_gets_only_so_many_connections()
    {
        var open = new List<RawClient>();
        for (int i = 0; i < _limits.MaxConnectionsPerAddress; i++) open.Add(await RawClient.Connect(_url));
        await Assert.ThrowsAsync<WebSocketException>(() => RawClient.Connect(_url));
        open.ForEach(c => c.Dispose());
    }

    [Fact]
    public async Task Connecting_in_a_loop_is_refused()
    {
        await Assert.ThrowsAsync<WebSocketException>(async () =>
        {
            for (int i = 0; i < 60; i++) using (var c = await RawClient.Connect(_url)) { await c.Send("{\"type\":\"join\"}"); await c.WaitForClose(); }
        });
    }

    [Fact]
    public async Task Joining_in_a_loop_is_refused_and_leaves_the_seat_alone()
    {
        // Every join is answered with the whole state, and in a fight with its log: too dear to be had without end.
        RawClient? last = null;
        for (int i = 0; i < MatchHost.JoinBurst; i++)
        {
            last?.Dispose();
            last = await RawClient.Connect(_url);
            await last.Send(Join(0));
            await last.Send("{\"type\":\"set_look\"}");
            await last.WaitFor("ack");
        }
        using var tooMuch = await RawClient.Connect(_url);
        await tooMuch.Send(Join(0));
        Assert.Equal(CloseCodes.TryLater, await tooMuch.WaitForClose());
        Assert.False(CloseCodes.IsFinal(CloseCodes.TryLater));
        await last!.Send("{\"type\":\"set_look\"}");
        await last.WaitFor("ack");
        last.Dispose();
    }

    // ---------------- slow clients ----------------

    /// <summary>A client that accepts the connection and then reads nothing.</summary>
    private sealed class StuckSocket : WebSocket
    {
        private readonly TaskCompletionSource _aborted = new();
        private WebSocketState _state = WebSocketState.Open;
        public Task Aborted => _aborted.Task;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;
        public override void Abort() { _state = WebSocketState.Aborted; _aborted.TrySetResult(); }
        public override void Dispose() { }
        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => Task.Delay(-1, ct);
        public override Task CloseOutputAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => Task.Delay(-1, ct);
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool end, CancellationToken ct) => Task.Delay(-1, ct);
        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken ct)
        {
            await Task.Delay(-1, ct);
            throw new InvalidOperationException();
        }
    }

    /// <summary>A client that has said goodbye and is gone before the next message gets out.</summary>
    private sealed class LeavingSocket : WebSocket
    {
        private readonly TaskCompletionSource _sent = new();
        public int? ClosedWith { get; private set; }
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => WebSocketState.CloseReceived;
        public override string? SubProtocol => null;
        public override void Abort() { }
        public override void Dispose() { }
        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) { ClosedWith = (int)s; return Task.CompletedTask; }
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool end, CancellationToken ct)
        {
            _sent.TrySetResult();
            throw new WebSocketException("gone");
        }
        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken ct)
        {
            await _sent.Task;
            await Task.Delay(200, CancellationToken.None);
            return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
        }
    }

    [Fact]
    public async Task A_client_that_leaves_while_something_is_sent_is_no_error()
    {
        var leaving = new LeavingSocket();
        var socket = new GameSocket(leaving, new SocketLimits(), NullLogger.Instance, CancellationToken.None);
        socket.Send("x");
        await socket.Run((_, _) => null).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotEqual(0, leaving.ClosedWith); // 0 isn't a close code: it would throw, and log a stack trace for every such client
    }

    [Theory]
    [InlineData(10, 1000000)] // too many messages
    [InlineData(1000, 900)] // too many characters
    public async Task A_client_that_does_not_read_is_dropped_without_holding_up_the_game(int messages, int chars)
    {
        var stuck = new StuckSocket();
        var socket = new GameSocket(stuck, new SocketLimits { MaxQueuedMessages = messages, MaxQueuedChars = chars }, NullLogger.Instance, CancellationToken.None);
        var run = socket.Run((_, _) => null);
        for (int i = 0; i < 20; i++) socket.Send(new string('x', 100)); // returns at once
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        await stuck.Aborted.WaitAsync(TimeSpan.FromSeconds(1));
    }
}
