using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>What boards are made of: photographed surfaces with relief (Resources/Stuff) that Osrs.shader lays over their painted colours, 3D grass and leafy trees.</summary>
    public sealed partial class ArenaView
    {
        /// <summary>The numbers are those of Osrs.shader's table; up to 14 also the place in Resources/Stuff, counted from 1.</summary>
        private enum Stuff { None, Grass, Dirt, Rock, Blocks, Sandstone, Cobble, Sand, Cliff, Clay, Slate, Planks, Bark, Plaster, Snow, Marble }

        // What the point being painted is made of. Painters say so through As; ground and sheets read it after every point.
        private static Stuff _of;
        private static float _dent; // 1 = in a gap between stones
        private static Vector2 _tilt; // how the ground leans into such a gap
        private static readonly float[] _mix = new float[16];
        private static bool _mixed;

        private static Color As(Stuff of, Color c)
        {
            _of = of;
            if (of == Stuff.Grass || of == Stuff.Dirt || of == Stuff.Sand || of == Stuff.Snow) _dent = 0;
            return c;
        }

        /// <summary>A wall whose stones, tiles or boards come from the photo: one colour with soft stains.</summary>
        private static Color Plain(Stuff of, float a, float b, Color c, float stains = 0.2f) => As(of, Dim(c, 1f - stains / 2f + stains * Fbm(a * 0.7f + 3f, b * 0.7f)));

        private static bool _loaded;

        private static void LoadStuff()
        {
            if (_loaded) return;
            _loaded = true;
            Shader.SetGlobalTexture("_OsrsStuff", Resources.Load<Texture2DArray>("Stuff/colour"));
            Shader.SetGlobalTexture("_OsrsRelief", Resources.Load<Texture2DArray>("Stuff/relief"));
        }

        private static readonly List<Renderer> _grass = new List<Renderer>();
        private static bool _lush = true;

        /// <summary>Slow computers do without the blades of grass.</summary>
        public static void Lush(bool on)
        {
            _lush = on;
            _grass.RemoveAll(r => r == null);
            foreach (var r in _grass) r.enabled = on;
        }

        /// <summary>What an OSRS piece is made of. Their own colours stay.</summary>
        private static Stuff OfPiece(string piece)
        {
            switch (piece)
            {
                case "barrel": case "boat": case "wreck": case "rack": case "bench": case "chest": case "stall_desert": case "stall_fur": case "stall_silver": case "stall_books": case "stall_food":
                    return Stuff.Planks;
                case "palm": case "dead_tree": case "roots":
                    return Stuff.Bark;
                case "knight_stone": case "spires": case "gothic_pillar": case "dark_pillar": case "statue": case "cursed_stones": case "chaos_altar": case "blood_fountain": case "grave": case "fountain": case "well":
                case "tzhaar_furnace": case "tzhaar_statue": case "glyph_stones": case "magma_rock": case "magma_rock_small": case "lava_rock": case "volcano": case "rubble": case "mourner": case "stone_of_jas":
                case "sphinx": case "menaphite_a": case "menaphite_b": case "sarcophagus": case "skull_throne": case "zaros_altar":
                    return Stuff.Rock;
                case "saradomin": case "saradomin_altar": case "unicorn":
                    return Stuff.Marble;
                case "snow_rock": case "ice_throne":
                    return Stuff.Snow;
                default: return Stuff.None;
            }
        }

        private sealed partial class Merge
        {
            private readonly List<Vector4> _at = new List<Vector4>(); // place on the surface, shares of the first and second stuff
            private readonly List<float> _mixes = new List<float>();

            private static void Ask(Stuff of) { _of = of; _dent = 0; _tilt = Vector2.zero; _mixed = false; Array.Clear(_mix, 0, 16); }

            private void Note(Vector2 at)
            {
                if (!_mixed) _mix[(int)_of] = 1f;
                _at.Add(new Vector4(at.x, at.y, 0, 0));
                _mixes.AddRange(_mix);
            }

            /// <summary>Gives the points since <paramref name="start"/> their common three kinds of stuff, and each its share of them.</summary>
            private void Settle(int start, bool ground)
            {
                var all = new float[16];
                for (int i = 0; i < _mixes.Count; i++) all[i & 15] += _mixes[i];
                var best = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    for (int s = 1; s < 16; s++) if (all[s] > all[best[k]] || best[k] == 0 && all[s] > 0) best[k] = s;
                    all[best[k]] = 0;
                }
                float code = best[0] + 16 * best[1] + 256 * best[2] + (ground ? 4096 : 0);
                for (int i = start, m = 0; i < _pos.Count; i++, m += 16)
                {
                    float sum = 0;
                    for (int s = 0; s < 16; s++) sum += _mixes[m + s];
                    // what is made of nothing in particular takes its share out of all three
                    _at[i] = new Vector4(_at[i].x, _at[i].y, best[0] > 0 ? _mixes[m + best[0]] / sum : 0, best[1] > 0 ? _mixes[m + best[1]] / sum : 0);
                    float third = best[2] > 0 ? _mixes[m + best[2]] / sum : 0;
                    var u = _uv[i];
                    if (u.z < 0.5f) _uv[i] = new Vector3(u.z < -0.5f ? u.x : third, code, u.z);
                }
                _mixes.Clear();
            }
        }

        private sealed partial class Kit
        {
            private readonly Merge _blades = new Merge(), _leaves = new Merge();
            private Func<float, float, float> _height;
            private Func<float, float, Color> _paint;

            /// <summary>Blades of grass wherever the ground is painted as grass. Call after Ground.</summary>
            /// <param name="many">Per square unit, beside the fighting area; inside it there are fewer and shorter ones.</param>
            public void Blades(Rect area, float many)
            {
                int n = (int)(area.width * area.height * many);
                for (int i = 0; i < n; i++)
                {
                    float x = area.xMin + area.width * Hash(i, 1), z = area.yMin + area.height * Hash(i, 2), h = Hash(i, 3);
                    float out_ = Mathf.Max(Mathf.Abs(x) - 6.6f, Mathf.Max(z - 6.4f, -9.4f - z)), calm = Smooth(-0.4f, 1.6f, out_);
                    if (h > Mathf.Lerp(0.6f, 1f, calm) || Edge(x, z) < 0.12f) continue;
                    if (out_ > 6f && Hash(i, 8) > 0.6f) continue;
                    _of = Stuff.None;
                    var c = _paint(x, z);
                    if (_of != Stuff.Grass) continue;
                    float patch = Fbm(x * 0.9f + 30f, z * 0.9f), turn = Hash(i, 4) * 6.2832f;
                    float tall = Mathf.Lerp(0.07f, 0.15f + 0.16f * patch, calm) * (0.7f + 0.6f * Hash(i, 5)), wide = 0.018f + 0.016f * Hash(i, 6);
                    var at = new Vector3(x, _height(x, z) - 0.01f, z);
                    var side = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * wide;
                    var lean = new Vector3(Hash(i, 7) - 0.5f, 0, Hash(i, 9) - 0.5f) * tall * 1.1f;
                    _blades.Blade(at - side, at + side, at + lean + Vector3.up * tall, Dim(c, 0.74f), Color.Lerp(Dim(c, 1.2f), Rgb(0x9db84e), 0.22f * Hash(i, 10)), tall * 0.9f);
                }
            }

            /// <summary>Moves a place away from the water until it has firm ground all round.</summary>
            private void Ashore(ref float x, ref float z, float margin)
            {
                for (int i = 0; i < 60 && Edge(x, z) < margin; i++)
                {
                    const float e = 0.25f;
                    var up = new Vector2(Edge(x + e, z) - Edge(x - e, z), Edge(x, z + e) - Edge(x, z - e));
                    if (up.sqrMagnitude < 1e-6f) return;
                    up = up.normalized * 0.12f;
                    x += up.x; z += up.y;
                }
            }

            /// <summary>A flower or bush, rooted in the ground.</summary>
            public void Plant(string piece, float x, float z, float turn, float scale)
            {
                Ashore(ref x, ref z, 0.7f);
                Put(piece, x, _height(x, z) + 0.02f, z, turn, scale);
            }

            /// <summary>A leafy tree: roots in the ground, a bent trunk with real bark, branches, and one wide crown of single leaves that move in the wind. Call after Ground.</summary>
            public void Tree(float x, float z, float scale, int seed, Color? leaf = null)
            {
                float R(int k) => Hash(seed * 131 + k, seed + 7);
                Ashore(ref x, ref z, 0.75f * scale);
                var foot = new Vector3(x, _height(x, z), z);
                Color bark = Color.Lerp(Rgb(0x7a5c3e), Rgb(0x6b5a48), R(0)), green = Dim(leaf ?? Rgb(0x55802c), 0.92f + 0.16f * R(1));
                var bend = new Vector3(R(2) - 0.5f, 0, R(3) - 0.5f) * 0.55f * scale;
                var sway = Vector3.Cross(bend, Vector3.up) * 0.35f;
                Vector3 Trunk(float t) => foot + Vector3.up * (scale * (1.95f * t - 0.2f)) + bend * (t * t) + sway * Mathf.Sin(t * 5f);
                _m.Limb(Trunk, t => scale * (0.10f + 0.07f * (1f - t) + 0.10f * Mathf.Pow(1f - t, 6f)), 14, 10, bark);
                // roots run out and dive into the earth
                int roots = 5 + (int)(R(6) * 1.99f);
                for (int i = 0; i < roots; i++)
                {
                    float turn = (i + 0.5f * R(50 + i)) / roots * 6.2832f, far = (0.42f + 0.26f * R(60 + i)) * scale;
                    var dir = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
                    _m.Limb(t =>
                    {
                        var at = foot + dir * (0.06f * scale + far * t);
                        at.y = Mathf.Lerp(foot.y, _height(at.x, at.z), t) + scale * (0.30f * (1f - t) * (1f - t) - 0.07f * t);
                        return at;
                    }, t => scale * Mathf.Lerp(0.095f, 0.025f, t), 7, 6, Dim(bark, 0.9f));
                }
                // the crown: clumps in three storeys, shaded as one shape
                var heart = foot + bend + Vector3.up * 2.25f * scale;
                float wide = (0.92f + 0.2f * R(7)) * scale, high = (0.78f + 0.2f * R(8)) * scale;
                int n = 0;
                foreach (var (count, out_, up, size) in new[] { (6, 0.80f, -0.42f, 0.44f), (5, 0.62f, 0.18f, 0.48f), (3, 0.28f, 0.66f, 0.46f) })
                    for (int i = 0; i < count; i++, n++)
                    {
                        float turn = (i + 0.45f * R(10 + n)) / count * 6.2832f + up * 3f, off = out_ * (0.82f + 0.36f * R(30 + n));
                        var mid = heart + new Vector3(Mathf.Cos(turn) * off * wide, (up + 0.24f * (R(70 + n) - 0.5f)) * high, Mathf.Sin(turn) * off * wide);
                        if (up < 0.3f)
                        {
                            var from = Trunk(0.62f + 0.3f * R(90 + n));
                            var tip = Vector3.Lerp(from, mid, 0.85f);
                            _m.Limb(t => Vector3.Lerp(from, tip, t) + Vector3.down * (Mathf.Sin(t * 3.14f) * 0.07f * scale), t => scale * Mathf.Lerp(0.062f, 0.022f, t), 6, 4, bark);
                        }
                        _leaves.Crown(mid, size * (0.86f + 0.3f * R(110 + n)) * scale, (int)(330 * Mathf.Sqrt(scale)), 0.074f * Mathf.Sqrt(scale), green, seed * 17 + n, heart, new Vector3(wide * 1.2f, high * 1.15f, wide * 1.2f));
                    }
            }

            /// <summary>A round tower of stone with battlements and arrow slits.</summary>
            public void Tower(float x, float y, float z, float r, float h, Color stone)
            {
                const int sides = 32;
                void Ring(float y0, float y1, float r0, float r1, float shade) => _m.Sheet(sides, Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 0.4f)), (a, b) =>
                {
                    float k = Mathf.Lerp(r0, r1, b);
                    return new Vector3(x + Mathf.Cos(a * 6.2832f) * k, Mathf.Lerp(y0, y1, b), z + Mathf.Sin(a * 6.2832f) * k);
                }, a => new Vector3(Mathf.Cos(a * 6.2832f), 0, Mathf.Sin(a * 6.2832f)), (a, b) => Plain(Stuff.Blocks, a * 8f + x, y0 + b, Dim(stone, shade)), Mathf.Round(r * 6.2832f / 2.22f) * 2.22f, y1 - y0, Stuff.Blocks);
                Ring(y - 0.5f, y + 0.35f, r * 1.14f, r, 0.85f);
                Ring(y + 0.35f, y + h - 0.45f, r, r, 1f);
                Ring(y + h - 0.45f, y + h - 0.2f, r, r * 1.14f, 0.8f);
                Ring(y + h - 0.2f, y + h + 0.12f, r * 1.14f, r * 1.14f, 1f);
                _m.Sheet(sides, 1, (a, b) => new Vector3(x + Mathf.Cos(a * 6.2832f) * r * 1.14f * (1 - b), y + h + 0.1f, z + Mathf.Sin(a * 6.2832f) * r * 1.14f * (1 - b)), _ => Vector3.up, (a, b) => Dim(stone, 0.8f), r * 6f, r);
                int teeth = Mathf.Max(6, Mathf.RoundToInt(r * 7f));
                for (int i = 0; i < teeth; i++)
                {
                    float t = (i + 0.5f) / teeth * 360f, rad = t * Mathf.Deg2Rad;
                    Block(x + Mathf.Cos(rad) * r * 1.03f, y + h + 0.1f, z + Mathf.Sin(rad) * r * 1.03f, r * 3.6f / teeth, 0.42f, 0.24f, (a, b, f) => Plain(Stuff.Blocks, a, b, stone), 90f - t, 0.4f, 0, Stuff.Blocks);
                }
                foreach (float turn in new[] { -38f, 0f, 38f })
                    foreach (float up in new[] { 0.36f, 0.68f })
                    {
                        if (turn == 0 == up > 0.5f) continue;
                        float rad = (270f + turn) * Mathf.Deg2Rad;
                        Slit(x + Mathf.Cos(rad) * (r + 0.01f), y + h * up, z + Mathf.Sin(rad) * (r + 0.01f), -turn);
                    }
            }

            /// <summary>A narrow window to shoot from, in a frame.</summary>
            public void Slit(float x, float y, float z, float turn = 0)
            {
                Block(x, y - 0.06f, z, 0.30f, 0.86f, 0.06f, (a, b, f) => Rgb(0x86837e), turn, 9f);
                Block(x, y, z, 0.13f, 0.74f, 0.10f, (a, b, f) => As(Stuff.None, Rgb(0x14110f)), turn, 9f);
            }
        }

        private sealed partial class Merge
        {
            public int Points => _pos.Count;

            private int Point(Vector3 at, Vector3 n, Color c, float sway)
            {
                _pos.Add(at); _nrm.Add(n); _col.Add(c); _uv.Add(new Vector3(sway, 0, 0)); _at.Add(Vector4.zero);
                return _pos.Count - 1;
            }

            private void Both(int a, int b, int c) { _solid.Add(a); _solid.Add(b); _solid.Add(c); _solid.Add(a); _solid.Add(c); _solid.Add(b); }

            public void Blade(Vector3 left, Vector3 right, Vector3 tip, Color low, Color high, float sway)
            {
                low.a = high.a = 1;
                int a = Point(left, Vector3.up, low, 0), b = Point(right, Vector3.up, low, 0), c = Point(tip, Vector3.up, high, sway);
                Both(a, b, c);
            }

            /// <summary>A trunk or branch.</summary>
            public void Limb(Func<float, Vector3> along, Func<float, float> radius, int sides, int parts, Color bark)
            {
                float length = (along(1f) - along(0f)).magnitude, round = radius(0.5f) * 6.2832f;
                Vector3 Round(float a)
                {
                    var dir = (along(1f) - along(0f)).normalized;
                    var r = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                    return r * Mathf.Cos(a * 6.2832f) + Vector3.Cross(dir, r) * Mathf.Sin(a * 6.2832f);
                }
                Sheet(sides, parts, (a, b) => along(b) + Round(a) * (radius(b) * (1f + 0.12f * Mathf.Sin(a * 6.2832f * 3f) * (1f - b))), a => Round(a), (a, b) => As(Stuff.Bark, Dim(bark, 0.75f + 0.3f * b)), round, length);
            }

            /// <summary>A ball of leaves round a dark heart.</summary>
            public void Crown(Vector3 mid, float r, int leaves, float size, Color green, int seed, Vector3 heart, Vector3 whole)
            {
                // how much light a place in the whole crown gets: the top and the outside are bright, the inside and below are dark
                Vector3 In(Vector3 p) { var d = p - heart; return new Vector3(d.x / whole.x, d.y / whole.y, d.z / whole.z); }
                float Open(Vector3 p) { var d = In(p); return Mathf.Lerp(0.42f, 1.08f, Mathf.Clamp01(0.5f + 0.42f * d.y)) * Mathf.Lerp(0.6f, 1.05f, Mathf.Clamp01(d.magnitude * 1.25f - 0.25f)); }
                const int sides = 9, rows = 6;
                int start = _pos.Count;
                for (int j = 0; j <= rows; j++)
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = i / (float)sides * 6.2832f, b = j / (float)rows * 3.1416f;
                        var n = new Vector3(Mathf.Cos(a) * Mathf.Sin(b), -Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b));
                        Point(mid + new Vector3(n.x, n.y * 0.8f, n.z) * r * 0.7f, (n + In(mid + n * r)).normalized, Dim(green, 0.55f * Open(mid + n * r * 0.7f)), 0.03f);
                    }
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i < sides; i++)
                    {
                        int a = start + j * (sides + 1) + i, b = a + sides + 1;
                        Both(a, b, b + 1);
                        Both(a, b + 1, a + 1);
                    }
                for (int i = 0; i < leaves; i++)
                {
                    float up = 1f - 1.85f * Hash(i, seed), a = Hash(i, seed + 1) * 6.2832f, flat = Mathf.Sqrt(Mathf.Max(0, 1 - up * up));
                    var n = new Vector3(Mathf.Cos(a) * flat, up, Mathf.Sin(a) * flat);
                    float far = 0.72f + 0.36f * Hash(i, seed + 2);
                    var at = mid + new Vector3(n.x, n.y * 0.8f, n.z) * r * far;
                    // leaves lie roughly along the ball and hang a little
                    var stray = new Vector3(Hash(i, seed + 3) - 0.5f, Hash(i, seed + 4) - 0.5f, Hash(i, seed + 5) - 0.5f);
                    var face = (n + stray * 1.5f).normalized;
                    var along = Vector3.Cross(face, (stray + Vector3.up * 0.1f).normalized).normalized * size * (0.75f + 0.5f * Hash(i, seed + 6));
                    var across = Vector3.Cross(face, along) * 0.5f;
                    var light = (n * 0.8f + In(at) + Vector3.up * 0.3f).normalized;
                    var c = Color.Lerp(Dim(green, (0.82f + 0.36f * Mathf.InverseLerp(0.72f, 1.08f, far)) * Open(at)), Dim(Rgb(0x93a83c), Open(at)), 0.28f * Hash(i, seed + 7));
                    c.a = 1;
                    float sway = 0.05f + 0.03f * Hash(i, seed + 8);
                    int p = Point(at - along, light, Dim(c, 0.85f), sway), q = Point(at - across, light, c, sway), s = Point(at + along, light, Dim(c, 1.1f), sway), t = Point(at + across, light, c, sway);
                    Both(p, q, s);
                    Both(p, s, t);
                }
            }
        }
    }
}
