using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Pantheon.Client.Board
{
    /// <summary>The fixed view of the board: mouse-wheel zoom, a shake for heavy hits, and the picture's finishing (glow, contrast).
    /// In the main menu it drifts slowly past the party of <see cref="MenuScene"/> instead.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        private const float Fov = 50f, Pitch = 47f, Distance = 19.6f;
        public const float Near = 0.68f, Far = 1.2f;
        private static readonly Vector3 Planning = new Vector3(0, 0, -2.75f), Fight = Planning; // the bench stays in use during a fight
        private static CameraRig _it;
        /// <summary>How much of each shake to show (a setting).</summary>
        public static float ShakeScale = 1f;

        /// <summary>True when the pointer is over the interface (the wheel doesn't zoom then).</summary>
        public Func<Vector2, bool> IsOverUi;

        private float _zoom = 1f, _wanted = 1f, _shake, _fight;
        private float _apart; // two fingers, in screen heights
        private bool _fighting, _menu;
        private Camera _cam;
        private Bloom _bloom;

        private void Awake()
        {
            _it = this;
            var cam = _cam = GetComponent<Camera>();
            cam.fieldOfView = Fov;
            cam.clearFlags = CameraClearFlags.Skybox; // BoardLights sets one for places under the open air
            cam.backgroundColor = Color.black; // the others end in darkness
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = _bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.6f);
            var tones = profile.Add<Tonemapping>(true); // bright magic and lava keep their colour instead of turning white
            tones.mode.Override(TonemappingMode.Neutral);
            var colour = profile.Add<ColorAdjustments>(true);
            colour.postExposure.Override(0.25f);
            colour.contrast.Override(14f);
            colour.saturation.Override(14f);
            var vignette = _vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.5f);
            var volume = new GameObject("Finish").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.profile = profile;
            Place();
        }

        private Vignette _vignette;
        private Color _tint;
        private float _tinted;

        /// <summary>The edges of the screen glow in a colour for a moment: a fight won or lost.</summary>
        public static void Tint(Color c)
        {
            if (_it == null) return;
            _it._tint = c;
            _it._tinted = 1;
        }

        private void Edges()
        {
            if (_tinted <= 0) return;
            _tinted = Mathf.Max(0, _tinted - Time.deltaTime / 1.6f);
            float k = _tinted * _tinted;
            _vignette.color.Override(Color.Lerp(Color.black, _tint, Mathf.Min(1, k * 1.6f)));
            _vignette.intensity.Override(0.24f + 0.2f * k);
        }

        public static void SetFighting(bool on)
        {
            if (_it != null) _it._fighting = on;
        }

        /// <summary>Low and close, for the main menu.</summary>
        public static void SetMenu(bool on)
        {
            if (_it == null || _it._menu == on) return;
            _it._menu = on;
            _it._cam.fieldOfView = on ? 34f : Fov;
        }

        /// <summary>The menu has a panel on its right too: the party moves over to stay between the two.</summary>
        public static bool MenuCrowded;
        private float _crowd;

        public static void SetGlow(bool on)
        {
            if (_it != null) _it._bloom.active = on;
        }

        public static void Shake(float amount)
        {
            if (_it != null) _it._shake = Mathf.Min(0.4f, Mathf.Max(_it._shake, amount * ShakeScale));
        }

        private void LateUpdate()
        {
            Edges();
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0 && (IsOverUi == null || !IsOverUi(Input.mousePosition))) _wanted = Mathf.Clamp(_wanted - wheel * 0.06f, Near, Far);
            if (Input.touchCount == 2)
            {
                float apart = Vector2.Distance(Input.GetTouch(0).position, Input.GetTouch(1).position) / Screen.height;
                if (_apart > 0) _wanted = Mathf.Clamp(_wanted - (apart - _apart) * 0.9f, Near, Far);
                _apart = apart;
            }
            else _apart = 0;
            _zoom = Mathf.Lerp(_zoom, _wanted, 1f - Mathf.Exp(-10f * Time.deltaTime));
            _fight = Mathf.Lerp(_fight, _fighting ? 1f : 0f, 1f - Mathf.Exp(-5f * Time.deltaTime));
            _shake = Mathf.MoveTowards(_shake, 0, Time.deltaTime * 0.7f);
            Place();
        }

        private static (Vector3, Quaternion) View(float zoom, float fight)
        {
            var turn = Quaternion.Euler(Pitch, 0, 0);
            return (Vector3.Lerp(Planning, Fight, fight) - turn * Vector3.forward * (Distance * zoom * Mathf.Lerp(1f, 1.03f, fight)), turn);
        }

        /// <summary>The game's view for another camera.</summary>
        public static void Frame(Camera cam, float zoom, float fight)
        {
            var (at, turn) = View(zoom, fight);
            cam.fieldOfView = Fov;
            cam.transform.SetPositionAndRotation(at, turn);
        }

        private void Place()
        {
            if (_menu)
            {
                float a = Mathf.Sin(Time.time * 0.11f), b = Mathf.Sin(Time.time * 0.083f + 1f);
                _crowd = Mathf.Lerp(_crowd, MenuCrowded ? 1f : 0f, 1f - Mathf.Exp(-3f * Time.deltaTime));
                var eye = new Vector3(-1.3f + a * Mathf.Lerp(1.3f, 0.8f, _crowd) + 1.5f * _crowd, 3.1f + b * 0.3f + 0.3f * _crowd, -11.8f - 2.6f * _crowd);
                transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(-1.7f + 1.5f * _crowd, 2.2f, 0.5f) - eye));
                return;
            }
            var (at, turn) = View(_zoom, _fight);
            if (_shake > 0)
            {
                float t = Time.time * 28f;
                at += turn * new Vector3(Mathf.PerlinNoise(t, 0) - 0.5f, Mathf.PerlinNoise(0, t) - 0.5f, 0) * (_shake * 1.6f);
            }
            transform.SetPositionAndRotation(at, turn);
        }
    }
}
