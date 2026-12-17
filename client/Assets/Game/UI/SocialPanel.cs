using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// Friends, party and chat (docs/15-multiplayer.md). In the menu it stands under the player's card; during a game the
    /// Chat button opens it. It shows what the <see cref="SocialClient"/> knows and keeps nothing itself but the open tab.
    /// </summary>
    public sealed class SocialPanel
    {
        public const float Width = 440;

        public readonly VisualElement Root;
        private readonly Ui _ui;
        private readonly VisualElement _invites, _party, _tabs, _chat, _friends, _talks, _people, _closed;
        private readonly ScrollView _lines;
        private readonly TextField _say, _add;
        private SocialClient _social;
        private bool _showFriends, _dirty = true;
        private string _talk = ChatChannels.Global;
        private readonly List<string> _direct = new List<string>(); // open conversations with friends

        /// <summary>The player chose an account thing: "create", "sign_in", "register".</summary>
        public Action<string> OnAccount;

        public SocialPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
            Root.style.width = Width;
            _closed = Skin.Column(Root);
            _invites = Skin.Column(Root);
            _party = Skin.Column(Root);
            _tabs = Skin.Row(Root);
            foreach (var e in new[] { _closed, _invites, _party, _tabs }) e.style.flexShrink = 0;

            _chat = Filling(Skin.Column(Root));
            _talks = Skin.Wrap(_chat);
            _talks.style.flexShrink = 0;
            var well = Filling(Skin.Well(_chat, 8));
            _lines = Skin.Scroll(well);
            var write = Skin.Row(_chat);
            write.style.marginTop = 6;
            write.style.flexShrink = 0;
            bool touch = Application.isMobilePlatform; // Enter on a phone only puts its keyboard away
            _say = Skin.Field(write, null, "", Width - 20 - (touch ? 108 : 0));
            _say.maxLength = 200;
            if (touch) Skin.Button(write, "Send", Speak, 100, 44).style.marginRight = 0;
            OnEnter(_say, () => { Speak(); _say.schedule.Execute(() => _say.Focus()); });

            _friends = Filling(Skin.Column(Root));
            var row = Skin.Row(_friends);
            row.style.flexShrink = 0;
            _add = Skin.Field(row, null, "", Width - 20 - 108);
            _add.maxLength = State.Profile.NameLength;
            _add.textEdition.placeholder = "Name of a player";
            Skin.Button(row, "Add", AddTyped, 100, 44).style.marginRight = 0;
            OnEnter(_add, AddTyped);
            _people = Skin.Scroll(Filling(Skin.Well(_friends, 8))).contentContainer;
        }

        private static VisualElement Filling(VisualElement e)
        {
            e.style.flexGrow = 1;
            e.style.flexShrink = 1;
            e.style.flexBasis = 0;
            e.style.minHeight = 0;
            return e;
        }

        public static void OnEnter(TextField f, Action go) => f.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
            go();
            e.StopPropagation();
        }, TrickleDown.TrickleDown);

        /// <summary>Unread messages from friends, or something to answer.</summary>
        public bool Calls => _social != null && (_social.AnyUnreadFriend || _social.Invites.Count > 0 || _social.Incoming.Count > 0);

        /// <summary>Null while there is no online account.</summary>
        public void Use(SocialClient social)
        {
            if (_social != null) { _social.Changed -= Dirty; _social.Spoke -= Spoke; }
            _social = social;
            _direct.Clear();
            _talk = ChatChannels.Global;
            if (social != null) { social.Changed += Dirty; social.Spoke += Spoke; }
            _dirty = true;
        }

        private void Dirty() => _dirty = true;
        public void Redraw() => _dirty = true;

        private void Spoke(string talk)
        {
            _dirty = true;
            if (_social.IsFriend(talk) && !_direct.Contains(talk) && _social.IsUnread(talk)) _direct.Add(talk);
        }

        /// <summary>Opens a conversation: a channel, or a friend's account.</summary>
        public void Open(string talk)
        {
            _talk = talk;
            _showFriends = false;
            if (_social != null && _social.IsFriend(talk))
            {
                if (!_direct.Contains(talk)) _direct.Add(talk);
                _social.LoadHistory(talk);
            }
            _dirty = true;
        }

        public void ShowFriends() { _showFriends = true; _dirty = true; }

        public void FocusChat() { _showFriends = false; _dirty = true; if (!Application.isMobilePlatform) _say.schedule.Execute(() => _say.Focus()); }

        /// <summary>Call every frame while it is on screen: redraws at most once per frame.</summary>
        public void Tick()
        {
            if (!_dirty || Root.panel == null || Root.resolvedStyle.display == DisplayStyle.None) return;
            _dirty = false;
            Draw();
        }

        private void Draw()
        {
            bool on = _social != null && _social.Connected;
            _closed.Clear();
            _closed.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            foreach (var e in new[] { _invites, _party, _tabs }) { e.Clear(); e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }
            _chat.style.display = on && !_showFriends ? DisplayStyle.Flex : DisplayStyle.None;
            _friends.style.display = on && _showFriends ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) { Closed(); return; }
            if (_talk == ChatChannels.Party && _social.Party == null || _talk == ChatChannels.Match && _social.Lines(_talk).Count == 0 && !_ui.InMatch
                || !IsChannel(_talk) && !_social.IsFriend(_talk)) _talk = ChatChannels.Global;

            foreach (var i in _social.Invites.ToList()) Invited(i);
            if (_social.Party != null) Party(_social.Party);
            int there = _social.Friends.Count(f => f.IsOnline);
            Tab("Chat", !_showFriends, () => { _showFriends = false; _dirty = true; }, _social.AnyUnreadFriend);
            Tab(there == 0 ? "Friends" : $"Friends ({there})", _showFriends, ShowFriends, _social.Incoming.Count > 0);
            if (_showFriends) People(); else Talk();

            void Tab(string text, bool open, Action go, bool calls)
            {
                var b = Skin.Button(_tabs, text, go, (Width - 36) / 2, 46, selected: open);
                b.style.marginLeft = b.style.marginRight = 2;
                if (open || calls) b.style.color = open ? Skin.Yellow : Skin.Green;
            }
        }

        private static bool IsChannel(string talk) => talk == ChatChannels.Global || talk == ChatChannels.Party || talk == ChatChannels.Match;

        private void Closed()
        {
            Skin.Text(_closed, "Friends and chat", Skin.Head, Skin.Orange, "b12");
            bool has = _ui.Online != null && _ui.Online.HasAccount;
            if (has && _social != null) { Skin.Paragraph(_closed, "Connecting...", Skin.White); return; }
            Skin.Paragraph(_closed, "You are playing offline. Sign in to play with friends, chat and climb the leaderboard.", Skin.White).style.marginBottom = 8;
            var b = Skin.Button(_closed, "Sign in", () => OnAccount?.Invoke("retry"), Width - 20, 52);
            b.style.marginLeft = b.style.marginRight = 0;
            b.style.color = Skin.Yellow;
        }

        // ---------------- party ----------------

        private void Invited(PartyInvite i)
        {
            var box = Skin.Well(_invites, 10);
            box.style.marginBottom = 6;
            Skin.Paragraph(box, $"{i.From.Name} invites you to a party", Skin.Yellow);
            var row = Skin.Row(box, Justify.Center);
            Skin.Button(row, "Join", () => _social.Answer(i, true), 180, 44).style.color = Skin.Yellow;
            Skin.Button(row, "No", () => _social.Answer(i, false), 120, 44);
        }

        private void Party(SocialParty p)
        {
            var box = Skin.Well(_party, 10);
            box.style.marginBottom = 6;
            var faces = Skin.Row(box);
            faces.style.marginBottom = 4;
            foreach (var m in p.Members)
            {
                var member = m;
                var face = Avatar.Build(_ui, faces, Look(m.Player), 46);
                face.pickingMode = PickingMode.Position;
                face.style.marginRight = 4;
                face.style.opacity = m.IsOnline ? 1 : 0.4f;
                face.RegisterCallback<ClickEvent>(_ => _ui.Online.ShowPlayer(member.Player));
                _ui.Tip.On(face, () => Skin.Text(null, member.Player.Name + (member.Player.Id == p.Leader ? ", leads the party" : ""), Skin.Body, Skin.White), keep: false);
            }
            var row = Skin.Row(box);
            if (_social.IsLeader)
            {
                var find = Skin.Button(row, "Find a game", () => _social.StartParty(false), 150, 44);
                find.style.marginLeft = 0;
                find.style.color = Skin.Yellow;
                Skin.Button(row, "Just us", () => _social.StartParty(true), 124, 44);
            }
            else
            {
                var leader = p.Members.Find(m => m.Player.Id == p.Leader);
                Skin.OneLine(Skin.Text(row, (leader?.Player.Name ?? "The leader") + " starts the game", Skin.Body, Skin.Grey));
            }
            Skin.Button(row, "Leave", _social.LeaveParty, 104, 44);
        }

        // ---------------- chat ----------------

        private void Talk()
        {
            _social.MarkRead(_talk);
            _talks.Clear();
            Chip("Everyone", ChatChannels.Global);
            if (_social.Party != null) Chip("Party", ChatChannels.Party);
            if (_ui.InMatch || _social.Lines(ChatChannels.Match).Count > 0) Chip("Game", ChatChannels.Match);
            foreach (var id in _direct) { var f = _social.Friends.Find(x => x.Player.Id == id); if (f != null) Chip(f.Player.Name, id); }
            _say.textEdition.placeholder = _talk == ChatChannels.Global ? "Say something" : _talk == ChatChannels.Party ? "To your party" : _talk == ChatChannels.Match ? "To this game" : "Only your friend sees this";

            var to = _lines.contentContainer;
            to.Clear();
            var list = _social.Lines(_talk);
            foreach (var l in list.Skip(Math.Max(0, list.Count - 80))) Line(to, l);
            if (list.Count == 0) Skin.Paragraph(to, _talk == ChatChannels.Global ? "Nobody has said anything yet." : "Say hello.", Skin.Grey);
            if (_talk == ChatChannels.Global && !_social.Registered)
            {
                var b = Skin.Button(to, "Set a password to chat here", () => OnAccount?.Invoke("register"), 380, 44);
                b.style.marginLeft = 0;
                b.style.color = Skin.Yellow;
            }
            _lines.schedule.Execute(() => _lines.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(30);

            void Chip(string text, string talk)
            {
                bool open = talk == _talk;
                var b = Skin.Button(_talks, text, () => Open(talk), Mathf.Clamp(text.Length * 13 + 26, 84, 200), 40, selected: open);
                b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 2;
                b.style.color = open ? Skin.Yellow : _social.IsUnread(talk) ? Skin.Green : Skin.Orange;
            }
        }

        private void Line(VisualElement to, ChatLine l)
        {
            if (l.From == null) { Skin.Paragraph(to, Plain(l.Text), Skin.Cyan).style.marginBottom = 3; return; }
            bool me = l.From == _social.You?.Id;
            var who = l.Name ?? (me ? _social.You.Name : _social.Friends.Find(f => f.Player.Id == l.From)?.Player.Name) ?? "?"; // older lines come without
            var t = Skin.Paragraph(to, $"<color={(me ? "#ffff00" : "#ff981f")}>{Plain(who)}:</color> {Plain(l.Text)}", Skin.White);
            t.style.marginBottom = 3;
            if (me) return;
            t.pickingMode = PickingMode.Position;
            t.RegisterCallback<ClickEvent>(_ => _ui.Online.ShowPlayer(new NetPlayer { Id = l.From, Name = who }, l.Id));
        }

        /// <summary>What somebody typed, with nothing in it that could change how it is drawn.</summary>
        public static string Plain(string text) => "<noparse>" + (text ?? "").Replace("</", "< /") + "</noparse>";

        private void Speak()
        {
            var text = _say.value.Trim();
            _say.SetValueWithoutNotify("");
            if (text.Length == 0) return;
            if (IsChannel(_talk)) _social.Say(_talk, text);
            else _social.Say(ChatChannels.Direct, text, _talk);
        }

        // ---------------- friends ----------------

        private void AddTyped()
        {
            var name = _add.value.Trim();
            _add.SetValueWithoutNotify("");
            if (name.Length > 0) _social?.AddFriend(name);
        }

        private void People()
        {
            _people.Clear();
            foreach (var p in _social.Incoming.ToList())
            {
                var row = Person(p, "wants to be friends", Skin.Yellow, 1);
                Mark(row, "check", Skin.Green, "Accept", () => _social.AddFriendById(p.Id));
                Mark(row, "close", Skin.Red, "No", () => _social.RemoveFriend(p.Id));
            }
            foreach (var f in _social.Friends.OrderByDescending(f => f.IsOnline).ThenBy(f => f.Player.Name, StringComparer.OrdinalIgnoreCase))
            {
                var friend = f;
                var row = Person(f.Player, f.Status == "match" ? "In a game" : f.Status == "queue" ? "Looking for a game" : f.IsOnline ? "Online" : "Offline", f.IsOnline ? Skin.Green : Skin.Grey, f.IsOnline ? 1 : 0.55f);
                Mark(row, "chat", _social.IsUnread(f.Player.Id) ? Skin.Green : Skin.Orange, "Message", () => Open(friend.Player.Id));
                bool inParty = _social.Party != null && _social.Party.Members.Exists(m => m.Player.Id == f.Player.Id);
                if (f.IsOnline && !inParty && (_social.Party == null || _social.IsLeader)) Mark(row, "plus", Skin.Orange, "Invite to your party", () => _social.Invite(friend.Player.Id));
            }
            foreach (var p in _social.Outgoing) Person(p, "Asked, no answer yet", Skin.Grey, 0.7f);
            if (_social.Friends.Count + _social.Incoming.Count + _social.Outgoing.Count == 0)
                Skin.Paragraph(_people, "Type a friend's name above to add them. They need an online account too.", Skin.Grey);
        }

        private VisualElement Person(NetPlayer p, string what, Color colour, float strength)
        {
            var row = Skin.Row(_people);
            row.pickingMode = PickingMode.Position;
            row.style.height = 62;
            row.style.borderBottomWidth = 2;
            row.style.borderBottomColor = new Color(0.3f, 0.26f, 0.21f);
            var face = Avatar.Build(_ui, row, Look(p), 48);
            face.style.marginRight = 8;
            face.style.opacity = strength;
            var text = Skin.Column(row);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.style.minWidth = 0;
            var name = Skin.OneLine(Skin.Text(Skin.Row(text), p.Name, Skin.Body, Skin.White, "b12"));
            name.style.marginBottom = -6;
            Skin.OneLine(Skin.Text(Skin.Row(text), what, Skin.Body, colour));
            row.RegisterCallback<ClickEvent>(_ => _ui.Online.ShowPlayer(p));
            return row;
        }

        private void Mark(VisualElement row, string glyph, Color colour, string meaning, Action go)
        {
            var b = Skin.Button(row, "", go, 44, 44);
            b.style.marginLeft = 4;
            b.style.marginRight = 0;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            Skin.Icon(b, Glyphs.Icon(glyph, colour), 24);
            b.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            _ui.Tip.On(b, () => Skin.Text(null, meaning, Skin.Body, Skin.White), keep: false);
        }

        /// <summary>The avatar of a player the platform told about; a made-up one for those it only named.</summary>
        public State.PlayerLook Look(NetPlayer p)
        {
            if (p.Look == null) return State.PlayerLook.For(_ui.Data.Cosmetics, 0, p.Name);
            var l = new State.PlayerLook();
            foreach (var s in State.PlayerLook.Slots) l[s] = p.Look.Get(s);
            return l;
        }
    }
}
