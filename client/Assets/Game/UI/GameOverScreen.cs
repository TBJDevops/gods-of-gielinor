using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>One player's final place.</summary>
    public sealed class Standing
    {
        public int Seat, Placement, Points;
        public string Name, Patron;
        public bool You;
        public PlayerLook Look;
    }

    /// <summary>The final places, the winner on top, and the points earned.</summary>
    public static class GameOverScreen
    {
        public static void Rating(Dialog d, int change, int now)
        {
            var row = d.Body.Q("rating");
            if (row == null) return;
            row.Clear();
            Rank.Badge(row, now, Skin.Head);
            Skin.Text(row, (change > 0 ? "+" : "") + change, Skin.Head, change > 0 ? Skin.Green : Skin.Red, "b12").style.marginLeft = 14;
        }

        public static Dialog Build(Ui ui, List<Standing> places, string note, Action back)
        {
            var you = places.FirstOrDefault(p => p.You);
            string title = you == null ? "Game over" : you.Placement == 1 ? "Victory!" : "You finished " + PlayerCard.Ordinal(you.Placement);
            var d = new Dialog(title, 760, titleSize: 64);
            foreach (var p in places.OrderBy(p => p.Placement))
            {
                bool first = p.Placement == 1;
                var row = Skin.Row(d.Body);
                row.style.height = first ? 92 : 58;
                row.style.paddingLeft = row.style.paddingRight = 10;
                row.style.marginBottom = 2;
                row.style.backgroundColor = p.You ? new Color(1f, 0.8f, 0.2f, 0.16f) : new Color(0, 0, 0, 0.22f);
                var place = Skin.Text(row, p.Placement.ToString(), first ? 64 : Skin.Head, first ? Skin.Yellow : p.Placement <= 4 ? Skin.White : Skin.Grey, first ? "q8" : "b12");
                place.style.width = 60;
                place.style.unityTextAlign = TextAnchor.MiddleCenter;
                Avatar.Build(ui, row, p.Look, first ? 80 : 48).style.marginRight = 12;
                var text = Skin.Column(row);
                text.style.flexGrow = 1;
                Skin.Text(text, p.Name, first ? Skin.Head : Skin.Body, p.You ? Skin.Yellow : Skin.White, "b12");
                if (first) Skin.Text(text, Avatar.Title(ui, p.Look), Skin.Body, Skin.Cyan);
                if (p.Patron != null) Skin.Icon(row, Glyphs.God(p.Patron), 36);
            }
            if (you != null)
            {
                var earned = Skin.Row(d.Body, Justify.Center);
                earned.style.marginTop = 14;
                Skin.Icon(earned, Glyphs.Icon("star", Ui.Gold), 32).style.marginRight = 6;
                Skin.Text(earned, $"+{you.Points} points", Skin.Head, Skin.Yellow, "b12");
                Skin.Text(earned, note, Skin.Body, Skin.White).style.marginLeft = 14;
            }
            var rating = Skin.Row(d.Body, Justify.Center);
            rating.name = "rating"; // filled when the platform has counted the game
            rating.style.height = 40;
            d.Action("Back to menu", back, 300);
            return d;
        }
    }
}
