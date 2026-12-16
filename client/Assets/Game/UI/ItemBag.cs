using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The player's items, beside the shop. Drag one onto a unit to give it, or onto another to combine them; while it is
    /// carried, a card beside the pointer says what would come of it.
    /// </summary>
    public sealed class ItemBag
    {
        public const float Width = 284;
        private const float Slot = 48;
        private const int PerRow = 5;

        public readonly VisualElement Root;
        /// <summary>Index in the inventory, and a unit's instance id or another index.</summary>
        public Action<int, int> OnEquip, OnCombine;
        /// <summary>The unit of the player's under a point of the panel, or null.</summary>
        public Func<Vector2, UnitView> UnitAt;
        /// <summary>The unit an item is held over (null = none), and whether it can take it.</summary>
        public Action<UnitView, bool> OnAim;
        public bool Dragging => _ghost != null;

        private readonly Ui _ui;
        private readonly VisualElement _layer;
        private readonly List<VisualElement> _tiles = new List<VisualElement>();
        private VisualElement _ghost, _preview;
        private int _held = -1, _pointer = -1;
        private Vector2 _from;
        private object _target; // a UnitView, or the index of another item
        private bool _works, _open = true;
        private List<string> _before = new List<string>();

        /// <param name="layer">Where the carried item and its card are drawn.</param>
        public ItemBag(Ui ui, VisualElement parent, VisualElement layer)
        {
            _ui = ui;
            _layer = layer;
            Root = Skin.Panel(parent, FlexDirection.Row, thin: true);
            Root.style.flexWrap = Wrap.WrapReverse; // what doesn't fit piles up on top
            Root.style.width = Width;
            Root.style.paddingRight = 6;
            Root.style.paddingBottom = 6;
            Root.RegisterCallback<PointerMoveEvent>(e => Move(e.position));
            Root.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == _pointer) Drop(); });
            Root.RegisterCallback<PointerCaptureOutEvent>(_ => Cancel());
        }

        /// <summary>False while a fight runs: the bag then shows what was there before it.</summary>
        public void SetOpen(bool open)
        {
            _open = open;
            if (!open) Cancel();
        }

        public void Render(ClientState s)
        {
            Cancel();
            Root.Clear();
            _tiles.Clear();
            var fresh = new List<string>(s.Inventory);
            foreach (var id in _before) fresh.Remove(id);
            bool first = _before.Count == 0 && s.Inventory.Count > 1; // joined late: nothing is news
            for (int i = 0; i < Mathf.Max(s.InventorySlots, s.Inventory.Count); i++)
            {
                VisualElement e;
                if (i < s.Inventory.Count)
                {
                    int index = i;
                    var id = s.Inventory[i];
                    e = ItemTile.Build(_ui, Root, id, Slot);
                    e.RegisterCallback<PointerDownEvent>(d => { if (d.button == 0) Press(index, d.position, d.pointerId); });
                    e.RegisterCallback<PointerEnterEvent>(_ => { if (!Dragging) e.style.unityBackgroundImageTintColor = new Color(1.35f, 1.25f, 1.1f); });
                    e.RegisterCallback<PointerLeaveEvent>(_ => e.style.unityBackgroundImageTintColor = Color.white);
                    if (!first && fresh.Remove(id)) Flash(e);
                    _tiles.Add(e);
                }
                else
                {
                    e = new VisualElement();
                    e.style.width = e.style.height = Slot;
                    e.style.marginRight = e.style.marginBottom = 4;
                    e.style.backgroundColor = new Color(0.08f, 0.065f, 0.05f, 0.6f);
                    Skin.Border(e, 2, new Color(0.07f, 0.055f, 0.04f));
                    e.style.borderBottomColor = e.style.borderRightColor = new Color(0.36f, 0.31f, 0.25f);
                    _ui.TipText(e, "Items", () => _ui.Guide.Tip("items"));
                    Root.Add(e);
                }
            }
            _before = new List<string>(s.Inventory);
        }

        /// <summary>A new item glows for a moment.</summary>
        private static void Flash(VisualElement e)
        {
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(glow, top: 0, left: 0, right: 0, bottom: 0);
            e.Add(glow);
            float at = Time.time;
            glow.schedule.Execute(() =>
            {
                float t = Time.time - at;
                glow.style.backgroundColor = new Color(1f, 0.9f, 0.4f, t > 2.4f ? 0f : 0.45f * Mathf.Abs(Mathf.Cos(t * 4f)) * (1f - t / 2.4f));
            }).Every(30).Until(() => Time.time - at > 2.5f);
        }

        /// <summary>For the next game.</summary>
        public void Forget() => _before.Clear();

        // ---------------- dragging ----------------

        private void Press(int index, Vector2 at, int pointer)
        {
            if (!_open) { _ui.Say?.Invoke("You can use your items when the fight is over"); return; }
            _held = index;
            _from = at;
            _pointer = pointer;
            Root.CapturePointer(pointer);
        }

        /// <param name="at">A point of the panel.</param>
        public void Move(Vector2 at)
        {
            if (_held < 0) return;
            if (_ghost == null && (at - _from).magnitude < 7f) return;
            if (_ghost == null) Lift();
            var local = _layer.WorldToLocal(at);
            _ghost.style.left = local.x - 32;
            _ghost.style.top = local.y - 32;
            Aim(Under(at));
            PlacePreview(local);
        }

        private void Lift()
        {
            _ui.Tip.Hide();
            var items = _ui.State.Inventory;
            _ghost = ItemTile.Build(_ui, _layer, items[_held], 64, card: false);
            _ghost.style.position = Position.Absolute;
            _ghost.pickingMode = PickingMode.Ignore;
            foreach (var c in _ghost.Children()) c.pickingMode = PickingMode.Ignore;
            for (int i = 0; i < _tiles.Count; i++)
                _tiles[i].style.opacity = i == _held ? 0.25f : ItemUse.OnItem(_ui.Data, items[_held], items[i]).Problem == null ? 1f : 0.45f;
        }

        private object Under(Vector2 at)
        {
            for (var e = Root.panel.Pick(at); e != null; e = e.parent)
            {
                int i = _tiles.IndexOf(e);
                if (i >= 0) return i == _held ? null : (object)i;
                if (e == Root) return null;
            }
            return UnitAt?.Invoke(at);
        }

        private void Aim(object target)
        {
            if (Equals(target, _target) && (_preview != null || target == null)) return;
            _target = target;
            _preview?.RemoveFromHierarchy();
            _preview = null;
            _works = false;
            OnAim?.Invoke(null, false);
            if (target == null) return;
            var s = _ui.State;
            var id = s.Inventory[_held];
            ItemUse use;
            string title = null;
            OwnedUnitInfo unit = null;
            var view = target as UnitView;
            if (view != null)
            {
                unit = s.Find(view.OwnedId);
                if (unit == null) return;
                use = ItemUse.OnUnit(_ui.Data, id, unit);
                var name = _ui.Data.Unit(unit.UnitId).Name;
                title = use.Empties ? "Take these off " + name : use.Combines ? "On " + name + " this makes" : "Give to " + name;
            }
            else
            {
                use = ItemUse.OnItem(_ui.Data, id, s.Inventory[(int)target]);
                title = "Together they make";
            }
            _works = use.Problem == null;
            OnAim?.Invoke(view, _works);
            _preview = Skin.Panel(_layer, FlexDirection.Column);
            _preview.style.position = Position.Absolute;
            _preview.pickingMode = PickingMode.Ignore;
            _preview.style.visibility = Visibility.Hidden;
            if (!_works)
            {
                var p = Skin.Paragraph(_preview, use.Problem, Skin.Red);
                p.style.maxWidth = 360;
            }
            else if (use.Empties)
            {
                Skin.Text(_preview, title, Skin.Body, Skin.Cyan).style.marginBottom = 6;
                var row = Skin.Row(_preview);
                foreach (var i in unit.Items) ItemTile.Build(_ui, row, i, 64, card: false);
            }
            else _preview.Add(ItemCard.Build(_ui, use.Result, title, recipes: false));
            foreach (var e in _preview.Query().ToList()) e.pickingMode = PickingMode.Ignore;
            _preview.RegisterCallback<GeometryChangedEvent>(_ => PlacePreview(_ghost.layout.center));
        }

        /// <summary>Beside the carried item, on the side with more room.</summary>
        private void PlacePreview(Vector2 at)
        {
            if (_preview == null) return;
            float w = _preview.layout.width, h = _preview.layout.height, sw = _layer.layout.width, sh = _layer.layout.height;
            if (!(w > 1)) return;
            bool right = at.x + 60 + w < sw;
            _preview.style.left = right ? at.x + 56 : at.x - 56 - w;
            _preview.style.top = Mathf.Clamp(at.y - h * 0.6f, 8, Mathf.Max(8, sh - h - 8));
            _preview.style.visibility = Visibility.Visible;
        }

        public void Drop()
        {
            int item = _held;
            var target = _target;
            bool go = _works && Dragging;
            bool tried = Dragging && target != null;
            Cancel();
            if (!go) { if (tried) _ui.Say?.Invoke("That doesn't work"); return; }
            if (target is UnitView u) OnEquip?.Invoke(item, u.OwnedId);
            else OnCombine?.Invoke(item, (int)target);
        }

        public void Cancel()
        {
            if (_held < 0) return;
            _held = -1;
            _target = null;
            _works = false;
            _ghost?.RemoveFromHierarchy();
            _preview?.RemoveFromHierarchy();
            _ghost = _preview = null;
            foreach (var t in _tiles) t.style.opacity = 1f;
            OnAim?.Invoke(null, false);
            int p = _pointer;
            _pointer = -1;
            if (p >= 0 && Root.HasPointerCapture(p)) Root.ReleasePointer(p);
        }

        // ---------------- for the autopilot ----------------

        /// <summary>Picks up an item as a finger would, without a pointer; then <see cref="Move"/> and <see cref="Drop"/>.</summary>
        public void PickUp(int index)
        {
            _held = index;
            _from = new Vector2(-100, -100);
        }

        public Vector2 TileAt(int index) => _tiles[index].worldBound.center;
    }
}
