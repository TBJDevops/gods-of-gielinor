using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// Boards we lay out ourselves, instead of a piece of the OSRS map: the ground is made here, and single OSRS objects
    /// ("piece.NAME" in skin.ron) stand on it. Without the exported objects only the ground is there.
    /// </summary>
    public sealed partial class ArenaView
    {
        private const float LavaY = -1.5f;

        /// <summary>The Infernal Temple: a stone platform with Zamorak's mark in a lake of lava, before a throne of skulls.</summary>
        private GameObject Temple(string id)
        {
            var root = new GameObject(id);
            root.transform.SetParent(transform, false);
            var merged = new Merge();
            merged.Grid(-27f, 27f, -14f, 27f, 0.15f, (x, z) => LavaY + 0.12f * (Noise(x * 0.5f, z * 0.5f) - 0.5f), Lava, kind: 1, keep: (x, z) => Edge(x, z) < 0.6f);
            merged.Grid(-10.2f, 10.2f, -10.4f, 15.2f, 0.1f, Top, Stone, kind: 0, keep: (x, z) => Edge(x, z) > -0.45f);

            var k = new Kit(id, root.transform) { Edge = Edge, Deep = LavaY };
            k.Surround(Round.Lava);

            void Put(string piece, float x, float y, float z, float turn = 0, float scale = 1f, float tint = 1f, bool glows = false)
            {
                var m = OsrsFiles.Model("piece." + piece);
                if (m == null) return;
                var rot = Quaternion.Euler(0, turn, 0);
                var at = new Vector3(x, y, z);
                k.Alive(piece, m, at, scale);
                if (m.Clips.TryGetValue("idle", out var c) && c.Count > 1) // it moves: flames
                {
                    var body = OsrsBody.Create(m, root.transform);
                    body.transform.localPosition = at;
                    body.transform.localRotation = rot;
                    body.transform.localScale = Vector3.one * scale;
                    return;
                }
                var s = m.Still();
                for (int i = 0; i < s.Corners; i++)
                {
                    var k = s.Colors[i];
                    if (glows && k.r > 150 && k.b < 70 && k.r > k.g * 1.5f) s.Uvs[i] = new Vector3(0, 0, -1);
                    else s.Colors[i] = new Color32(Byte(k.r * tint), Byte(k.g * tint), Byte(k.b * tint), k.a);
                }
                for (int i = 0; i < s.Corners; i += 3)
                    merged.Add(s, i, at + rot * s.Positions[i] * scale, at + rot * s.Positions[i + 1] * scale, at + rot * s.Positions[i + 2] * scale, rot, OfPiece(piece));
            }

            Put("skull_throne", 0, 0.82f, 9.7f, 180, 0.66f, 1.15f, glows: true);
            foreach (int side in new[] { -1, 1 })
            {
                Put("red_brazier", side * 3.6f, 0.84f, 8.3f, 0, 0.8f);
                Put("gothic_pillar", side * 7.0f, -0.05f, 7.4f, 0, 0.6f, 1.3f);
                Put("statue", side * 5.15f, -0.05f, 7.5f, 180 + side * 10, 0.72f, 1.9f);
                foreach (float z in new[] { -7.6f, -1.2f, 5.2f }) // pillars with fires along the sides
                {
                    Put("dark_pillar", side * 8.6f, -0.05f, z, 0, 0.62f, 1.25f);
                    Put("fire", side * 8.6f, 1.72f, z, 40 * z, 0.62f);
                }
                Put("banner", side * 8.5f, -0.05f, 2f, 180 - side * 35, 0.85f);
                Put("banner", side * 8.5f, -0.05f, -4.4f, 180 - side * 35, 0.85f);
                Put("spires", side * 11.4f, LavaY - 0.2f, -4.2f, side * 50, 1.5f, 1.3f);
                Put("spires", side * 11.2f, LavaY - 0.2f, 9.4f, side * 120, 2.1f, 1.3f);
                Put("lava_rock", side * 15.2f, LavaY - 0.3f, 7.8f, 30, 1.1f, glows: true);
                Put("lava_rock", side * 14.6f, LavaY - 0.4f, -1.2f, 200, 0.75f, glows: true);
                Put("lava_rock", side * 8.6f, LavaY - 0.3f, 17.5f, 110, 1.3f, glows: true);
                Put("spires", side * 13f, LavaY - 0.1f, 2.2f, 70, 1.9f, 1.3f);
                Put("spires", side * 16.8f, LavaY - 0.1f, 3.4f, 10, 2f, 1.3f);
                Put("spires", side * 13.6f, LavaY - 0.1f, 12.5f, 190, 2.2f, 1.3f);
                Put("rubble", side * 12.9f, LavaY - 0.15f, -6f, side * 60, 0.9f);
            }
            merged.Make(root.transform, Rect.MinMaxRect(-15f, -11f, 15f, 15f), 10f);
            k.Finish(Rect.MinMaxRect(-15f, -11f, 15f, 15f), 10f);
            return root;
        }

        private static byte Byte(float v) => (byte)Mathf.Clamp(v, 0f, 255f);

        // ---------------- the platform ----------------

        private const float Wide = 9.6f, Front = -9.7f, Back = 8.2f;

        private static float Cut(float x, float z, float wide, float front, float back, float corner)
        {
            float ax = Mathf.Abs(x), d = Mathf.Min(wide - ax, Mathf.Min(z - front, back - z));
            float mid = (front + back) / 2f, half = (back - front) / 2f;
            return Mathf.Min(d, (wide + half - corner - ax - Mathf.Abs(z - mid)) * 0.7071f);
        }

        /// <summary>How far inside the platform a point is; below 0 is lava.</summary>
        private static float Edge(float x, float z) => Mathf.Max(Cut(x, z, Wide, Front, Back, 1.7f), Cut(x, z, 5.4f, 5f, 14.6f, 1.6f));

        private static float Dais(float x, float z) => Cut(x, z, 5.4f, 7.1f, 18f, 0.9f);

        private static float Top(float x, float z)
        {
            float e = Edge(x, z), y = -0.04f;
            if (e < 0) return Mathf.Lerp(y, LavaY - 0.4f, Mathf.Clamp01(-e / 0.3f)) + (Noise(x * 3f, z * 3f) - 0.5f) * 0.12f;
            float up = Dais(x, z);
            if (up > 0) y += Mathf.Min(3, 1 + (int)(up / 0.45f)) * 0.3f; // three steps
            if (e < 0.14f) y -= 0.07f;
            return y - Joint(x, z) * 0.035f;
        }

        /// <summary>1 in the gaps between the flagstones.</summary>
        private static float Joint(float x, float z)
        {
            Slab(x, z, out float gap, out _);
            return 1f - Mathf.InverseLerp(0.025f, 0.11f, gap);
        }

        private static void Slab(float x, float z, out float gap, out int number)
        {
            float e = Edge(x, z);
            if (e < 0.95f && Dais(x, z) <= 0) // the rim: long blocks
            {
                float run = (Mathf.Abs(x) > Wide - 1f ? z : x) / 1.9f;
                number = 900 + Mathf.FloorToInt(run) * 7 + (x > 0 ? 3 : 0);
                gap = Mathf.Min(0.95f - e, Mathf.Min(Frac(run), 1f - Frac(run)) * 1.9f);
                return;
            }
            float row = z / 1.5f;
            int r = Mathf.FloorToInt(row);
            float col = x / 2.1f + (r & 1) * 0.5f + 0.25f;
            number = r * 31 + Mathf.FloorToInt(col);
            gap = Mathf.Min(Mathf.Min(Frac(row), 1f - Frac(row)) * 1.5f, Mathf.Min(Frac(col), 1f - Frac(col)) * 2.1f);
        }

        // Zamorak's mark as on his banners, about 1 wide and high.
        private static readonly Vector2[] Mark =
        {
            new Vector2(-0.86f, -0.66f), new Vector2(-1.15f, -0.02f), new Vector2(-0.44f, 0.74f), new Vector2(0, 0.2f), new Vector2(0.44f, 0.74f), new Vector2(1.15f, -0.02f), new Vector2(0.86f, -0.66f),
            new Vector2(0.42f, -0.42f), new Vector2(0.66f, -0.06f), new Vector2(0.48f, 0.1f), new Vector2(0, -0.34f), new Vector2(-0.48f, 0.1f), new Vector2(-0.66f, -0.06f), new Vector2(-0.42f, -0.42f),
        };

        private static float InMark(Vector2 p)
        {
            float d = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = Mark.Length - 1; i < Mark.Length; j = i++)
            {
                Vector2 a = Mark[j], b = Mark[i], e = b - a;
                d = Mathf.Min(d, (p - a - e * Mathf.Clamp01(Vector2.Dot(p - a, e) / e.sqrMagnitude)).magnitude);
                if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside ? d : -d;
        }

        private static Color Stone(float x, float z)
        {
            float e = Edge(x, z);
            if (e < 0) return Color.Lerp(new Color(0.32f, 0.23f, 0.22f), new Color(0.40f, 0.12f, 0.06f), Mathf.Clamp01(-e / 0.3f)); // its side, lit from below
            Slab(x, z, out float gap, out int number);
            float grain = Noise(x * 2.3f, z * 2.3f) * 0.6f + Noise(x * 9f, z * 9f) * 0.4f;
            float v = 0.8f + 0.22f * Hash(number, 5) + 0.28f * (grain - 0.5f);
            var c = number >= 880 ? new Color(0.30f, 0.24f, 0.24f) : new Color(0.41f, 0.36f, 0.355f);
            if (Dais(x, z) > 0) c = new Color(0.34f, 0.275f, 0.275f);
            c *= v;
            // the mark and its rings, worn by feet
            var p = new Vector2(x, z - 0.1f);
            float r = p.magnitude, line = Mathf.Max(0.09f - Mathf.Abs(r - 4.5f), 0.05f - Mathf.Abs(r - 4.2f));
            float mark = Mathf.Clamp01(Mathf.Max(InMark(p / 2.9f) * 2.9f, line) / 0.1f + 0.4f);
            c = Color.Lerp(c, new Color(0.56f, 0.085f, 0.07f) * v, mark * Mathf.Clamp01(0.45f + 0.7f * Noise(x * 1.4f + 9f, z * 1.4f)));
            c = Color.Lerp(c, new Color(0.16f, 0.11f, 0.115f), Joint(x, z) * 0.85f);
            c.a = 1;
            return c;
        }

        /// <summary>Dark plates of crust with bright cracks between them.</summary>
        private static Color Lava(float x, float z)
        {
            float px = x / 2.5f + (Noise(x * 0.9f, z * 0.9f) - 0.5f) * 0.7f, pz = z / 2.5f + (Noise(x * 0.9f + 40f, z * 0.9f) - 0.5f) * 0.7f;
            int cx = Mathf.FloorToInt(px), cz = Mathf.FloorToInt(pz);
            float first = 9, second = 9;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    float dx = cx + i + Hash(cx + i, cz + j) - px, dz = cz + j + Hash(cz + j, cx + i + 77) - pz, d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < first) { second = first; first = d; }
                    else if (d < second) second = d;
                }
            float open = 1f - Mathf.InverseLerp(0.02f, 0.15f, second - first - 0.5f * Mathf.Max(0f, Noise(x * 0.2f + 7f, z * 0.2f) - 0.6f)); // wide pools in places
            var c = Color.Lerp(new Color(0.11f, 0.045f, 0.045f) * (0.7f + 0.6f * Noise(x * 1.8f, z * 1.8f)), new Color(0.58f, 0.09f, 0.015f), Mathf.Clamp01(open * 1.5f));
            c = Color.Lerp(c, new Color(0.95f, 0.40f, 0.07f), Mathf.Clamp01(open * 2f - 1f));
            c.a = 1;
            return c;
        }

        private static float Frac(float v) => v - Mathf.Floor(v);

        private static float Hash(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        private static float Noise(float x, float y) => Mathf.Clamp01(Mathf.PerlinNoise(x + 100f, y + 100f));

        private sealed partial class Merge
        {
            private float Apart(int a, int b)
            {
                Color32 p = _col[a], q = _col[b];
                return Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b) + (_uv[a].z != _uv[b].z ? 500 : 0);
            }

            /// <summary>Ground made of small squares that share their corners, coloured point by point.</summary>
            public void Grid(float x0, float x1, float z0, float z1, float step, Func<float, float, float> height, Func<float, float, Color> colour, int kind, Func<float, float, bool> keep, Stuff of = Stuff.Rock)
            {
                int start = _pos.Count;
                int w = Mathf.CeilToInt((x1 - x0) / step), h = Mathf.CeilToInt((z1 - z0) / step);
                var at = new int[(w + 1) * (h + 1)];
                for (int j = 0; j <= h; j++)
                    for (int i = 0; i <= w; i++)
                    {
                        float x = x0 + i * step, z = z0 + j * step, e = step * 0.5f;
                        at[j * (w + 1) + i] = -1;
                        if (!keep(x, z)) continue;
                        at[j * (w + 1) + i] = _pos.Count;
                        _pos.Add(new Vector3(x, height(x, z), z));
                        _nrm.Add(new Vector3(height(x - e, z) - height(x + e, z), 2 * e, height(x, z - e) - height(x, z + e)).normalized);
                        if (kind > 0) { Tint(colour(x, z), kind); _at.Add(Vector4.zero); continue; }
                        Ask(of);
                        Tint(colour(x, z), 0);
                        if (_tilt != Vector2.zero) _nrm[_nrm.Count - 1] = (_nrm[_nrm.Count - 1] + new Vector3(_tilt.x, 0, _tilt.y)).normalized;
                        Note(new Vector2(x, z));
                    }
                if (kind == 0) Settle(start, true);
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int a = at[j * (w + 1) + i], b = at[(j + 1) * (w + 1) + i], c = at[(j + 1) * (w + 1) + i + 1], d = at[j * (w + 1) + i + 1];
                        if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                        // cut each square along its flatter diagonal, or slanted edges come out as saw teeth
                        // (and on flat ground along the diagonal whose colours are alike, for the same reason)
                        float up = Mathf.Abs(_pos[a].y - _pos[c].y) - Mathf.Abs(_pos[b].y - _pos[d].y);
                        bool ac = Mathf.Abs(up) > 0.02f ? up < 0 : Apart(a, c) <= Apart(b, d);
                        _solid.Add(a); _solid.Add(b); _solid.Add(ac ? c : d);
                        _solid.Add(ac ? a : b); _solid.Add(c); _solid.Add(d);
                    }
            }
        }
    }
}
