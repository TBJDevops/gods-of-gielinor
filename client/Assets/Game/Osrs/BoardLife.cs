using System;
using System.Collections.Generic;
using Pantheon.Client.Effects;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// What moves on a board without anyone playing: fires, smoke, motes over crystals, bubbling lava, ripples, birds, floating
    /// stones and spectators (docs/06). Boards list their sources through the Kit; everything of one look shares one particle system.
    /// A click on one of them answers (<see cref="Poke"/>). Only for the eye: nothing here touches the game.
    /// </summary>
    public sealed class BoardLife : MonoBehaviour
    {
        public enum Kind { Fire, Candle, Magic, Motes, Glow, Spring, Smoke, Volcano, Lava, Pool, Ripples, Mist, Glint }

        private sealed class Source
        {
            public Kind Is;
            public Vector3 At;
            public Color C;
            public float Size, Due, Slow, Flare;
            public Vector3[] Places; // for what comes up now here, now there
        }

        private sealed class Flyer
        {
            public Transform Body, Left, Right;
            public Vector3 Mid, At, Dir, To;
            public float Wide, Deep, Speed, Phase, Beat, Bob;
            public bool Flutters, Bat;
            public float Fright, Lift, Bank, Hover, Yaw, YawRate, AltVel;
        }

        private sealed class Beam_ { public Renderer R; public Color C; public float Phase; }

        private sealed class Floater { public Transform T; public Vector3 At; public float Bob, Spin, Phase; }

        private sealed class Guest { public OsrsBody Body; public float Wait; public bool Glad; }

        private sealed class Walker { public OsrsBody Body; public Vector3[] Way; public int To; public float Speed, Rest; }

        /// <summary>For slow computers: about half of everything, and no mist.</summary>
        public static bool Few;
        private static BoardLife _now;

        private readonly List<Source> _sources = new List<Source>();
        private readonly List<Flyer> _flyers = new List<Flyer>();
        private readonly List<Floater> _floats = new List<Floater>();
        private readonly List<Beam_> _beams = new List<Beam_>();
        private readonly List<Guest> _crowd = new List<Guest>();
        private readonly List<Walker> _walkers = new List<Walker>();
        private ParticleSystem _flame, _halo, _ember, _smoke, _drop, _ring, _mist;
        private Func<float, float, float> _edge;
        private float _deep;
        private Kind? _around;
        private Color _wet;

        // ---------------- building (Kit) ----------------

        public void Add(Kind kind, Vector3 at, Color c, float size, Vector3[] places = null) =>
            _sources.Add(new Source { Is = kind, At = at, C = c, Size = size, Places = places, Due = Random.value * 0.3f, Slow = Random.value * 2f });

        /// <summary>What lies round the board, so a click there splashes.</summary>
        public void Around(Kind kind, Color c, Func<float, float, float> edge, float deep) { _around = kind; _wet = c; _edge = edge; _deep = deep; }

        private static Material _beam;

        /// <summary>A beam of light from above.</summary>
        public void Beam(Vector3 at, float w, float h, Color c)
        {
            const float lean = 0.22f;
            var m = new Mesh { name = "beam" };
            m.vertices = new[] { new Vector3(-w / 2f, 0, 0), new Vector3(-w / 3f + h * lean, h, 0), new Vector3(w / 3f + h * lean, h, 0), new Vector3(w / 2f, 0, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.colors32 = new Color32[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            var go = new GameObject("Beam");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            if (_beam == null) _beam = Juice.Glow(Juice.Paint(64, FilterMode.Bilinear, (x, y) =>
                Mathf.Pow(1f - Mathf.Abs(x), 1.3f) * (0.75f + 0.25f * Mathf.Sin(x * 17f + 1f)) * Mathf.Clamp01((y + 1f) * 1.6f) * Mathf.Clamp01((1f - y) * 0.9f)), 1f, true);
            r.sharedMaterial = _beam;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _beams.Add(new Beam_ { R = r, C = c, Phase = Random.value * 6.28f });
        }

        public void Float(Transform t, float bob, float spin) => _floats.Add(new Floater { T = t, At = t.localPosition, Bob = bob, Spin = spin, Phase = Random.value * 6.28f });

        public void Watch(OsrsBody b) => _crowd.Add(new Guest { Body = b, Wait = Random.Range(3f, 20f) });

        public void Walk(OsrsBody b, Vector3[] way, float speed)
        {
            b.transform.localPosition = way[0];
            _walkers.Add(new Walker { Body = b, Way = way, To = 1, Speed = speed });
        }

        /// <summary>The OSRS animal that fits: crows, gulls, bats and butterflies, which fly in their walk.</summary>
        private static string Animal(Color wing, float beat, bool flutters)
        {
            Color.RGBToHSV(wing, out float h, out float s, out float v);
            if (flutters) return s < 0.25f ? "life_butterfly_white" : h < 0.1f ? "life_butterfly_orange" : h < 0.2f ? "life_butterfly_yellow" : "life_butterfly_blue";
            if (beat >= 14f) return "life_bat";
            return v > 0.7f && s < 0.2f ? "life_gull" : "life_crow";
        }

        /// <summary>Birds, bats and butterflies that go round a place. Without the exported animals: a body and two wings that beat.</summary>
        public void Fly(int count, Vector3 mid, float wide, float deep, float size, Color body, Color wing, float speed, float beat, bool flutters)
        {
            var animal = Animal(wing, beat, flutters);
            var model = OsrsFiles.Model("model.unit." + animal);
            // Bigger than they are, or the camera sees specks: birds most, bats a little.
            float grow = animal == "life_bat" ? 1.25f : animal.StartsWith("life_butterfly", StringComparison.Ordinal) ? 0.9f : animal == "life_gull" ? 1.65f : 2.2f;
            for (int i = 0; i < count; i++)
            {
                var t = new GameObject("Flyer").transform;
                t.SetParent(transform, false);
                // Each goes its own way about the place: birds sweep in wide arcs, bats dart and jink, butterflies drift and stop.
                bool bat = animal == "life_bat";
                var f = new Flyer
                {
                    Body = t, Mid = mid, Wide = wide, Deep = deep, Flutters = flutters, Bat = bat,
                    Speed = (flutters ? 0.42f : bat ? 2.6f : 2.4f) * Random.Range(0.85f, 1.15f), Phase = Random.value * 100f,
                    Beat = beat * Random.Range(0.85f, 1.15f), Bob = flutters ? 0.3f : bat ? 1.1f : 0.9f,
                };
                f.At = Somewhere(f);
                f.To = Somewhere(f);
                var flat = Random.insideUnitCircle.normalized;
                f.Dir = new Vector3(flat.x, 0, flat.y);
                f.Yaw = Mathf.Atan2(flat.x, flat.y);
                f.Hover = flutters ? Random.Range(0f, 3f) : 0;
                _flyers.Add(f);
                if (model != null)
                {
                    t.localScale = Vector3.one * (grow * Random.Range(0.85f, 1.05f));
                    OsrsBody.Create(model, t).Moving = true;
                    continue;
                }
                t.localScale = Vector3.one * (size * Random.Range(0.85f, 1.2f));
                Piece(t, body, new Vector3(-0.09f, 0, -0.42f), new Vector3(0, 0.07f, 0.5f), new Vector3(0.09f, 0, -0.42f));
                var l = new GameObject("Left").transform;
                var r = new GameObject("Right").transform;
                l.SetParent(t, false); r.SetParent(t, false);
                var tip = wing * 0.72f; tip.a = 1;
                Piece(l, wing, new Vector3(0, 0, 0.3f), new Vector3(-0.62f, 0, 0.16f), new Vector3(0, 0, -0.26f));
                Piece(l, tip, new Vector3(-0.62f, 0, 0.16f), new Vector3(-1.15f, 0, -0.18f), new Vector3(-0.3f, 0, -0.16f));
                Piece(r, wing, new Vector3(0, 0, 0.3f), new Vector3(0.62f, 0, 0.16f), new Vector3(0, 0, -0.26f));
                Piece(r, tip, new Vector3(0.62f, 0, 0.16f), new Vector3(1.15f, 0, -0.18f), new Vector3(0.3f, 0, -0.16f));
                f.Left = l; f.Right = r;
            }
        }

        private static void Piece(Transform parent, Color c, params Vector3[] p)
        {
            var m = new Mesh { name = "wing" };
            m.SetVertices(new List<Vector3> { p[0], p[1], p[2], p[0], p[1], p[2] });
            m.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            m.SetColors(new List<Color> { c, c, c, c, c, c });
            m.SetUVs(0, new Vector3[6]);
            m.SetUVs(1, new Vector4[6]);
            m.triangles = new[] { 0, 1, 2, 3, 5, 4 };
            var go = new GameObject("Piece");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = OsrsFiles.Opaque;
        }

        // ---------------- answering the player ----------------

        /// <summary>The player's side won: the spectators cheer, clap and jump for joy.</summary>
        public static void Cheer(bool won)
        {
            if (_now == null) return;
            if (won) foreach (var g in _now._crowd) { g.Glad = true; g.Wait = Random.Range(0.05f, 0.7f); }
            foreach (var s in _now._sources) if (s.Is == Kind.Fire || s.Is == Kind.Volcano) s.Flare = won ? 1f : 0.35f;
        }

        /// <summary>A click on the scenery. False when nothing was there.</summary>
        public static bool Poke(Camera cam, Vector2 screen)
        {
            if (_now == null || cam == null) return false;
            Source best = null;
            float near = Screen.height * 0.055f;
            foreach (var s in _now._sources)
            {
                if (s.Places != null || s.Is == Kind.Mist || s.Is == Kind.Smoke) continue;
                var p = cam.WorldToScreenPoint(_now.transform.TransformPoint(s.At));
                float d = p.z > 0 ? Vector2.Distance(p, screen) : 9999;
                if (d < near) { near = d; best = s; }
            }
            if (best != null) { _now.Answer(best); return true; }
            foreach (var g in _now._crowd)
            {
                var p = cam.WorldToScreenPoint(g.Body.transform.position + Vector3.up * 0.8f);
                if (p.z <= 0 || Vector2.Distance(p, screen) > Screen.height * 0.05f) continue;
                g.Body.Play(g.Body.Has("wave") ? "wave" : "block");
                Audio.Sound.Play("put", 0.4f);
                return true;
            }
            var ray = cam.ScreenPointToRay(screen);
            if (_now._around is Kind kind && new Plane(Vector3.up, new Vector3(0, _now._deep, 0)).Raycast(ray, out float far))
            {
                var p = ray.GetPoint(far);
                if (_now._edge(p.x, p.z) < -0.25f)
                {
                    _now.Splash(p, kind, _now._wet, 1.3f);
                    foreach (var f in _now._flyers) if ((f.Body.position - p).sqrMagnitude < 25f) f.Fright = 1f;
                    Audio.Sound.Play("put", 0.35f);
                    return true;
                }
            }
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out far)) return false;
            var at = ray.GetPoint(far);
            _now.Emit(_now._ring, at + Vector3.up * 0.06f, Vector3.zero, new Color(1f, 0.95f, 0.8f, 0.35f), 0.7f, 0.35f);
            foreach (var f in _now._flyers) if ((f.Body.position - at).sqrMagnitude < 12f) f.Fright = 1f;
            return false;
        }

        private void Answer(Source s)
        {
            s.Flare = 1f;
            var c = Juicy(s.C);
            switch (s.Is)
            {
                case Kind.Fire: case Kind.Candle: case Kind.Volcano:
                    Juice.Burst(s.At, c, 18, 3.4f * Mathf.Min(1.4f, 0.5f + s.Size), 0.14f, 0.8f);
                    Audio.Sound.Play("pick", 0.5f);
                    break;
                case Kind.Glint:
                    Juice.Burst(s.At, new Color(1f, 0.8f, 0.25f), 20, 3.6f, 0.15f, 0.7f);
                    Audio.Sound.Play("sell", 0.35f);
                    break;
                case Kind.Spring:
                    for (int i = 0; i < 26; i++) Emit(_drop, s.At, new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(2.5f, 5f), Random.Range(-1.6f, 1.6f)), s.C, 0.13f, 1f);
                    Audio.Sound.Play("put", 0.4f);
                    break;
                default:
                    Juice.Motes(s.At - Vector3.up * 0.6f, 0.6f, c, 18, 0.16f);
                    Juice.Shockwave(new Vector3(s.At.x, 0, s.At.z), c, 1.5f, 0.6f);
                    Audio.Sound.Play("pick", 0.5f);
                    break;
            }
            BoardLights.Flash(s.At, c, 3f, 5f, 0.6f);
        }

        private static Color Juicy(Color c)
        {
            float most = Mathf.Max(0.01f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
            return new Color(c.r / most, c.g / most, c.b / most, 1f);
        }

        // ---------------- every frame ----------------

        private void Awake()
        {
            var soft = Soft(32, 1.4f);
            _smoke = Make("Smoke", Juice.Glow(Soft(32, 0.8f), 1f, false), 0.4f, 1f, 0.5f, 1.7f);
            _mist = Make("Mist", Juice.Glow(soft, 1f, false), 0, 0, 0.9f, 1.2f, slow: true);
            _ring = Make("Ripples", Juice.Glow(Juice.Disc(64, 0.80f, 0.96f, 0.05f), 1.2f, false), 0, 0, 0.15f, 1f);
            _halo = Make("Halo", Juice.Glow(soft, 1f, true), 0, 0, 1f, 1f, slow: true);
            _flame = Make("Flames", Juice.Glow(Tongue(), 1.25f, true), 0.6f, 0, 1f, 0.25f);
            _ember = Make("Embers", Juice.Glow(Juice.Spark(), 2f, true), 0.8f, 0, 1f, 0.2f, wander: 0.7f);
            _drop = Make("Drops", Juice.Glow(soft, 1.5f, false), 0, 0, 1f, 0.6f, pull: 1f);
            var flat = _ring.GetComponent<ParticleSystemRenderer>();
            flat.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        private void OnEnable() => _now = this;
        private void OnDisable() { if (_now == this) _now = null; }

        private void Update()
        {
            float dt = Mathf.Min(0.1f, Time.deltaTime), t = Time.time;
            float many = Few ? 0.5f : 1f;
            foreach (var s in _sources)
            {
                s.Due -= dt; s.Slow -= dt;
                s.Flare = Mathf.Max(0, s.Flare - dt * 0.9f);
                Live(s, many);
            }
            foreach (var f in _flyers) Move(f, dt, t);
            foreach (var f in _floats)
            {
                f.T.localPosition = f.At + Vector3.up * (Mathf.Sin(t * 0.55f + f.Phase) * f.Bob);
                f.T.Rotate(0, f.Spin * dt, 0, Space.World);
            }
            foreach (var b in _beams) Juice.Paint(b.R, Fade(b.C, 2.2f * b.C.a * (0.75f + 0.35f * Mathf.Sin(t * 0.5f + b.Phase))));
            foreach (var g in _crowd)
            {
                g.Wait -= dt;
                if (g.Wait > 0 || g.Body.Action != null) continue;
                // Glad after a won fight; otherwise now and then a clap or a wave, as people watching do.
                var clip = g.Glad ? Pick(g.Body, "cheer", "jump", "clap", "cheer") : Random.value < 0.4f ? Pick(g.Body, "clap", "wave", "clap") : null;
                if (clip != null) g.Body.Play(clip);
                g.Glad = false;
                g.Wait = Random.Range(8f, 26f);
            }
            foreach (var w in _walkers) Step(w, dt);
        }

        private static string Pick(OsrsBody b, params string[] clips)
        {
            var c = clips[Random.Range(0, clips.Length)];
            return b.Has(c) ? c : null;
        }

        private static void Step(Walker w, float dt)
        {
            if (w.Rest > 0) { w.Rest -= dt; w.Body.Moving = false; return; }
            var at = w.Body.transform.localPosition;
            var to = w.Way[w.To];
            var d = to - at;
            if (d.sqrMagnitude < 0.01f)
            {
                w.To = (w.To + 1) % w.Way.Length;
                if (Random.value < 0.4f) w.Rest = Random.Range(1.5f, 5f);
                return;
            }
            w.Body.Moving = true;
            w.Body.transform.localPosition = Vector3.MoveTowards(at, to, w.Speed * dt);
            w.Body.transform.localRotation = Quaternion.RotateTowards(w.Body.transform.localRotation, Quaternion.LookRotation(new Vector3(d.x, 0, d.z)), 400f * dt);
        }

        /// <summary>A place to make for, inside the flyer's own space.</summary>
        private Vector3 Somewhere(Flyer f)
        {
            if (!f.Flutters)
            {
                // birds and bats make for somewhere roughly ahead, far enough off, so they sweep on in long curves instead of doubling back
                var forward = new Vector2(Mathf.Sin(f.Yaw), Mathf.Cos(f.Yaw));
                Vector3 best = f.Mid;
                float score = float.MinValue;
                for (int i = 0; i < 24; i++)
                {
                    var p = f.Mid + new Vector3(Random.Range(-f.Wide, f.Wide), Random.Range(-f.Bob, f.Bob), Random.Range(-f.Deep, f.Deep));
                    if (InSolid(p, f, 0.5f)) continue;
                    var to = new Vector2(p.x - f.At.x, p.z - f.At.z);
                    float far = to.magnitude;
                    float s = Vector2.Dot(forward, to / Mathf.Max(far, 0.01f)) + Random.value * 0.7f - (far < 3f ? 2f : 0f);
                    if (s > score) { score = s; best = p; }
                }
                return best;
            }
            for (int i = 0; ; i++)
            {
                var p = f.Mid + new Vector3(Random.Range(-f.Wide, f.Wide), Random.Range(-f.Bob, f.Bob), Random.Range(-f.Deep, f.Deep));
                // birds and bats cross their space instead of hopping about one corner of it
                if (i > 12) return p;
                if (InSolid(p, f, 0.5f)) continue; // never make for the inside of a tree, rock or wall
                if (f.Flutters || i > 6 || (p - f.At).sqrMagnitude > 0.36f * (f.Wide * f.Wide + f.Deep * f.Deep)) return p;
            }
        }

        private void Move(Flyer f, float dt, float t)
        {
            f.Fright = Mathf.Max(0, f.Fright - dt * 0.35f);
            f.Lift = Mathf.Lerp(f.Lift, f.Fright * (f.Flutters ? 0.5f : 1.6f), 1f - Mathf.Exp(-2.5f * dt));
            if (f.Hover > 0)
            {
                // a butterfly stops for a moment and hangs there, wings going
                f.Hover -= dt * (1f + 4f * f.Fright);
                f.Body.localPosition = f.At + Vector3.up * (f.Lift + Mathf.Sin(t * 2.3f + f.Phase) * 0.04f);
                Wings(f, t, 1f);
                return;
            }
            if (!f.Flutters) { Glide(f, dt, t); return; }
            float near = f.Flutters ? 0.08f : f.Bat ? 1.2f : 2.5f;
            if ((f.To - f.At).sqrMagnitude < near)
            {
                f.To = Somewhere(f);
                if (f.Flutters && Random.value < 0.45f) f.Hover = Random.Range(0.8f, 2.6f);
            }
            var want = (f.To - f.At).normalized;
            // butterflies wander from side to side, bats weave in smooth swoops
            if (f.Flutters || f.Bat)
            {
                float k = f.Flutters ? 1.3f : 1.1f, a = t * k + f.Phase;
                want = (want + new Vector3(Mathf.Sin(a * 1.7f), Mathf.Sin(a * 2.3f) * 0.6f, Mathf.Cos(a * 1.3f)) * (f.Flutters ? 0.8f : 0.28f)).normalized;
            }
            float turn = (f.Flutters ? 2.2f : f.Bat ? 2.0f : 1.1f) * (1f + f.Fright);
            var was = f.Dir;
            f.Dir = Vector3.RotateTowards(f.Dir, want, turn * dt, 0f);
            // never climb or dive steeply
            f.Dir.y = Mathf.Clamp(f.Dir.y, -0.35f, 0.35f);
            f.Dir.Normalize();
            // something in the way: climb and turn away from it, and find somewhere else to go
            if (InSolid(f.At + f.Dir * (f.Flutters ? 0.3f : 1.2f), f, 0.3f))
            {
                var away = f.At - Nearest(f.At);
                away.y = 0;
                f.Dir = Vector3.RotateTowards(f.Dir, (away.normalized + Vector3.up * 0.6f).normalized, turn * 2.5f * dt, 0f).normalized;
                if (Random.value < dt * 2f) f.To = Somewhere(f);
            }
            float speed = f.Speed * (1f + (f.Flutters ? 0.8f : 1.2f) * f.Fright);
            f.At += f.Dir * speed * dt;
            // back into its space, in case a fright carried it out
            var off = f.At - f.Mid;
            if (Mathf.Abs(off.x) > f.Wide * 1.25f || Mathf.Abs(off.z) > f.Deep * 1.25f) f.To = Somewhere(f);
            float bob = f.Flutters ? Mathf.Sin(t * 6.5f + f.Phase) * 0.05f : 0;
            f.Body.localPosition = f.At + Vector3.up * (f.Lift + bob);
            // lean into turns
            float swing = Vector3.SignedAngle(new Vector3(was.x, 0, was.z), new Vector3(f.Dir.x, 0, f.Dir.z), Vector3.up) / Mathf.Max(dt, 1e-4f);
            f.Bank = Mathf.Lerp(f.Bank, Mathf.Clamp(-swing * (f.Flutters ? 0f : 0.25f), -35f, 35f), 1f - Mathf.Exp(-4f * dt));
            var look = new Vector3(f.Dir.x, f.Dir.y * 0.5f, f.Dir.z);
            if (look.sqrMagnitude > 1e-6f) f.Body.localRotation = Quaternion.LookRotation(look, Vector3.up) * Quaternion.Euler(0, 0, f.Bank);
            // birds beat their wings for a while, then glide
            Wings(f, t, f.Flutters ? 1f : Mathf.Clamp01(Mathf.Sin(t * 0.6f + f.Phase) * 3f + 1.4f) * 0.9f + 0.1f + f.Fright);
        }

        /// <summary>Birds and bats: a heading that turns at an easing rate, so the path is all smooth curves; height eases
        /// up and down by itself; they slow a little in a turn and lean into it.</summary>
        private void Glide(Flyer f, float dt, float t)
        {
            var flat = new Vector2(f.To.x - f.At.x, f.To.z - f.At.z);
            if (flat.sqrMagnitude < (f.Bat ? 4f : 9f)) { f.To = Somewhere(f); flat = new Vector2(f.To.x - f.At.x, f.To.z - f.At.z); }
            float most = (f.Bat ? 1.8f : 0.95f) * (1f + f.Fright);
            // near the edge of its space: head back in, turning harder
            var out_ = f.At - f.Mid;
            bool outside = Mathf.Abs(out_.x) > f.Wide * 0.95f || Mathf.Abs(out_.z) > f.Deep * 0.95f;
            if (outside && (Mathf.Abs(f.To.x - f.Mid.x) > f.Wide * 0.6f || Mathf.Abs(f.To.z - f.Mid.z) > f.Deep * 0.6f))
            {
                f.To = new Vector3(f.Mid.x + Random.Range(-0.5f, 0.5f) * f.Wide, f.To.y, f.Mid.z + Random.Range(-0.5f, 0.5f) * f.Deep);
                flat = new Vector2(f.To.x - f.At.x, f.To.z - f.At.z);
            }
            float err = Mathf.DeltaAngle(f.Yaw * Mathf.Rad2Deg, Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float aim = Mathf.Clamp(err * 1.1f, -most, most);
            if (f.Bat) aim += Mathf.Sin(t * 0.9f + f.Phase) * 0.45f; // a gentle weave
            // something ahead: bank away from it and climb
            var ahead = f.At + new Vector3(Mathf.Sin(f.Yaw), 0, Mathf.Cos(f.Yaw)) * 1.6f;
            bool blocked = InSolid(ahead, f, 0.3f);
            if (blocked)
            {
                var away = f.At - Nearest(f.At);
                float side = Mathf.Sign(Mathf.Sin(f.Yaw) * away.z - Mathf.Cos(f.Yaw) * away.x);
                aim = -side * most * 1.6f;
                if (Random.value < dt) f.To = Somewhere(f);
            }
            // the turn rate itself changes smoothly: no snapping from straight to a full turn
            f.YawRate = Mathf.Lerp(f.YawRate, aim, 1f - Mathf.Exp(-(blocked ? 4f : outside ? 2.6f : 1.6f) * dt));
            f.Yaw += f.YawRate * dt;
            float bend = Mathf.Clamp01(Mathf.Abs(f.YawRate) / most);
            float speed = f.Speed * (1f - 0.22f * bend) * (1f + 1.2f * f.Fright);
            float y = Mathf.SmoothDamp(f.At.y, f.To.y + (blocked ? 1.5f : 0f), ref f.AltVel, f.Bat ? 1.1f : 1.8f, 1.1f, dt);
            f.At = new Vector3(f.At.x + Mathf.Sin(f.Yaw) * speed * dt, y, f.At.z + Mathf.Cos(f.Yaw) * speed * dt);
            f.Dir = new Vector3(Mathf.Sin(f.Yaw), f.AltVel / Mathf.Max(speed, 0.1f), Mathf.Cos(f.Yaw));
            f.Body.localPosition = f.At + Vector3.up * f.Lift;
            f.Bank = Mathf.Lerp(f.Bank, -f.YawRate * Mathf.Rad2Deg * (f.Bat ? 0.35f : 0.5f), 1f - Mathf.Exp(-3f * dt));
            float pitch = Mathf.Clamp(-Mathf.Atan2(f.AltVel, Mathf.Max(speed, 0.1f)) * Mathf.Rad2Deg * 0.7f, -20f, 20f);
            f.Body.localRotation = Quaternion.Euler(pitch, f.Yaw * Mathf.Rad2Deg, Mathf.Clamp(f.Bank, -32f, 32f));
            Wings(f, t, Mathf.Clamp01(Mathf.Sin(t * 0.6f + f.Phase) * 3f + 1.4f) * 0.9f + 0.1f + f.Fright + bend * 0.5f);
        }

        private static void Wings(Flyer f, float t, float glide)
        {
            if (f.Left == null) return; // an animal from the game flaps by itself
            float wing = Mathf.Sin(t * f.Beat) * Mathf.Min(1f, glide) * (f.Flutters ? 62f : 34f) + (f.Flutters ? 20f : 8f);
            f.Left.localRotation = Quaternion.Euler(0, 0, -wing);
            f.Right.localRotation = Quaternion.Euler(0, 0, wing);
        }

        private readonly List<(string What, Bounds Box)> _solids = new List<(string, Bounds)>();

        /// <summary>Is this inside a piece of scenery? Butterflies may go among flowers and ferns, but not into anything taller.</summary>
        private bool InSolid(Vector3 p, Flyer f, float room)
        {
            float low = f.Flutters ? 1.2f : 0.5f;
            foreach (var (_, box) in _solids)
            {
                if (box.size.y < low) continue;
                var b = box;
                b.Expand(room * 2f);
                if (b.Contains(p)) return true;
            }
            return false;
        }

        private Vector3 Nearest(Vector3 p)
        {
            Vector3 best = p + Vector3.forward;
            float near = float.MaxValue;
            foreach (var (_, box) in _solids)
            {
                float d = (box.ClosestPoint(p) - p).sqrMagnitude;
                if (box.size.y >= 0.5f && d < near) { near = d; best = box.center; }
            }
            return best;
        }

        /// <summary>A piece of scenery, for the autopilot to see what walks or flies through it.</summary>
        public void Solid(string what, Bounds local, Vector3 at, Quaternion turn, float scale)
        {
            var box = new Bounds(at + turn * (local.center * scale), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? local.min.x : local.max.x, (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                box.Encapsulate(at + turn * (c * scale));
            }
            _solids.Add((what, box));
        }

        /// <summary>Who is inside a piece of scenery now: "flyer 3 in house", "walker 0 in rock" (board space).</summary>
        public static IEnumerable<string> Clashes()
        {
            if (_now == null) yield break;
            var root = _now.transform;
            IEnumerable<(string, Vector3, float)> Movers()
            {
                for (int i = 0; i < _now._flyers.Count; i++) yield return ("flyer " + i, _now._flyers[i].Body.localPosition, 0.1f);
                for (int i = 0; i < _now._walkers.Count; i++) yield return ("walker " + i, root.InverseTransformPoint(_now._walkers[i].Body.transform.position) + Vector3.up * 0.8f, 0.3f);
                for (int i = 0; i < _now._crowd.Count; i++) yield return ("guest " + i, root.InverseTransformPoint(_now._crowd[i].Body.transform.position) + Vector3.up * 0.8f, 0.25f);
            }
            foreach (var (who, p, r) in Movers())
                foreach (var (what, box) in _now._solids)
                {
                    var b = box;
                    // a small piece, or a thin one, is something to stand on or step over
                    if (b.size.y < 0.5f) continue;
                    b.Expand(new Vector3(r * 2f, 0, r * 2f));
                    if (b.Contains(p)) yield return $"{who} in {what} at {box.center.x:0.0},{box.center.z:0.0}";
                }
        }

        /// <summary>Where every flyer is on the screen (0..1 inside it), for the autopilot's look at the boards.</summary>
        public static IEnumerable<Vector3> FlyersOnScreen(Camera cam)
        {
            if (_now == null) yield break;
            foreach (var f in _now._flyers) yield return cam.WorldToViewportPoint(f.Body.position);
        }

        private Vector3 Any(Source s) => s.Places == null ? s.At : s.Places[Random.Range(0, s.Places.Length)];

        private static Vector3 Near(Vector3 at, float r) { var o = Random.insideUnitCircle * r; return new Vector3(at.x + o.x, at.y, at.z + o.y); }

        private static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private void Live(Source s, float many)
        {
            float big = s.Size * (1f + 0.7f * s.Flare);
            switch (s.Is)
            {
                case Kind.Fire:
                case Kind.Candle:
                {
                    bool small = s.Is == Kind.Candle;
                    while (s.Due <= 0)
                    {
                        s.Due += (small ? 0.09f : 0.034f) / many;
                        // the heart is light, the edge has the fire's own colour
                        float off = Random.value;
                        var at = Near(s.At, 0.17f * big * off);
                        var c = Color.Lerp(Color.Lerp(s.C, Color.white, 0.22f), s.C, off);
                        Emit(_flame, at, new Vector3(0, Random.Range(1.0f, 1.9f) * big, 0), Fade(c, 0.62f), (0.5f - 0.2f * off) * big * Random.Range(0.8f, 1.2f), Random.Range(0.34f, 0.62f), turn: false);
                    }
                    if (s.Slow > 0) return;
                    s.Slow = (small ? 3f : Random.Range(0.12f, 0.5f)) / (many * (1f + 3f * s.Flare));
                    Emit(_halo, s.At + Vector3.up * 0.15f, Vector3.zero, Fade(s.C, small ? 0.3f : 0.17f), (small ? 3.4f : 2.9f) * big, small ? 3.6f : 0.8f);
                    if (small) return;
                    for (int i = 0; i < 2; i++)
                        Emit(_ember, Near(s.At, 0.16f * big) + Vector3.up * 0.2f, new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(1.2f, 2.8f), Random.Range(-0.4f, 0.4f)) * Mathf.Sqrt(big), s.C, Random.Range(0.07f, 0.13f), Random.Range(0.9f, 2.2f));
                    if (Random.value < 0.5f) Emit(_smoke, s.At + Vector3.up * (0.75f * big), new Vector3(0.15f, 0.9f, 0), new Color(0.13f, 0.12f, 0.12f, 0.13f), 0.5f * big, Random.Range(1.2f, 2f));
                    return;
                }
                case Kind.Magic: // rising motes round a thing that glows
                case Kind.Motes: // only a few of them, over a wider place
                    if (s.Due <= 0)
                    {
                        s.Due = (s.Is == Kind.Magic ? 0.07f : 0.14f) / (many * (1f + 4f * s.Flare));
                        Emit(_ember, Near(s.At, 0.65f * s.Size) + Vector3.up * Random.Range(-0.6f, 0.3f) * s.Size, new Vector3(0, Random.Range(0.35f, 1.0f), 0), s.C, Random.Range(0.08f, 0.18f), Random.Range(1.4f, 2.8f));
                    }
                    if (s.Slow > 0 || s.Is == Kind.Motes) return;
                    s.Slow = 0.55f;
                    Emit(_halo, s.At, Vector3.zero, Fade(s.C, 0.2f), 2.9f * big, 1.7f);
                    return;
                case Kind.Glow:
                    if (s.Slow > 0) return;
                    s.Slow = 0.8f;
                    Emit(_halo, s.At, Vector3.zero, Fade(s.C, 0.26f), 2.1f * big, 2.4f);
                    return;
                case Kind.Spring:
                    while (s.Due <= 0)
                    {
                        s.Due += 0.013f / many;
                        float a = Random.value * 6.2832f, out_ = Random.Range(0.35f, 0.75f) * Mathf.Sqrt(s.Size);
                        Emit(_drop, s.At, new Vector3(Mathf.Cos(a) * out_, Random.Range(1.6f, 2.5f) * Mathf.Sqrt(s.Size), Mathf.Sin(a) * out_), Fade(Color.Lerp(s.C, Color.white, Random.value * 0.4f), 0.7f), Random.Range(0.09f, 0.17f) * Mathf.Sqrt(s.Size), 0.75f * Mathf.Sqrt(s.Size));
                    }
                    return;
                case Kind.Smoke:
                    if (s.Due > 0) return;
                    s.Due = 0.22f / many;
                    Emit(_smoke, Near(s.At, 0.1f * s.Size), new Vector3(Random.Range(0.2f, 0.5f), Random.Range(0.7f, 1.1f), 0.1f) * Mathf.Sqrt(s.Size), s.C, 0.75f * s.Size * Random.Range(0.7f, 1.2f), Random.Range(2.4f, 4f));
                    return;
                case Kind.Volcano:
                    if (s.Due <= 0)
                    {
                        s.Due = 0.05f / (many * (1f + 2f * s.Flare));
                        var up = new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(2.2f, 4.6f), Random.Range(-0.8f, 0.8f)) * Mathf.Sqrt(s.Size);
                        Emit(_drop, s.At, up, Fade(new Color(2.2f, 0.75f, 0.14f), 1f), Random.Range(0.12f, 0.26f) * s.Size, 1.2f);
                        if (Random.value < 0.35f) Emit(_smoke, s.At + Vector3.up * 0.5f, new Vector3(0.35f, 1.5f, 0.1f), new Color(0.10f, 0.08f, 0.08f, 0.28f), 1.1f * s.Size, 3.4f);
                    }
                    if (s.Slow <= 0) { s.Slow = 0.4f; Emit(_halo, s.At, Vector3.zero, Fade(s.C, 0.2f), 3.6f * big, 1.1f); }
                    return;
                case Kind.Lava:
                    if (s.Due > 0) return;
                    s.Due = Random.Range(0.06f, 0.2f) / (many * s.Size);
                    Splash(Any(s), Kind.Lava, s.C, Random.Range(0.4f, 1.3f));
                    Emit(_halo, Any(s), Vector3.zero, Fade(s.C, 0.10f), Random.Range(3f, 6f), 2.6f);
                    Emit(_ember, Any(s), new Vector3(0, Random.Range(0.8f, 2.2f), 0), s.C, Random.Range(0.08f, 0.16f), Random.Range(1.5f, 3.5f));
                    return;
                case Kind.Pool:
                    if (s.Due > 0) return;
                    s.Due = Random.Range(0.06f, 0.16f) / (many * s.Size);
                    var pool = Any(s);
                    Emit(_ring, pool + Vector3.up * 0.06f, Vector3.zero, Fade(Color.Lerp(s.C, Color.white, 0.45f), 0.8f), Random.Range(0.35f, 0.95f), Random.Range(0.6f, 1.2f));
                    if (Random.value < 0.12f) Splash(pool, Kind.Pool, s.C, 0.6f);
                    if (Random.value < 0.5f) Emit(_ember, pool + Vector3.up * 0.1f, new Vector3(0, Random.Range(0.5f, 1.4f), 0), s.C, Random.Range(0.09f, 0.16f), 1.8f);
                    return;
                case Kind.Ripples:
                    if (s.Due > 0) return;
                    s.Due = Random.Range(0.08f, 0.26f) / (many * s.Size);
                    Emit(_ring, Any(s) + Vector3.up * 0.06f, Vector3.zero, Fade(s.C, 0.5f), Random.Range(0.6f, 1.7f), Random.Range(1.2f, 2.2f));
                    if (s.Slow > 0) return;
                    s.Slow = Random.Range(3.5f, 9f); // a fish
                    Splash(Any(s), Kind.Ripples, s.C, 0.7f);
                    return;
                case Kind.Mist:
                    if (Few || s.Due > 0) return;
                    s.Due = Random.Range(0.25f, 0.5f) / s.Size;
                    Emit(_mist, Any(s), new Vector3(Random.Range(0.1f, 0.4f), 0, Random.Range(-0.1f, 0.1f)), Fade(s.C, s.C.a * 1.7f), Random.Range(4f, 7f), Random.Range(6f, 10f));
                    return;
                case Kind.Glint:
                    if (s.Due > 0) return;
                    s.Due = Random.Range(0.1f, 0.35f) / many;
                    Emit(_ember, Near(s.At, 0.8f * s.Size) + Vector3.up * Random.Range(-0.3f, 0.6f) * s.Size, Vector3.zero, s.C, Random.Range(0.14f, 0.3f), Random.Range(0.25f, 0.6f));
                    return;
            }
        }

        private void Splash(Vector3 at, Kind kind, Color c, float size)
        {
            bool hot = kind == Kind.Lava;
            var drop = hot ? new Color(2.1f, 0.62f, 0.10f, 1f) : Fade(Color.Lerp(c, Color.white, 0.45f), 0.85f);
            int n = Mathf.RoundToInt((hot ? 7 : 12) * size) + 2;
            for (int i = 0; i < n; i++)
                Emit(_drop, at + Vector3.up * 0.08f, new Vector3(Random.Range(-1f, 1f), Random.Range(1.6f, 3.8f), Random.Range(-1f, 1f)) * Mathf.Sqrt(size), drop, Random.Range(0.11f, 0.27f) * Mathf.Max(0.7f, size), Random.Range(0.5f, 0.9f));
            Emit(_ring, at + Vector3.up * 0.07f, Vector3.zero, hot ? new Color(1.6f, 0.75f, 0.2f, 0.95f) : new Color(1f, 1f, 1f, 0.6f), 1.8f * size, 0.9f);
            if (hot) Emit(_halo, at + Vector3.up * 0.2f, Vector3.zero, new Color(1f, 0.35f, 0.06f, 0.3f), 2.8f * size, 0.6f);
        }

        // ---------------- plumbing ----------------

        private static void Set(ref ParticleSystem.EmitParams e, Color c)
        {
            // colours are bytes: what is brighter than white goes into the size of the glow instead
            float most = Mathf.Max(1f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
            e.startColor = new Color(c.r / most, c.g / most, c.b / most, c.a);
        }

        private void Emit(ParticleSystem ps, Vector3 at, Vector3 speed, Color c, float size, float life, bool turn = true)
        {
            var e = new ParticleSystem.EmitParams { position = at, velocity = speed, startSize = size, startLifetime = life, rotation = turn && ps != _ring ? Random.Range(0f, 360f) : Random.Range(-12f, 12f) };
            Set(ref e, c);
            ps.Emit(e, 1);
        }

        private ParticleSystem Make(string name, Material m, float drag, float rise, float first, float last, bool slow = false, float pull = 0, float wander = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1500;
            main.gravityModifier = pull;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            if (drag > 0)
            {
                var limit = ps.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.limit = 100;
                limit.drag = drag;
                limit.multiplyDragByParticleSize = false;
                limit.multiplyDragByParticleVelocity = false;
            }
            if (wander > 0)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = wander;
                noise.frequency = 0.6f;
                noise.quality = ParticleSystemNoiseQuality.Low;
            }
            var size = ps.sizeOverLifetime;
            size.enabled = first != last;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, first, 1, last));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                slow ? new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.35f), new GradientAlphaKey(1, 0.65f), new GradientAlphaKey(0, 1) }
                    : new[] { new GradientAlphaKey(0.3f, 0), new GradientAlphaKey(1, 0.15f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.maxParticleSize = 2f;
            ps.Play();
            return ps;
        }

        private static Texture2D _soft14, _soft8, _tongue;

        private static Texture2D Soft(int n, float power)
        {
            ref var t = ref (power > 1f ? ref _soft14 : ref _soft8);
            return t != null ? t : t = Juice.Paint(n, FilterMode.Bilinear, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), power));
        }

        /// <summary>A tongue of fire: round below, pointed above, in a few flat steps like everything from the old game.</summary>
        private static Texture2D Tongue() => _tongue != null ? _tongue : _tongue = Juice.Paint(32, FilterMode.Bilinear, (x, y) =>
        {
            float up = (y + 1f) / 2f, wide = 0.78f * Mathf.Sqrt(Mathf.Clamp01(up * 3.2f)) * Mathf.Pow(1f - up, 0.75f) * 1.25f;
            float v = wide <= 0.01f ? 0 : Mathf.Clamp01(1f - Mathf.Abs(x) / wide);
            return Mathf.Clamp01(Mathf.Floor(v * 4f + 0.6f) / 4f);
        });
    }
}
