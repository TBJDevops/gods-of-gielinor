using System;
using System.Collections.Generic;
using Pantheon.Client.Effects;
using Pantheon.Client.Osrs;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Board
{
    /// <summary>
    /// The planning board: hex tiles, the bench, and the player's units, with drag and drop.
    /// It only sends intents (place / bench / sell); the next "state" from the server says where units really are.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        /// <summary>Asks the client to send an intent. Args: unit instance id, and col/row (or -1 for bench, -2 for sell).</summary>
        public Action<int, int, int> OnDrop;
        /// <summary>True when the pointer is over the shop (drop there to sell).</summary>
        public Func<Vector2, bool> IsOverSellZone;
        /// <summary>True when the pointer is over any UI (clicks there don't pick units).</summary>
        public Func<Vector2, bool> IsOverUi;
        /// <summary>The unit being carried, or null when it was put down.</summary>
        public Action<UnitView> OnDragChanged;
        /// <summary>A unit was dropped on a free cell of a full board.</summary>
        public Action OnFull;
        /// <summary>A click that didn't move a unit; null when it hit none.</summary>
        public Action<UnitView> OnClick;
        /// <summary>The unit under the pointer changed (null when there is none).</summary>
        public Action<UnitView> OnHover;

        public bool Interactive = true;
        public Transform UnitsRoot { get; private set; }

        private GameData _data;
        private ClientState _state;
        private readonly Dictionary<int, UnitView> _views = new Dictionary<int, UnitView>();
        private readonly List<GameObject> _benchTiles = new List<GameObject>();
        private UnitView _hovered;
        private Transform _tiles, _mine, _full, _benchRoot;
        private GameObject _target, _benchTarget;
        private UnitView _dragging, _aimed;
        private Transform _scout;
        private string _scouted;
        private Vector3 _dragStart;
        private bool _benchOnly; // a fight is on: the player's own board is hidden
        private Vector2 _pressed;
        private bool _byHand = true; // false while the autopilot carries a unit
        private bool _lifted; // false until the pointer has really moved, so a click isn't a drag

        public void Init(GameData data)
        {
            _data = data;
            var tiles = new GameObject("Tiles").transform;
            tiles.SetParent(transform, false);
            _tiles = tiles;
            _mine = new GameObject("Mine").transform;
            _mine.SetParent(tiles, false);
            _full = new GameObject("Full").transform;
            _full.SetParent(tiles, false);
            _benchRoot = new GameObject("Bench").transform;
            _benchRoot.SetParent(tiles, false);
            for (int row = 0; row < HexLayout.Rows; row++)
                for (int col = 0; col < HexLayout.Cols; col++)
                {
                    bool mine = row < HexLayout.RowsPerTeam, between = !mine && row < HexLayout.Rows - HexLayout.RowsPerTeam;
                    var at = HexLayout.BoardToWorld(col, row);
                    // Dark cells show on every ground; the player's own half gets a light edge on top while planning.
                    if (between) { Tile(tiles, at, HexLayout.Tile * 0.5f, 6, new Color32(12, 8, 6, 45), 12); continue; } // open ground
                    Tile(tiles, at, HexLayout.Tile, 6, new Color32(12, 8, 6, 130), 34);
                    if (mine) Tile(_full, at + Vector3.up * 0.01f, HexLayout.Tile * 0.97f, 6, new Color32(255, 60, 45, 235), 72);
                    if (mine) Tile(_mine, at + Vector3.up * 0.01f, HexLayout.Tile * 0.97f, 6, new Color32(255, 232, 160, 190), 26);
                }
            _target = Tile(tiles, Vector3.zero, HexLayout.Tile, 6, new Color32(120, 255, 120, 255), 110);
            _target.SetActive(false);
            _benchTarget = Tile(tiles, Vector3.zero, HexLayout.BenchStep * 0.66f, 4, new Color32(120, 255, 120, 255), 110);
            _benchTarget.SetActive(false);
            _full.gameObject.SetActive(false);
            UnitsRoot = new GameObject("PlanningUnits").transform;
            UnitsRoot.SetParent(transform, false);
        }

        private void BuildBench(int size)
        {
            if (_benchTiles.Count == size) return;
            foreach (var t in _benchTiles) Destroy(t);
            _benchTiles.Clear();
            for (int i = 0; i < size; i++)
            {
                _benchTiles.Add(Tile(_benchRoot, HexLayout.BenchToWorld(i, size), HexLayout.BenchStep * 0.66f, 4, new Color32(16, 11, 7, 190), 95));
            }
        }

        /// <summary>A flat see-through tile with an outline, so the arena's own ground shows through.</summary>
        public static GameObject Tile(Transform parent, Vector3 at, float radius, int sides, Color32 edge, byte fill)
        {
            var pos = new List<Vector3>();
            var col = new List<Color32>();
            var tri = new List<int>();
            var inside = new Color32(edge.r, edge.g, edge.b, fill);
            float turn = sides == 4 ? 45f : 0f;
            Vector3 P(int i, float r) => Quaternion.Euler(0, turn + i * 360f / sides, 0) * new Vector3(0, 0, r);
            void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 color)
            {
                for (int k = 0; k < 3; k++) { tri.Add(pos.Count + k); col.Add(color); }
                pos.Add(a); pos.Add(b); pos.Add(c);
            }
            for (int i = 0; i < sides; i++)
            {
                float inner = radius * 0.945f;
                Tri(Vector3.zero, P(i, inner), P(i + 1, inner), inside);
                Tri(P(i, inner), P(i, radius), P(i + 1, radius), edge);
                Tri(P(i, inner), P(i + 1, radius), P(i + 1, inner), edge);
            }
            var mesh = new Mesh();
            mesh.SetVertices(pos);
            mesh.SetColors(col);
            var up = new Vector3[pos.Count];
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
            mesh.normals = up;
            mesh.SetUVs(0, new Vector3[pos.Count]);
            mesh.SetTriangles(tri, 0);
            var go = new GameObject("Tile");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at + new Vector3(0, 0.02f, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = OsrsFiles.Blend;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ---------------- items ----------------

        /// <summary>The player's unit at a point of the screen: the model itself, or the cell it stands on.</summary>
        public UnitView UnitAt(Vector2 screen)
        {
            var cam = Camera.main;
            if (cam == null || _state == null || Scouting) return null;
            var ray = cam.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out var hit, 100f) && hit.collider.GetComponentInParent<UnitView>() is UnitView v && v.OwnedId >= 0) return v;
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float dist)) return null;
            var p = transform.InverseTransformPoint(ray.GetPoint(dist));
            bool cell = HexLayout.WorldToLocal(p, out int col, out int row), bench = HexLayout.WorldToBench(p, _state.BenchSize);
            foreach (var u in _state.Units)
            {
                bool here = u.OnBoard ? cell && u.Col == col && u.Row == row
                    : bench && Mathf.Abs(HexLayout.BenchToWorld(u.Slot, _state.BenchSize).x - p.x) < HexLayout.BenchStep / 2;
                if (here && _views.TryGetValue(u.Id, out v)) return v;
            }
            return null;
        }

        public UnitView ViewOf(int ownedId) => _views.TryGetValue(ownedId, out var v) ? v : null;

        /// <summary>The unit under the pointer, for the keys.</summary>
        /// <summary>For the autopilot, which has no pointer.</summary>
        public UnitView Pointed;

        public UnitView Hovered => Pointed != null ? Pointed : _dragging == null && _hovered != null && _hovered.OwnedId >= 0 ? _hovered : null;

        /// <summary>Lights the cell of the unit an item is held over.</summary>
        public void Aim(UnitView unit, bool works)
        {
            if (_aimed != null) _aimed.SetHighlight(false);
            _aimed = unit;
            _target.SetActive(unit != null && works);
            if (unit == null) return;
            unit.SetHighlight(works);
            _target.transform.localPosition = unit.transform.localPosition + Vector3.up * 0.04f;
        }

        // ---------------- campaign ----------------

        private Transform _foes;
        private readonly List<GameObject> _closed = new List<GameObject>();
        private CampaignInfo _story;
        private PveGroup _boss;

        /// <summary>The boss waiting on the far half while the player plans, with its company. Null takes it away.</summary>
        public void ShowBoss(PveGroup b)
        {
            if (b == null && _boss == null) return;
            _boss = b;
            if (_foes != null) { Destroy(_foes.gameObject); _foes = null; }
            if (b != null) Army(b.Units, u => u.UnitId == b.Boss ? (b.HpPm, b.DamagePm) : (1000, 1000));
        }

        /// <summary>The army to come on the far half, the hexes that can't be used, and who sits this round out. Null takes it all away.</summary>
        public void ShowStory(CampaignInfo c)
        {
            bool same = _story != null && c != null && Same(_story.Foes, c.Foes) && _story.PowerPm == c.PowerPm;
            _story = c;
            foreach (var t in _closed) Destroy(t);
            _closed.Clear();
            if (!same && _foes != null) { Destroy(_foes.gameObject); _foes = null; }
            if (c == null) return;
            foreach (var cell in c.Closed)
                _closed.Add(Tile(_mine, HexLayout.LocalToWorld(cell.x, cell.y) + Vector3.up * 0.02f, HexLayout.Tile * 0.97f, 6, new Color32(110, 14, 8, 255), 215));
            foreach (var kv in _views) if (c.SitsOut.Contains(kv.Key)) kv.Value.Shade(new Color(0.25f, 0.25f, 0.28f, 0.65f)); else kv.Value.Shade(Color.clear);
            if (!same) Army(c.Foes, u => (c.PowerPm, c.PowerPm));
        }

        private void Army(List<PveUnit> foes, System.Func<PveUnit, (int hp, int damage)> power)
        {
            _foes = new GameObject("Foes").transform;
            _foes.SetParent(transform, false);
            _foes.localRotation = Quaternion.Euler(0, 180f, 0); // their half is ours turned around
            _foes.gameObject.SetActive(UnitsRoot.gameObject.activeSelf);
            foreach (var u in foes)
            {
                if (!_data.HasUnit(u.UnitId)) continue;
                var view = UnitModels.Create(_data, u.UnitId, u.Star, _foes);
                view.Team = 1;
                (view.HpPm, view.PowerPm) = power(u);
                if (u.Items.Count > 0) view.SetItems(u.Items.ConvertAll(i => i.Id));
                view.MakePickable();
                view.transform.localPosition = HexLayout.LocalToWorld(u.Col, u.Row);
            }
        }

        private static bool Same(List<PveUnit> a, List<PveUnit> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].UnitId != b[i].UnitId || a[i].Star != b[i].Star || a[i].Col != b[i].Col || a[i].Row != b[i].Row) return false;
            return true;
        }

        // ---------------- scouting ----------------

        public bool Scouting => _scout != null;

        /// <summary>Puts another player's units on the board, to look at; null goes back to the player's own.</summary>
        public void Scout(PlayerInfo p)
        {
            string now = p == null ? null : p.Seat + string.Concat(p.Board.ConvertAll(u => $" {u.UnitId},{u.Star},{u.Col},{u.Row},{string.Join("+", u.Items)}"));
            if (_scout != null && now == _scouted) { UnitsRoot.gameObject.SetActive(false); return; }
            _scouted = now;
            if (_scout != null) Destroy(_scout.gameObject);
            _scout = null;
            CancelDrag();
            UnitsRoot.gameObject.SetActive(p == null);
            _benchRoot.gameObject.SetActive(p == null);
            if (p == null) return;
            _scout = new GameObject("Scouted").transform;
            _scout.SetParent(transform, false);
            foreach (var u in p.Board)
            {
                if (u.Col < 0) continue;
                var view = UnitModels.Create(_data, u.UnitId, u.Star, _scout);
                view.MakePickable();
                view.SetItems(u.Items);
                view.transform.localPosition = HexLayout.LocalToWorld(u.Col, u.Row);
            }
        }

        public void SetTilesVisible(bool visible) => _tiles.gameObject.SetActive(visible);

        /// <summary>Planning shows your units, bench and the edge of your half; a fight has the board to itself.</summary>
        /// <param name="bench">In a fight: keep the bench, which can still be used.</param>
        public void SetPlanningVisible(bool visible, bool bench = false)
        {
            if (Scouting) Scout(null);
            CancelDrag();
            _benchOnly = !visible;
            UnitsRoot.gameObject.SetActive(visible || bench);
            if (_state != null) foreach (var u in _state.Units) if (_views.TryGetValue(u.Id, out var v)) v.gameObject.SetActive(!_benchOnly || !u.OnBoard);
            if (_foes != null) _foes.gameObject.SetActive(visible);
            CameraRig.SetFighting(!visible);
            _mine.gameObject.SetActive(visible);
            _benchRoot.gameObject.SetActive(visible || bench);
            _full.gameObject.SetActive(false);
            _target.SetActive(false);
            _benchTarget.SetActive(false);
        }

        /// <summary>Shows the player's units where the server says they are.</summary>
        public void Render(ClientState state)
        {
            _state = state;
            BuildBench(state.BenchSize);
            CancelDrag();
            var seen = new HashSet<int>();
            bool started = _views.Count > 0; // not when the first units appear all at once
            foreach (var u in state.Units)
            {
                seen.Add(u.Id);
                bool upgraded = false;
                if (_views.TryGetValue(u.Id, out var view) && (view.UnitId != u.UnitId || view.Star != u.Star))
                {
                    upgraded = u.Star > view.Star;
                    Destroy(view.gameObject);
                    _views.Remove(u.Id);
                }
                bool fresh = false;
                if (!_views.TryGetValue(u.Id, out view))
                {
                    view = UnitModels.Create(_data, u.UnitId, u.Star, UnitsRoot);
                    view.OwnedId = u.Id;
                    view.MakePickable();
                    _views[u.Id] = view;
                    fresh = true;
                }
                view.SetItems(u.Items);
                view.transform.localPosition = u.OnBoard ? HexLayout.LocalToWorld(u.Col, u.Row) : HexLayout.BenchToWorld(Mathf.Max(0, u.Slot), state.BenchSize);
                view.transform.localRotation = Quaternion.identity;
                // Big monsters crouch on the bench so they don't cover their neighbours.
                view.transform.localScale = Vector3.one * (u.OnBoard ? 1f : Mathf.Min(1f, 1.9f / Mathf.Max(0.1f, view.Wide)));
                view.gameObject.SetActive(!_benchOnly || !u.OnBoard);
                if (fresh && started && UnitsRoot.gameObject.activeInHierarchy && view.gameObject.activeSelf) Arrive(view, upgraded || u.Star > 1);
            }
            var gone = new List<int>();
            foreach (var kv in _views) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var id in gone) { Destroy(_views[id].gameObject); _views.Remove(id); }
        }

        /// <summary>A bought unit steps out of a puff; an upgraded one gets OSRS's level-up fireworks.</summary>
        private void Arrive(UnitView view, bool upgraded)
        {
            var at = view.transform.position;
            if (!upgraded) { Juice.Puff(at, 0.55f, new Color(0.8f, 0.76f, 0.68f, 0.5f), 8); return; }
            OsrsFx.At(view.Star >= 3 ? "level_99" : "level_up", UnitsRoot, at, 1.2f);
            var gold = new Color(1f, 0.8f, 0.25f);
            Juice.Shockwave(at, gold, 1.5f + view.Star * 0.4f, 0.8f);
            Juice.Motes(at, 0.6f, gold, 14 + 8 * view.Star, 0.16f);
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null || _state == null) return;
            Vector2 mouse = Input.mousePosition;

            if (_dragging == null)
            {
                UnitView view = null;
                if ((IsOverUi == null || !IsOverUi(mouse)) && Physics.Raycast(cam.ScreenPointToRay(mouse), out var hit, 100f))
                    view = hit.collider.GetComponentInParent<UnitView>();
                if (view != _hovered) { _hovered = view; OnHover?.Invoke(view); }
                if (Input.GetMouseButtonDown(1) && (IsOverUi == null || !IsOverUi(mouse))) { OnClick?.Invoke(view); return; } // its card, also where the left button picks it up
                if (!Input.GetMouseButtonDown(0) || IsOverUi != null && IsOverUi(mouse)) return;
                if (!Interactive || view == null || view.OwnedId < 0)
                {
                    OnClick?.Invoke(view);
                    if (view == null) BoardLife.Poke(cam, mouse); // fires flare, water splashes, the crowd waves
                    return;
                }
                _dragging = view;
                _dragStart = view.transform.localPosition;
                _pressed = mouse;
                _lifted = false;
                return;
            }

            if (!Interactive) { CancelDrag(); return; }
            if (!_byHand) return;
            if (!_lifted)
            {
                if (Input.GetMouseButtonUp(0)) { var clicked = _dragging; _dragging = null; OnClick?.Invoke(clicked); return; }
                if ((mouse - _pressed).magnitude < Screen.height * 0.008f) return;
                Lift();
            }
            var ground = new Plane(Vector3.up, Vector3.zero);
            var ray = cam.ScreenPointToRay(mouse);
            if (ground.Raycast(ray, out float dist)) Carry(transform.InverseTransformPoint(ray.GetPoint(dist)));
            if (Input.GetMouseButtonUp(0)) PutDown(IsOverSellZone != null && IsOverSellZone(mouse));
        }

        /// <summary>Picks a unit up without a pointer (the autopilot); then <see cref="Carry"/> and <see cref="PutDown"/>.</summary>
        public void PickUp(UnitView unit)
        {
            _byHand = false;
            _dragging = unit;
            _dragStart = unit.transform.localPosition;
            Lift();
        }

        private void Lift()
        {
            _lifted = true;
            _dragging.SetHighlight(true);
            ShowFull(!_benchOnly && NoRoomFor(_state.Find(_dragging.OwnedId)));
            OnDragChanged?.Invoke(_dragging);
        }

        /// <summary>The board is full and this unit isn't on it yet. It may still change places with one that is.</summary>
        private bool NoRoomFor(OwnedUnitInfo u) => u != null && !u.OnBoard && _state.BoardCount >= _state.BoardSlots;

        /// <summary>Red cells: no room for the unit being carried.</summary>
        private void ShowFull(bool on)
        {
            _full.gameObject.SetActive(on);
            _mine.gameObject.SetActive(!on && !_benchOnly);
        }

        /// <summary>Moves the carried unit and marks where it would land.</summary>
        public void Carry(Vector3 p)
        {
            _dragging.transform.localPosition = new Vector3(p.x, 0.3f, p.z);
            var u = _state.Find(_dragging.OwnedId);
            bool onCell = HexLayout.WorldToLocal(p, out int col, out int row);
            bool fits = onCell && !_benchOnly && (!NoRoomFor(u) || _state.Units.Exists(o => o.OnBoard && o.Col == col && o.Row == row));
            _target.SetActive(fits);
            if (fits) _target.transform.localPosition = HexLayout.LocalToWorld(col, row) + Vector3.up * 0.04f;
            int slot = onCell || u == null ? -1 : HexLayout.BenchSlot(p, _state.BenchSize);
            _benchTarget.SetActive(slot >= 0);
            if (slot >= 0) _benchTarget.transform.localPosition = HexLayout.BenchToWorld(slot, _state.BenchSize) + Vector3.up * 0.04f;
        }

        public void PutDown(bool sell)
        {
            _target.SetActive(false);
            _benchTarget.SetActive(false);
            ShowFull(false);
            _byHand = true;
            var dropped = _dragging;
            var at = dropped.transform.localPosition;
            int id = dropped.OwnedId;
            var u = _state.Find(id);
            dropped.SetHighlight(false);
            dropped.transform.localPosition = _dragStart; // it stays where it was unless something below moves it
            _dragging = null;
            OnDragChanged?.Invoke(null);

            if (sell) { OnDrop?.Invoke(id, -2, -2); return; }
            if (HexLayout.WorldToLocal(at, out int col, out int row))
            {
                if (_benchOnly) return;
                if (NoRoomFor(u) && !_state.Units.Exists(o => o.OnBoard && o.Col == col && o.Row == row)) { OnFull?.Invoke(); return; }
                dropped.transform.localPosition = HexLayout.LocalToWorld(col, row);
                OnDrop?.Invoke(id, col, row);
                return;
            }
            int slot = u == null ? -1 : HexLayout.BenchSlot(at, _state.BenchSize);
            if (slot < 0 || !u.OnBoard && slot == u.Slot) return;
            if (!u.OnBoard)
            {
                dropped.transform.localPosition = HexLayout.BenchToWorld(slot, _state.BenchSize);
                OnDrop?.Invoke(id, -1, slot);
                return;
            }
            // On top of a benched unit the two change places, which also works with a full bench.
            var other = _state.Units.Find(o => !o.OnBoard && o.Slot == slot);
            if (other != null) OnDrop?.Invoke(other.Id, u.Col, u.Row);
            else OnDrop?.Invoke(id, -1, slot);
        }

        private void CancelDrag()
        {
            _target.SetActive(false);
            _benchTarget.SetActive(false);
            _byHand = true;
            if (_dragging == null) return;
            ShowFull(false);
            _dragging.SetHighlight(false);
            _dragging.transform.localPosition = _dragStart;
            _dragging = null;
            OnDragChanged?.Invoke(null);
        }
    }
}
