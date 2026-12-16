using UnityEngine;
using UnityEngine.Rendering;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// Plays an OSRS model's clips by swapping its frame mesh, as the original client does (no blending between frames).
    /// One action (attack, cast, block, death) plays over the idle or walk loop.
    /// </summary>
    public sealed class OsrsBody : MonoBehaviour
    {
        public OsrsModel Model { get; private set; }
        public bool Moving;

        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;
        private string _action;
        private float _time, _speed = 1f;
        private bool _hold, _wasMoving;
        private int _shown = -1;

        public static OsrsBody Create(OsrsModel model, Transform parent, bool effect = false, bool still = false)
        {
            var go = new GameObject("Body");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<OsrsBody>();
            b.Model = model;
            b._filter = go.AddComponent<MeshFilter>();
            b._renderer = go.AddComponent<MeshRenderer>();
            b._renderer.sharedMaterials = effect ? new[] { OsrsFiles.Fx, OsrsFiles.Fx }
                : model.Ghost ? new[] { OsrsFiles.Opaque, OsrsFiles.Blend, OsrsFiles.Depth } // a third material draws the see-through part again
                : new[] { OsrsFiles.Opaque, OsrsFiles.Blend };
            if (effect) b._renderer.shadowCastingMode = ShadowCastingMode.Off;
            b._time = effect || still ? 0 : Random.value * 2f; // a crowd shouldn't breathe in step
            b.Show();
            return b;
        }

        public string Action => _action;
        public bool Has(string clip) => Model.Clips.ContainsKey(clip);
        public float LengthOf(string clip) => Model.Clips.TryGetValue(clip, out var c) ? c.Length : 0f;

        /// <summary>Plays a clip once. With <paramref name="hold"/> it stays on the last frame (death).</summary>
        public void Play(string clip, float speed = 1f, bool hold = false)
        {
            if (!Has(clip)) return;
            _action = clip;
            _time = 0;
            _speed = speed;
            _hold = hold;
            Show();
        }

        /// <summary>Stops at a moment of a clip (0 to 1), for pictures.</summary>
        public void Pose(string clip, float part)
        {
            Play(clip);
            _time = LengthOf(clip) * part;
            _speed = 0;
            Show();
        }

        /// <summary>Mixes a colour over the model (alpha = how much).</summary>
        public void SetTint(Color c)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.SetColor("_Tint", c);
            _renderer.SetPropertyBlock(c.a > 0 ? _block : null);
        }

        private void Update()
        {
            _time += Time.deltaTime * _speed;
            if (_action != null && !_hold && _time >= LengthOf(_action)) { _action = null; _time = 0; _speed = 1f; }
            if (_action == null && Moving != _wasMoving) { _time = 0; _wasMoving = Moving; }
            Show();
        }

        private void Show()
        {
            var name = _action ?? (Moving && Has("walk") ? "walk" : Has("idle") ? "idle" : "play");
            if (!Model.Clips.TryGetValue(name, out var c) || c.Count == 0) return;
            float t = _action != null ? Mathf.Min(_time, c.Length - 0.001f) : Mathf.Repeat(_time, Mathf.Max(0.02f, c.Length));
            int i = 0;
            while (i < c.Count - 1 && t >= c.Ends[i]) i++;
            int frame = c.First + i;
            if (frame == _shown) return;
            _shown = frame;
            _filter.sharedMesh = Model.Frame(frame);
        }
    }
}
