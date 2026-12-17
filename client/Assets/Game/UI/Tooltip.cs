using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The floating cards of the interface. Anything can have one: <c>tip.On(element, () => content)</c>.
    /// While the pointer is on the element its card stands beside it and never catches the pointer. A right click (or a finger that
    /// stays) keeps the card open as a window: what is in it can be pointed at and clicked, which opens that card, with a way back.
    /// </summary>
    public sealed class Tooltip
    {
        private const float Gap = 10, Edge = 8, AboveShop = 158;
        private readonly VisualElement _layer, _box, _kept;
        private VisualElement _owner;
        private bool _shown;

        private readonly List<Func<VisualElement>> _stack = new List<Func<VisualElement>>();
        private Rect _at;
        private float? _x;

        public Tooltip(VisualElement layer)
        {
            _layer = layer;
            _kept = Skin.Panel(layer, FlexDirection.Column);
            _kept.style.position = Position.Absolute;
            _kept.style.transformOrigin = new TransformOrigin(0, 0);
            _kept.style.display = DisplayStyle.None;
            _kept.RegisterCallback<GeometryChangedEvent>(_ => PlaceKept());
            _box = Skin.Panel(layer, FlexDirection.Column);
            _box.style.position = Position.Absolute;
            _box.style.display = DisplayStyle.None;
            _box.pickingMode = PickingMode.Ignore;
            _box.RegisterCallback<GeometryChangedEvent>(_ => Place());
            // A click anywhere else closes the kept card.
            layer.RegisterCallback<PointerDownEvent>(e => { if (Kept && e.button != 1 && !Inside(e.target as VisualElement)) Drop(); }, TrickleDown.TrickleDown);
        }

        public bool Open => _owner != null;

        /// <summary>What a card says about looking closer.</summary>
        public static string Hint => Application.isMobilePlatform ? "Hold to keep this open" : "Right click to inspect";

        // ---------------- while the pointer is there ----------------

        /// <summary>Shows content while the pointer is on an element. It is built each time, so it is always up to date.</summary>
        /// <param name="keep">A right click keeps it open. Not for a line of plain text.</param>
        public void On(VisualElement target, Func<VisualElement> content, bool keep = true)
        {
            target.pickingMode = PickingMode.Position;
            target.RegisterCallback<PointerEnterEvent>(_ => Show(target, content(), keep ? Inside(target) ? "Click to open" : Hint : null));
            target.RegisterCallback<PointerLeaveEvent>(_ => Hide(target));
            target.RegisterCallback<DetachFromPanelEvent>(_ => Hide(target));
            if (!keep) return;
            target.AddToClassList("card");
            IVisualElementScheduledItem held = null;
            target.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1) return;
                Keep(content, target);
                e.StopPropagation();
            });
            target.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.pointerType != UnityEngine.UIElements.PointerType.touch) return;
                int finger = e.pointerId;
                held = target.schedule.Execute(() =>
                {
                    if (target.HasPointerCapture(finger)) target.ReleasePointer(finger); // letting go is no click any more
                    Keep(content, target);
                }).StartingIn(550);
            }, TrickleDown.TrickleDown);
            target.RegisterCallback<PointerMoveEvent>(e => { if (e.deltaPosition.sqrMagnitude > 9) held?.Pause(); }, TrickleDown.TrickleDown);
            target.RegisterCallback<PointerUpEvent>(_ => held?.Pause(), TrickleDown.TrickleDown);
            target.RegisterCallback<PointerLeaveEvent>(_ => held?.Pause());
            target.RegisterCallback<ClickEvent>(e =>
            {
                if (!Inside(target)) return;
                Keep(content, target);
                e.StopPropagation();
            });
        }

        public void Show(VisualElement target, VisualElement content, string hint = null)
        {
            _owner = target;
            _box.Clear();
            if (content == null) { Hide(); return; }
            _box.Add(content);
            if (hint != null) Skin.Text(_box, hint, Skin.Body, Skin.Grey).style.marginTop = 6;
            Still(content);
            _box.style.display = DisplayStyle.Flex;
            _box.style.visibility = Visibility.Hidden; // until it has a size and a place
            _shown = false;
            _box.BringToFront();
            _box.schedule.Execute(Place).StartingIn(30); // a card of the same size as the last one causes no geometry event
        }

        /// <param name="target">Only hide if it belongs to this element.</param>
        public void Hide(VisualElement target = null)
        {
            if (target != null && target != _owner) return;
            _owner = null;
            _box.Clear();
            _box.style.display = DisplayStyle.None;
        }

        private static void Still(VisualElement e)
        {
            e.pickingMode = PickingMode.Ignore;
            foreach (var c in e.Children()) Still(c);
        }

        private void Place()
        {
            if (_owner == null || _owner.panel == null) return;
            if (!Beside(_box, _layer.WorldToLocal(_owner.worldBound))) return;
            _box.style.visibility = Visibility.Visible;
            if (_shown) return;
            _shown = true;
            Motion.Appear(_box, 0, 6, 0.1f);
        }

        // ---------------- kept open ----------------

        public bool Kept => _stack.Count > 0;
        public int Depth => _stack.Count;
        /// <summary>The first thing in the kept card that has a card of its own (for the autopilot).</summary>
        public VisualElement Inner => _kept.Q(className: "card");

        private bool Inside(VisualElement e) => e != null && Kept && (e == _kept || _kept.Contains(e));

        /// <summary>Keeps a card open beside an element. From inside the kept card it goes one deeper, and Back returns.</summary>
        public void Keep(Func<VisualElement> content, VisualElement beside)
        {
            bool deeper = Inside(beside);
            if (!deeper) { _at = _layer.WorldToLocal(beside.worldBound); _x = null; }
            Push(content, deeper);
        }

        /// <summary>Keeps a card open above the shop.</summary>
        /// <param name="x">From the left edge; negative = from the right.</param>
        public void KeepAt(Func<VisualElement> content, float x)
        {
            _x = x;
            Push(content, false);
        }

        /// <summary>One deeper, as a click in the kept card does (for the autopilot).</summary>
        public void Deeper(Func<VisualElement> content) => Push(content, Kept);

        private void Push(Func<VisualElement> content, bool deeper)
        {
            if (!deeper) _stack.Clear();
            _stack.Add(content);
            Audio.Sound.Play("page", 0.35f);
            Fill();
            if (Kept) Motion.Appear(_kept, deeper ? 14 : 0, deeper ? 0 : 14, 0.16f);
        }

        /// <summary>Builds the kept card again, after the game has moved on.</summary>
        public void Refresh() { if (Kept) Fill(); }

        private void Fill()
        {
            Hide();
            _kept.Clear();
            var card = _stack[_stack.Count - 1]();
            if (card == null) { Drop(); return; }
            _kept.Add(card);
            Corner("close", right: -12, left: null, Drop);
            if (_stack.Count > 1) Corner("back", right: null, left: -12, Back);
            _kept.style.display = DisplayStyle.Flex;
            _kept.BringToFront();
            _kept.schedule.Execute(PlaceKept).StartingIn(30);

            void Corner(string icon, float? right, float? left, Action go)
            {
                var b = Skin.Button(_kept, "", go, icon == "back" ? 76 : 36, 36);
                Skin.Abs(b, top: -12, left: left, right: right);
                b.style.marginLeft = b.style.marginRight = b.style.marginTop = 0;
                b.style.alignItems = Align.Center;
                b.style.justifyContent = Justify.Center;
                if (icon == "back") b.text = "Back"; else Skin.Icon(b, Glyphs.Icon(icon, Skin.Orange), 18);
            }
        }

        private void Back()
        {
            _stack.RemoveAt(_stack.Count - 1);
            Fill();
        }

        /// <summary>Closes the kept card.</summary>
        public void Drop()
        {
            if (!Kept) return;
            _stack.Clear();
            Hide();
            _kept.Clear();
            _kept.style.display = DisplayStyle.None;
        }

        private void PlaceKept()
        {
            float w = _kept.layout.width, h = _kept.layout.height, sw = _layer.layout.width, sh = _layer.layout.height;
            if (!Kept || !(h > 1)) return;
            float small = Mathf.Min(1f, (sh - 36) / h); // a long card on a small screen
            _kept.style.scale = new Scale(Vector2.one * small);
            if (_x is float x)
            {
                _kept.style.left = x >= 0 ? x : sw + x - w * small;
                _kept.style.top = Mathf.Max(18, sh - AboveShop - h * small);
            }
            else Beside(_kept, _at, small, 18);
        }

        // ---------------- where ----------------

        private bool Beside(VisualElement box, Rect at, float scale = 1, float edge = Edge)
        {
            float w = box.layout.width * scale, h = box.layout.height * scale, sw = _layer.layout.width, sh = _layer.layout.height;
            if (float.IsNaN(w) || w <= 1) return false;
            float x, y;
            bool below = at.yMin > sh * 0.72f, top = at.yMax < sh * 0.12f && at.center.x > sw * 0.3f && at.center.x < sw * 0.7f;
            if (below && at.yMin - Gap - h > 0) { x = at.center.x - w / 2; y = at.yMin - Gap - h; }
            else if (top) { x = at.center.x - w / 2; y = at.yMax + Gap; }
            else
            {
                bool right = at.center.x < sw / 2 ? at.xMax + Gap + w < sw - Edge : at.xMin - Gap - w < Edge;
                x = right ? at.xMax + Gap : at.xMin - Gap - w;
                y = at.yMin - 10;
            }
            box.style.left = Mathf.Clamp(x, edge, Mathf.Max(edge, sw - w - edge));
            box.style.top = Mathf.Clamp(y, edge, Mathf.Max(edge, sh - h - edge));
            return true;
        }
    }
}
