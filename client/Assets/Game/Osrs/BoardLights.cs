using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// The HD light of a board: its own sun and sky, and the torches, fires and lava that 117 HD places on the map.
    /// The lamps go straight to Osrs.shader as a list, so they need no Unity lights. Portraits are taken in one plain white light.
    /// </summary>
    public sealed class BoardLights : MonoBehaviour
    {
        private const int Most = 32; // as in Osrs.shader
        private const float Gain = 0.9f; // 117 HD's strengths to ours

        /// <summary>How a place is lit: the light from above and from below, and the sun with its height and direction.</summary>
        private sealed class Mood
        {
            public readonly Color Sky, Earth, Sun;
            public readonly float Strength, Height, From;
            public Color Paint = Color.white; // multiplies the map's own colours, not the units'
            public float Around = 0.5f;       // how bright it is far from the board: the eye goes to the fight
            public Heaven Above;              // null = under the ground or in the dark
            public Lamp[] Own = new Lamp[0];  // where 117 HD has few or no lamps
            public Mood(Color sky, Color earth, Color sun, float strength, float height = 50f, float from = -30f)
            { Sky = sky; Earth = earth; Sun = sun; Strength = strength; Height = height; From = from; }
        }

        /// <summary>The sky of a place (Sky.shader), seen from the menu and past the edge of a board.</summary>
        private sealed class Heaven
        {
            private readonly Color _low, _mid, _high;
            private Material _paint;

            /// <summary>The haze at the horizon, the blue above it and the one overhead.</summary>
            public Heaven(int low, int mid, int high) { _low = C(low); _mid = C(mid); _high = C(high); }

            private static Color C(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

            public Material Paint
            {
                get
                {
                    if (_paint != null) return _paint;
                    _paint = new Material(Resources.Load<Shader>("Osrs/Sky"));
                    _paint.SetColor("_Low", _low);
                    _paint.SetColor("_Mid", _mid);
                    _paint.SetColor("_High", _high);
                    return _paint;
                }
            }
        }

        internal static readonly Color Fire = new Color(1f, 0.42f, 0.10f), Ice = new Color(0.25f, 0.65f, 1f), Blood = new Color(1f, 0.12f, 0.06f), Zaros = new Color(0.55f, 0.18f, 1f), Gold = new Color(1f, 0.66f, 0.25f), Green = new Color(0.25f, 1f, 0.45f);

        internal static Lamp At(float x, float y, float z, Color colour, float strength, float radius, int kind = 1) =>
            new Lamp { At = new Vector3(x, y, z), Colour = colour * strength, Radius = radius, Kind = kind, Period = 4f, Range = kind == 1 ? 0.3f : 0.35f };

        private static readonly Mood Plain = new Mood(new Color(0.32f, 0.38f, 0.50f), new Color(0.20f, 0.20f, 0.17f), new Color(1f, 0.90f, 0.72f), 1.2f);
        private static readonly Dictionary<string, Mood> Moods = new Dictionary<string, Mood>
        {
            ["duel_arena"] = new Mood(new Color(0.34f, 0.38f, 0.50f), new Color(0.28f, 0.21f, 0.13f), new Color(1f, 0.84f, 0.60f), 1.2f, 50f, -40f) { Around = 0.8f, Above = new Heaven(0xf2dfb8, 0x86bde8, 0x2468c4) },
            ["lumbridge_castle"] = new Mood(new Color(0.36f, 0.44f, 0.56f), new Color(0.20f, 0.24f, 0.15f), new Color(1f, 0.92f, 0.72f), 1.25f, 46f, -40f) { Around = 0.85f, Above = new Heaven(0xd6e6f2, 0x86b8e8, 0x2f70c8) },
            ["varrock_square"] = new Mood(new Color(0.30f, 0.33f, 0.50f), new Color(0.22f, 0.19f, 0.17f), new Color(1f, 0.74f, 0.50f), 0.95f, 38f, -48f) { Around = 0.75f, Above = new Heaven(0xf2b58a, 0xa490b8, 0x2f4480) },
            ["chaos_temple"] = new Mood(new Color(0.34f, 0.26f, 0.36f), new Color(0.26f, 0.09f, 0.09f), new Color(1f, 0.66f, 0.60f), 0.75f, 48f, -40f) { Around = 0.8f },
            ["kbd_lair"] = new Mood(new Color(0.28f, 0.29f, 0.34f), new Color(0.15f, 0.17f, 0.10f), new Color(0.95f, 0.92f, 0.82f), 0.75f, 56f, -30f) { Around = 0.6f },
            ["fight_caves"] = new Mood(new Color(0.36f, 0.25f, 0.26f), new Color(0.40f, 0.15f, 0.06f), new Color(1f, 0.74f, 0.56f), 0.95f, 54f, -30f) { Around = 0.8f },
            ["saradomin_encampment"] = new Mood(new Color(0.34f, 0.42f, 0.58f), new Color(0.30f, 0.32f, 0.38f), new Color(1f, 0.93f, 0.78f), 0.95f, 48f, -38f) { Around = 0.95f, Above = new Heaven(0xd6e2f4, 0x86b4ea, 0x2c6ac4) },
            ["crandor_dungeon"] = new Mood(new Color(0.28f, 0.21f, 0.22f), new Color(0.28f, 0.12f, 0.06f), new Color(1f, 0.76f, 0.58f), 0.8f, 54f, -34f) { Around = 0.7f },
            ["senntisten_ruins"] = new Mood(new Color(0.34f, 0.30f, 0.46f), new Color(0.20f, 0.14f, 0.26f), new Color(0.92f, 0.86f, 1f), 0.75f, 54f, -34f) { Around = 0.85f },
            ["ancient_prison"] = new Mood(new Color(0.22f, 0.29f, 0.44f), new Color(0.12f, 0.17f, 0.28f), new Color(0.74f, 0.86f, 1f), 0.5f, 52f, -34f) { Around = 0.75f },
            ["ancient_pyramid"] = new Mood(new Color(0.24f, 0.24f, 0.48f), new Color(0.24f, 0.15f, 0.14f), new Color(1f, 0.58f, 0.32f), 0.8f, 30f, -46f) { Around = 0.75f, Above = new Heaven(0xf6a765, 0xa87fa8, 0x2c3a78) },
            ["infernal_temple"] = new Mood(new Color(0.40f, 0.31f, 0.36f), new Color(0.40f, 0.16f, 0.09f), new Color(1f, 0.80f, 0.66f), 1.15f, 52f, -35f)
            {
                Around = 0.8f,
                Own = new[]
                {
                    At(-3.6f, 3.2f, 8.1f, Blood, 2.4f, 5f), At(3.6f, 3.2f, 8.1f, Blood, 2.4f, 5f), At(0f, 2.6f, 8f, Fire, 1.5f, 4.5f, 2),
                    At(-8.3f, 2.4f, 5.2f, Fire, 1.9f, 4.5f), At(8.3f, 2.4f, 5.2f, Fire, 1.9f, 4.5f), At(-8.3f, 2.4f, -1.2f, Fire, 1.9f, 4.5f), At(8.3f, 2.4f, -1.2f, Fire, 1.9f, 4.5f),
                    At(-8.3f, 2.4f, -7.6f, Fire, 1.9f, 4.5f), At(8.3f, 2.4f, -7.6f, Fire, 1.9f, 4.5f),
                    At(-11.4f, -0.9f, 3f, Fire, 2.6f, 6f, 2), At(11.4f, -0.9f, 3f, Fire, 2.6f, 6f, 2), At(-11.4f, -0.9f, -3.4f, Fire, 2.6f, 6f, 2), At(11.4f, -0.9f, -3.4f, Fire, 2.6f, 6f, 2),
                    At(-10f, -0.9f, 10.5f, Fire, 2.8f, 7f, 2), At(10f, -0.9f, 10.5f, Fire, 2.8f, 7f, 2), At(-14.5f, -0.6f, 8f, Fire, 2.6f, 6f, 2), At(14.5f, -0.6f, 8f, Fire, 2.6f, 6f, 2), At(0f, -0.6f, 16.5f, Fire, 3f, 8f, 2),
                },
            },
            ["stone_of_jas"] = new Mood(new Color(0.26f, 0.36f, 0.36f), new Color(0.12f, 0.22f, 0.18f), new Color(0.82f, 1f, 0.92f), 0.75f, 56f, -30f) { Around = 0.85f },
        };

        /// <summary>One lamp of the map, in board space.</summary>
        public struct Lamp
        {
            public Vector3 At;
            public Color Colour; // linear, strength included
            public float Radius, Period, Range;
            public int Kind; // 0 steady, 1 flickering, 2 pulsing
        }

        private static readonly int Hd = Shader.PropertyToID("_OsrsHd"), Sky = Shader.PropertyToID("_OsrsSky"), Earth = Shader.PropertyToID("_OsrsEarth"),
            Count = Shader.PropertyToID("_OsrsLampCount"), Spots = Shader.PropertyToID("_OsrsLampAt"), Colours = Shader.PropertyToID("_OsrsLampColour");

        private static BoardLights _it;
        private static int _limit = Most;

        private readonly Vector4[] _at = new Vector4[Most], _colour = new Vector4[Most];
        private Light _sun;
        private Mood _mood = Plain;
        private List<Lamp> _lamps = new List<Lamp>();

        private struct Spell { public Vector3 At; public Color Colour; public float Radius, Age, Life; }
        private readonly List<Spell> _flashes = new List<Spell>();

        /// <summary>Light that a spell or a spark throws on everything round it, for a moment.</summary>
        public static void Flash(Vector3 at, Color c, float strength, float radius, float life)
        {
            if (_it == null || _it._flashes.Count > 11) return;
            float most = Mathf.Max(0.01f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
            _it._flashes.Add(new Spell { At = at, Colour = c * (strength / most), Radius = radius, Life = life });
        }

        public static void Create(Light sun)
        {
            _it = new GameObject("Board lights").AddComponent<BoardLights>();
            _it._sun = sun;
            _it.Apply();
        }

        /// <param name="few">For slow computers: only the lamps nearest to the board.</param>
        public static void Set(bool few)
        {
            _limit = few ? 8 : Most;
            ArenaView.Lush(!few);
            BoardLife.Few = few;
            if (_it != null) _it.Apply();
        }

        /// <param name="lamps">Nearest to the board first.</param>
        public static void Show(string board, List<Lamp> lamps)
        {
            if (_it == null) return;
            _it._mood = Moods.TryGetValue(board, out var mood) ? mood : Plain;
            RenderSettings.skybox = _it._mood.Above?.Paint;
            _it._lamps = new List<Lamp>(_it._mood.Own);
            if (lamps != null) _it._lamps.AddRange(lamps);
            _it.Apply();
        }

        /// <summary>Plain light while a portrait is taken: shop pictures must not change with the board.</summary>
        public static void ForPortrait(bool on)
        {
            if (_it != null) _it.Use(!on);
        }

        private void Apply() { Use(true); Update(); }

        private void Use(bool hd)
        {
            Shader.SetGlobalFloat(Hd, hd ? 1f : 0f);
            Shader.SetGlobalColor(Sky, _mood.Sky.gamma); // SetGlobalColor makes it linear again
            Shader.SetGlobalColor(Earth, _mood.Earth.gamma);
            Shader.SetGlobalVector("_OsrsPaint", new Vector4(_mood.Paint.r, _mood.Paint.g, _mood.Paint.b, _mood.Around));
            if (_sun == null) return;
            _sun.color = hd ? _mood.Sun.gamma : Color.white;
            _sun.intensity = hd ? _mood.Strength : 1.2f;
            _sun.transform.rotation = Quaternion.Euler(hd ? _mood.Height : 50f, hd ? _mood.From : -30f, 0);
        }

        private void Update()
        {
            float t = Time.time;
            int first = 0;
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                var f = _flashes[i];
                f.Age += Time.deltaTime;
                if (f.Age >= f.Life) { _flashes.RemoveAt(i); continue; }
                _flashes[i] = f;
                if (first >= 6) continue;
                float left = 1f - f.Age / f.Life;
                _at[first] = new Vector4(f.At.x, f.At.y, f.At.z, f.Radius);
                _colour[first++] = f.Colour * (left * left);
            }
            int n = Mathf.Min(_limit, _lamps.Count + first);
            for (int i = first; i < n; i++)
            {
                var l = _lamps[i - first];
                float by = 1f;
                if (l.Kind == 1) by = 1f - l.Range * Mathf.PerlinNoise(t * 4.5f, i * 7.3f);
                else if (l.Kind == 2) by = 1f - l.Range * (0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI / Mathf.Max(0.2f, l.Period) + i));
                _at[i] = new Vector4(l.At.x, l.At.y, l.At.z, l.Radius);
                _colour[i] = l.Colour * by;
            }
            Shader.SetGlobalFloat(Count, n);
            Shader.SetGlobalVectorArray(Spots, _at);
            Shader.SetGlobalVectorArray(Colours, _colour);
        }
    }
}
