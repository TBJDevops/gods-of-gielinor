using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Pantheon.Common;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

/// <summary>
/// The live part of the social system, over one WebSocket per game (<c>/v1/social</c>): who is online, friends, parties and
/// chat. Friends, blocks and direct messages are in the database; parties and public chat only live here.
/// The messages are described in docs/15-multiplayer.md. Guests may listen; to speak or have friends an account is needed.
/// </summary>
public sealed class SocialHub : BackgroundService
{
    public const int MaxText = 200, MaxParty = Matchmaker.SeatsPerMatch;
    private const int MaxMessageBytes = 4096, MaxConnections = 4000, MaxConnectionsPerAccount = 3, MaxConnectionsPerAddress = 40;
    /// <summary>For a client that reads slower than it is written to.</summary>
    private const int MaxWaitingBytes = 512 * 1024, SendWithinMs = 15000;
    private const int RememberedChat = 50, RememberedForReports = 500;
    /// <summary>Somebody whose connection broke keeps the place in the party for this long.</summary>
    private static readonly TimeSpan PartyGrace = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan InviteLife = TimeSpan.FromMinutes(2);

    private sealed class Connection
    {
        public required Session Session;
        public required string Address;
        public required WebSocket Socket;
        public string? Release; // of the game, as it says
        public readonly Channel<byte[]> Out = Channel.CreateBounded<byte[]>(256);
        public long Waiting; // bytes in Out
        public readonly CancellationTokenSource Closing = new();
    }

    /// <summary>One account that is here, or was a moment ago.</summary>
    private sealed class Session
    {
        public required PlayerCard Card;
        public bool Registered, Admin;
        public readonly List<Connection> Connections = new();
        public HashSet<string> Friends = new(), Blocked = new();
        public Party? Party;
        public string Status = Online;
        public DateTimeOffset Left;
        public TokenBucket Chat = null!;
        public TokenBucket Actions = null!;
        public string Id => Card.Id;
    }

    private sealed class Party
    {
        public readonly string Id = "p" + Store.RandomId();
        public required Session Leader;
        public readonly List<Session> Members = new();
        public readonly Dictionary<string, DateTimeOffset> Invited = new();
    }

    private sealed record Said(long Id, string Channel, string From, string Name, string Text, long At);

    public const string Offline = "offline", Online = "online", Queue = "queue", InMatch = "match";
    private const string Global = "global", PartyChannel = "party", Match = "match", Direct = "direct";

    private readonly PlatformOptions _options;
    private readonly Store _store;
    private readonly Matchmaker _matchmaker;
    private readonly IMatchAllocator _allocator;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly string[] _blockedWords;
    private readonly Dictionary<string, Session> _sessions = new();
    private readonly ConnectionLimiter _connections = new(MaxConnections, MaxConnectionsPerAddress);
    private readonly List<Said> _said = new();
    private long _lastSaid;
    private readonly object _lock = new();

    /// <summary>Somebody was banned: their access tokens must stop working.</summary>
    public event Action? Revoked;

    private readonly ReleaseWatch _releases;
    private readonly UpdatePlan _update;

    public SocialHub(PlatformOptions options, Store store, Matchmaker matchmaker, IMatchAllocator allocator, ReleaseWatch releases, UpdatePlan update, TimeProvider time, ILogger<SocialHub> log)
    {
        _update = update;
        _releases = releases;
        _options = options;
        _store = store;
        _matchmaker = matchmaker;
        _allocator = allocator;
        _time = time;
        _log = log;
        foreach (var id in options.Admins.Where(a => store.Card(a) == null)) _log.LogWarning("Platform__Admins has {Id}, which is no account's id. Type /me into the chat to get yours", id);
        _blockedWords = options.BlockedWords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(w => w.ToLowerInvariant()).ToArray();
        matchmaker.Changed += Refresh;
    }

    public int OnlineCount { get { lock (_lock) return _sessions.Values.Count(s => s.Connections.Count > 0); } }

    private long NowMs => _time.GetUtcNow().ToUnixTimeMilliseconds();

    // ---------------- the connection ----------------

