using System;
using Pantheon.Client.Net;
using Pantheon.Client.Units;
using Pantheon.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>A rank: the metal of a rating, as a shield in its colour.</summary>
    public static class Rank
    {
        public static Color Colour(string id)
        {
            switch (id)
            {
                case "bronze": return new Color32(0xb8, 0x76, 0x3a, 255);
                case "iron": return new Color32(0x9a, 0x94, 0x8c, 255);
                case "steel": return new Color32(0xd2, 0xd4, 0xdc, 255);
                case "mithril": return new Color32(0x6a, 0x72, 0xc4, 255);
                case "adamant": return new Color32(0x4c, 0xa8, 0x62, 255);
                case "rune": return new Color32(0x3c, 0xb4, 0xd0, 255);
                default: return new Color32(0xe0, 0x2c, 0x24, 255);
            }
        }

        /// <summary>The shield, the rank's name and the rating on one line.</summary>
        public static VisualElement Badge(VisualElement parent, int rating, int size = Skin.Body, bool name = true)
        {
            var id = Ranks.Of(rating);
            var row = Skin.Row(parent);
            row.style.flexShrink = 0;
            Skin.Icon(row, Glyphs.Icon("shield", Colour(id)), size + 4).style.marginRight = 6;
            Skin.Text(row, name ? $"{Hud.Cap(id)} {rating}" : rating.ToString(), size, Colour(id), "b12");
            return row;
        }
    }

    /// <summary>Another player: who they are, and what can be done about it.</summary>
    public static class PlayerScreen
    {
        /// <param name="line">The chat line that led here, to report; 0 = none.</param>
        public static Dialog Build(Ui ui, SocialClient social, NetPlayer p, long line, Action<string> talk, Action back)
        {
            var friend = social.Friends.Find(f => f.Player.Id == p.Id);
            var known = friend?.Player ?? social.Party?.Members.Find(m => m.Player.Id == p.Id)?.Player ?? p;
            var d = new Dialog(known.Name, 560, back: back, titleSize: 48);
            d.Body.style.alignItems = Align.Center;
            Avatar.Build(ui, d.Body, ui.Social.Look(known), 150);
            if (known.Look != null)
            {
                Skin.Text(d.Body, Avatar.Title(ui, ui.Social.Look(known)), Skin.Body, Skin.Cyan);
                Rank.Badge(d.Body, known.Rating, Skin.Head);
                Skin.Text(d.Body, known.Games == 0 ? "No games yet" : $"{known.Games} games, {known.Wins} won, {known.Top4} in the top 4", Skin.Body, Skin.White);
            }
            Skin.Gap(d.Body, 10);
            if (p.Id == social.You?.Id) return d;
            bool blocked = social.Blocked.Exists(b => b.Id == p.Id);
            bool leads = social.IsLeader && social.Party.Members.Exists(m => m.Player.Id == p.Id);
            if (friend != null)
            {
                Do("Message", () => talk(p.Id)).style.color = Skin.Yellow;
                if (friend.IsOnline && !leads) Do("Invite to your party", () => social.Invite(p.Id));
            }
            else if (!blocked) Do("Add as friend", () => social.AddFriendById(p.Id)).style.color = Skin.Yellow;
            if (leads) Do("Remove from the party", () => social.Kick(p.Id));
            if (line > 0) Do("Report what they said", () => social.Report(line));
            if (friend != null) Do("End the friendship", () => social.RemoveFriend(p.Id));
            if (blocked) Do("Unblock", () => social.Unblock(p.Id));
            else Do("Block", () => social.Block(p.Id)).style.color = Skin.Red;
            return d;

            Button Do(string text, Action go) => Skin.Button(d.Body, text, () => { back(); go(); }, 420, 52, size: Skin.Body);
        }
    }

    /// <summary>The best players, by rating or wins, among everyone or friends.</summary>
    public static class LeaderboardScreen
    {
        /// <param name="board">Null while it is being fetched.</param>
        public static Dialog Build(Ui ui, string by, bool friends, Leaderboard board, string problem, string me, Action<string, bool> show, Action<NetPlayer> open, Action back)
        {
            var d = new Dialog("Leaderboard", 1000, 900, back: back);
            var top = Skin.Row(d.Body, Justify.SpaceBetween);
            top.style.flexShrink = 0;
            top.style.marginBottom = 8;
            Skin.Choice(top, new[] { "Rating", "Wins" }, by == "wins" ? 1 : 0, i => show(i == 1 ? "wins" : "rating", friends), 170, 48);
            Skin.Choice(top, new[] { "Everyone", "Friends" }, friends ? 1 : 0, i => show(by, i == 1), 170, 48);
            var list = new CardGrid(d.Body).Group();
            list.style.flexDirection = FlexDirection.Column;
            list.style.flexWrap = Wrap.NoWrap;
            if (board == null) { Skin.Paragraph(list, problem ?? "Fetching...", problem == null ? Skin.Grey : Skin.White); return d; }
            if (board.Players.Count == 0)
                Skin.Paragraph(list, friends ? "Neither you nor your friends have played a rated game yet." : "Nobody has played a rated game yet. Be the first: play online against at least one other player.", Skin.Grey);
            foreach (var entry in board.Players)
            {
                var p = entry.Value;
                bool mine = p.Id == me;
                var row = Skin.Row(list);
                row.pickingMode = PickingMode.Position;
                row.style.height = 66;
                row.style.paddingLeft = row.style.paddingRight = 10;
                row.style.marginBottom = 2;
                row.style.backgroundColor = mine ? new Color(1f, 0.8f, 0.2f, 0.16f) : new Color(0, 0, 0, 0.22f);
                var place = Skin.Text(row, entry.Key.ToString(), Skin.Head, entry.Key == 1 ? Skin.Yellow : entry.Key <= 3 ? Skin.White : Skin.Grey, "b12");
                place.style.width = 80;
                place.style.unityTextAlign = TextAnchor.MiddleCenter;
                Avatar.Build(ui, row, ui.Social.Look(p), 54).style.marginRight = 12;
                var name = Skin.Text(row, p.Name, Skin.Body, mine ? Skin.Yellow : Skin.White, "b12");
                name.style.flexGrow = 1;
                var won = Skin.Text(row, p.Wins == 1 ? "1 win" : p.Wins + " wins", Skin.Body, by == "wins" ? Skin.Yellow : Skin.Grey);
                won.style.width = 130;
                won.style.unityTextAlign = TextAnchor.MiddleRight;
                var games = Skin.Text(row, p.Games + " games", Skin.Body, Skin.Grey);
                games.style.width = 150;
                games.style.marginRight = 24;
                games.style.unityTextAlign = TextAnchor.MiddleRight;
                Rank.Badge(row, p.Rating).style.width = 190;
                row.RegisterCallback<ClickEvent>(_ => open(p));
            }
            string where = board.MyPlace > 0 ? $"You are number {board.MyPlace}." : "You are not on it yet: finish an online game against at least one other player.";
            var note = Skin.Text(d.Body, where, Skin.Body, Skin.Yellow);
            note.style.flexShrink = 0;
            note.style.marginTop = 8;
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            return d;
        }
    }
}
