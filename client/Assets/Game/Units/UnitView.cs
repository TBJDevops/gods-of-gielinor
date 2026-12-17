using System.Collections.Generic;
using Pantheon.Client.Effects;
using Pantheon.Client.Osrs;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Units
{
    /// <summary>
    /// One unit on screen: body (OSRS model or placeholder capsule), star pips and a health/shield bar.
    /// Planning views carry the owned instance id (for drag and drop); combat views carry the combat unit id.
    /// </summary>
    public sealed class UnitView : MonoBehaviour
    {
        public string UnitId { get; private set; }
        public int Star { get; private set; }
        /// <summary>Height of the model in world units.</summary>
        public float Height { get; private set; }
        /// <summary>Widest side of the model in world units.</summary>
        public float Wide { get; private set; }
        /// <summary>The colour of this unit's sparks: its god's, brightened.</summary>
        public Color Glow { get; private set; }
        /// <summary>Running effects that make the unit give off light (frenzies, blessings).</summary>
        public readonly HashSet<string> Auras = new HashSet<string>();
        public int OwnedId = -1;
        public int CombatId = -1;
        public int Team;
        /// <summary>A foe of the campaign or a boss: its damage and its health in this round, in per-mille of the usual.</summary>
        public int PowerPm = 1000, HpPm = 1000;

        /// <summary>How many hitsplats it has shown (they take turns over four spots).</summary>
        public int Splats;
        public int MaxHp = 1, Hp = 1, Shield;
        public Vector3 Target;
        public bool Dead;

        private GameObject _body;
        private OsrsBody _osrs; // null for placeholder capsules
        private Vector3 _bodyPos;
        private Quaternion? _faceTarget;
        private Transform _bar, _fill, _shield, _lost, _stars;
        private GameObject _base, _bubble;
        private float _barWidth = 0.95f, _lostFrac = 1f, _top;
        private readonly List<GameObject> _pips = new List<GameObject>();
        /// <summary>Ids of the items it holds, shown small at its feet.</summary>
        public readonly List<string> Items = new List<string>();
        private Transform _items;
        private static readonly Dictionary<string, Sprite> ItemSprites = new Dictionary<string, Sprite>();
        private float _attackInterval = 1.5f;
        private float _flashStrength = 0.28f;
        private float _flash, _lunge, _leapHeight, _leapT = 1f, _deathTimer = -1f, _moving;
        private Vector3 _lungeDir, _lastPos;
        private bool _pushed;
        private Color _tint = Color.clear;

        public void Init(GameData data, string unitId, int star, GameObject body, float height, float wide, OsrsBody osrs)
        {
            UnitId = unitId;
            Star = star;
            _body = body;
            _osrs = osrs;
            float scale = 1f + 0.12f * (star - 1);
            body.transform.localScale *= scale;
            _bodyPos = body.transform.localPosition;
            Height = height * scale;
            Wide = wide * scale;
            Glow = Look.Bright(Look.UnitColor(data, unitId));
            _attackInterval = UnitModels.AttackInterval(data, unitId);
            float top = _top = Mathf.Max(0.9f, Height) + 0.45f; // the camera looks down: hats and the back of a head show above their height

            var stars = new GameObject("Stars").transform;
            stars.SetParent(transform, false);
            stars.localPosition = new Vector3(0, top, 0);
            for (int i = 0; i < star; i++)
            {
                var pip = Look.Star(stars, star >= 3 ? new Color(1f, 0.82f, 0.15f) : star == 2 ? new Color(0.88f, 0.92f, 1f) : new Color(0.86f, 0.55f, 0.3f));
                pip.transform.localPosition = new Vector3((i - (star - 1) / 2f) * 0.27f, 0.24f, 0);
                pip.transform.localScale = Vector3.one * 0.15f;
            }
            _stars = stars;
            _pips.Add(stars.gameObject);
            _base = Juice.Base(transform, Wide > 5f ? 1.7f : Mathf.Clamp(Wide * 0.34f, 0.48f, 0.78f), new Color(0, 0, 0, 0.35f));
            _pips.Add(_base);
            _barWidth = Mathf.Clamp(Wide * 0.62f, 0.95f, UnitModels.IsBoss(unitId) ? 2.6f : 1.45f); // within a hex, so neighbours' bars never meet
            if (osrs == null)
            {
                // A capsule needs its name; a model is recognisable.
                var label = Look.Text(transform, data.HasUnit(unitId) ? data.Unit(unitId).Name : unitId, Color.white, 0.026f);
                label.transform.localPosition = new Vector3(0, top + 0.85f, 0); // above the stars
                _pips.Add(label.gameObject);
            }

            _bar = new GameObject("Bar").transform;
            _bar.SetParent(transform, false);
            _bar.localPosition = new Vector3(0, top, 0);
            var bg = Look.Primitive(PrimitiveType.Quad, _bar, Color.black, unlit: true);
            bg.transform.localScale = new Vector3(_barWidth + 0.06f, 0.2f, 1);
            _lost = Look.Primitive(PrimitiveType.Quad, _bar, new Color(1f, 0.85f, 0.45f), unlit: true).transform;
            _fill = Look.Primitive(PrimitiveType.Quad, _bar, Color.green, unlit: true).transform;
            _shield = Look.Primitive(PrimitiveType.Quad, _bar, Color.white, unlit: true).transform;
            foreach (var r in _bar.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SetBarVisible(false);
            Target = _lastPos = transform.localPosition;
        }

        public void SetItems(IList<string> ids)
        {
            if (ids.Count == Items.Count)
            {
                bool same = true;
                for (int i = 0; i < ids.Count; i++) same &= ids[i] == Items[i];
                if (same) return;
            }
            Items.Clear();
            Items.AddRange(ids);
            if (_items != null) { _pips.Remove(_items.gameObject); Destroy(_items.gameObject); }
            _items = null;
            if (ids.Count == 0) return;
            _items = new GameObject("Items").transform;
            _items.SetParent(transform, false);
            const float size = 0.36f;
            for (int i = 0; i < ids.Count; i++)
            {
                float x = (i - (ids.Count - 1) / 2f) * (size + 0.05f);
                for (int k = 0; k < 2; k++)
                {
                    // A dark edge and a ground light enough for dark things.
                    var back = Look.Primitive(PrimitiveType.Quad, _items, k == 0 ? new Color(0.08f, 0.06f, 0.04f) : new Color(0.5f, 0.43f, 0.31f), unlit: true);
                    back.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    back.transform.localScale = Vector3.one * (size - 0.05f * k);
                    back.transform.localPosition = new Vector3(x, 0, -0.004f * k);
                }
                var r = new GameObject(ids[i]).AddComponent<SpriteRenderer>();
                r.transform.SetParent(_items, false);
                r.transform.localPosition = new Vector3(x, 0, -0.01f);
                r.transform.localScale = Vector3.one * (size * 0.95f);
                r.sprite = ItemSprite(ids[i]);
                r.sortingOrder = 5;
            }
            _pips.Add(_items.gameObject);
        }

        /// <summary>An item's picture for the board, or a plain gem without pictures.</summary>
        public static Sprite ItemSprite(string id)
        {
            if (ItemSprites.TryGetValue(id, out var s) && s != null) return s;
            var t = OsrsFiles.Icon("item." + id) ?? OsrsFiles.Icon("favor." + id) ?? UI.Glyphs.Icon("hex", new Color(0.9f, 0.7f, 0.3f));
            return ItemSprites[id] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), Mathf.Max(t.width, t.height));
        }

        /// <summary>A collider around the whole unit, so it is easy to point at.</summary>
        public void MakePickable()
        {
            var col = gameObject.AddComponent<CapsuleCollider>();
            col.radius = Mathf.Clamp(Wide * 0.35f, 0.45f, 0.75f);
            col.height = Mathf.Max(1.4f, Height);
            col.center = new Vector3(0, col.height * 0.5f, 0);
        }

        /// <summary>Basic attack: speeds up if the unit attacks faster than the clip lasts.</summary>
        public void PlayAttack(Vector3 towardWorld, float windup)
        {
            FaceToward(towardWorld);
            if (_osrs == null || !_osrs.Has("attack")) { Lunge(towardWorld); return; }
            // The blow lands about halfway through the clip: time that to the hit. Giants swing slowly, imps in a flash.
            float length = _osrs.LengthOf("attack");
            _osrs.Play("attack", Mathf.Clamp(Mathf.Max(length * 0.5f / Mathf.Max(0.05f, windup), length / (_attackInterval * 0.95f)), 0.6f, 3.5f));
        }

        public void PlayCast()
        {
            if (_osrs == null) { _flash = 0.15f; return; }
            _osrs.Play(_osrs.Has("cast") ? "cast" : "attack");
        }

        /// <summary>The block animation, unless the unit is busy attacking or walking (as in the game).</summary>
        /// <param name="weight">0 to 1: small scratches on big monsters hardly flash.</param>
        public void PlayHit(float weight = 1f)
        {
            _flash = 0.12f;
            _flashStrength = Mathf.Clamp(weight, 0.04f, 0.28f);
            if (_osrs != null && !Dead && _osrs.Action == null && !_osrs.Moving) _osrs.Play("block", 1.6f);
        }

        public void PlayVictory()
        {
            if (_osrs != null && !Dead && _osrs.Has("cast")) _osrs.Play("cast");
        }

        /// <summary>Death: models play their clip, lie a moment, then sink; placeholders hide at once.</summary>
        public void Die()
        {
            Dead = true;
            Hp = 0;
            if (_osrs == null || !_osrs.Has("death")) { gameObject.SetActive(false); return; }
            SetBarVisible(false);
            foreach (var p in _pips) p.SetActive(false);
            _osrs.SetTint(Color.clear);
            _osrs.Play("death", Mathf.Max(1f, _osrs.LengthOf("death") / 2.2f), hold: true);
            _deathTimer = Mathf.Min(2.2f, _osrs.LengthOf("death")) + 1f;
        }

        public void SetTeamColor(bool mine)
        {
            Look.Tint(_fill.gameObject, mine ? new Color(0.05f, 0.85f, 0.1f) : new Color(0.9f, 0.12f, 0.08f), unlit: true);
            Juice.Paint(_base.GetComponent<Renderer>(), mine ? new Color(0.2f, 0.9f, 0.35f, 0.42f) : new Color(1f, 0.2f, 0.12f, 0.45f));
        }

        public void SetBarVisible(bool visible) => _bar.gameObject.SetActive(visible);

        /// <summary>Turns (smoothly, in <see cref="Animate"/>) to face a world point.</summary>
        public void FaceToward(Vector3 worldPoint)
        {
            var d = worldPoint - transform.position;
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) _faceTarget = Quaternion.LookRotation(d);
        }

        private void Lunge(Vector3 towardWorld)
        {
            var d = towardWorld - transform.position;
            d.y = 0;
            _lungeDir = d.sqrMagnitude > 0.001f ? d.normalized : Vector3.zero;
            _lunge = 1f;
        }

        public void Leap() { _leapT = 0f; _leapHeight = 1.2f; }

        /// <summary>Slides to a spot against its will: no turning, no steps.</summary>
        public void Push(Vector3 to) { Target = to; _pushed = true; }

        /// <summary>There at once, without the way between.</summary>
        public void Teleport(Vector3 to)
        {
            _leapT = 1f;
            _pushed = false;
            transform.localPosition = Target = _lastPos = to;
        }

        /// <summary>A lasting colour over the model, for shades.</summary>
        public void Shade(Color c)
        {
            _tint = c;
            if (_osrs != null) _osrs.SetTint(c);
            else Look.Tint(_body, Color.Lerp(Glow, new Color(c.r, c.g, c.b), c.a));
        }

        /// <summary>Gone in an instant (the Mahjarrat teleport rather than fall).</summary>
        public void Vanish()
        {
            Dead = true;
            Hp = 0;
            gameObject.SetActive(false);
        }

        public void SetHighlight(bool on) => _body.transform.localPosition = _bodyPos + (on ? new Vector3(0, 0.3f, 0) : Vector3.zero);

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                // Halfway to the camera at half the size: it looks the same, but no body, however big, can stand in front of it.
                const float near = 0.5f;
                _bar.rotation = _stars.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
                _bar.position = _stars.position = Vector3.Lerp(cam.transform.position, transform.TransformPoint(0, _top, 0), near);
                _bar.localScale = _stars.localScale = Vector3.one * near;
                if (_items != null)
                {
                    // At its feet: over the head they would hide a face, its own or that of whoever stands behind.
                    _items.rotation = _stars.rotation;
                    _items.position = Vector3.Lerp(cam.transform.position, transform.position + Vector3.back * 0.5f, near);
                    _items.localScale = Vector3.one * near;
                }
            }

            float frac = Mathf.Clamp01(Hp / (float)Mathf.Max(1, MaxHp));
            float shieldFrac = Mathf.Clamp01(Shield / (float)Mathf.Max(1, MaxHp));
            float w = _barWidth;
            _lostFrac = Mathf.Max(frac, Mathf.MoveTowards(_lostFrac, frac, Time.deltaTime * 0.6f));
            _fill.localScale = new Vector3(w * frac, 0.14f, 1);
            _fill.localPosition = new Vector3(w * (frac - 1) / 2, 0, -0.02f);
            _lost.localScale = new Vector3(w * _lostFrac, 0.14f, 1);
            _lost.localPosition = new Vector3(w * (_lostFrac - 1) / 2, 0, -0.01f);
            _shield.gameObject.SetActive(shieldFrac > 0);
            _shield.localScale = new Vector3(w * shieldFrac, 0.05f, 1);
            _shield.localPosition = new Vector3(w * (shieldFrac - 1) / 2, -0.045f, -0.03f);
            bool guarded = Shield > 0 && !Dead;
            if (guarded && _bubble == null)
                _bubble = Juice.Bubble(transform, new Vector3(0, Height * 0.5f, 0), new Vector3(Mathf.Max(1.2f, Wide * 1.1f), Height * 1.2f, Mathf.Max(1.2f, Wide * 1.1f)), new Color(0.55f, 0.75f, 1f, 1f));
            if (_bubble != null && _bubble.activeSelf != guarded) _bubble.SetActive(guarded);

            if (_flash > 0)
            {
                _flash -= Time.deltaTime;
                if (_osrs != null && !Dead) _osrs.SetTint(_flash > 0 ? Color.Lerp(_tint, Color.white, Mathf.Clamp01(_flash / 0.12f) * _flashStrength) : _tint);
            }
            if (_deathTimer > 0)
            {
                _deathTimer -= Time.deltaTime;
                if (_deathTimer < 0.7f) _body.transform.localPosition = _bodyPos + Vector3.down * ((0.7f - _deathTimer) * Mathf.Max(0.9f, Height * 0.6f));
                if (_deathTimer <= 0) gameObject.SetActive(false);
            }
        }

        /// <summary>Moves toward <see cref="Target"/> (used by combat playback).</summary>
        public void Animate(float dt)
        {
            if (_faceTarget.HasValue)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, _faceTarget.Value, 720f * dt);
            var pos = Vector3.MoveTowards(transform.localPosition, Target, (_leapT < 1f || _pushed ? 6f : 3.2f) * dt);
            if (_leapT < 1f)
            {
                _leapT = Mathf.Min(1f, _leapT + dt * 2.5f);
                pos.y = Mathf.Sin(_leapT * Mathf.PI) * _leapHeight;
            }
            else pos.y = 0;
            transform.localPosition = pos;

            if (_osrs != null && dt > 0)
            {
                var moved = pos - _lastPos;
                moved.y = 0;
                // Steps come one hex at a time: keep walking through the short gaps between them.
                _moving = moved.sqrMagnitude > 1e-6f ? 0.15f : _moving - dt;
                _osrs.Moving = _moving > 0 && !_pushed;
            }
            if (_pushed && (pos - Target).sqrMagnitude < 1e-4f) { _pushed = false; _moving = 0; }
            _lastPos = pos;

            if (_lunge > 0)
            {
                _lunge = Mathf.Max(0, _lunge - dt * 5f);
                _body.transform.localPosition = _bodyPos + transform.InverseTransformDirection(_lungeDir) * (Mathf.Sin(_lunge * Mathf.PI) * 0.3f);
            }
        }
    }
}
