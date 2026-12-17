using System.Collections.Generic;
using Pantheon.Client.Osrs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pantheon.Client.Effects
{
    /// <summary>
    /// Our own effects on top of the OSRS spell graphics: sparks, smoke, ground rings, trails, shields and the air of each board.
    /// Purely cosmetic and safe to call from anywhere; textures are small and blocky on purpose, to sit with the OSRS look.
    /// </summary>
    public sealed class Juice : MonoBehaviour
    {
        private static Juice _it;
        private ParticleSystem _sparks, _puffs, _air;
        private Material _airGlow, _airSolid;
        private readonly List<Ring> _rings = new List<Ring>();
        private static Mesh _quad;

        private struct Ring
        {
            public Transform T;
            public MeshRenderer R;
            public Color C;
            public float Age, Life, Radius;
        }

        private static Juice It
        {
            get
            {
                if (_it == null) _it = new GameObject("Juice").AddComponent<Juice>();
                return _it;
            }
        }

        private void Awake()
        {
            _sparks = Make("Sparks", GlowMaterial(Spark(), 1.8f, true), 3f, shrink: true);
            _puffs = Make("Puffs", GlowMaterial(Cloud(), 1f, false), 2.5f, shrink: false);
            _airGlow = GlowMaterial(Spark(), 1.6f, true);
            _airSolid = GlowMaterial(Spark(), 1f, false);
        }

        // ---------------- one-shot effects ----------------

        /// <summary>No effects for now: a fight is being wound forward.</summary>
        public static bool Quiet;

        /// <summary>Sparks flying out from a point.</summary>
        public static void Burst(Vector3 at, Color c, int count, float speed = 3f, float size = 0.16f, float life = 0.45f)
        {
            if (Quiet) return;
            if (count >= 12) BoardLights.Flash(at, c, 1.4f, 1.5f + speed * 0.6f, life);
            for (int i = 0; i < count; i++)
            {
                var v = Random.onUnitSphere * speed * Random.Range(0.4f, 1f);
                v.y = Mathf.Abs(v.y) * 0.9f + speed * 0.2f;
                It.Emit(It._sparks, at, v, Vary(c), size * Random.Range(0.5f, 1.1f), life * Random.Range(0.6f, 1.1f));
            }
        }

        /// <summary>Lights rising slowly: healing, blessings, a soul leaving.</summary>
        public static void Motes(Vector3 at, float radius, Color c, int count, float size = 0.13f)
        {
            if (Quiet) return;
            for (int i = 0; i < count; i++)
            {
                var o = Random.insideUnitCircle * radius;
                It.Emit(It._sparks, at + new Vector3(o.x, Random.Range(0f, 0.5f), o.y), new Vector3(0, Random.Range(1.4f, 3.2f), 0), Vary(c), size * Random.Range(0.6f, 1.2f), Random.Range(0.6f, 1.2f));
            }
        }

        /// <summary>Dust or smoke spreading along the ground.</summary>
        public static void Puff(Vector3 at, float radius, Color c, int count)
        {
            if (Quiet) return;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.value) * Mathf.PI * 2f / count;
                var d = new Vector3(Mathf.Cos(a), 0.12f, Mathf.Sin(a));
                It.Emit(It._puffs, at + d * (radius * 0.35f), d * (radius * Random.Range(2f, 3.4f)), c, radius * Random.Range(0.5f, 0.95f), Random.Range(0.45f, 0.85f));
            }
        }

        /// <summary>A ring of light opening on the ground.</summary>
        public static void Shockwave(Vector3 at, Color c, float radius, float life = 0.5f)
        {
            if (Quiet) return;
            var go = Flat("Ring", It.transform, RingMaterial);
            at.y = 0.06f;
            go.transform.position = at;
            go.transform.localScale = Vector3.zero;
            BoardLights.Flash(at + Vector3.up * 0.9f, c, 1.7f * Mathf.Clamp(c.a, 0.3f, 1f), 1.5f + radius * 1.3f, life);
            It._rings.Add(new Ring { T = go.transform, R = go.GetComponent<MeshRenderer>(), C = c, Life = life, Radius = radius });
        }

        /// <summary>A line of light behind a moving object.</summary>
        public static void Trail(GameObject on, Color c, float width, float seconds)
        {
            var t = on.AddComponent<TrailRenderer>();
            t.sharedMaterial = TrailMaterial;
            t.time = seconds;
            t.startWidth = width;
            t.endWidth = 0;
            t.minVertexDistance = 0.05f;
            t.startColor = c;
            t.endColor = new Color(c.r, c.g, c.b, 0);
            t.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------------- lasting pieces ----------------

        /// <summary>The see-through ball around a shielded unit.</summary>
        public static GameObject Bubble(Transform parent, Vector3 middle, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "Shield";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = middle;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            if (_bubble == null) _bubble = new Material(Resources.Load<Shader>("Osrs/Bubble"));
            r.sharedMaterial = _bubble;
            r.shadowCastingMode = ShadowCastingMode.Off;
            Paint(r, c);
            return go;
        }

        /// <summary>The soft ring a unit stands on, in its side's colour.</summary>
        public static GameObject Base(Transform parent, float radius, Color c)
        {
            var go = Flat("Base", parent, BaseMaterial);
            go.transform.localPosition = new Vector3(0, 0.045f, 0);
            go.transform.localScale = Vector3.one * (radius * 2f);
            Paint(go.GetComponent<MeshRenderer>(), c);
            return go;
        }

        public static void Paint(Renderer r, Color c)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }

        // ---------------- the air of a board ----------------

        private struct Air
        {
            public Color A, B;
            public float Rate, Size, Life;
            public Vector3 Drift;
            public bool Glow;
        }

        private static readonly Dictionary<string, Air> Airs = new Dictionary<string, Air>
        {
            // Embers over lava, sparks of magic, snow in the prison, sand in the desert, pollen in the towns.
            ["fight_caves"] = new Air { A = new Color(1f, 0.45f, 0.1f), B = new Color(1f, 0.2f, 0.05f), Rate = 34, Size = 0.10f, Life = 6, Drift = new Vector3(0.25f, 0.9f, 0), Glow = true },
            ["infernal_temple"] = new Air { A = new Color(1f, 0.45f, 0.1f), B = new Color(1f, 0.2f, 0.05f), Rate = 34, Size = 0.10f, Life = 6, Drift = new Vector3(0.25f, 0.9f, 0), Glow = true },
            ["kbd_lair"] = new Air { A = new Color(0.4f, 1f, 0.2f), B = new Color(0.2f, 0.8f, 0.15f), Rate = 18, Size = 0.09f, Life = 7, Drift = new Vector3(-0.1f, 0.5f, 0.1f), Glow = true },
            ["saradomin_encampment"] = new Air { A = new Color(1f, 0.92f, 0.6f), B = new Color(0.7f, 0.85f, 1f), Rate = 18, Size = 0.08f, Life = 9, Drift = new Vector3(0.2f, 0.25f, 0.05f), Glow = true },
            ["duel_arena"] = new Air { A = new Color(1f, 0.9f, 0.6f, 0.6f), B = new Color(0.9f, 0.75f, 0.45f, 0.5f), Rate = 22, Size = 0.07f, Life = 7, Drift = new Vector3(1.1f, 0.05f, 0.1f) },
            ["chaos_temple"] = new Air { A = new Color(1f, 0.15f, 0.08f), B = new Color(0.7f, 0.05f, 0.05f), Rate = 24, Size = 0.09f, Life = 7, Drift = new Vector3(-0.2f, 0.6f, 0), Glow = true },
            ["lumbridge_castle"] = new Air { A = new Color(1f, 1f, 0.6f, 0.7f), B = new Color(0.8f, 1f, 0.5f, 0.6f), Rate = 12, Size = 0.08f, Life = 8, Drift = new Vector3(0.35f, 0.1f, 0.1f), Glow = true },
            ["varrock_square"] = new Air { A = new Color(1f, 0.95f, 0.8f, 0.5f), B = new Color(1f, 0.85f, 0.6f, 0.5f), Rate = 12, Size = 0.07f, Life = 8, Drift = new Vector3(0.3f, 0.1f, 0) },
            ["crandor_dungeon"] = new Air { A = new Color(1f, 0.45f, 0.1f), B = new Color(0.5f, 0.4f, 0.38f), Rate = 30, Size = 0.09f, Life = 6, Drift = new Vector3(0.3f, 0.8f, 0), Glow = true },
            ["senntisten_ruins"] = new Air { A = new Color(0.7f, 0.3f, 1f), B = new Color(0.45f, 0.15f, 0.9f), Rate = 22, Size = 0.09f, Life = 8, Drift = new Vector3(0.1f, 0.4f, 0), Glow = true },
            ["ancient_prison"] = new Air { A = new Color(1f, 1f, 1f, 0.9f), B = new Color(0.8f, 0.9f, 1f, 0.9f), Rate = 70, Size = 0.08f, Life = 7, Drift = new Vector3(0.5f, -1.0f, -0.15f) },
            ["ancient_pyramid"] = new Air { A = new Color(1f, 0.85f, 0.5f, 0.6f), B = new Color(0.9f, 0.7f, 0.4f, 0.5f), Rate = 24, Size = 0.07f, Life = 7, Drift = new Vector3(1.2f, 0.05f, 0.1f) },
            ["stone_of_jas"] = new Air { A = new Color(0.3f, 1f, 0.55f), B = new Color(0.7f, 1f, 0.5f), Rate = 18, Size = 0.09f, Life = 9, Drift = new Vector3(0.1f, 0.3f, 0.05f), Glow = true },
        };

        public static void SetAir(string board) => It.StartAir(board);

        private void StartAir(string board)
        {
            if (_air != null) Destroy(_air.gameObject);
            _air = null;
            if (board == null || !Airs.TryGetValue(board, out var a)) return;
            var go = new GameObject("Air");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0, a.Drift.y < -0.3f ? 5.5f : 2.2f, 2f);
            _air = go.AddComponent<ParticleSystem>();
            _air.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _air.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 8;
            main.startLifetime = new ParticleSystem.MinMaxCurve(a.Life * 0.7f, a.Life);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(a.Size * 0.6f, a.Size * 1.3f);
            main.startColor = new ParticleSystem.MinMaxGradient(a.A, a.B);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 800;
            var emission = _air.emission;
            emission.rateOverTime = a.Rate;
            var shape = _air.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(32, 4, 24);
            var v = _air.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(a.Drift.x * 0.5f, a.Drift.x * 1.5f);
            v.y = new ParticleSystem.MinMaxCurve(a.Drift.y * 0.6f, a.Drift.y * 1.4f);
            v.z = new ParticleSystem.MinMaxCurve(a.Drift.z - 0.15f, a.Drift.z + 0.15f);
            var noise = _air.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.3f;
            FadeInOut(_air);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = a.Glow ? _airGlow : _airSolid;
            r.shadowCastingMode = ShadowCastingMode.Off;
            _air.Play();
        }

        // ---------------- plumbing ----------------

        private void Emit(ParticleSystem ps, Vector3 at, Vector3 velocity, Color c, float size, float life)
        {
            var e = new ParticleSystem.EmitParams { position = at, velocity = velocity, startColor = c, startSize = size, startLifetime = life, rotation = Random.Range(0, 4) * 45f };
            ps.Emit(e, 1);
        }

        private static Color Vary(Color c)
        {
            float w = Random.Range(0f, 0.35f);
            return new Color(Mathf.Lerp(c.r, 1, w), Mathf.Lerp(c.g, 1, w), Mathf.Lerp(c.b, 1, w), c.a);
        }

        private ParticleSystem Make(string name, Material m, float drag, bool shrink)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 100;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, shrink ? AnimationCurve.Linear(0, 1, 1, 0.2f) : AnimationCurve.EaseInOut(0, 0.5f, 1, 1.3f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        private static void FadeInOut(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.75f), new GradientAlphaKey(0, 1) });
            col.color = g;
        }

        private void Update()
        {
            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Age += Time.deltaTime;
                float t = r.Age / r.Life;
                if (t >= 1 || r.T == null)
                {
                    if (r.T != null) Destroy(r.T.gameObject);
                    _rings.RemoveAt(i);
                    continue;
                }
                r.T.localScale = Vector3.one * (r.Radius * 2f * (1f - (1f - t) * (1f - t)));
                Paint(r.R, new Color(r.C.r, r.C.g, r.C.b, r.C.a * (1f - t)));
                _rings[i] = r;
            }
        }

        private static GameObject Flat(string name, Transform parent, Material m)
        {
            if (_quad == null)
            {
                _quad = new Mesh { name = "flat" };
                _quad.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
                _quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                _quad.colors32 = new[] { (Color32)Color.white, (Color32)Color.white, (Color32)Color.white, (Color32)Color.white };
                _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                _quad.RecalculateBounds();
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static Material _bubble, _ring, _base, _trail;
        private static Material RingMaterial => _ring != null ? _ring : _ring = GlowMaterial(Disc(128, 0.74f, 0.96f, 0.10f), 1.7f, true);
        private static Material BaseMaterial => _base != null ? _base : _base = GlowMaterial(Disc(64, 0.80f, 0.98f, 0.22f), 1f, false);
        private static Material TrailMaterial => _trail != null ? _trail : _trail = GlowMaterial(Texture2D.whiteTexture, 1.8f, true);

        internal static Material Glow(Texture2D tex, float boost, bool additive) => GlowMaterial(tex, boost, additive);

        private static Material GlowMaterial(Texture2D tex, float boost, bool additive)
        {
            var m = new Material(Resources.Load<Shader>("Osrs/Glow"));
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Boost", boost);
            m.SetFloat("_Dst", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            return m;
        }

        internal static Texture2D Paint(int n, FilterMode filter, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = filter, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha((x + 0.5f) / n * 2 - 1, (y + 0.5f) / n * 2 - 1))));
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>A small hard-edged diamond.</summary>
        internal static Texture2D Spark() => Paint(8, FilterMode.Point, (x, y) => { float d = Mathf.Abs(x) + Mathf.Abs(y); return d < 0.6f ? 1 : d < 1f ? 0.45f : 0; });

        /// <summary>A lumpy cloud in three flat shades.</summary>
        private static Texture2D Cloud() => Paint(16, FilterMode.Point, (x, y) =>
        {
            float lump = 0.78f + 0.2f * Mathf.Sin(Mathf.Atan2(y, x) * 5f + 1f), d = Mathf.Sqrt(x * x + y * y) / lump;
            return d < 0.5f ? 0.6f : d < 0.8f ? 0.4f : d < 1f ? 0.2f : 0;
        });

        internal static Texture2D Disc(int n, float inner, float outer, float fill) => Paint(n, FilterMode.Bilinear, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y);
            if (d > outer) return 0;
            return d > inner ? 1 : fill * (0.35f + 0.65f * d / inner);
        });
    }
}
