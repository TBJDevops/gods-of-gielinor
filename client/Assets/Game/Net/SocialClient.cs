using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Client.Net
{
    public static class ChatChannels
    {
        public const string Global = "global", Party = "party", Match = "match", Direct = "direct";
    }

    public sealed class ChatLine
    {
        /// <summary>For reporting it; 0 for old ones.</summary>
        public long Id { get; internal set; }
        public string Channel { get; internal set; }
        /// <summary>An account, or null for a notice from the server.</summary>
        public string From { get; internal set; }
        public string Name { get; internal set; }
        public string To { get; internal set; }
        public string Text { get; internal set; }
        public DateTime AtUtc { get; internal set; }
    }

    public sealed class SocialFriend
    {
        public NetPlayer Player { get; internal set; }
        /// <summary>"offline", "online", "queue" or "match".</summary>
        public string Status { get; internal set; }
        public bool IsOnline => Status != "offline";
    }

    public sealed class SocialParty
    {
        public string Id { get; internal set; }
        public string Leader { get; internal set; }
        public List<SocialFriend> Members { get; } = new List<SocialFriend>();
    }

    public sealed class PartyInvite
    {
        public string Party { get; internal set; }
        public NetPlayer From { get; internal set; }
        public DateTime AtUtc { get; internal set; }
    }

    /// <summary>
    /// The live connection to the platform's social hub: friends and what they do, parties, chat. It connects by itself and
    /// again after a break. Everything here belongs to the main thread: <see cref="Update"/> takes in what has arrived and
    /// raises the events.
    /// </summary>
    public sealed class SocialClient : IDisposable
    {
        private const int KeepLines = 100;
        private const int PingEveryMs = 25000;

        private readonly PlatformClient _platform;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private volatile Link _link;

        private sealed class Link
        {
            public ISocket Socket;
            public readonly ConcurrentQueue<string> Out = new ConcurrentQueue<string>();
            public volatile TaskCompletionSource<bool> Signal = Threads.NewSignal();
        }

        public bool Connected { get; private set; }
        public bool Registered { get; private set; }
        public bool Admin { get; private set; }
        public NetPlayer You { get; private set; }
        /// <summary>Players in the game when this one connected.</summary>
        public int Online { get; private set; }
        public List<SocialFriend> Friends { get; private set; } = new List<SocialFriend>();
        public List<NetPlayer> Incoming { get; private set; } = new List<NetPlayer>();
        public List<NetPlayer> Outgoing { get; private set; } = new List<NetPlayer>();
        public List<NetPlayer> Blocked { get; private set; } = new List<NetPlayer>();
        public SocialParty Party { get; private set; }
        /// <summary>When the server will be updated, and from when on no game starts before that; null = nothing is planned. Kept while
        /// the connection is away: the next welcome says whether it is over.</summary>
        public DateTime? UpdateAt { get; private set; }
        public DateTime? ClosesAt { get; private set; }
        public List<PartyInvite> Invites { get; } = new List<PartyInvite>();

        private readonly Dictionary<string, List<ChatLine>> _lines = new Dictionary<string, List<ChatLine>>();
        private readonly HashSet<string> _unread = new HashSet<string>();
        private readonly HashSet<string> _asked = new HashSet<string>();

        /// <summary>Friends, party, invites or the connection changed.</summary>
        public event Action Changed;
        /// <summary>The lines of this conversation changed (see <see cref="Lines"/>).</summary>
        public event Action<string> Spoke;
        /// <summary>A request didn't work: error code and what it was about.</summary>
        public event Action<string, string> Refused;
        /// <summary>A request worked: "asked", "friends" or "reported", and a name.</summary>
        public event Action<string, string> Done;
        /// <summary>The party's leader has started a search: follow this ticket.</summary>
        public event Action<string> Ticket;

        public SocialClient(PlatformClient platform)
        {
            _platform = platform;
            _ = Threads.Run(Run);
        }

        /// <summary>The conversation's key: a channel, or a friend's account.</summary>
        private static string KeyOf(ChatLine l, string me) => l.Channel != ChatChannels.Direct ? l.Channel : l.From == me ? l.To : l.From;

        /// <param name="conversation">"global", "party", "match", or a friend's account.</param>
        public IReadOnlyList<ChatLine> Lines(string conversation) => _lines.TryGetValue(conversation, out var l) ? l : (IReadOnlyList<ChatLine>)Array.Empty<ChatLine>();

        public bool IsUnread(string conversation) => _unread.Contains(conversation);
        public bool AnyUnreadFriend => _unread.Overlaps(FriendIds());
        private IEnumerable<string> FriendIds() { foreach (var f in Friends) yield return f.Player.Id; }

        public void MarkRead(string conversation)
        {
            if (_unread.Remove(conversation)) Changed?.Invoke();
        }

        public bool IsFriend(string account) => Friends.Exists(f => f.Player.Id == account);
        public bool IsLeader => Party != null && You != null && Party.Leader == You.Id;

        // ---------------- requests ----------------

        public void Say(string channel, string text, string to = null)
        {
            var w = Message("chat").Prop("channel", channel).Prop("text", text);
            if (to != null) w.Prop("to", to);
            Send(w);
        }

        /// <summary>Gets what was said with a friend before. Asks once.</summary>
        public void LoadHistory(string friend)
        {
            if (Connected && _asked.Add(friend)) Send(Message("history").Prop("id", friend));
        }

        public void AddFriend(string name) => Send(Message("friend_add").Prop("name", name));
        public void AddFriendById(string account) => Send(Message("friend_add").Prop("id", account));
        /// <summary>Ends a friendship, refuses a request or takes it back.</summary>
        public void RemoveFriend(string account) => Send(Message("friend_remove").Prop("id", account));
        public void Block(string account) => Send(Message("block").Prop("id", account));
        public void Unblock(string account) => Send(Message("unblock").Prop("id", account));
        public void Report(long line) => Send(Message("report").Prop("message", line));
        public void Invite(string account) => Send(Message("invite").Prop("id", account));

        public void Answer(PartyInvite invite, bool yes)
        {
            Invites.Remove(invite);
            Send(Message(yes ? "invite_accept" : "invite_decline").Prop("party", invite.Party));
            Changed?.Invoke();
        }

        public void LeaveParty() => Send(Message("party_leave"));
        public void Kick(string account) => Send(Message("party_kick").Prop("id", account));
        /// <param name="isPrivate">Only the party, with bots on the other seats; it isn't rated.</param>
        public void StartParty(bool isPrivate) => Send(Message("party_start").Prop("private", isPrivate));

        private static JsonWriter Message(string type) => new JsonWriter().Obj().Prop("type", type);

        private void Send(JsonWriter message)
        {
            var link = _link;
            if (link == null || !Connected) { Refused?.Invoke(PlatformErrors.Offline, ""); return; }
            link.Out.Enqueue(message.End().ToString());
            link.Signal.TrySetResult(true);
        }

        // ---------------- arriving ----------------

        /// <summary>Call once a frame.</summary>
        public void Update()
        {
            bool changed = false;
            while (_inbox.TryDequeue(out var text))
            {
                if (_cts.IsCancellationRequested) return;
                if (text == null) { Connected = false; Party = null; Invites.Clear(); _asked.Clear(); changed = true; continue; }
                try { changed |= Take((Dictionary<string, object>)Json.Parse(text)); }
                catch (Exception e) when (e is FormatException || e is InvalidCastException || e is KeyNotFoundException || e is NullReferenceException) { } // from a newer server
            }
            if (Invites.RemoveAll(i => DateTime.UtcNow - i.AtUtc > TimeSpan.FromMinutes(2)) > 0) changed = true;
            if (changed) Changed?.Invoke();
        }

        private bool Take(Dictionary<string, object> m)
        {
            switch (Fields.Text(m, "type"))
            {
                case "welcome":
                    Connected = true;
                    Online = Fields.Number(m, "online");
                    TakeYou(m);
                    TakeUpdate(m);
                    _lines.Remove(ChatChannels.Global);
                    foreach (var l in Fields.List(m, "chat")) Add(ReadLine(l), false);
                    Spoke?.Invoke(ChatChannels.Global);
                    return true;
                case "you": TakeYou(m); return true;
                case "update": TakeUpdate(m); return true;
                case "friends":
                    Friends = new List<SocialFriend>();
                    foreach (var f in Fields.List(m, "friends")) Friends.Add(ReadFriend(f));
                    Friends.Sort((a, b) => a.IsOnline != b.IsOnline ? (a.IsOnline ? -1 : 1) : string.Compare(a.Player.Name, b.Player.Name, StringComparison.OrdinalIgnoreCase));
                    Incoming = Players(m, "incoming");
                    Outgoing = Players(m, "outgoing");
                    Blocked = Players(m, "blocked");
                    return true;
                case "presence":
                    var friend = Friends.Find(f => f.Player.Id == Fields.Text(m, "id"));
                    if (friend == null) return false;
                    friend.Status = Fields.Text(m, "status") ?? "offline";
                    Friends.Sort((a, b) => a.IsOnline != b.IsOnline ? (a.IsOnline ? -1 : 1) : string.Compare(a.Player.Name, b.Player.Name, StringComparison.OrdinalIgnoreCase));
                    return true;
                case "party":
                    var p = Fields.Obj(m, "party");
                    if (p == null) { Party = null; _lines.Remove(ChatChannels.Party); Spoke?.Invoke(ChatChannels.Party); return true; }
                    var party = new SocialParty { Id = Fields.Text(p, "id"), Leader = Fields.Text(p, "leader") };
                    foreach (var member in Fields.List(p, "members")) party.Members.Add(ReadFriend(member));
                    Party = party;
                    return true;
                case "invite":
                    var invite = new PartyInvite { Party = Fields.Text(m, "party"), From = NetPlayer.Read(Fields.Obj(m, "from")), AtUtc = DateTime.UtcNow };
                    Invites.RemoveAll(i => i.Party == invite.Party);
                    Invites.Add(invite);
                    return true;
                case "queue":
                    if (Fields.Text(m, "ticket_id") is string ticket) Ticket?.Invoke(ticket);
                    return false;
                case "chat":
                    var line = ReadLine(m["line"]);
                    Add(line, line.From != You?.Id);
                    Spoke?.Invoke(KeyOf(line, You?.Id));
                    return line.Channel == ChatChannels.Direct;
                case "history":
                {
                    var id = Fields.Text(m, "id");
                    _lines.Remove(id);
                    foreach (var l in Fields.List(m, "lines")) Add(ReadLine(l), false);
                    Spoke?.Invoke(id);
                    return false;
                }
                case "notice":
                    foreach (var part in (Fields.Text(m, "text") ?? "").Split('\n'))
                        Add(new ChatLine { Channel = ChatChannels.Global, Text = part, AtUtc = DateTime.UtcNow }, false);
                    Spoke?.Invoke(ChatChannels.Global);
                    return false;
                case "done": Done?.Invoke(Fields.Text(m, "what"), Fields.Text(m, "name")); return false;
                case "error": Refused?.Invoke(Fields.Text(m, "code") ?? "", Fields.Text(m, "about") ?? ""); return false;
                default: return false;
            }
        }

        private void TakeUpdate(Dictionary<string, object> m)
        {
            var u = Fields.Obj(m, "update");
            UpdateAt = u == null ? (DateTime?)null : DateTime.UtcNow.AddMilliseconds(Fields.Number(u, "in_ms"));
            ClosesAt = u == null ? (DateTime?)null : DateTime.UtcNow.AddMilliseconds(Fields.Number(u, "open_ms"));
        }

        private void TakeYou(Dictionary<string, object> m)
        {
            You = NetPlayer.Read(Fields.Obj(m, "you"));
            Registered = Fields.Flag(m, "registered");
            Admin = Fields.Flag(m, "admin");
        }

        private static SocialFriend ReadFriend(object o)
        {
            var f = (Dictionary<string, object>)o;
            return new SocialFriend { Player = NetPlayer.Read(Fields.Obj(f, "player")), Status = Fields.Text(f, "status") ?? "offline" };
        }

        private static List<NetPlayer> Players(Dictionary<string, object> m, string key)
        {
            var list = new List<NetPlayer>();
            foreach (var p in Fields.List(m, key)) list.Add(NetPlayer.Read((Dictionary<string, object>)p));
            return list;
        }

        private static ChatLine ReadLine(object o)
        {
            var l = (Dictionary<string, object>)o;
            return new ChatLine
            {
                Id = Fields.Long(l, "id"), Channel = Fields.Text(l, "channel"), From = Fields.Text(l, "from"), Name = Fields.Text(l, "name"), To = Fields.Text(l, "to"), Text = Fields.Text(l, "text") ?? "",
                AtUtc = DateTimeOffset.FromUnixTimeSeconds(Fields.Long(l, "at")).UtcDateTime,
            };
        }

        private void Add(ChatLine line, bool unread)
        {
            var key = KeyOf(line, You?.Id);
            if (!_lines.TryGetValue(key, out var list)) _lines[key] = list = new List<ChatLine>();
            list.Add(line);
            if (list.Count > KeepLines) list.RemoveAt(0);
            if (unread) _unread.Add(key);
        }

        // ---------------- the connection ----------------

        private async Task Run()
        {
            int failures = 0, refused = 0;
            while (!_cts.IsCancellationRequested)
            {
                bool welcomed = false;
                try
                {
                    var token = await _platform.Access(refused > 0).ConfigureAwait(Threads.Same);
                    if (token != null)
                        using (var socket = Sockets.Create())
                        using (var ending = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
                        {
                            await socket.Connect(_platform.SocialUri, 10000, ending.Token).ConfigureAwait(Threads.Same);
                            await socket.Send(Message("hello").Prop("token", token).Prop("release", _platform.Release ?? "").End().ToString(), ending.Token).ConfigureAwait(Threads.Same);
                            var link = new Link { Socket = socket };
                            var sending = SendLoop(link, ending);
                            try
                            {
                                while (await socket.Receive(ending.Token).ConfigureAwait(Threads.Same) is string text)
                                {
                                    if (!welcomed) { welcomed = true; failures = refused = 0; _link = link; }
                                    _inbox.Enqueue(text);
                                }
                                if (socket.CloseCode == CloseCodes.BadJoin && ++refused >= 3) return; // signed out: a new account makes a new client
                            }
                            finally
                            {
                                ending.Cancel();
                                await sending.ConfigureAwait(Threads.Same);
                            }
                        }
                }
                catch (Exception e) when (e is IOException || e is OperationCanceledException || e is ObjectDisposedException) { }
                _link = null;
                if (welcomed) _inbox.Enqueue(null);
                int wait = Math.Min(30000, 1000 << Math.Min(failures++, 5));
                try { await Threads.Delay(wait + Math.Abs(Guid.NewGuid().GetHashCode() % 1000), _cts.Token).ConfigureAwait(Threads.Same); }
                catch (OperationCanceledException) { return; }
            }
        }

        private static async Task SendLoop(Link link, CancellationTokenSource ending)
        {
            try
            {
                var ping = Threads.Delay(PingEveryMs, ending.Token);
                while (!ending.IsCancellationRequested)
                {
                    await Task.WhenAny(link.Signal.Task, ping).ConfigureAwait(Threads.Same);
                    link.Signal = Threads.NewSignal();
                    while (link.Out.TryDequeue(out var text)) await link.Socket.Send(text, ending.Token).ConfigureAwait(Threads.Same);
                    if (!ping.IsCompleted) continue;
                    await link.Socket.Send("{\"type\":\"ping\"}", ending.Token).ConfigureAwait(Threads.Same);
                    ping = Threads.Delay(PingEveryMs, ending.Token);
                }
            }
            catch (Exception e) when (e is IOException || e is OperationCanceledException || e is ObjectDisposedException)
            {
                try { ending.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        public void Dispose() => _cts.Cancel();
    }
}
