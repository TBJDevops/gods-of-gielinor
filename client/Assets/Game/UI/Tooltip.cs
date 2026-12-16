using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The one floating card of the interface. Anything can have one: <c>tip.On(element, () => content)</c>.
    /// It stands beside its element, inside the screen, and never catches the pointer. Use it for units, traits, items, augments…
    /// </summary>
    public sealed class Tooltip
    {
        private const float Gap = 10, Edge = 8;
        private readonly VisualElement _layer, _box;
        private VisualElement _owner;

        public Tooltip(VisualElement layer)
        {
            _layer = layer;
            _box = Skin.Panel(layer, FlexDirection.Column);
            _box.style.position = Position.Absolute;
            _box.style.display = DisplayStyle.None;
            _box.pickingMode = PickingMode.Ignore;
            _box.RegisterCallback<GeometryChangedEvent>(_ => Place());
        }

        public bool Open => _owner != null;

        /// <summary>Shows content while the pointer is on an element. It is built each time, so it is always up to date.</summary>
        public void On(VisualElement target, Func<VisualElement> content)
        {
            target.pickingMode = PickingMode.Position;
            target.RegisterCallback<PointerEnterEvent>(_ => Show(target, content()));
            target.RegisterCallback<PointerLeaveEvent>(_ => Hide(target));
            target.RegisterCallback<DetachFromPanelEvent>(_ => Hide(target));
        }

        public void Show(VisualElement target, VisualElement content)
        {
            _owner = target;
            _box.Clear();
            if (content == null) { Hide(); return; }
            Still(content);
            _box.Add(content);
            _box.style.display = DisplayStyle.Flex;
            _box.style.visibility = Visibility.Hidden; // until it has a size and a place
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
            var at = _layer.WorldToLocal(_owner.worldBound);
            float w = _box.layout.width, h = _box.layout.height, sw = _layer.layout.width, sh = _layer.layout.height;
            if (float.IsNaN(w) || w <= 1) return;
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
            _box.style.left = Mathf.Clamp(x, Edge, Mathf.Max(Edge, sw - w - Edge));
            _box.style.top = Mathf.Clamp(y, Edge, Mathf.Max(Edge, sh - h - Edge));
            _box.style.visibility = Visibility.Visible;
        }
    }
}
