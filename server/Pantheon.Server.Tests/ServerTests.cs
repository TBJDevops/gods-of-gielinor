using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Pantheon.Server;
using Pantheon.Sim.Data;

namespace Pantheon.Server.Tests;

/// <summary>Runs the real server on a random local port and talks to it over a real WebSocket.</summary>
public class ServerTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private Uri _ws = null!;

    public async Task InitializeAsync()
    {
        var options = new ServerOptions { Port = 0, FillWaitMs = 300, TickMs = 20 };
        options.Lobby.PatronPickMs = 2000;
        options.Lobby.PlanningMs = options.Lobby.Stage1PlanningMs = 2000;
        options.Lobby.MsPerTick = 0;
        options.Lobby.CombatGraceMs = 0;
        _app = ServerApp.Build(options);
        await _app.StartAsync();
        _ws = new Uri(_app.Urls.First().Replace("http://0.0.0.0", "ws://127.0.0.1").Replace("http://[::]", "ws://127.0.0.1") + "/ws");
    }

    public async Task DisposeAsync() => await _app.StopAsync();

    private sealed class Client : IAsyncDisposable
    {
        private readonly ClientWebSocket _socket = new();
        public readonly List<Dictionary<string, object?>> Received = new();

        public static async Task<Client> Connect(Uri uri)
        {
            var c = new Client();
            await c._socket.ConnectAsync(uri, CancellationToken.None);
            return c;
        }

        public Task Send(string json) =>
            _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

        /// <summary>Reads messages until one matches, or fails after the timeout.</summary>
        public async Task<Dictionary<string, object?>> WaitFor(Func<Dictionary<string, object?>, bool> match, int timeoutMs = 10000)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            var buffer = new byte[1 << 16];
            while (true)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await _socket.ReceiveAsync(buffer, cts.Token);
                    ms.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("Server closed the socket");
                var msg = (Dictionary<string, object?>)Json.Parse(Encoding.UTF8.GetString(ms.ToArray()))!;
                Received.Add(msg);
                if (match(msg)) return msg;
            }
        }

        public Task<Dictionary<string, object?>> WaitForType(string type, int timeoutMs = 10000) =>
            WaitFor(m => (string)m["type"]! == type, timeoutMs);

        public async ValueTask DisposeAsync()
        {
            if (_socket.State == WebSocketState.Open)
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
            _socket.Dispose();
        }
    }

    [Fact]
    public async Task Health_check_answers()
    {
        using var http = new HttpClient();
        var text = await http.GetStringAsync(_app.Urls.First().Replace("0.0.0.0", "127.0.0.1").Replace("[::]", "127.0.0.1") + "/");
        Assert.StartsWith("Pantheon server", text);
    }

    [Fact]
    public async Task Messages_before_join_are_rejected()
    {
        await using var c = await Client.Connect(_ws);
        await c.Send("{\"type\":\"buy\",\"slot\":0}");
        var err = await c.WaitForType("error");
        Assert.Contains("join", (string)err["message"]!);
    }

    [Fact]
    public async Task Solo_game_plays_a_round_over_the_socket()
    {
        await using var c = await Client.Connect(_ws);
        await c.Send("{\"type\":\"join\",\"name\":\"Tester\",\"solo\":true}");
        var welcome = await c.WaitForType("welcome");
        Assert.Equal(8, ((List<object?>)welcome["seats"]!).Count);
        await c.WaitFor(m => (string)m["type"]! == "phase" && (string)m["phase"]! == "patron_pick");

        await c.Send("{\"type\":\"pick_patron\",\"god\":\"saradomin\",\"seq\":1}");
        var state = await c.WaitForType("state");
        Assert.Equal("saradomin", ((Dictionary<string, object?>)state["you"]!)["patron"]);

        await c.Send("{\"type\":\"buy\",\"slot\":0,\"seq\":2}");
        var ack = await c.WaitFor(m => (string)m["type"]! == "ack" && m.TryGetValue("seq", out var s) && (long)s! == 2);
        Assert.Equal(true, ack["ok"]);

        await c.Send("{\"type\":\"ready\",\"seq\":3}");
        var combat = await c.WaitForType("combat");
        Assert.NotEmpty((List<object?>)combat["events"]!);
        await c.WaitForType("round_result");
        // The next planning phase follows on its own once playback time is up.
        await c.WaitFor(m => (string)m["type"]! == "phase" && (string)m["phase"]! == "planning" && (string)m["round"]! == "1-2");
    }

    [Fact]
    public async Task Two_humans_share_a_public_lobby()
    {
        await using var a = await Client.Connect(_ws);
        await using var b = await Client.Connect(_ws);
        await a.Send("{\"type\":\"join\",\"name\":\"Alice\"}");
        await b.Send("{\"type\":\"join\",\"name\":\"Bob\"}");
        var wa = await a.WaitForType("welcome");
        var wb = await b.WaitForType("welcome");
        Assert.Equal(wa["lobby"], wb["lobby"]);
        Assert.NotEqual(wa["seat"], wb["seat"]);
        var names = ((List<object?>)wa["seats"]!).Select(s => (string)((Dictionary<string, object?>)s!)["name"]!).ToList();
        Assert.Contains("Alice", names);
        Assert.Contains("Bob", names);
    }
}
