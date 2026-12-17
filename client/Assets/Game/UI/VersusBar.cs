using System;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>Under the round bar during a fight: who fights whom, with faces and health. A click opens the player's card.</summary>
    public sealed class VersusBar
    {
        public readonly VisualElement Root;
        private readonly Ui _ui;
        public Action<int> OnClick;

        public VersusBar(Ui ui, VisualElement parent)
        {
            _ui = ui;
            var holder = Skin.Row(parent, Justify.Center);
            holder.pickingMode = PickingMode.Ignore;
            Skin.Abs(holder, top: 112, left: 0, right: 0);
            Root = Skin.Panel(holder, FlexDirection.Row, thin: true);
            Root.style.alignItems = Align.Center;
            Hide();
        }

        private (int, int, string) _last;

        public void Hide() => Root.style.display = DisplayStyle.None;

        public void Show(int seat, int foe)
        {
            Root.Clear();
            var s = _ui.State;
            PlayerInfo a = s?.Player(seat), b = s?.Player(foe);
            if (a == null || b == null) { Hide(); return; }
            Side(s, a, false);
            var vs = Skin.Text(Root, "vs", Skin.Head, Skin.Red, "q8");
            vs.style.marginLeft = vs.style.marginRight = 14;
            Side(s, b, true);
            Root.style.display = DisplayStyle.Flex;
            if (_last == (seat, foe, s.Round)) return;
            _last = (seat, foe, s.Round);
            Motion.Appear(Root.ElementAt(0), -90, 0, 0.35f);
            Motion.Appear(Root.ElementAt(2), 90, 0, 0.35f);
            Motion.Punch(vs, 2.2f, 0.45f);
        }

        private void Side(ClientState s, PlayerInfo p, bool foe)
        {
            var row = Skin.Row(Root);
            row.style.width = 250;
            row.style.flexDirection = foe ? FlexDirection.Row : FlexDirection.RowReverse;
            var face = Avatar.Build(_ui, row, PlayersPanel.LookOf(_ui, s, p), 52);
            face.style.marginLeft = foe ? 0 : 10;
            face.style.marginRight = foe ? 10 : 0;
            var text = Skin.Column(row);
            text.style.flexGrow = text.style.flexShrink = 1;
            text.style.alignItems = foe ? Align.FlexStart : Align.FlexEnd;
            Skin.OneLine(Skin.Text(text, p.Seat == s.Seat ? "You" : p.Name, Skin.Body, p.Seat == s.Seat ? Skin.Yellow : foe ? Skin.Red : Skin.White, "b12"));
            Skin.Text(text, "Level " + p.Level, Skin.Body, Skin.White);
            int seat = p.Seat;
            row.RegisterCallback<ClickEvent>(_ => OnClick?.Invoke(seat));
        }
    }
}
