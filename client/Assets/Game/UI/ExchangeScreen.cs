using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The Grand Exchange: a shared row of offers, whose turn it is, and who took what. Updated by every "exchange" message.</summary>
    public sealed class ExchangeScreen : Dialog
    {
        private readonly Ui _ui;
        private readonly Action<int> _pick;
        private readonly Label _say;
        private readonly VisualElement _order, _offers;

        public ExchangeScreen(Ui ui, Action<int> pick) : base("Grand Exchange", 1270, dim: 0.35f)
        {
            _ui = ui;
            _pick = pick;
            style.paddingTop = 60; // the timer stays in sight
            var say = Skin.Row(Body, Justify.Center);
            _say = Skin.Text(say, "", Skin.Head, Skin.White, "b12");
            _order = Skin.Row(Body, Justify.Center);
            _order.style.marginTop = 10;
            _order.style.marginBottom = 14;
            _offers = Skin.Wrap(Body);
            _offers.style.justifyContent = Justify.Center;
            var how = Skin.Paragraph(Body, ui.Guide.Tip("exchange"), Skin.Grey);
            how.style.unityTextAlign = TextAnchor.MiddleCenter;
            how.style.marginTop = 10;
        }

        public void Set(Dictionary<string, object> msg)
        {
            var s = _ui.State;
            if (s == null) return;
            bool done = J.Bool(msg, "done");
            int turn = J.Int(msg, "turn");
            var waiting = J.Arr(msg, "waiting").Select(x => (int)(long)x).ToList();
            var slots = J.Arr(msg, "slots").Select(x => (Dictionary<string, object>)x).ToList();
            bool mine = waiting.Contains(s.Seat), took = slots.Any(x => Taker(x) == s.Seat);
            _ui.Tip.Hide();

            _say.text = mine ? "Your turn: take one offer" : done ? "The exchange is closed" : took ? "You have made your choice" : waiting.Count > 0 ? "Waiting for " + string.Join(" and ", waiting.Select(Name)) : "";
            _say.style.color = mine ? Skin.Yellow : Skin.White;

            _order.Clear();
            var groups = J.Arr(msg, "groups");
            for (int g = 0; g < groups.Count; g++)
            {
                bool now = g == turn && !done;
                var box = Skin.Row(_order);
                box.style.marginLeft = box.style.marginRight = 5;
                Skin.Pad(box, 6);
                box.style.backgroundColor = now ? new Color(0.55f, 0.36f, 0.06f) : new Color(0.09f, 0.075f, 0.055f, 0.62f);
                Skin.Border(box, 2, now ? new Color(0.95f, 0.72f, 0.2f) : new Color(0.05f, 0.04f, 0.03f));
                foreach (var x in (List<object>)groups[g])
                {
                    int seat = (int)(long)x;
                    var p = s.Player(seat);
                    if (p == null) continue;
                    var one = Skin.Column(box);
                    one.style.alignItems = Align.Center;
                    one.style.marginLeft = one.style.marginRight = 3;
                    Avatar.Build(_ui, one, PlayersPanel.LookOf(_ui, s, p), 52);
                    Skin.Text(one, p.Hp.ToString(), Skin.Body, seat == s.Seat ? Skin.Yellow : Skin.White, "b12");
                    if (slots.Any(o => Taker(o) == seat)) one.style.opacity = 0.45f;
                    _ui.TipText(one, p.Name, () => seat == s.Seat ? "You" : p.Hp + " health");
                }
            }

            _offers.Clear();
            for (int i = 0; i < slots.Count; i++) Offer(i, slots[i], mine);
        }

        private static int Taker(Dictionary<string, object> slot) => J.Int(slot, "taken_by", -1);

        private string Name(int seat) => seat == _ui.State.Seat ? "you" : _ui.State.Player(seat)?.Name ?? "a player";

        private void Offer(int index, Dictionary<string, object> slot, bool mine)
        {
            var item = Explain.FindItem(_ui.Data, J.Str(slot, "item"));
            var unit = J.Str(slot, "unit");
            int taker = Taker(slot);
            const float w = 232, h = 158;
            var c = ItemTile.ColorOf(_ui, item);
            var card = Skin.Button(_offers, "", () => { if (mine && taker < 0) _pick(index); }, w, h, art: Skin.Card(c * 0.5f, taker == _ui.State.Seat ? (Color)Skin.Yellow : c, w, h, 0));
            card.style.paddingTop = 14;
            card.style.alignItems = Align.Center;
            var row = Skin.Row(card);
            if (item != null) ItemTile.Build(_ui, row, item.Id, 84).style.marginRight = 10;
            if (unit != null && _ui.Data.HasUnit(unit)) _ui.UnitTile(row, unit, 84).style.marginRight = 0;
            var name = Skin.Text(card, item?.Name ?? "", Skin.Body, taker >= 0 ? Skin.Grey : Skin.Orange, "p11");
            name.style.width = w - 20;
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            Skin.OneLine(name);
            if (taker < 0)
            {
                if (!mine) card.style.opacity = 0.85f;
                return;
            }
            row.style.opacity = name.style.opacity = 0.3f;
            var p = _ui.State.Player(taker);
            if (p == null) return;
            var by = Skin.Column(card);
            by.style.alignItems = Align.Center;
            Skin.Abs(by, top: 18, left: 0, right: 0);
            Avatar.Build(_ui, by, PlayersPanel.LookOf(_ui, _ui.State, p), 64);
            Skin.Text(by, taker == _ui.State.Seat ? "You" : p.Name, Skin.Body, taker == _ui.State.Seat ? Skin.Yellow : Skin.White, "b12");
        }
    }
}
