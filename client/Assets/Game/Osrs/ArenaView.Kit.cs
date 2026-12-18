using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>The tools our own boards (ArenaView.Boards.cs) are laid out with: ground, what lies round it, walls, columns, OSRS pieces and lamps.</summary>
    public sealed partial class ArenaView
    {
        /// <summary>What lies round a platform. The numbers are those of Osrs.shader (uv.x where uv.z is -1).</summary>
        private enum Round { None = -1, Lava = 1, Water = 2, Clouds = 3, Void = 4 }

        private static Color Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        private static Color Dim(Color c, float by) => new Color(c.r * by, c.g * by, c.b * by, 1f);

        /// <summary>Marks a colour as shining by itself; used by the ground and by blocks.</summary>
        private static Color Shine(Color c) { c.a = 0.5f; return c; }

        private static float Smooth(float from, float to, float v) { v = Mathf.Clamp01((v - from) / (to - from)); return v * v * (3 - 2 * v); }
        private static float Fbm(float x, float z) => Noise(x, z) * 0.55f + Noise(x * 2.1f + 9f, z * 2.1f) * 0.3f + Noise(x * 4.3f, z * 4.3f + 5f) * 0.15f;
        private static float Disc(float x, float z, float cx, float cz, float r) => r - Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
        /// <summary>A coast with bays: wobbles an edge by up to <paramref name="by"/>.</summary>
        private static float Wild(float edge, float x, float z, float by, float size = 0.45f) => edge + (Fbm(x * size, z * size) - 0.5f) * 2f * by;

        // ---------------- what ground looks like ----------------

        /// <summary>Rows of cut stone. Each has its own shade; the gaps are dark.</summary>
        private static Color Slabs(float x, float z, float w, float h, Color a, Color b, Color gap, float worn = 0.3f, float shift = 0.5f)
        {
            float row = z / h;
            int r = Mathf.FloorToInt(row);
            float col = x / w + (r & 1) * shift + 0.25f;
            int n = r * 31 + Mathf.FloorToInt(col);
            float d = Mathf.Min(Mathf.Min(Frac(row), 1f - Frac(row)) * h, Mathf.Min(Frac(col), 1f - Frac(col)) * w);
            var c = Color.Lerp(a, b, Hash(n, 3)) * (0.9f + 0.18f * Hash(n, 5) + worn * (Fbm(x * 2.2f, z * 2.2f) - 0.5f));
            c = Color.Lerp(gap, c, Mathf.InverseLerp(0.02f, 0.1f, d));
            _dent = 1f - Smooth(0.0f, 0.12f, d);
            c.a = 1;
            return c;
        }

        /// <summary>Rings of stones round a middle.</summary>
        private static Color Wheel(float x, float z, float cx, float cz, float ring, float stone, Color a, Color b, Color gap, out float seam)
        {
            float dx = x - cx, dz = z - cz, r = Mathf.Sqrt(dx * dx + dz * dz) / ring;
            int k = Mathf.FloorToInt(r);
            int parts = Mathf.Max(6, Mathf.RoundToInt((k + 0.5f) * ring * 6.283f / stone));
            float turn = (Mathf.Atan2(dz, dx) / 6.2832f + 1f + (k & 1) * 0.5f / parts) * parts;
            int n = k * 97 + Mathf.FloorToInt(turn) % parts;
            seam = Mathf.Min(Mathf.Min(Frac(r), 1f - Frac(r)) * ring, Mathf.Min(Frac(turn), 1f - Frac(turn)) * 6.283f * r * ring / parts);
            var c = Color.Lerp(a, b, Hash(n, 3)) * (0.9f + 0.18f * Hash(n, 5) + 0.3f * (Fbm(x * 2.2f, z * 2.2f) - 0.5f));
            c = Color.Lerp(gap, c, Mathf.InverseLerp(0.02f, 0.1f, seam));
            _dent = 1f - Smooth(0.0f, 0.12f, seam);
            c.a = 1;
            return c;
        }

        /// <summary>Round stones pressed into the earth.</summary>
        private static Color Cobbles(float x, float z, float size, Color a, Color b, Color gap)
        {
            float gapTo = Cells(x / size, z / size, out float id) * size;
            var c = Color.Lerp(a, b, id) * (0.86f + 0.3f * Fbm(x * 3f, z * 3f));
            c = Color.Lerp(gap, c, Mathf.InverseLerp(0.0f, 0.13f, gapTo));
            _dent = 1f - Smooth(0.0f, 0.2f, gapTo);
            c.a = 1;
            return c;
        }

        private static float Cells(float x, float z, out float id)
        {
            int cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z);
            float first = 9, second = 9;
            id = 0;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    float dx = cx + i + 0.15f + 0.7f * Hash(cx + i, cz + j) - x, dz = cz + j + 0.15f + 0.7f * Hash(cz + j, cx + i + 77) - z, d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < first) { second = first; first = d; id = Hash(cx + i, cz + j + 31); }
                    else if (d < second) second = d;
                }
            return second - first;
        }

        /// <summary>Earth, grass, sand: two colours in soft patches.</summary>
        private static Color Soil(float x, float z, Color a, Color b, float size = 0.4f)
        {
            var c = Color.Lerp(a, b, Smooth(0.3f, 0.7f, Fbm(x * size, z * size))) * (0.93f + 0.14f * Noise(x * 5f, z * 5f));
            c.a = 1;
            return c;
        }

        /// <summary>How much of a thin circle lies here, 0 to 1.</summary>
        private static float Circle(float r, float at, float wide) => Mathf.Clamp01((wide - Mathf.Abs(r - at)) / 0.06f + 0.5f);

        /// <summary>A star with sharp points: above 0 inside. The first point looks at the enemy's side.</summary>
        private static float Star(float x, float z, int points, float outer, float inner, float turn = 0)
        {
            float r = Mathf.Sqrt(x * x + z * z), a = Frac((Mathf.Atan2(x, z) + turn) / 6.2832f * points + 0.5f) - 0.5f;
            float half = 3.14159f / points, t = Mathf.Abs(a) * 2f * half; // 0 at a point, half between two
            // the straight line from the tip to the valley
            Vector2 tip = new Vector2(outer, 0), dent = new Vector2(Mathf.Cos(half), Mathf.Sin(half)) * inner, p = new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r, e = dent - tip;
            return -(e.x * (p.y - tip.y) - e.y * (p.x - tip.x)) / e.magnitude * -1f;
        }

        private static Color Paint(Color c, Color over, float much) { var a = c.a; c = Color.Lerp(c, over, Mathf.Clamp01(much)); c.a = a; return c; }

        private sealed partial class Kit
        {
            public readonly GameObject Root;
            public readonly List<BoardLights.Lamp> Lamps = new List<BoardLights.Lamp>();
            /// <summary>How far inside the platform a place is; below 0 is what lies round it.</summary>
            public Func<float, float, float> Edge = (x, z) => 1f;
            public float Deep = -1.4f, Bank = 0.3f;
            public Shore Coast;
            private readonly Merge _m = new Merge();
            private readonly string _id;

            public Kit(string id, Transform parent)
            {
                Root = new GameObject(id);
                Root.transform.SetParent(parent, false);
                _id = id;
                Life = Root.AddComponent<BoardLife>();
            }

            public void Finish(Rect? room = null, float fade = 8f)
            {
                Dress(_id, this);
                Stir();
                _m.Make(Root.transform, room, fade);
                _leaves.Make(Root.transform, room, fade, "Leaves", sways: true);
                var grass = _blades.Make(Root.transform, room, fade, "Grass", sways: true, shadows: false);
                if (grass == null) return;
                grass.enabled = _lush;
                _grass.Add(grass);
            }

            // ---------------- ground ----------------

            /// <param name="top">Height of the ground, 0 = where units stand (a hair lower, under the tiles).</param>
            public void Ground(Rect area, float step, Func<float, float, float> top, Func<float, float, Color> paint, Color side, Stuff of = Stuff.Rock, Stuff bank = Stuff.Cliff)
            {
                float Height(float x, float z)
                {
                    float e = Edge(x, z), y = top(x, z) - 0.04f;
                    if (e >= 0) return y;
                    float t = Mathf.Clamp01(-e / Bank);
                    return Mathf.Lerp(y, Deep - 0.4f, Bank > 0.6f ? t * t * (3 - 2 * t) : t) + (Noise(x * 3f, z * 3f) - 0.5f) * 0.14f * Mathf.Min(1f, t * 4f);
                }
                Color At(float x, float z, float share)
                {
                    _of = of;
                    _dent = 0;
                    var c = paint(x, z);
                    _mix[(int)_of] += share;
                    return c;
                }
                _height = Height;
                _paint = paint;
                var dents = new float[4];
                Color Look(float x, float z)
                {
                    float e = Edge(x, z);
                    _mixed = true;
                    if (e >= 0)
                    {
                        // the average of five places, so that thin lines don't break up
                        var mid = At(x, z, 2f);
                        if (mid.a < 0.9f) return mid;
                        var sum = mid * 2f;
                        float all = 2f, d = step * 0.35f;
                        for (int i = 0; i < 4; i++)
                        {
                            var near = At(x + ((i & 1) == 0 ? d : -d), z + (i < 2 ? d : -d), 1f);
                            dents[i] = _dent;
                            if (near.a < 0.9f) continue;
                            sum += near;
                            all += 1f;
                        }
                        // gaps between stones catch the light like gaps
                        _tilt = new Vector2(dents[0] + dents[2] - dents[1] - dents[3], dents[0] + dents[1] - dents[2] - dents[3]) * (0.035f / (4f * d));
                        return sum / all;
                    }
                    float over = Mathf.Clamp01(-e / Mathf.Min(Bank, 0.5f) * 1.5f);
                    _mix[(int)bank] += over;
                    var c = Color.Lerp(At(x, z, 1f - over), side, over) * (0.85f + 0.3f * Noise(x * 4f, z * 4f));
                    c.a = 1;
                    return c;
                }
                _m.Grid(area.xMin, area.xMax, area.yMin, area.yMax, step, Height, Look, 0, (x, z) => Edge(x, z) > -Bank - step * 1.6f);
                if (area != Field) return;
                // the same land goes on to the horizon, in coarse squares
                var inner = Rect.MinMaxRect(area.xMin + 1f, area.yMin - 1f, area.xMax - 1f, area.yMax - 1f);
                _m.Grid(-52f, 52f, -14f, 52f, 1f, (x, z) => Height(x, z) - 0.06f, Look, 0, (x, z) => !inner.Contains(new Vector2(x, z)) && Edge(x, z) > -Bank - 1.6f);
            }

            /// <summary>Lava, water, clouds or the void, as far as the eye reaches.</summary>
            public void Around(Round kind, Color colour, float step = 0.5f)
            {
                float far = step < 0.5f ? 34f : 54f;
                _round = kind;
                _wet = colour;
                if (kind == Round.Clouds)
                {
                    // the shader builds the clouds below this sheet; its own colours only show in plain light
                    CloudMap.Show();
                    _m.Grid(-80f, 80f, -15f, 100f, 0.8f, (x, z) => Deep, (x, z) => Paint(Rgb(0x6f9bd4), Rgb(0xf4f6fa), Smooth(0.15f, 0.6f, CloudMap.Top(x, z))), (int)kind, (x, z) => Edge(x, z) < 1.2f);
                    Coast = Bake(Edge, 0);
                    return;
                }
                _m.Grid(-far, far, -15f, far, step, (x, z) => Deep, kind == Round.Lava ? Lava : (Func<float, float, Color>)((x, z) => Paint(colour, colour * 0.6f, Fbm(x * 0.3f, z * 0.3f))), (int)kind,
                    (x, z) => Edge(x, z) < Mathf.Max(0.6f, step * 1.5f));
                if (kind == Round.Water) Coast = Bake(Edge, Bank * Mathf.InverseLerp(0f, Deep - 0.4f, Deep));
            }

            /// <summary>The map of how far water is from land.</summary>
            private static Shore Bake(Func<float, float, float> edge, float under)
            {
                const int w = 68 * 3, h = 49 * 3;
                var cells = new byte[w * h];
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                        cells[j * w + i] = (byte)Mathf.Clamp((-edge(-34f + (i + 0.5f) / 3f, -15f + (j + 0.5f) / 3f) - under) / 4f * 255f, 0f, 255f);
                var map = new Texture2D(w, h, TextureFormat.R8, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "shore" };
                map.SetPixelData(cells, 0);
                map.Apply(false, true);
                return new Shore { Map = map, U = new Vector4(1f / 68f, 0, 0.5f, 1), V = new Vector4(0, 1f / 49f, 15f / 49f, 1) };
            }

            // ---------------- things ----------------

            /// <summary>An OSRS object ("piece.NAME" in skin.ron). Turn 0 looks at the player. Without exported assets nothing appears.</summary>
            /// <param name="glow">Parts that shine by themselves: h = red and orange ones, c = blue, green and purple ones, a = all.</param>
            public void Put(string piece, float x, float y, float z, float turn = 0, float scale = 1f, float tint = 1f, char glow = ' ', Color? dye = null)
            {
                var m = OsrsFiles.Model("piece." + piece);
                if (m == null) return;
                var rot = Quaternion.Euler(0, turn + 180f, 0);
                var at = new Vector3(x, y, z);
                Life.Solid(piece, m.Bounds, at, rot, scale);
                Alive(piece, m, at, scale);
                if (m.Clips.TryGetValue("idle", out var clip) && clip.Count > 1) { Stand(m, at, rot, scale); return; }
                var s = m.Still();
                var d = dye ?? Color.white;
                for (int i = 0; i < s.Corners; i++)
                {
                    var k = s.Colors[i];
                    Color.RGBToHSV(k, out float hue, out float sat, out float value);
                    bool warm = hue < 0.17f || hue > 0.94f;
                    if (s.Uvs[i].z < 0.5f && (glow == 'a' || glow != ' ' && sat > 0.55f && value > 0.55f && warm == (glow == 'h'))) s.Uvs[i] = new Vector3(0, 0, -1);
                    else s.Colors[i] = new Color32(Byte(k.r * tint * d.r), Byte(k.g * tint * d.g), Byte(k.b * tint * d.b), k.a);
                }
                for (int i = 0; i < s.Corners; i += 3)
                    _m.Add(s, i, at + rot * s.Positions[i] * scale, at + rot * s.Positions[i + 1] * scale, at + rot * s.Positions[i + 2] * scale, rot, OfPiece(piece));
            }

            /// <summary>The same piece left and right.</summary>
            public void Pair(string piece, float x, float y, float z, float turn = 0, float scale = 1f, float tint = 1f, char glow = ' ', Color? dye = null)
            {
                Put(piece, -x, y, z, -turn, scale, tint, glow, dye);
                Put(piece, x, y, z, turn, scale, tint, glow, dye);
            }

            /// <summary>Someone who watches: a unit's model, breathing.</summary>
            public void Watcher(string unit, float x, float y, float z, float turn, float scale)
            {
                var m = OsrsFiles.Model("model.unit." + unit);
                if (m != null) Stand(m, new Vector3(x, y, z), Quaternion.Euler(0, turn + 180f, 0), scale);
            }

            private OsrsBody Stand(OsrsModel m, Vector3 at, Quaternion rot, float scale)
            {
                var body = OsrsBody.Create(m, Root.transform);
                body.transform.localPosition = at;
                body.transform.localRotation = rot;
                body.transform.localScale = Vector3.one * scale;
                return body;
            }

            public void Lamp(float x, float y, float z, Color colour, float strength, float radius, int kind = 1) => Lamps.Add(BoardLights.At(x, y, z, colour, strength, radius, kind));

            public void Lamp2(float x, float y, float z, Color colour, float strength, float radius, int kind = 1)
            {
                Lamp(-x, y, z, colour, strength, radius, kind);
                Lamp(x, y, z, colour, strength, radius, kind);
            }

            // ---------------- building ----------------

            private static readonly (Vector3 u, Vector3 r)[] Sides =
            {
                (Vector3.up, Vector3.right), (Vector3.up, Vector3.left), (Vector3.up, Vector3.forward), (Vector3.up, Vector3.back), (Vector3.forward, Vector3.right),
            };

            /// <summary>A box standing on y. Paint gets metres along the face, metres up, and the face: 0 front, 1 back, 2 right, 3 left, 4 top.</summary>
            /// <param name="lean">How much smaller the top is, 0 to 1.</param>
            public void Block(float x, float y, float z, float w, float h, float d, Func<float, float, int, Color> paint, float turn = 0, float step = 0.25f, float lean = 0, Stuff of = Stuff.Rock)
            {
                var rot = Quaternion.Euler(0, turn, 0);
                Life.Solid("block", new Bounds(new Vector3(0, h / 2f, 0), new Vector3(w, h, d)), new Vector3(x, y, z), rot, 1f);
                for (int f = 0; f < 5; f++)
                {
                    var (u, r) = Sides[f];
                    float wide = Mathf.Abs(r.x) > 0.5f ? w : d, tall = f == 4 ? d : h;
                    var n = Vector3.Cross(u, r);
                    var mid = new Vector3(n.x * w, 0, n.z * d) / 2f + (f == 4 ? new Vector3(0, h, 0) : new Vector3(0, h / 2f, 0));
                    var start = mid - r * wide / 2f - u * tall / 2f;
                    Vector3 Bend(Vector3 p) { float k = 1f - lean * Mathf.Clamp01(p.y / h); return new Vector3(x, y, z) + rot * new Vector3(p.x * k, p.y, p.z * k); }
                    var slant = (n + (f == 4 ? Vector3.zero : Vector3.up * (lean * (Mathf.Abs(n.x) > 0.5f ? w : d) / 2f / h))).normalized;
                    _m.Sheet(Mathf.Max(1, Mathf.RoundToInt(wide / step)), Mathf.Max(1, Mathf.RoundToInt(tall / step)),
                        (a, b) => Bend(start + r * (a * wide) + u * (b * tall)), _ => rot * slant, (a, b) => paint(a * wide, b * tall, f), wide, tall, of);
                }
            }

            /// <summary>Round steps, the widest first, painted like the ground below them. Call after Ground.</summary>
            public void Steps(float x, float z, float rise, Color side, Stuff of, params float[] radii)
            {
                for (int i = 0; i < radii.Length; i++)
                {
                    float r = radii[i], y = i * rise, inner = i + 1 < radii.Length ? radii[i + 1] - 0.05f : 0.01f;
                    int round = 168;
                    Vector3 On(float a, float far, float up) => new Vector3(x + Mathf.Cos(a * 6.2832f) * far, up, z + Mathf.Sin(a * 6.2832f) * far);
                    _m.Sheet(round, 2, (a, b) => On(a, r, y - 0.05f + b * (rise + 0.01f)), a => On(a, 1f, 0) - new Vector3(x, 0, z), (a, b) => Dim(side, 0.72f + 0.24f * b), r * 6.2832f, rise, of);
                    _m.Sheet(round, Mathf.Max(2, Mathf.RoundToInt((r - inner) / 0.06f)), (a, b) => On(a, Mathf.Lerp(r, inner, b), y + rise - 0.04f), _ => Vector3.up, (a, b) =>
                    {
                        var p = On(a, Mathf.Lerp(r - 0.01f, inner, b), 0);
                        return _paint(p.x, p.z);
                    }, r * 4f, r - inner, of);
                }
            }

            /// <summary>A round column with grooves, a foot and a head.</summary>
            public void Column(float x, float y, float z, float radius, float h, Color shaft, Color ends, float breakAt = 1f, Stuff of = Stuff.Rock)
            {
                Color Plain(float a, float b, int f) => ends * (0.92f + 0.12f * Noise(a * 3f + x, b * 3f + z));
                Color Solid(Color c) { c.a = 1; return c; }
                Block(x, y, z, radius * 3f, h * 0.07f, radius * 3f, (a, b, f) => Solid(Plain(a, b, f)), 0, 9f, 0, of);
                Block(x, y + h * 0.07f, z, radius * 2.5f, h * 0.04f, radius * 2.5f, (a, b, f) => Solid(Plain(a, b, f) * 0.92f), 0, 9f, 0, of);
                const int sides = 16;
                float foot = y + h * 0.11f, top = y + h * 0.88f * breakAt;
                _m.Sheet(sides, 6, (a, b) =>
                {
                    float t = a * 6.2832f, k = radius * (1f - 0.14f * b) * ((Mathf.RoundToInt(a * sides) & 1) == 0 ? 1f : 0.9f);
                    float up = breakAt < 1f && b > 0.99f ? (Hash(Mathf.RoundToInt(a * sides) % sides, (int)(x * 7)) - 0.5f) * 0.7f : 0f;
                    return new Vector3(x + Mathf.Cos(t) * k, Mathf.Lerp(foot, top, b) + up, z + Mathf.Sin(t) * k);
                }, a => new Vector3(Mathf.Cos(a * 6.2832f), 0, Mathf.Sin(a * 6.2832f)), (a, b) => Solid(shaft * (((Mathf.RoundToInt(a * sides) & 1) == 0 ? 1f : 0.8f) * (0.9f + 0.2f * Noise(a * 9f, b * 5f + z)))), radius * 6.2832f, h * 0.77f, of);
                if (breakAt < 1f) { Block(x, top - 0.3f, z, radius * 1.4f, 0.2f, radius * 1.4f, (a, b, f) => Solid(shaft * 0.7f), 45, 9f, 0, of); return; }
                Block(x, top, z, radius * 2.4f, h * 0.05f, radius * 2.4f, (a, b, f) => Solid(Plain(a, b, f) * 0.95f), 0, 9f, 0, of);
                Block(x, top + h * 0.05f, z, radius * 3f, h * 0.07f, radius * 3f, (a, b, f) => Solid(Plain(a, b, f)), 0, 9f, 0, of);
            }

            /// <summary>A round roof with ribs and a gold point.</summary>
            public void Dome(float x, float y, float z, float radius, Color skin, Color ribs)
            {
                const int sides = 32;
                _m.Sheet(sides, 12, (a, b) =>
                {
                    float t = a * 6.2832f, up = b * 1.5708f, k = radius * Mathf.Cos(up) * (1f + 0.10f * Mathf.Sin(b * 3.1416f));
                    return new Vector3(x + Mathf.Cos(t) * k, y + Mathf.Sin(up) * radius * 1.15f, z + Mathf.Sin(t) * k);
                }, a => new Vector3(Mathf.Cos(a * 6.2832f), 0.55f, Mathf.Sin(a * 6.2832f)).normalized, (a, b) => Mathf.RoundToInt(a * sides) % 4 == 0 || b < 0.05f ? Dim(ribs, 1f) : Dim(skin, 0.92f + 0.12f * Noise(a * 20f, b * 6f)), radius * 6.2832f, radius * 1.6f, Stuff.Marble);
                Block(x, y + radius * 1.1f, z, 0.12f, 0.8f, 0.12f, (a, b, f) => Dim(ribs, 1f), 0, 9f, 0.9f);
            }

            /// <summary>A roof with its ridge along x.</summary>
            public void Roof(float x, float y, float z, float w, float d, float h, Color tiles, Color wall, float turn = 0)
            {
                var rot = Quaternion.Euler(0, turn, 0);
                Vector3 P(float a, float b, float c) => new Vector3(x, y, z) + rot * new Vector3(a, b, c);
                Color Tile(float a, float b)
                {
                    return Plain(tiles.r > tiles.b ? Stuff.Clay : Stuff.Slate, a * w + x, b * d + z, tiles, 0.35f);
                }
                int across = Mathf.RoundToInt(w * 5f);
                float slope = Mathf.Sqrt(h * h + d * d / 4f);
                var front = rot * new Vector3(0, d / 2f, -h).normalized;
                var back = rot * new Vector3(0, d / 2f, h).normalized;
                _m.Sheet(across, 21, (a, b) => P((a - 0.5f) * w, h * b, -d / 2f * (1 - b)), _ => front, Tile, w, slope);
                _m.Sheet(across, 21, (a, b) => P((0.5f - a) * w, h * b, d / 2f * (1 - b)), _ => back, Tile, w, slope);
                _m.Sheet(1, 1, (a, b) => P(w * 0.46f, h * b, (a - 0.5f) * d * (1 - b)), _ => rot * Vector3.right, (a, b) => wall, d, h, Stuff.Plaster);
                _m.Sheet(1, 1, (a, b) => P(-w * 0.46f, h * b, (0.5f - a) * d * (1 - b)), _ => rot * Vector3.left, (a, b) => wall, d, h, Stuff.Plaster);
            }

            /// <summary>A timber-framed house that looks at the square.</summary>
            /// <summary>A town house: plaster between timbers, or dressed stone like Varrock's.</summary>
            public void House(float x, float z, float w, float h, float d, float turn, Color plaster, Color tiles, bool dressed = false)
            {
                Color wood = Rgb(0x4a3220), stone = Rgb(0x7c766c), dark = Rgb(0x2a2018), lit = Rgb(0xffc45a);
                Color Wall(float a, float b, int f)
                {
                    float wide = f < 2 ? w : d;
                    if (f == 4) return As(Stuff.Planks, wood);
                    if (b < h * 0.2f) return Plain(Stuff.Blocks, a + x, b, stone);
                    if (f == 0 && Mathf.Abs(a - wide / 2f) < 0.45f && b < h * 0.55f) return As(Stuff.Planks, Mathf.Abs(a - wide / 2f) > 0.34f ? dark : Dim(wood, 1.25f));
                    float bay = Frac(a / (wide / 4f)) * wide / 4f, storey = Frac(b / (h / 2f)) * h / 2f;
                    if (!dressed && (bay < 0.13f || bay > wide / 4f - 0.02f || storey < 0.15f || b > h - 0.15f)) return As(Stuff.Planks, wood);
                    int k = Mathf.FloorToInt(a / (wide / 4f)) + Mathf.FloorToInt(b / (h / 2f)) * 4;
                    if (f == 0 && (k == 0 || k == 3 || k == 5 || k == 6))
                    {
                        float p = bay - wide / 8f - 0.05f, q = storey - h * 0.3f;
                        if (Mathf.Abs(p) < wide * 0.065f && Mathf.Abs(q) < h * 0.1f) return Mathf.Abs(p) < 0.04f || Mathf.Abs(q) < 0.04f ? dark : Shine(lit);
                    }
                    if (dressed) return Plain(Stuff.Blocks, a + x, b, Dim(plaster, 0.92f + 0.14f * Noise(a * 0.7f + x, b * 0.7f)));
                    var c = plaster * (0.9f + 0.16f * Noise(a * 2f + x, b * 2f));
                    c.a = 1;
                    return c;
                }
                Block(x, -0.05f, z, w, h, d, Wall, turn, 0.09f, 0, dressed ? Stuff.Blocks : Stuff.Plaster);
                Roof(x, h - 0.1f, z, w + 0.5f, d + 0.7f, d * 0.62f, tiles, Dim(plaster, 0.8f), turn);
            }

            /// <summary>A pointed pillar; its signs shine.</summary>
            public void Obelisk(float x, float y, float z, float w, float h, Color stone, Color signs)
            {
                Color Dark(Color c, float by) { c *= by; c.a = 1; return c; }
                Block(x, y, z, w * 1.7f, 0.25f, w * 1.7f, (a, b, f) => Dark(stone, 0.8f), 0, 9f);
                Block(x, y + 0.25f, z, w, h, w, (a, b, f) =>
                {
                    float p = a / w * 6f, q = b / 0.16f;
                    bool sign = f < 4 && p > 1.5f && p < 4.5f && b > 0.4f && b < h - 0.35f && Frac(q / 3f) < 0.67f && Hash(Mathf.FloorToInt(p * 1.01f) + f * 9, Mathf.FloorToInt(q)) > 0.42f;
                    return sign ? Shine(signs) : Dark(stone, 0.86f + 0.2f * Noise(a * 4f + x, b * 3f));
                }, 0, 0.08f, 0.35f);
                Block(x, y + 0.25f + h, z, w * 0.65f, w * 0.6f, w * 0.65f, (a, b, f) => Shine(signs), 0, 9f, 0.97f);
                Life.Add(BoardLife.Kind.Magic, new Vector3(x, y + h + 0.4f, z), signs, 0.8f);
            }

            public void Lantern(float x, float z, float h)
            {
                Color iron = Rgb(0x34343a);
                Block(x, -0.05f, z, 0.42f, 0.3f, 0.42f, (a, b, f) => iron, 0, 9f);
                Block(x, 0.2f, z, 0.14f, h, 0.14f, (a, b, f) => iron, 0, 9f);
                Block(x, h + 0.2f, z, 0.34f, 0.46f, 0.34f, (a, b, f) => Shine(Rgb(0xffb84a)), 0, 9f, -0.3f);
                Block(x, h + 0.66f, z, 0.6f, 0.26f, 0.6f, (a, b, f) => iron, 0, 9f, 0.9f);
                Life.Add(BoardLife.Kind.Glow, new Vector3(x, h + 0.42f, z), BoardLights.Gold, 1.1f);
            }
        }

        private sealed partial class Merge
        {
            /// <summary>A bent sheet of w by h squares; places come as 0 to 1 along and up it. Seen from the side where up x along points.</summary>
            public void Sheet(int w, int h, Func<float, float, Vector3> at, Func<float, Vector3> normal, Func<float, float, Color> colour, float wide, float tall, Stuff of = Stuff.Rock)
            {
                int start = _pos.Count;
                for (int j = 0; j <= h; j++)
                    for (int i = 0; i <= w; i++)
                    {
                        float a = i / (float)w, b = j / (float)h;
                        _pos.Add(at(a, b));
                        _nrm.Add(normal(a));
                        Ask(of);
                        Tint(colour(a, b), 0);
                        Note(new Vector2(a * wide, b * tall));
                    }
                Settle(start, false);
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int a = start + j * (w + 1) + i, b = a + w + 1;
                        _solid.Add(a); _solid.Add(b); _solid.Add(b + 1);
                        _solid.Add(a); _solid.Add(b + 1); _solid.Add(a + 1);
                    }
            }

            /// <param name="kind">0 = plain, else what Osrs.shader draws there (<see cref="Round"/>).</param>
            private void Tint(Color c, int kind)
            {
                _uv.Add(kind > 0 ? new Vector3(kind, 0, -1) : c.a < 0.9f ? new Vector3(0, 0, -1) : Vector3.zero);
                c.a = 1;
                _col.Add(c);
            }
        }
    }
}
