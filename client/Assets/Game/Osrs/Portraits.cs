using System.Collections.Generic;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.Osrs
{
    /// <summary>Pictures of units for the interface: the unit's own model, photographed once far below the board.
    /// Long lists ask with <see cref="Into"/>, which takes a few pictures each frame.</summary>
    public sealed class Portraits : MonoBehaviour
    {
        private const int Size = 256, PerFrame = 4;

        private const string Small = "|small"; // behind an id: the face up close and lit brighter, for pictures of a few dozen pixels

        private static readonly Dictionary<string, RenderTexture> Cache = new Dictionary<string, RenderTexture>();
        private static readonly Queue<(VisualElement e, string id)> Waiting = new Queue<(VisualElement, string)>();
        private static Portraits _it;
        private static readonly int Solid = Shader.PropertyToID("_OsrsSolid"), Lift = Shader.PropertyToID("_OsrsLift");
        private static Camera _cam;
        private static RenderTexture _shot;

        /// <summary>True if a unit has a model to photograph.</summary>
        public static bool Has(string unitId) =>
            Cache.ContainsKey(unitId) || State.Files.Exists(System.IO.Path.Combine(OsrsFiles.Root, "npc", "model.unit." + unitId + ".gnpc"));

        /// <summary>Puts a unit's picture on an element, now if it has been taken already, otherwise as soon as it is its turn.
        /// With <paramref name="now"/> it doesn't wait behind a long list.</summary>
        public static void Into(VisualElement e, string unitId, bool now = false, bool small = false)
        {
            if (small) unitId += Small;
            if (Cache.TryGetValue(unitId, out var rt) && rt != null && rt.IsCreated()) { Put(e, rt); return; }
            if (now) { Put(e, Of(unitId)); return; }
            if (_it == null) _it = new GameObject("Portraits").AddComponent<Portraits>();
            Waiting.Enqueue((e, unitId));
        }

        private static void Put(VisualElement e, RenderTexture rt)
        {
            if (rt != null) e.style.backgroundImage = Background.FromRenderTexture(rt);
        }

        private void Update()
        {
            for (int taken = 0; taken < PerFrame && Waiting.Count > 0;)
            {
                var (e, id) = Waiting.Dequeue();
                if (e.panel == null) continue; // gone before its turn
                if (!Cache.TryGetValue(id, out var rt) || rt == null || !rt.IsCreated()) taken++;
                Put(e, Of(id));
            }
        }

        /// <summary>A unit's picture, or null if it has no model.</summary>
        public static RenderTexture Of(string unitId)
        {
            if (Cache.TryGetValue(unitId, out var rt) && rt != null && rt.IsCreated()) return rt;
            bool small = unitId.EndsWith(Small, System.StringComparison.Ordinal);
            var model = OsrsFiles.Model("model.unit." + (small ? unitId.Substring(0, unitId.Length - Small.Length) : unitId));
            if (model == null) return null;
            if (_cam == null)
            {
                _cam = new GameObject("Portrait camera").AddComponent<Camera>();
                _cam.enabled = false;
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = Color.clear;
                _cam.fieldOfView = 20f;
                _cam.nearClipPlane = 0.1f;
                _cam.farClipPlane = 40f;
                // One large smooth picture, shrunk into a small one per unit.
                _shot = new RenderTexture(Size * 2, Size * 2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            }
            var stage = new GameObject("Portrait").transform;
            stage.position = new Vector3(0, -200, 0);
            var body = OsrsBody.Create(model, stage, still: true);
            float size = UnitModels.PortraitScale(model);
            body.transform.localRotation = Quaternion.Euler(0, 205f, 0);
            body.transform.localScale = Vector3.one * size;
            // Head and shoulders of tall things, all of small and wide ones.
            var b = model.Bounds;
            float top = b.max.y * size, wide = Mathf.Max(b.size.x, b.size.z) * size;
            float frame = Mathf.Clamp(Mathf.Max(top * 0.62f, wide * 0.78f), 0.6f, 2.8f);
            float middle = Mathf.Max(top - frame * 0.48f, top * 0.5f);
            if (UnitModels.Lower(model, 1f) > 0)
            {
                // Flying things: the body, with as much of the wings as fits.
                frame = (top - model.Feet * size) * 0.78f;
                middle = top - frame * 0.47f;
            }
            if (small) { middle += frame * 0.16f; frame *= 0.66f; }
            var look = stage.position + Vector3.up * middle;
            _cam.transform.position = look + new Vector3(0, frame * 0.35f, -frame / (2f * Mathf.Tan(10f * Mathf.Deg2Rad)));
            _cam.transform.LookAt(look);
            _cam.targetTexture = _shot;
            Shader.SetGlobalFloat(Solid, 0.85f);
            Shader.SetGlobalFloat(Lift, small ? 1f : 0f);
            BoardLights.ForPortrait(true);
            _cam.Render();
            BoardLights.ForPortrait(false);
            Shader.SetGlobalFloat(Solid, 0f);
            Shader.SetGlobalFloat(Lift, 0f);
            _cam.targetTexture = null;
            DestroyImmediate(stage.gameObject);

            rt = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear };
            rt.Create();
            Graphics.Blit(_shot, rt);
            rt.GenerateMips();
            Cache[unitId] = rt;
            return rt;
        }
    }
}
