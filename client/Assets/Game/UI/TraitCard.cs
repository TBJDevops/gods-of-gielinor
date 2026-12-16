using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>Everything about one trait: what it is about, what each breakpoint gives, and which units have it.</summary>
    public static class TraitCard
    {
        public const float Width = 460;

        /// <param name="onBoard">Whose board to count; null = the player's own.</param>
        /// <param name="counted">The count to show, when the server has said it.</param>
        /// <param name="click">In the guide: what clicking a unit does.</param>
        public static VisualElement Build(Ui ui, TraitDef t, ICollection<string> onBoard = null, Action<string> click = null, float width = Width, int counted = -1)
        {
            var card = new VisualElement();
            card.style.width = width;
            bool playing = ui.State != null || onBoard != null;
            var board = new HashSet<string>(onBoard ?? ui.MyBoard);
            int fielded = board.Count(id => ui.Data.HasUnit(id) && ui.Data.Unit(id).AllTraits().Contains(t.Id));
            int count = counted >= 0 ? counted : onBoard == null ? ui.CountOf(t.Id) : fielded, tier = t.TierFor(count);

            var head = Skin.Row(card);
            ui.TraitIcon(head, t.Id, 48).style.marginRight = 10;
            var names = Skin.Column(head);
            names.style.flexGrow = 1;
            Skin.Text(names, t.Name, Skin.Head, tier > 0 ? Skin.Yellow : Skin.Orange, "b12").style.marginTop = -4;
            Skin.Text(names, Explain.TraitKind(t), Skin.Body, Skin.Grey);
            if (playing) Skin.Text(head, $"{count} on the board", Skin.Body, tier > 0 ? Skin.Yellow : Skin.Grey);
            if (t.Text.Length > 0) Skin.Paragraph(card, Explain.About(t, tier), Skin.White).style.marginTop = 6;
            if (playing && count > fielded) Skin.Text(card, $"{count - fielded} of them from items or favors", Skin.Body, Skin.Cyan);
            Skin.Line(card);

            for (int i = 1; i <= t.Breakpoints.Count; i++)
            {
                bool now = playing && i == tier, all = !playing;
                var row = Skin.Row(card);
                row.style.alignItems = Align.FlexStart;
                row.style.marginBottom = 3;
                Skin.Pad(row, 4);
                if (now) row.style.backgroundColor = new Color(1f, 0.8f, 0.2f, 0.14f);
                Step(row, t.Breakpoints[i - 1], i <= tier || all).style.marginRight = 10;
                Skin.Paragraph(row, Explain.Tier(t, i, now || all), now || all ? Skin.White : Skin.Grey).style.flexGrow = 1;
            }

            var units = ui.Data.Units.Where(u => u.Category != UnitCategory.Creep && u.AllTraits().Contains(t.Id)).OrderBy(u => u.Cost).ThenBy(u => u.Name, StringComparer.Ordinal).ToList();
            if (units.Count == 0) return card;
            Skin.Line(card);
            var owned = new HashSet<string>(ui.State?.Units.Select(u => u.UnitId) ?? Enumerable.Empty<string>());
            var wrap = Skin.Wrap(card);
            float size = units.Count > 16 && click == null ? 46 : 54;
            foreach (var u in units)
            {
                var tile = ui.UnitTile(wrap, u.Id, size, click: click == null ? (Action)null : () => click(u.Id), card: click != null);
                if (!playing) continue;
                if (board.Contains(u.Id)) Mark(tile, Skin.Green);
                else if (onBoard == null && owned.Contains(u.Id)) Mark(tile, Skin.Yellow);
                else tile.style.opacity = 0.5f;
            }
            if (playing)
            {
                var key = Skin.Row(card);
                Key(key, Skin.Green, "on the board");
                if (onBoard == null) Key(key, Skin.Yellow, "on the bench");
            }
            return card;

            void Key(VisualElement row, Color c, string text)
            {
                Skin.Icon(row, Glyphs.Icon("check", c), 18).style.marginRight = 5;
                Skin.Text(row, text, Skin.Body, Skin.Grey).style.marginRight = 16;
            }
        }

        private static void Mark(VisualElement tile, Color c) => Skin.Abs(Skin.Icon(tile, Glyphs.Icon("check", c), 24), right: 0, bottom: 0);

        /// <summary>A trait's breakpoints as a row of small plates, those reached lit.</summary>
        public static void Steps(VisualElement parent, TraitDef t, int count)
        {
            foreach (var b in t.Breakpoints) Step(parent, b, count >= b).style.marginLeft = 3;
        }

        private static VisualElement Step(VisualElement parent, int number, bool lit)
        {
            var e = Skin.Row(parent, Justify.Center);
            e.style.width = 28;
            e.style.height = 26;
            e.style.flexShrink = 0;
            e.style.backgroundColor = lit ? new Color(0.55f, 0.36f, 0.06f) : new Color(0.12f, 0.1f, 0.08f);
            Skin.Border(e, 2, lit ? new Color(0.95f, 0.72f, 0.2f) : new Color(0.3f, 0.26f, 0.21f));
            Skin.Text(e, number.ToString(), Skin.Body, lit ? Skin.Yellow : Skin.Grey, "b12").style.unityTextAlign = TextAnchor.MiddleCenter;
            return e;
        }
    }
}