    /// <param name="authenticate">Access token → account, or null.</param>
    public async Task Handle(HttpContext context, Func<string, string?> authenticate)
    {
        if (!context.WebSockets.IsWebSocketRequest) throw new ApiError(400, "bad_request");
        var address = Hosting.AddressKey(context);
        if (!_connections.TryOpen(address)) throw new ApiError(429, "rate_limited");
        Connection? connection = null;
        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
            var buffer = new byte[MaxMessageBytes];
            using (var patience = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
            {
                patience.CancelAfter(TimeSpan.FromSeconds(10));
                var hello = await Receive(socket, buffer, patience.Token);
                // The token comes in the first message and not in the address, because addresses end up in logs.
                var account = hello != null && Text(hello.RootElement, "type") == "hello" && Text(hello.RootElement, "token") is { } token ? authenticate(token) : null;
                if (account == null) { await Close(socket, CloseCodes.BadJoin, "unauthorized"); return; }
                connection = Enter(account, address, socket);
                if (connection == null) { await Close(socket, CloseCodes.Full, "too many connections"); return; }
                connection.Release = Text(hello!.RootElement, "release");
            }
            Refresh(connection.Session.Id); // the friends see it
            using var ending = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, connection.Closing.Token);
            var sending = Send(connection, ending.Token);
            try
            {
                while (await Receive(socket, buffer, ending.Token) is { } message)
                    using (message) Act(connection, message.RootElement);
            }
            finally
            {
                connection.Out.Writer.TryComplete();
                connection.Closing.Cancel();
                try { await sending; } catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            }
            await Close(socket, CloseCodes.Finished, "");
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or JsonException or IOException) { }
        finally
        {
            _connections.Close(address);
            if (connection != null) Exit(connection);
        }
    }

    private static async Task Close(WebSocket socket, int code, string why)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived)) return;
        using var patience = new CancellationTokenSource(2000);
        try { await socket.CloseOutputAsync((WebSocketCloseStatus)code, why, patience.Token); }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    }

    /// <summary>One whole message, or null at the end. Too long a message ends the connection.</summary>
    private static async Task<JsonDocument?> Receive(WebSocket socket, byte[] buffer, CancellationToken ct)
    {
        int length = 0;
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(length), ct);
            if (part.MessageType == WebSocketMessageType.Close) return null;
            length += part.Count;
            if (part.EndOfMessage) break;
            if (length == buffer.Length) return null;
        }
        var doc = JsonDocument.Parse(buffer.AsMemory(0, length).ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
        return doc.RootElement.ValueKind == JsonValueKind.Object ? doc : null;
    }

    private static async Task Send(Connection c, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await foreach (var message in c.Out.Reader.ReadAllAsync(ct))
        {
            patience.CancelAfter(SendWithinMs);
            try { await c.Socket.SendAsync(message, WebSocketMessageType.Text, true, patience.Token); }
            catch { c.Closing.Cancel(); throw; }
            patience.CancelAfter(Timeout.Infinite);
            Interlocked.Add(ref c.Waiting, -message.Length);
        }
    }

    private static string? Text(JsonElement message, string name) =>
        message.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static void Tell(Connection c, object message)
    {
        // A client that doesn't read is cut off. It connects again and gets everything anew.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, Wire.Json);
        if (Interlocked.Add(ref c.Waiting, bytes.Length) > MaxWaitingBytes || !c.Out.Writer.TryWrite(bytes)) c.Closing.Cancel();
    }

    private static void Tell(Session s, object message) { foreach (var c in s.Connections) Tell(c, message); }

    // ---------------- coming and going ----------------

    private Connection? Enter(string account, string address, WebSocket socket)
    {
        var card = _store.Card(account);
        if (card == null) return null;
        bool registered = _store.IsRegistered(account);
        var relations = _store.RelationsOf(account);
        lock (_lock)
        {
            if (!_sessions.TryGetValue(account, out var s))
                _sessions[account] = s = new Session { Card = card, Chat = new TokenBucket(0.5, 5, NowMs), Actions = new TokenBucket(4, 30, NowMs), Status = Offline };
            if (s.Connections.Count >= MaxConnectionsPerAccount) return null;
            s.Card = card;
            s.Registered = registered;
            s.Admin = IsAdmin(account, registered);
            SetRelations(s, relations);
            var c = new Connection { Session = s, Address = address, Socket = socket };
            s.Connections.Add(c);
            Tell(c, new
            {
                type = "welcome", you = card, registered, admin = s.Admin,
                online = _sessions.Values.Count(o => o.Connections.Count > 0), update = _update.Message,
                chat = _said.Where(m => m.Channel == Global && !s.Blocked.Contains(m.From)).TakeLast(RememberedChat).Select(Line),
            });
            Tell(c, FriendsMessage(relations));
            if (s.Party != null) Tell(c, PartyMessage(s.Party));
            return c;
        }
    }

    private void Exit(Connection c)
    {
        lock (_lock)
        {
            c.Session.Connections.Remove(c);
            if (c.Session.Connections.Count > 0) return;
            c.Session.Left = _time.GetUtcNow();
        }
        Refresh(c.Session.Id);
    }

    private static void SetRelations(Session s, Relations r)
    {
        s.Friends = r.Friends.Select(f => f.Id).ToHashSet();
        s.Blocked = r.Blocked.Select(b => b.Id).ToHashSet();
    }

    private object FriendsMessage(Relations r) => new
    {
        type = "friends",
        friends = r.Friends.Select(f => new { player = f, status = StatusOf(f.Id) }),
        r.Incoming, r.Outgoing, r.Blocked,
    };

    private string StatusOf(string account) => _sessions.TryGetValue(account, out var s) ? s.Status : Offline;

    /// <summary>Reads the friends of an account again and sends them.</summary>
    private void RelationsChanged(string account)
    {
        var relations = _store.RelationsOf(account);
        lock (_lock)
        {
            if (!_sessions.TryGetValue(account, out var s)) return;
            SetRelations(s, relations);
            Tell(s, FriendsMessage(relations));
        }
    }

    /// <summary>The player's name, look or registration changed.</summary>
    public void ProfileChanged(string account)
    {
        if (_store.Card(account) is not { } card) { Drop(account); return; }
        bool registered = _store.IsRegistered(account);
        lock (_lock)
        {
            if (!_sessions.TryGetValue(account, out var s)) return;
            s.Card = card;
            s.Registered = registered;
            s.Admin = IsAdmin(account, registered);
            Tell(s, new { type = "you", you = card, registered, admin = s.Admin });
            if (s.Party != null) Tell(s.Party, PartyMessage(s.Party));
        }
    }

    /// <summary>Ends all connections of an account (banned, signed out everywhere, deleted).</summary>
    public void Drop(string account)
    {
        lock (_lock)
            if (_sessions.TryGetValue(account, out var s)) foreach (var c in s.Connections) c.Closing.Cancel();
    }

    /// <summary>Works out what somebody is doing and tells their friends if it changed.</summary>
    private void Refresh(string account) => Refresh(account, _store.MatchesOf(account).Count > 0);

    private void Refresh(string account, bool inMatch)
    {
        string? ticket = _matchmaker.TicketOf(account);
        lock (_lock)
        {
            if (!_sessions.TryGetValue(account, out var s)) return;
            var status = s.Connections.Count == 0 ? Offline : ticket != null ? Queue : inMatch ? InMatch : Online;
            if (status == s.Status) return;
            bool wasQueue = s.Status == Queue;
            s.Status = status;
            // The player's own game follows this ticket; a party's leader starts the search for everybody.
            if (status == Queue || wasQueue) Tell(s, new { type = "queue", ticketId = ticket });
            foreach (var friend in s.Friends)
                if (_sessions.TryGetValue(friend, out var f)) Tell(f, new { type = "presence", id = account, status });
            if (s.Party != null) Tell(s.Party, PartyMessage(s.Party));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                try { Sweep(); } catch (Exception e) { _log.LogError(e, "the social sweep failed"); }
        }
        catch (OperationCanceledException) { }
        lock (_lock) foreach (var c in _sessions.Values.SelectMany(s => s.Connections)) c.Closing.Cancel();
    }

    /// <summary>Notices matches that ended, and forgets who has been gone for a while.</summary>
    private void Sweep()
    {
        var playing = _store.PlayersInMatches();
        List<string> here;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            foreach (var s in _sessions.Values.Where(s => s.Connections.Count == 0 && now - s.Left > PartyGrace).ToList())
            {
                if (s.Party != null) Leave(s);
                _sessions.Remove(s.Id);
            }
            foreach (var p in _sessions.Values.Select(s => s.Party).OfType<Party>().Distinct())
                foreach (var old in p.Invited.Where(i => now - i.Value > InviteLife).Select(i => i.Key).ToList()) p.Invited.Remove(old);
            here = _sessions.Keys.ToList();
        }
        foreach (var account in here) Refresh(account, playing.Contains(account));
    }

    // ---------------- what players do ----------------

    private void Act(Connection c, JsonElement message)
    {
        var s = c.Session;
        var type = Text(message, "type") ?? "";
        if (type == "ping") { Tell(c, new { type = "pong" }); return; }
        try
        {
            lock (_lock) if (!s.Actions.TryTake(NowMs)) throw new ApiError(429, "rate_limited");
            if (!s.Registered) throw new ApiError(403, "register_first");
            string Need(string name) => Text(message, name) is { Length: > 0 and <= 64 } v ? v : throw new ApiError(400, "bad_request");
            switch (type)
            {
                case "chat": Chat(c, Text(message, "channel") ?? "", Text(message, "to"), Text(message, "text")); break;
                case "history": Tell(c, History(s, Need("id"))); break;
                case "friend_add":
                {
                    var other = Text(message, "id") is { Length: > 0 and <= 64 } id ? _store.Card(id) : _store.FindPlayer(Need("name"));
                    if (other == null || !_store.IsRegistered(other.Id)) throw new ApiError(404, "unknown_player");
                    var result = _store.Befriend(s.Id, other.Id);
                    RelationsChanged(s.Id);
                    if (result != null) RelationsChanged(other.Id);
                    Tell(c, new { type = "done", what = result == true ? "friends" : "asked", name = other.Name });
                    break;
                }
                case "friend_remove": { var id = Need("id"); if (_store.Unfriend(s.Id, id)) RelationsChanged(id); RelationsChanged(s.Id); break; }
                case "block":
                {
                    var other = _store.Card(Need("id")) ?? throw new ApiError(404, "unknown_player");
                    if (_store.Block(s.Id, other.Id)) RelationsChanged(other.Id);
                    RelationsChanged(s.Id);
                    break;
                }
                case "unblock": _store.Unblock(s.Id, Need("id")); RelationsChanged(s.Id); break;
                case "report": Report(s, message.TryGetProperty("message", out var m) && m.TryGetInt64(out long said) ? said : 0); Tell(c, new { type = "done", what = "reported" }); break;
                case "invite": Invite(s, Need("id")); break;
                case "invite_accept": Accept(s, Need("party")); break;
                case "invite_decline": lock (_lock) FindParty(Need("party"))?.Invited.Remove(s.Id); break;
                case "party_leave": { lock (_lock) if (s.Party != null) Leave(s); break; }
                case "party_kick":
                    lock (_lock)
                    {
                        var kicked = s.Party is { } p && p.Leader == s ? p.Members.Find(x => x.Id == Need("id") && x != s) : null;
                        Leave(kicked ?? throw new ApiError(403, "not_leader"));
                    }
                    break;
                case "party_start": StartSearch(s, message.TryGetProperty("private", out var v) && v.ValueKind == JsonValueKind.True); break;
                case "party_stop": _matchmaker.LeaveAny(s.Id); break;
                default: throw new ApiError(400, "bad_request");
            }
        }
        catch (ApiError e) { Tell(c, new { type = "error", code = e.Code, about = type }); }
        catch (Exception e)
        {
            _log.LogError(e, "social message {Type} failed", type.Length > 20 ? "?" : type);
            Tell(c, new { type = "error", code = "internal", about = type });
        }
    }

    // ---------------- parties ----------------

    private Party? FindParty(string id) => _sessions.Values.Select(s => s.Party).FirstOrDefault(p => p?.Id == id);

    private static object PartyMessage(Party p) => new
    {
        type = "party",
        party = new { id = p.Id, leader = p.Leader.Id, members = p.Members.Select(m => new { player = m.Card, status = m.Status }) },
    };

    private static void Tell(Party p, object message) { foreach (var m in p.Members) Tell(m, message); }

    private void Invite(Session s, string id)
    {
        lock (_lock)
        {
            if (!s.Friends.Contains(id)) throw new ApiError(403, "not_friends");
            if (!_sessions.TryGetValue(id, out var other) || other.Connections.Count == 0) throw new ApiError(409, "offline");
            if (s.Party != null && s.Party.Leader != s) throw new ApiError(403, "not_leader");
            if (s.Party == null)
            {
                s.Party = new Party { Leader = s };
                s.Party.Members.Add(s);
                Tell(s.Party, PartyMessage(s.Party));
            }
            if (s.Party.Members.Contains(other)) return;
            if (s.Party.Members.Count >= MaxParty) throw new ApiError(409, "party_full");
            s.Party.Invited[id] = _time.GetUtcNow();
            Tell(other, new { type = "invite", party = s.Party.Id, from = s.Card });
        }
    }

    private void Accept(Session s, string id)
    {
        string leader;
        lock (_lock)
        {
            var p = FindParty(id);
            if (p == null || !p.Invited.Remove(s.Id)) throw new ApiError(404, "invite_gone");
            if (p.Members.Count >= MaxParty) throw new ApiError(409, "party_full");
            if (s.Party != null) Leave(s);
            s.Party = p;
            p.Members.Add(s);
            leader = p.Leader.Id;
            Tell(p, PartyMessage(p));
        }
        // Whoever searches already would play without the new one.
        _matchmaker.LeaveAny(leader);
        _matchmaker.LeaveAny(s.Id);
    }

    /// <summary>Inside the lock.</summary>
    private void Leave(Session s)
    {
        var p = s.Party!;
        p.Members.Remove(s);
        s.Party = null;
        Tell(s, new { type = "party", party = (object?)null });
        if (p.Members.Count <= 1)
        {
            foreach (var last in p.Members) { last.Party = null; Tell(last, new { type = "party", party = (object?)null }); }
            p.Members.Clear();
        }
        else
        {
            if (p.Leader == s) p.Leader = p.Members[0];
            Tell(p, PartyMessage(p));
        }
        // Their search ends too, as it was for all of them. Not here: it calls back into this class.
        Task.Run(() => _matchmaker.LeaveAny(s.Id));
    }

    private void StartSearch(Session s, bool isPrivate)
    {
        List<QueuePlayer> players;
        lock (_lock)
        {
            if (s.Party == null) throw new ApiError(409, "no_party");
            if (s.Party.Leader != s) throw new ApiError(403, "not_leader");
            if (s.Party.Members.Any(m => m.Connections.Count == 0)) throw new ApiError(409, "member_offline");
            if (Protocol.IsOlder(s.Connections[0].Release, _releases.Required)) throw new ApiError(426, "update_required");
            if (s.Party.Members.Any(m => Protocol.IsOlder(m.Connections[0].Release, _releases.Required))) throw new ApiError(409, "member_outdated");
            players = s.Party.Members.OrderBy(m => m == s ? 0 : 1).Select(m => new QueuePlayer(m.Id, m.Connections[0].Address)).ToList();
        }
        _matchmaker.Join(players, isPrivate);
    }

    // ---------------- chat ----------------

    /// <summary>One line without control characters and long gaps; "" if nothing is left.</summary>
    public static string CleanText(string? text)
    {
        var sb = new StringBuilder();
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsWhiteSpace(rune)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); }
            else if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned) continue;
            // A few marks belong to a letter; dozens draw over the lines around it.
            else if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark && sb.Length > 1 && CharUnicodeInfo.GetUnicodeCategory(sb[^1]) == category && CharUnicodeInfo.GetUnicodeCategory(sb[^2]) == category) continue;
            else sb.Append(rune.ToString());
            if (sb.Length >= MaxText) break;
        }
        return sb.ToString().Trim();
    }

    private string Censor(string text)
    {
        foreach (var word in _blockedWords) text = text.Replace(word, new string('*', word.Length), StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private static object Line(Said m) => new { m.Id, m.Channel, m.From, m.Name, m.Text, m.At };

    private void Chat(Connection c, string channel, string? to, string? text)
    {
        var s = c.Session;
        text = CleanText(text);
        if (text.Length == 0) return;
        if (text[0] == '/') { Command(c, text); return; }
        lock (_lock) if (!s.Chat.TryTake(NowMs)) throw new ApiError(429, "slow_down");
        if (_store.IsMuted(s.Id)) throw new ApiError(403, "muted");
        text = Censor(text);

        if (channel == Direct)
        {
            if (to == null || !_store.AreFriends(s.Id, to)) throw new ApiError(403, "not_friends");
            var dm = _store.AddMessage(s.Id, to, text);
            lock (_lock)
            {
                var said = Remember(Direct, s, text);
                var line = new { type = "chat", line = new { said.Id, Channel = Direct, said.From, said.Name, said.Text, said.At, To = dm.To } };
                Tell(s, line);
                if (_sessions.TryGetValue(to, out var other)) Tell(other, line);
            }
            return;
        }
        var match = channel == Match ? _store.PlayersWith(s.Id) : null;
        lock (_lock)
        {
            IEnumerable<Session> listeners = channel switch
            {
                Global => _sessions.Values,
                PartyChannel => s.Party?.Members ?? throw new ApiError(409, "no_party"),
                Match => match!.Count == 0 ? throw new ApiError(409, "no_match") : match.Append(s.Id).Distinct().Where(_sessions.ContainsKey).Select(id => _sessions[id]),
                _ => throw new ApiError(400, "bad_request"),
            };
            var message = new { type = "chat", line = Line(Remember(channel, s, text)) };
            foreach (var l in listeners) if (!l.Blocked.Contains(s.Id)) Tell(l, message);
        }
    }

    private Said Remember(string channel, Session from, string text)
    {
        var said = new Said(++_lastSaid, channel, from.Id, from.Card.Name, text, _time.GetUtcNow().ToUnixTimeSeconds());
        _said.Add(said);
        if (_said.Count > RememberedForReports) _said.RemoveAt(0);
        return said;
    }

    private object History(Session s, string other) => new
    {
        type = "history", id = other,
        lines = _store.AreFriends(s.Id, other)
            ? _store.Messages(s.Id, other).Select(m => new { Id = 0, Channel = Direct, m.From, m.To, m.Text, At = m.SentAt })
            : throw new ApiError(403, "not_friends"),
    };

    /// <summary>Keeps what was said as the server saw it, not as the reporter tells it.</summary>
    private void Report(Session s, long id)
    {
        Said? said;
        lock (_lock) said = _said.Find(m => m.Id == id);
        // Only what the reporter could read. Private messages name their two people, but only the receiver can report them.
        if (said == null || said.From == s.Id || said.Channel == Direct && !_store.AreFriends(s.Id, said.From)) throw new ApiError(404, "unknown_message");
        _store.Report(s.Id, said.From, $"[{said.Channel}] {said.Text}");
        _log.LogInformation("a chat message was reported");
    }

    // ---------------- moderation ----------------

    /// <summary>Admins are account ids and not names: a name is free again when its owner takes another one.</summary>
    private bool IsAdmin(string account, bool registered) => registered && _options.Admins.Contains(account);

    private static string Minutes(int n) => n == 1 ? "1 minute" : n + " minutes";

    /// <summary>The countdown for the games that know it, and a line in the chat for all.</summary>
    private void TellUpdate(string text)
    {
        lock (_lock)
            foreach (var s in _sessions.Values)
            {
                Tell(s, new { type = "update", update = _update.Message });
                Tell(s, new { type = "notice", text });
            }
    }

    /// <summary>Commands for the accounts in Platform__Admins, typed into the chat. They work in every channel.</summary>
    private void Command(Connection c, string text)
    {
        void Answer(string answer) => Tell(c, new { type = "notice", text = answer });
        if (text.Trim() == "/me") { Answer("Your account's id is " + c.Session.Id); return; }
        if (!IsAdmin(c.Session.Id, c.Session.Registered)) throw new ApiError(400, "unknown_command");
        var parts = text.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        // Names may have spaces: "/mute 60 Iron Man"
        (int amount, PlayerCard player) Target(string use)
        {
            if (parts.Length < 3 || !int.TryParse(parts[1], out int n) || n < 0 || n > 100000) throw new ApiError(400, "unknown_command");
            return (n, _store.FindPlayer(parts[2]) ?? throw new ApiError(404, "unknown_player"));
        }
        switch (parts[0])
        {
            case "/mute": { var (minutes, p) = Target("minutes"); _store.Mute(p.Id, TimeSpan.FromMinutes(minutes)); Answer($"{p.Name} can't chat for {minutes} minutes"); break; }
            case "/ban":
            {
                var (hours, p) = Target("hours");
                _store.Ban(p.Id, TimeSpan.FromHours(hours));
                _matchmaker.LeaveAny(p.Id);
                Revoked?.Invoke();
                Drop(p.Id);
                Answer($"{p.Name} is banned for {hours} hours");
                break;
            }
            case "/reports":
            {
                var open = _store.OpenReports();
                Answer(open.Count == 0 ? "No open reports" : string.Join("\n", open.Select(r => $"#{r.Id} {r.Reported}: {r.Said} (from {r.Reporter})")));
                break;
            }
            case "/close" when parts.Length > 1 && parts[1] == "all": _store.CloseReport(null); Answer("All reports closed"); break;
            case "/close" when parts.Length > 1 && long.TryParse(parts[1], out long id): _store.CloseReport(id); Answer($"Report {id} closed"); break;
            case "/announce" when text.Length > 10: lock (_lock) foreach (var s in _sessions.Values) Tell(s, new { type = "notice", text = Censor(text[10..].Trim()) }); break;
            case "/drain": _allocator.Draining = true; Answer($"No new matches. {_allocator.Running} are running"); break;
            case "/resume": _allocator.Draining = false; Answer("New matches start again"); break;
            case "/update" when parts.Length == 2 && parts[1] == "off":
                if (_update.Left == null) { Answer("No update is planned"); break; }
                _update.Cancel();
                TellUpdate("The server update is called off");
                break;
            case "/update" when parts.Length == 2 && int.TryParse(parts[1], out int minutes) && minutes is >= 1 and <= UpdatePlan.MaxMinutes:
            {
                _update.Set(TimeSpan.FromMinutes(minutes));
                TellUpdate($"The server is updated in {Minutes(minutes)}. Games that are running are played to the end");
                Answer(_update.Closed ? $"No new games from now on: one takes up to {Minutes(_options.GameMinutes)}. {_allocator.Running} are running"
                    : $"New games start for another {Minutes((int)Math.Ceiling(_update.OpenFor!.Value.TotalMinutes))}");
                break;
            }
            case "/status": Answer($"{OnlineCount} online, {_matchmaker.Queued} searching, {_allocator.Running} matches{(_allocator.Draining ? ", draining" : "")}{(_update.Left is { } left ? $", update in {Minutes((int)Math.Ceiling(left.TotalMinutes))}" : "")}{(_update.Closed ? ", no new games" : "")}"); break;
            case "/help": Answer("/mute MINUTES NAME, /ban HOURS NAME (0 lifts it), /reports, /close NUMBER or all, /announce TEXT, /update MINUTES or off, /drain, /resume, /status"); break;
            default: throw new ApiError(400, "unknown_command");
        }
        _log.LogInformation("admin {Account} used {Command}", c.Session.Id, parts[0]);
    }
}
