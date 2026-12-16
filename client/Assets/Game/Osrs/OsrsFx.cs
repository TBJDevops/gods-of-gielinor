using Pantheon.Client.Effects;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>One spell graphic: plays in place, or flies from A to a unit, then goes away.</summary>
    public sealed class OsrsFx : MonoBehaviour
    {
        private float _life, _age, _arc;
        private bool _flies;
        private Vector3 _from, _toPos;
        private Transform _to;
        private string _thenHit;
        private Color? _glow;

        /// <summary>Plays a graphic once. Does nothing if it wasn't exported.</summary>
        public static void At(string id, Transform parent, Vector3 worldPos, float scale = 1f, float life = 0)
        {
            var fx = Make(id, parent, scale, out var body);
            if (fx == null) return;
            fx.transform.position = worldPos;
            fx._life = life > 0 ? life : Mathf.Max(0.3f, body.LengthOf("play"));
        }

        /// <summary>A projectile from one point to a unit's chest, then optionally a graphic where it lands.</summary>
        public static void Fly(string id, Transform parent, Vector3 from, Transform to, float seconds, float arc, float scale = 1f, string hit = null, Color? glow = null)
        {
            var fx = Make(id, parent, scale, out _);
            if (fx == null) return;
            fx._flies = true;
            fx._from = from;
            fx._to = to;
            fx._toPos = to.position;
            fx._life = seconds;
            fx._arc = arc;
            fx._thenHit = hit;
            fx._glow = glow;
            fx.transform.position = from;
            if (glow.HasValue) Juice.Trail(fx.gameObject, new Color(glow.Value.r, glow.Value.g, glow.Value.b, 0.55f), 0.16f * scale, 0.16f);
            fx.Move();
        }

        private static OsrsFx Make(string id, Transform parent, float scale, out OsrsBody body)
        {
            body = null;
            if (Juice.Quiet) return null;
            var model = OsrsFiles.Model("model.fx." + id);
            if (model == null) return null;
            var go = new GameObject("fx " + id);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            body = OsrsBody.Create(model, go.transform, effect: true);
            if (id == "ice_hit") body.SetTint(new Color(0.22f, 0.55f, 1f, 0.6f)); // its pale blocks would glow pure white
            return go.AddComponent<OsrsFx>();
        }

        private void Move()
        {
            if (_to != null) _toPos = _to.position;
            float t = Mathf.Clamp01(_age / _life);
            var end = _toPos + Vector3.up * 0.8f;
            var next = Vector3.Lerp(_from, end, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * _arc);
            var dir = next - transform.position;
            if (dir.sqrMagnitude < 1e-5f) dir = end - _from;
            if (dir.sqrMagnitude > 1e-5f) transform.rotation = Quaternion.LookRotation(dir);
            transform.position = next;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_flies) Move();
            if (_age < _life) return;
            if (_flies && _glow.HasValue) Juice.Burst(_toPos + Vector3.up * 0.8f, _glow.Value, 6, 2.6f);
            if (_flies && _thenHit != null) At(_thenHit, transform.parent, _toPos);
            Destroy(gameObject);
        }
    }
}
