using Pantheon.Client.Net;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.LoadTest;

/// <summary>Plays a match through the client's own connection code: picks a god, buys what it can, fills its board.</summary>
public sealed class SimulatedPlayer : IDisposable
{
    private readonly WebSocketConnection _connection;
    private readonly bool _hurry;
    private readonly Random _random;
    private readonly HashSet<string> _readyRounds = new();
    private int _seq;
    private string _phase = "";

    public int Seat { get; private set; } = -1;
    public int Welcomes { get; private set; }
    public int Combats { get; private set; }
    public long Received { get; private set; }
    public Dictionary<string, object?>? GameOver { get; private set; }
    public List<string> Refusals { get; } = new();
    public List<string> Seen { get; } = new();
    public WebSocketConnection Connection => _connection;

    /// <param name="hurry">Press "ready" every round instead of letting the time run out.</param>
    public SimulatedPlayer(MatchTicket match, string name, bool hurry, int seed = 1)
    {
        _connection = new WebSocketConnection(match.Url, name, match.JoinToken);
        _hurry = hurry;
        _random = new Random(seed);
    }

    /// <summary>Plays until the game is over, the connection is given up, or <paramref name="until"/> says stop.</summary>
    public async Task Play(CancellationToken ct, Func<bool>? until = null)
    {
        while (GameOver == null && !_connection.IsClosed && until?.Invoke() != true)
        {
            while (GameOver == null && _connection.TryReceive(out var json)) Handle(json);
            await Task.Delay(5, ct);
        }
    }

    private void Send(string type, Action<JsonWriter>? fields = null)
    {
        var w = new JsonWriter().Obj().Prop("type", type);
        fields?.Invoke(w);
        _connection.Send(w.Prop("seq", ++_seq).End().ToString());
    }

    private void Handle(string json)
    {
        Received += json.Length;
        var m = (Dictionary<string, object?>)Json.Parse(json)!;
        var type = (string)m["type"]!;
        Seen.Add(type);
        switch (type)
        {
            case MessageTypes.Welcome: Seat = (int)(long)m["seat"]!; Welcomes++; break;
            case MessageTypes.Phase:
                _phase = (string)m["phase"]!;
                if (_phase == SessionPhases.PatronPick)
                {
                    var gods = (List<object?>)m["gods"]!;
                    Send(MessageTypes.PickPatron, w => w.Prop("god", (string)gods[_random.Next(gods.Count)]!));
                }
                break;
            case MessageTypes.State: if (_phase == SessionPhases.Planning) Plan((string)m["round"]!, (Dictionary<string, object?>)m["you"]!); break;
            case MessageTypes.Combat: Combats++; break;
            case MessageTypes.Ack: if (m["ok"] is false) Refusals.Add((string)m["error"]!); break;
            case MessageTypes.GameOver: GameOver = m; break;
        }
    }

    /// <summary>One turn's intents, all at once, when the round's first state arrives.</summary>
    private void Plan(string round, Dictionary<string, object?> you)
    {
        if (!_readyRounds.Add(round)) return;
        if (you["alive"] is true)
        {
            if (((List<object?>)you["offer"]!).FirstOrDefault() is string champion) Send(MessageTypes.PickChampion, w => w.Prop("id", champion));
            for (int slot = 0; slot < 5; slot++) { int s = slot; Send(MessageTypes.Buy, w => w.Prop("slot", s)); }
            var units = ((List<object?>)you["units"]!).Cast<Dictionary<string, object?>>().ToList();
            int onBoard = units.Count(u => u["board"] is true), next = 0;
            var taken = units.Where(u => u["board"] is true).Select(u => ((long)u["col"]!, (long)u["row"]!)).ToHashSet();
            foreach (var u in units.Where(u => u["board"] is false))
            {
                if (onBoard >= (long)you["board_slots"]!) break;
                while (taken.Contains((next % 7, next / 7))) next++;
                int col = next % 7, row = next / 7;
                next++;
                onBoard++;
                Send(MessageTypes.Place, w => w.Prop("unit", (long)u["id"]!).Prop("col", col).Prop("row", row));
            }
            if ((long)you["gold"]! > 20) Send(MessageTypes.BuyXp);
        }
        if (_hurry) Send(MessageTypes.Ready);
    }

    public void Dispose() => _connection.Dispose();
}
