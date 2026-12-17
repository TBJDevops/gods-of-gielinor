using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The scoreboard: everyone's avatar, name and health. Pointing at a player shows their board; clicking keeps it open.</summary>
    public sealed class PlayersPanel
    {
        public readonly VisualElement Root;
        public Action<int> OnClick;
        private readonly Ui _ui;
        /// <summary>The seat being visited and the one being fought; -1 = none.</summary>
        public int Visiting = -1, Foe = -1;
        public Action OnVisit;

        public PlayersPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
        }

        /// <summary>The avatar to show for a player: the player's own choice, what the server sent, or one made up from the seat.</summary>
        public static PlayerLook LookOf(Ui ui, ClientState s, PlayerInfo p) =>
            p.Look ?? (p.Seat == s.Seat ? ui.Profile.Look : PlayerLook.For(ui.Data.Cosmetics, p.Seat, p.Name));

        private readonly Dictionary<int, (int hp, int from, float at)> _hp = new Dictionary<int, (int, int, float)>();

        public void Render(ClientState s)
        {
            Root.Clear();
            foreach (var p in s.Players)
                if (!_hp.TryGetValue(p.Seat, out var h) || p.Hp > h.hp) _hp[p.Seat] = (p.Hp, p.Hp, -9);
                else if (p.Hp < h.hp) _hp[p.Seat] = (p.Hp, h.hp, Time.unscaledTime);
            foreach (var p in s.Players.OrderByDescending(p => p.Alive).ThenByDescending(p => p.Hp).ThenBy(p => p.Placement))
            {
                bool you = p.Seat == s.Seat;
                var row = Skin.Row(Root);
                row.style.height = 40;
                row.style.paddingLeft = row.style.paddingRight = 2;
                if (you) row.style.backgroundColor = new Color(1f, 0.8f, 0.2f, 0.13f);
                if (p.Seat == Foe) row.style.backgroundColor = new Color(0.9f, 0.15f, 0.1f, 0.28f);
                if (p.Seat == Visiting) Skin.Border(row, 2, Skin.Cyan);
                if (!p.Alive) row.style.opacity = 0.5f;
                Avatar.Build(_ui, row, LookOf(_ui, s, p), 36).style.marginRight = 7;
                var mid = Skin.Column(row);
                mid.style.flexGrow = 1;
                mid.style.flexShrink = 1;
                var line = Skin.Row(mid);
                Skin.OneLine(Skin.Text(line, p.Name, Skin.Body, you ? Skin.Yellow : Skin.White, you ? "b12" : null)).style.marginTop = -3;
                if (p.Patron != null) Skin.Icon(line, Glyphs.God(p.Patron), 20).style.marginLeft = 4;
                if (p.Alive)
                {
                    var fill = Skin.Bar(mid, 8, p.Hp > 50 ? new Color(0.12f, 0.72f, 0.16f) : p.Hp > 25 ? new Color(0.9f, 0.65f, 0.1f) : new Color(0.85f, 0.15f, 0.1f));
                    // Health lost drains away; the panel may be built again meanwhile.
                    var (now, from, at) = _hp[p.Seat];
                    Motion.Run(fill, 0.9f, t => fill.style.width = Length.Percent(Mathf.Clamp(Mathf.Lerp(from, now, t * t * (3 - 2 * t)), 0, 100)), at - Time.unscaledTime);
                    if (Time.unscaledTime - at < 0.8f) Motion.Flash(row, new Color(1f, 0.15f, 0.08f, 0.5f), 0.9f, at - Time.unscaledTime);
                    fill.style.borderTopWidth = 0;
                }
                var hp = Skin.Text(row, p.Alive ? p.Hp.ToString() : "#" + p.Placement, Skin.Body, p.Alive ? Skin.White : Skin.Grey, "b12");
                hp.style.width = 40;
                hp.style.unityTextAlign = TextAnchor.MiddleRight;
                int seat = p.Seat;
                _ui.Tip.On(row, () => PlayerCard.Build(_ui, seat));
                row.RegisterCallback<ClickEvent>(_ => OnClick?.Invoke(seat));
            }
            if (Visiting < 0 && s.Alive && _ui.Campaign == null && s.Players.Count(p => p.Alive) > 1)
            {
                var b = Skin.Button(Root, "Visit other boards", () => OnVisit?.Invoke(), 240, 38);
                b.style.marginLeft = b.style.marginRight = 0;
                b.style.alignSelf = Align.Center;
            }
        }
    }

    /// <summary>One player in detail, for scouting: avatar, god, champion, active traits and the units on their board.</summary>
    public static class PlayerCard
    {
        public static VisualElement Build(Ui ui, int seat)
        {
            var s = ui.State;
            var p = s?.Player(seat);
            if (p == null) return null;
            var card = new VisualElement();
            card.style.width = 430;
            var look = PlayersPanel.LookOf(ui, s, p);
            var head = Skin.Row(card);
            Avatar.Build(ui, head, look, 84).style.marginRight = 12;
            var text = Skin.Column(head);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            Skin.OneLine(Skin.Text(text, p.Name, Skin.Head, p.Seat == s.Seat ? Skin.Yellow : Skin.Orange, "b12"));
            Skin.Text(text, Avatar.Title(ui, look), Skin.Body, Skin.Cyan);
            Skin.Text(text, p.Alive ? $"Level {p.Level}, {p.Hp} health" : $"Out, finished {Ordinal(p.Placement)}", Skin.Body, Skin.White);
            Skin.Line(card);

            if (p.Patron != null)
            {
                var row = Skin.Row(card);
                Skin.Icon(row, Glyphs.God(p.Patron), 30).style.marginRight = 8;
                Skin.Text(row, Hud.Cap(p.Patron), Skin.Body, Skin.White, "b12");
                var c = ui.Data.Champions.FirstOrDefault(x => x.Id == p.Champion);
                if (c != null)
                {
                    Skin.Text(row, "with " + c.Name, Skin.Body, Skin.White).style.marginLeft = 8;
                    string other = c.Links.FirstOrDefault(l => l != p.Patron);
                    if (other != null) Skin.Icon(row, Glyphs.God(other), 30).style.marginLeft = 8;
                }
            }
            if (p.Favors.Count > 0 || p.BenchCount > 0)
            {
                var row = Skin.Row(card);
                row.style.marginTop = 6;
                foreach (var f in p.Favors) FavorView.Tile(ui, row, f, 44).style.marginBottom = 0;
                var bench = Skin.Text(row, p.BenchCount == 1 ? "1 unit on the bench" : p.BenchCount + " units on the bench", Skin.Body, Skin.Grey);
                bench.style.marginLeft = p.Favors.Count > 0 ? 6 : 0;
            }
            if (p.Board.Count == 0) { Skin.Text(card, "No units on the board yet", Skin.Body, Skin.Grey); return card; }
            var units = Skin.Wrap(card);
            units.style.marginTop = 6;
            bool armed = p.Board.Any(u => u.Items.Count > 0);
            foreach (var u in p.Board.OrderByDescending(u => ui.Data.HasUnit(u.UnitId) ? ui.Data.Unit(u.UnitId).Cost : 0))
            {
                var col = Skin.Column(units);
                col.style.marginRight = 4;
                ui.UnitTile(col, u.UnitId, 66, u.Star, items: u.Items).style.marginRight = 0;
                if (!armed) continue;
                var held = Skin.Row(col, Justify.Center);
                held.style.height = 24;
                held.style.marginTop = -2;
                held.style.marginBottom = 4;
                foreach (var i in u.Items)
                {
                    var t = ItemTile.Build(ui, held, i, 22);
                    t.style.marginRight = t.style.marginBottom = 0;
                }
            }
            var ids = p.Board.Select(b => b.UnitId).ToList();
            var traits = Skin.Column(card);
            traits.style.marginTop = 4;
            TraitsPanel.Fill(ui, traits, p.Traits != null ? ui.Count(p.Traits) : ui.Count(ids), ids);
            return card;
        }

        public static string Ordinal(int n) => n + (n == 1 ? "st" : n == 2 ? "nd" : n == 3 ? "rd" : "th");
    }
}
