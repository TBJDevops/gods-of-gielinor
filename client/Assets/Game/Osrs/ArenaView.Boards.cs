using System;
using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// The boards of the game, each laid out by hand with the Kit (docs/06). Units stand on x -6 to 6, z -8.6 (bench) to 6.2 (enemy's back row).
    /// Free to dress: z 7 to 11 behind the enemies (the round timer hides the middle of the top), and the sides from x 8.5 to 14.
    /// </summary>
    public sealed partial class ArenaView
    {
        private static readonly Rect Field = Rect.MinMaxRect(-27f, -14f, 27f, 24f);

        private GameObject Custom(string id)
        {
            Action<Kit> lay;
            switch (id)
            {
                case "duel_arena": lay = DuelArena; break;
                case "lumbridge_castle": lay = Lumbridge; break;
                case "varrock_square": lay = Varrock; break;
                case "chaos_temple": lay = ChaosTemple; break;
                case "kbd_lair": lay = DragonLair; break;
                case "fight_caves": lay = FightCave; break;
                case "saradomin_encampment": lay = SaradominTemple; break;
                case "crandor_dungeon": lay = Crandor; break;
                case "senntisten_ruins": lay = Senntisten; break;
                case "ancient_prison": lay = AncientPrison; break;
                case "ancient_pyramid": lay = Pyramid; break;
                case "stone_of_jas": lay = StoneOfJas; break;
                default: return null;
            }
            var kit = new Kit(id, transform);
            lay(kit);
            _lamps[id] = kit.Lamps;
            _shores[id] = kit.Coast;
            return kit.Root;
        }

        // ---------------- bought with points, plain to grand ----------------

        /// <summary>A sand pit between sandstone walls; also what the menu looks at.</summary>
        private static void DuelArena(Kit k)
        {
            Color sand = Rgb(0xc9a56a), pale = Rgb(0xdcc08a), stone = Rgb(0xb59a70), gap = Rgb(0x6d5638), blood = Rgb(0x8a2a1c);
            float Pit(float x, float z) => Cut(x, z, 9.5f, -10f, 8.4f, 2.6f);
            float Top(float x, float z)
            {
                float e = Pit(x, z);
                if (e > 0) return (Fbm(x * 0.5f, z * 0.8f) - 0.5f) * 0.05f;
                if (e > -1.3f) return 0.5f;
                return 0.15f + Smooth(1.3f, 9f, -e) * (0.4f + 1.1f * Fbm(x * 0.16f, z * 0.16f));
            }
            Color Look(float x, float z)
            {
                float e = Pit(x, z);
                if (e < -1.3f) return As(Stuff.Sand, Soil(x, z, sand, Dim(sand, 0.86f), 0.25f));
                if (e < 0) return Slabs(x, z, 1.5f, 1.1f, stone, Dim(stone, 0.88f), gap);
                var c = Soil(x, z, pale, sand);
                c = Paint(c, Dim(sand, 0.8f), Circle(Mathf.Sqrt(x * x + z * z), 5f, 0.09f) * 0.7f); // the ring, drawn in the sand
                c = Paint(c, blood, Smooth(0.78f, 0.86f, Noise(x * 0.9f + 4f, z * 0.9f + 2f)) * 0.4f);
                return As(Stuff.Sand, Paint(c, Dim(sand, 0.7f), Smooth(0.5f, 0f, e) * 0.6f));
            }
            k.Ground(Field, 0.14f, Top, Look, sand);
            Color Wall(float a, float b, int f)
            {
                if (f < 2 && b < 2.9f)
                {
                    float bay = Mathf.Abs(Frac(a / 5f) - 0.5f) * 5f, arch = bay * bay + Mathf.Max(0, b - 1.5f) * Mathf.Max(0, b - 1.5f);
                    if (arch < 1.5f && bay < 1.2f) return As(Stuff.None, Rgb(0x2b2118));
                    if (arch < 2.2f && bay < 1.45f) return Dim(stone, Frac(Mathf.Atan2(b - 1.5f, bay) * 2.6f) < 0.1f ? 0.7f : 1.14f);
                }
                return Plain(Stuff.Sandstone, a, b, stone);
            }
            k.Block(0, 0, 11.2f, 45f, 4.2f, 1.6f, Wall, 0, 0.05f);
            k.Block(0, 4.1f, 11.2f, 45.4f, 0.4f, 2f, (a, b, f) => Dim(stone, 1.08f), 0, 2f);
            // an open gallery on top, and a tower at each end of it
            for (int i = -11; i <= 11; i++) if (Mathf.Abs(i) != 4) k.Column(i * 1.9f, 4.45f, 11.2f, 0.17f, 1.25f, Dim(stone, 1.14f), Dim(stone, 1.02f));
            k.Block(0, 5.65f, 11.2f, 43f, 0.34f, 1.1f, (a, b, f) => Dim(stone, f == 0 && Frac(a / 0.5f) < 0.5f && b < 0.17f ? 0.72f : 1.1f), 0, 0.17f);
            foreach (int s in new[] { -1, 1 })
            {
                k.Block(s * 7.6f, 0f, 11.4f, 2.3f, 5.7f, 2.3f, (a, b, f) =>
                {
                    float off = Mathf.Abs(a - 1.15f), over = Mathf.Max(0, b - 5.05f);
                    if (f < 4 && b > 4.65f && off * off + over * over < 0.16f) return As(Stuff.None, Rgb(0x2b2118));
                    return f == 4 ? Dim(stone, 1.05f) : Plain(Stuff.Sandstone, a, b, Dim(stone, 1.05f));
                }, 0, 0.05f);
                k.Block(s * 7.6f, 5.65f, 11.4f, 2.7f, 0.3f, 2.7f, (a, b, f) => Dim(stone, 1.14f), 0, 2f);
                k.Dome(s * 7.6f, 5.95f, 11.4f, 1.05f, Rgb(0xc07a36), Rgb(0xe8c25a));
            }
            for (int i = -4; i <= 4; i++)
            {
                k.Put("portcullis", i * 5f, -0.9f, 10.32f, 0, 0.5f);
                if (i != 4) k.Column(i * 5f + 2.5f, 0.4f, 10.1f, 0.3f, 3.8f, Dim(stone, 1.12f), stone);
            }
            for (int i = -2; i <= 2; i += 2) if (i != 0) k.Put("banner_red", i * 2.5f, 0.9f, 9.75f, 0, 0.9f);
            k.Pair("knight_stone", 7.6f, 0.45f, 8.7f, 12, 0.85f, 1.15f, dye: new Color(1.12f, 0.96f, 0.74f));
            k.Pair("rack", 10.2f, 0.45f, 3.6f, 75, 0.9f);
            foreach (float z in new[] { -6.6f, -0.6f, 6.2f })
            {
                k.Pair("brazier", 10.1f, 0.45f, z, 0, 1.1f);
                k.Lamp2(9.9f, 2.2f, z, BoardLights.Fire, 1.5f, 4f);
            }
            k.Put("barrel", 11.6f, 0.2f, -8.4f, 0, 1.1f); k.Put("barrel", -14f, 0.2f, 8.6f, 40, 1f);
            k.Put("cactus", 15.2f, 0.3f, 7.4f, 20, 1.2f); k.Put("cactus", -14.2f, 0.3f, -7f, 200, 1.1f); k.Put("cactus", 14.4f, 0.3f, -6.8f, 90, 0.9f);
            k.Finish();
        }

        /// <summary>A meadow in a bend of the Lum, before the castle.</summary>
        private static void Lumbridge(Kit k)
        {
            Color grass = Rgb(0x466a2b), light = Rgb(0x658a3c), path = Rgb(0x9c8358), wall = Rgb(0x8d8a86), gap = Rgb(0x4c4a48), mud = Rgb(0x6b5636);
            float Isle(float x, float z) => Wild(Cut(x, z, 11f, -12.5f, 8f, 4f), x, z, 1.3f, 0.28f);
            float Far(float x, float z) => Wild(Mathf.Max(z - 10.6f, Mathf.Abs(x) - 15f) + Smooth(9f, 14f, Mathf.Abs(x)) * Smooth(5f, 12f, z) * 1.6f, x, z, 1.5f, 0.28f);
            k.Edge = (x, z) => Mathf.Max(Isle(x, z), Far(x, z));
            k.Deep = -0.75f; k.Bank = 1.1f;
            float Way(float x, float z) => 1.0f - Mathf.Abs(x - (Noise(z * 0.3f, 2f) - 0.5f) * 1.6f * Smooth(6f, 2f, z)) + (Noise(x * 2f, z * 2f) - 0.5f) * 0.5f;
            k.Ground(Field, 0.16f, (x, z) => Smooth(0f, 8f, Far(x, z)) * Fbm(x * 0.2f, z * 0.2f) * 1.6f * Smooth(9.5f, 5f, z), (x, z) =>
            {
                var c = Soil(x, z, grass, light, 0.3f);
                float stones = Circle(Mathf.Sqrt(x * x + z * z), 4.6f, 0.34f);
                c = Paint(c, Soil(x, z, path, Dim(path, 0.85f), 0.8f), Smooth(0f, 0.4f, Way(x, z)) * Smooth(1.5f, 4.5f, Mathf.Abs(z)) * 0.85f);
                stones *= Smooth(0.25f, 0.5f, Noise(x * 1.3f, z * 1.3f + 8f));
                float way = Smooth(0f, 0.4f, Way(x, z)) * Smooth(1.5f, 4.5f, Mathf.Abs(z));
                return As(stones > 0.5f ? Stuff.Rock : way > 0.5f ? Stuff.Dirt : Stuff.Grass, Paint(c, Cobbles(x, z, 0.62f, wall, Dim(wall, 0.85f), Rgb(0x4a5a30)), stones));
            }, mud, Stuff.Grass, Stuff.Dirt);
            k.Blades(Rect.MinMaxRect(-21f, -11f, 21f, 15f), 62f);
            k.Around(Round.Water, new Color(0.14f, 0.36f, 0.46f));

            // The castle behind its bridge: a wall with towers right across the view, closed at the sides and the back, round a keep.
            Color Wall(float a, float b, int f) => f == 4 ? Dim(wall, 0.9f) : Plain(Stuff.Blocks, a, b, wall);
            void Run(float x0, float x1, float z) // a piece of wall that looks at the river
            {
                float mid = (x0 + x1) / 2f, wide = x1 - x0;
                k.Block(mid, -0.5f, z, wide, 3.3f, 0.9f, Wall, 0, 0.5f);
                k.Block(mid, -0.5f, z - 0.1f, wide, 0.85f, 0.95f, Wall, 0, 0.5f);
                k.Block(mid, 2.62f, z - 0.1f, wide, 0.2f, 1f, (a, b, f) => Dim(wall, 0.84f), 0, 1f);
                int teeth = Mathf.RoundToInt(wide / 0.92f);
                for (int i = 0; i < teeth; i++) k.Block(x0 + (i + 0.5f) * wide / teeth, 2.8f, z - 0.42f, 0.52f, 0.5f, 0.28f, Wall, 0, 0.3f);
                for (int i = 1; i * 2.7f < wide - 1f; i++) k.Slit(x0 + i * 2.7f, 1.2f, z - 0.45f);
            }
            k.Block(0, -0.75f, 9.1f, 2.6f, 0.78f, 4f, (a, b, f) => Plain(Stuff.Blocks, a, b, wall), 0, 0.12f);
            foreach (int s in new[] { -1, 1 })
            {
                k.Block(s * 1.4f, 0, 9.1f, 0.25f, 0.5f, 4f, Wall, 0, 0.12f);
                k.Tower(s * 2.25f, 0, 12.4f, 1.0f, 4.5f, wall);
                foreach (float x in new[] { 11f, 20f, 29f }) k.Tower(s * x, 0, 12.7f, 1.35f, 4.1f, wall);
                foreach (var (from, to) in new[] { (3f, 10f), (12f, 19f), (21f, 28f) }) Run(s < 0 ? -to : from, s < 0 ? -from : to, 12.7f);
                k.Block(s * 29f, -0.5f, 22f, 0.9f, 3.3f, 18f, Wall, 0, 1f);
                k.Tower(s * 29f, 0, 31f, 1.35f, 4.1f, wall);
                k.Tower(s * 5.4f, 0, 18.4f, 1.1f, 7f, wall);
                k.Put("banner_blue", s * 2.25f, 0.9f, 11.2f, 0, 0.85f);
                k.Put("banner_blue", s * 6.4f, -0.3f, 12f, 0, 0.8f);
                k.Put("banner_blue", s * 15.4f, -0.3f, 12f, 0, 0.8f);
            }
            k.Block(0, -0.5f, 31f, 58f, 3.3f, 0.9f, Wall, 0, 1f);
            k.Block(0, -0.5f, 21f, 10.8f, 6.6f, 6f, Wall, 0, 0.5f);
            for (int i = 0; i < 11; i++) k.Block(-5f + i, 6.1f, 18.2f, 0.55f, 0.5f, 0.3f, Wall, 0, 0.3f);
            k.Block(0, 2.9f, 12.4f, 2.8f, 1.1f, 1.2f, Wall, 0, 0.2f);
            for (int i = 0; i < 3; i++) k.Block(i * 0.85f - 0.85f, 4f, 11.95f, 0.5f, 0.45f, 0.3f, Wall, 0, 0.3f);
            k.Put("portcullis", 0, 0.4f, 12.1f, 0, 0.6f);
            k.Lamp2(1.9f, 2.3f, 11.1f, BoardLights.Gold, 1.4f, 4f);

            // trees and flowers on both banks
            k.Tree(-9.2f, 5.8f, 1f, 1); k.Tree(9.6f, -3.2f, 0.85f, 2); k.Tree(8.9f, 6.6f, 0.95f, 3); k.Tree(-9.6f, -5.4f, 0.85f, 4);
            foreach (var (x, z, s) in new[] { (-16.4f, 8.5f, 1.4f), (-17.5f, 3.6f, 1.5f), (-16f, -1.2f, 1.3f), (-17f, -6f, 1.4f), (16.6f, 8f, 1.5f), (16.2f, 3f, 1.3f), (17.6f, -1f, 1.5f), (16.2f, -5.8f, 1.35f) })
                k.Tree(x, z, s * 0.95f, (int)(x * 7f + z * 3f), x < 0 ? Rgb(0x4c7a2c) : Rgb(0x5f842e));
            foreach (var (n, x, z) in new[] { ("sunflower", -9.6f, 2.4f), ("sunflower", -9.2f, 1.5f), ("daisies", -8.6f, -1.4f), ("daisies", 8.6f, 2.2f), ("daisies", 8.8f, 0.4f), ("lily", 9.6f, 4f), ("lily", 9.2f, -6.8f), ("daisies", -8.7f, -7.6f), ("daisies", 4.6f, 7.1f), ("daisies", -3.6f, 7.2f), ("sunflower", 9.7f, -0.8f), ("fern", -10f, -2.6f), ("fern", 9.9f, -5f) })
                k.Plant(n, x, z, x * 70f + z * 40f, 1.1f);
            foreach (var (x, z) in new[] { (-12.4f, 3f), (12.6f, 0.6f), (-12.2f, -6f), (12.2f, 7f), (-5.6f, 9.2f), (5f, 9.1f) }) k.Put("lilypads", x, k.Deep + 0.03f, z, x * 33f, 1.1f);
            foreach (var (x, z) in new[] { (-11f, 5f), (11.2f, -1.6f), (-11f, -3.4f), (11.1f, 4.8f), (-8f, 8.4f), (7.6f, 8.5f) }) k.Put("reeds", x, k.Deep, z, x * 20f, 1.1f);
            k.Put("boat", 12.4f, k.Deep + 0.05f, -4.4f, 25, 0.9f);
            k.Put("well", -8.7f, 0, 4f, 20, 0.8f);
            k.Finish();
        }

        /// <summary>The square between the houses, in the evening.</summary>
        private static void Varrock(Kit k)
        {
            Color a1 = Rgb(0x8b8178), b1 = Rgb(0x756c66), gap = Rgb(0x3d3733), red = Rgb(0x8f3b2c), cream = Rgb(0xb9a98c), grass = Rgb(0x55792f);
            float Garden(float x, float z) => Mathf.Min(Mathf.Min(Mathf.Abs(x) - 9.1f, 13.6f - Mathf.Abs(x)), Mathf.Min(z + 8.2f, 5.6f - z));
            k.Ground(Field, 0.1f, (x, z) => { float g = Garden(x, z); return g > 0.22f ? 0.12f : g > 0 ? 0.24f : 0; }, (x, z) =>
            {
                float g = Garden(x, z);
                if (g > 0.22f) return As(Stuff.Grass, Soil(x, z, grass, Rgb(0x6d9238)));
                if (g > 0) return Dim(cream, Frac((Mathf.Abs(x) > 13.3f || Mathf.Abs(x) < 9.4f ? z : x) / 0.9f) < 0.08f ? 0.5f : 0.85f);
                float r = Mathf.Sqrt(x * x + z * z);
                if (r > 5.6f) return Plain(Stuff.Cobble, x, z, Color.Lerp(a1, b1, 0.3f), 0.3f);
                // a compass of coloured stone in the middle
                var c = Wheel(x, z, 0, 0, 0.8f, 0.9f, Dim(cream, 0.88f), Dim(cream, 0.74f), gap, out _);
                float star = Mathf.Max(Star(x, z, 4, 4.7f, 1.2f), Star(x, z, 4, 3.3f, 1.2f, 0.7854f));
                c = Paint(c, Dim(red, 0.85f + 0.3f * Noise(x * 4f, z * 4f)), Mathf.Clamp01(star / 0.08f));
                c = Paint(c, gap, Circle(star, 0f, 0.03f) * 0.8f);
                return Paint(c, Dim(red, 0.9f), Mathf.Max(Circle(r, 5.3f, 0.16f), Circle(r, 4.85f, 0.05f)));
            }, gap);
            k.Blades(Rect.MinMaxRect(-14f, -9f, 14f, 6f), 85f);
            // Varrock is a city of grey dressed stone under dark roofs (OSRS Wiki: Varrock Square, south of the palace)
            Color grey = Rgb(0x8e8a84), ash = Rgb(0x7b7770), pale = Rgb(0x9c978e), roof = Rgb(0x5b4636), slate = Rgb(0x4e535c);
            k.House(-10.8f, 12.2f, 4.6f, 3.6f, 3.6f, 16, grey, roof, true);
            k.House(-5.3f, 13f, 4.8f, 3.9f, 3.6f, 0, pale, slate, true);
            k.House(0f, 13.5f, 4.4f, 3.4f, 3.6f, 0, ash, roof, true);
            k.House(5.3f, 13f, 4.8f, 4f, 3.6f, 0, grey, slate, true);
            k.House(10.8f, 12.2f, 4.6f, 3.5f, 3.6f, -16, pale, roof, true);
            k.House(-17.6f, 6.5f, 5f, 3.6f, 4f, 75, ash, slate, true); k.House(17.6f, 6.5f, 5f, 3.8f, 4f, -75, grey, roof, true);
            k.House(-18.2f, 0f, 5f, 3.8f, 4f, 88, grey, roof, true); k.House(18.2f, 0f, 5f, 3.5f, 4f, -88, ash, slate, true);
            k.House(-18.2f, -6.4f, 5f, 3.5f, 4f, 92, pale, roof, true); k.House(18.2f, -6.4f, 5f, 3.9f, 4f, -92, grey, slate, true);
            k.Put("fountain", 0, 0, 8.8f, 0, 1.85f); // the great fountain is what the square is known for
            k.Put("stall_fur", -5.4f, 0, 8.9f, 8, 1f); k.Put("stall_silver", -8.1f, 0, 8.3f, 20, 1f);
            k.Put("stall_books", 5.4f, 0, 8.9f, -8, 1f); k.Put("stall_food", 8.2f, 0, 8.2f, -22, 1.15f);
            foreach (float z in new[] { 6.6f, -1.3f, -9f })
            {
                foreach (int s in new[] { -1, 1 }) k.Lantern(s * 8.55f, z, 2.1f);
                k.Lamp2(8.5f, 2.4f, z, BoardLights.Gold, 2.1f, 5f);
            }
            k.Lamp2(5.3f, 1.8f, 10.4f, BoardLights.Gold, 1.6f, 4f); k.Lamp2(11f, 1.8f, 9.8f, BoardLights.Gold, 1.6f, 4f); k.Lamp2(15f, 1.8f, 2f, BoardLights.Gold, 1.3f, 5f);
            foreach (int s in new[] { -1, 1 }) { k.Tree(s * 11.4f, 3.4f, 0.92f, 20 + s); k.Tree(s * 11.5f, -4.8f, 0.9f, 30 + s); }
            k.Pair("bench", 8.5f, 0, 2.6f, 90, 0.9f);
            foreach (float z in new[] { -7f, -2.6f, -0.2f, 1.2f, 5f }) { k.Pair(z > 0 ? "flower_red" : "flower_yellow", 10f, 0.1f, z, z * 60, 1f); k.Pair("daisies", 12.6f, 0.1f, z + 0.5f, z * 90, 1.1f); }
            k.Pair("knight_stone", 3.1f, 0, 8.4f, 0, 0.72f, 1.2f);
            k.Finish();
        }

        /// <summary>A broken circle of black stone in a lake of blood.</summary>
        private static void ChaosTemple(Kit k)
        {
            Color a1 = Rgb(0x57505a), b1 = Rgb(0x453f49), gap = Rgb(0x1a1418), glow = new Color(1f, 0.10f, 0.05f);
            k.Edge = (x, z) =>
            {
                float main = Wild(Mathf.Max(Disc(x, z, 0, -1.2f, 10.9f), Cut(x, z, 4.6f, 4f, 13f, 1f)), x, z, 0.5f, 0.9f);
                float bits = Mathf.Max(Mathf.Max(Disc(x, z, -13.6f, 5.6f, 1.9f), Disc(x, z, 13.8f, 4.6f, 2.1f)), Mathf.Max(Disc(x, z, -13.2f, -4.4f, 1.5f), Disc(x, z, 13f, -5.4f, 1.6f)));
                return Mathf.Max(main, Mathf.Max(Wild(bits, x, z, 0.5f, 0.9f), Wild(Mathf.Max(Disc(x, z, -8.6f, 12f, 2.2f), Disc(x, z, 8.8f, 12f, 2.3f)), x, z, 0.5f, 0.9f)));
            };
            k.Deep = -1.1f; k.Bank = 0.35f;
            float Step(float x, float z) { float d = Cut(x, z, 4f, 7.2f, 14f, 0.8f); return d > 0.5f ? 0.5f : d > 0 ? 0.25f : 0; }
            k.Ground(Rect.MinMaxRect(-17f, -13f, 17f, 16f), 0.1f, Step, (x, z) =>
            {
                float r = Mathf.Sqrt(x * x + z * z);
                var c = Wheel(x, z, 0, 0, 1.45f, 1.9f, a1, b1, gap, out _);
                c = Paint(c, gap, Smooth(0.10f, 0.02f, Cells(x * 0.33f + 5f, z * 0.33f, out _)) * 0.9f); // cracks
                // the sign: arrows out of a ring, burning
                float a = Mathf.Atan2(x, z), spoke = Frac(a / 6.2832f * 8f + 0.5f) - 0.5f, off = Mathf.Abs(spoke) * 6.2832f / 8f * r;
                float line = Mathf.Max(0.085f - Mathf.Abs(r - 3.1f), r > 1.1f && r < 4.5f ? 0.07f - off : -1f);
                line = Mathf.Max(line, Mathf.Min(0.42f - off - (r - 4.2f) * 0.55f, r - 4.2f)); // heads
                line = Mathf.Max(line, 0.06f - Mathf.Abs(r - 1.1f));
                if (line > 0 && Noise(x * 2.1f, z * 2.1f) > 0.2f) return Shine(Dim(glow, 0.75f));
                return Paint(c, Rgb(0x6a1410), Smooth(-0.35f, 0f, line) * 0.6f + Smooth(0.74f, 0.84f, Noise(x * 0.8f, z * 0.8f + 7f)) * 0.5f);
            }, Rgb(0x2c1c20));
            k.Around(Round.Water, new Color(0.50f, 0.005f, 0.01f));
            k.Put("chaos_altar", 0, 0.45f, 9.4f, 0, 1.15f, 1.3f, 'h');
            k.Pair("blood_fountain", 3.2f, 0.2f, 8f, -14, 0.8f, 1.25f, 'h');
            k.Pair("cursed_stones", 8.6f, 0, 6.6f, -24, 0.95f, 1.35f, 'h');
            k.Pair("cursed_stones", 13.4f, -0.1f, 4.9f, 10, 0.85f, 1.35f, 'h'); k.Pair("cursed_stones", 8.8f, -0.1f, 12f, 0, 1.2f, 1.35f, 'h');
            foreach (var (z, b) in new[] { (3.4f, 0.75f), (-0.6f, 1f), (-4.8f, 0.5f) })
            {
                k.Column(-9.7f + Mathf.Abs(z + 1f) * 0.12f, -0.05f, z, 0.42f, 3.4f, Rgb(0x5e5560), Rgb(0x4c4450), b);
                k.Column(9.7f - Mathf.Abs(z + 1f) * 0.12f, -0.05f, z + 0.5f, 0.42f, 3.4f, Rgb(0x5e5560), Rgb(0x4c4450), 1.35f - b > 1f ? 1f : 1.2f - b * 0.5f);
            }
            k.Pair("red_brazier", 8.9f, 0, -6.8f, 0, 0.85f); k.Pair("red_brazier", 5.6f, 0, 8f, 0, 0.85f);
            k.Lamp2(8.9f, 2.4f, -6.8f, BoardLights.Blood, 2.6f, 5.5f); k.Lamp2(5.6f, 2.4f, 8f, BoardLights.Blood, 2.6f, 5.5f);
            k.Lamp(0, 1f, 0, BoardLights.Blood, 1.3f, 6.5f, 2); k.Lamp(0, 2.4f, 8.4f, BoardLights.Blood, 2.2f, 5f, 2);
            k.Lamp2(13.2f, 1.8f, 5f, BoardLights.Blood, 2.4f, 6f, 2); k.Lamp2(13f, 1.5f, -5f, BoardLights.Blood, 2f, 6f, 2);
            k.Put("dead_tree", -13.3f, -0.1f, -4.4f, 30, 1.1f); k.Put("dead_tree", 13f, -0.1f, -5.4f, 130, 1.15f); k.Put("dead_tree", 9.2f, 0, 2f, 70, 0.8f);
            k.Put("grave", -8.7f, 0, 1.4f, 60, 0.7f, 1.2f);
            k.Finish(Rect.MinMaxRect(-16f, -13f, 16f, 15f), 10f);
        }

        /// <summary>The King Black Dragon's cave: a hoard, pools of poison, and its owner awake.</summary>
        private static void DragonLair(Kit k)
        {
            Color a1 = Rgb(0x5f564c), b1 = Rgb(0x484039), dark = Rgb(0x1f1a18), gold = Rgb(0xd9a52c);
            float Pools(float x, float z) => Mathf.Max(Mathf.Max(Disc(x, z, -11.8f, 0.2f, 2.5f), Disc(x, z, 12f, -3.2f, 2.7f)), Mathf.Max(Disc(x, z, 11.2f, 4.2f, 1.6f), Disc(x, z, -11.2f, -6.4f, 1.8f)));
            float Rim(float x, float z) => Mathf.Max(Mathf.Abs(x) - 14.2f, z - 12.2f) + (Fbm(x * 0.5f, z * 0.5f) - 0.5f) * 3f;
            k.Edge = (x, z) => -Wild(Pools(x, z), x, z, 0.8f, 0.7f);
            k.Deep = -0.45f; k.Bank = 0.8f;
            float Hoard(float x, float z) => Mathf.Max(0, 1f - Mathf.Sqrt((x - 6.6f) * (x - 6.6f) + (z - 10.2f) * (z - 10.2f) * 1.8f) / 4.2f);
            k.Ground(Field, 0.15f, (x, z) =>
            {
                float rock = Cells(x * 0.8f, z * 0.8f, out float id);
                float ledge = Smooth(0.4f, 0f, Mathf.Abs(Mathf.Clamp(-Disc(x, z, -6.4f, 10.6f, 3.6f), 0f, 0.4f))) * 0.45f;
                return Smooth(0f, 5f, Rim(x, z)) * (5f + id * 1.4f) + Mathf.Max(ledge, Hoard(x, z) * 1.7f) + Smooth(0f, 0.5f, rock) * 0.05f * Smooth(7.5f, 9f, Mathf.Max(Mathf.Abs(x), z));
            }, (x, z) =>
            {
                float g = Hoard(x, z);
                if (g > 0.12f + 0.25f * (Noise(x * 2f, z * 2f) - 0.5f)) return As(Stuff.None, Dim(gold, 0.6f + 0.6f * Hash(Mathf.FloorToInt(x * 7f), Mathf.FloorToInt(z * 7f))));
                float crack = Cells(x * 0.8f, z * 0.8f, out float id);
                var c = Paint(Soil(x, z, a1, b1), dark, Smooth(0.16f, 0.02f, crack) * 0.7f);
                c = Paint(c, Dim(a1, 1.15f), (id - 0.6f) * 0.6f);
                float coin = Hash(Mathf.FloorToInt(x * 6f), Mathf.FloorToInt(z * 6f));
                if (coin > 0.9983f) return gold;
                _dent = Smooth(0.16f, 0.02f, crack) * 0.8f;
                return As(Stuff.Cliff, Paint(c, Rgb(0x35581f), Smooth(1.3f, 0f, k.Edge(x, z)) * 0.8f));
            }, Rgb(0x2c4a1c));
            k.Around(Round.Water, new Color(0.16f, 0.62f, 0.06f));
            k.Watcher("king_black_dragon", -6.4f, 0.4f, 8.9f, -20, 1.35f);
            foreach (var (x, z, s, t) in new[] { (5.4f, 8.6f, 0.8f, 10f), (8.2f, 9.4f, 1f, 70f), (6.7f, 11f, 1.2f, 160f) }) k.Put("coins", x, Hoard(x, z) * 1.6f - 0.1f, z, t, s);
            k.Put("chest", 6.6f, 0.85f, 9.2f, -12, 0.75f); k.Put("chest", 9.3f, 0.2f, 7.6f, -40, 0.6f); k.Put("gold_pile", 4.2f, 0, 7.7f, 20, 0.9f); k.Put("gold_pile", 8.1f, 0, 7f, -20, 0.8f);
            k.Put("dragon_skull", -9f, 0, 5.6f, 40, 2.3f, 0.95f); k.Put("dragon_skull", 9.1f, 0, 1.4f, -60, 1.5f, 0.9f);
            k.Put("skeleton", -8.6f, 0, -3.6f, 50, 1.1f, 1.5f); k.Put("skeleton", 8.9f, 0, -6.8f, -60, 1.1f, 1.5f);
            k.Pair("spires", 12.8f, -0.1f, 8f, 50, 1.9f, 1.5f); k.Put("spires", -13.7f, 0, 3.6f, 120, 1.8f, 1.5f); k.Put("spires", 14.2f, 0, 1f, 10, 1.7f, 1.5f); k.Put("spires", -13.6f, 0, -3.4f, 200, 1.6f, 1.5f);
            k.Put("crystal_green", -13.2f, 0.1f, 5.8f, 0, 1.2f, 0.95f); k.Put("crystal_green", 14f, 0.1f, -0.6f, 60, 1.1f, 0.95f); k.Put("crystal_green", 9.6f, -0.1f, -1f, 0, 0.6f, 0.95f);
            k.Put("green_brazier", -2.6f, 0, 8f, 0, 0.62f); k.Put("white_brazier", 2.4f, 0, 8f, 0, 0.56f);
            k.Put("green_brazier", -9.1f, 0, 2.9f, 0, 0.6f); k.Put("red_brazier", 8.9f, 0, 4.4f, 0, 0.9f);
            k.Lamp(-2.6f, 1.9f, 7.8f, BoardLights.Green, 2f, 5f); k.Lamp(2.4f, 1.9f, 7.8f, new Color(0.6f, 0.6f, 1f), 1.8f, 5f); k.Lamp(-9.1f, 1.8f, 2.9f, BoardLights.Green, 1.8f, 4.5f); k.Lamp(8.9f, 2f, 4.4f, BoardLights.Blood, 2f, 5f);
            foreach (var (x, z) in new[] { (-11.8f, 0.2f), (12f, -3.2f), (11.2f, 4.4f), (-11.2f, -6.4f) }) k.Lamp(x, 0.9f, z, BoardLights.Green, 2.2f, 5.5f, 2);
            k.Lamp(6.4f, 3f, 8.6f, BoardLights.Gold, 2.4f, 6f); k.Lamp(-5.4f, 3.2f, 6.9f, BoardLights.Fire, 4.5f, 7f);
            k.Finish(Rect.MinMaxRect(-15f, -11f, 15f, 14f), 7f);
        }

        /// <summary>A disc of obsidian in the fires of Mor Ul Rek. Jad is waiting.</summary>
        private static void FightCave(Kit k)
        {
            Color a1 = Rgb(0x4a3a38), b1 = Rgb(0x352a2b), gap = Rgb(0x170f0f), hot = new Color(1f, 0.36f, 0.05f);
            float Main(float x, float z) => Mathf.Max(Disc(x, z, 0, -1.1f, 10.8f), Cut(x, z, 9.6f, 5f, 13.4f, 2.4f));
            k.Edge = (x, z) => Mathf.Max(Wild(Main(x, z), x, z, 0.22f, 1.2f), Wild(Mathf.Max(Disc(x, z, -14.6f, -1.4f, 2.3f), Disc(x, z, 14.6f, -1.4f, 2.3f)), x, z, 0.4f, 0.8f));
            k.Deep = -1.2f; k.Bank = 0.4f;
            float Up(float x, float z) { float d = Cut(x, z, 8.6f, 7.5f, 16f, 1.4f); return d > 0.55f ? 0.6f : d > 0 ? 0.3f : 0; }
            k.Ground(Rect.MinMaxRect(-18f, -13f, 18f, 16f), 0.1f, Up, (x, z) =>
            {
                float r = Mathf.Sqrt(x * x + z * z);
                var c = Wheel(x, z, 0, 0, 1.55f, 2.2f, a1, b1, gap, out float seam);
                int ring = Mathf.FloorToInt(r / 1.55f);
                // fire runs in the seams of the middle rings and dies out further away
                if (seam < 0.045f && (ring == 2 || ring == 3) && Noise(x * 0.8f, z * 0.8f) > 0.3f) return Shine(Dim(hot, 0.5f + 0.5f * Noise(x * 1.5f + 3f, z * 1.5f)));
                if (r < 1.5f && r > 0.5f && Star(x, z, 6, 1.35f, 0.75f) > 0) return Shine(Dim(hot, 0.7f));
                float a = Mathf.Atan2(z, x) / 6.2832f + 0.5f, u = a * 48f, v = (r - 4.75f) / 0.2f; // glyphs all round
                if (r > 4.95f && r < 5.75f && Frac(u) > 0.2f && Frac(u) < 0.8f && Hash(Mathf.FloorToInt(u) * 5 + Mathf.FloorToInt(Frac(u) * 5f), Mathf.FloorToInt(v)) > 0.5f) return Shine(Dim(hot, 0.8f));
                if (r > 4.8f && r < 5.9f) return Dim(b1, 0.85f);
                return Paint(c, Rgb(0x6a2410), Smooth(1.2f, 0f, k.Edge(x, z)) * 0.7f);
            }, Rgb(0x5a2410));
            k.Around(Round.Lava, Color.red, 0.3f);
            k.Watcher("tztok_jad", 5.6f, 0.55f, 9.7f, 18, 0.9f);
            k.Put("tzhaar_furnace", -5.6f, 0.55f, 10.6f, 180 - 14, 1.15f, 1.3f, 'h');
            k.Pair("tzhaar_statue", 2.9f, 0.55f, 8.8f, 0, 0.8f, 1.1f, 'h');
            k.Pair("glyph_stones", 9.3f, 0, 4.6f, -50, 0.9f); k.Pair("glyph_stones", 9.6f, 0, -4.2f, -70, 0.8f);
            k.Pair("magma_rock", 14.6f, -0.3f, 7.2f, 40, 0.75f, 1.1f, 'h'); k.Pair("magma_rock_small", 14.5f, -0.2f, -1.6f, 130, 1.1f, 1.1f, 'h'); k.Pair("magma_rock_small", 12.2f, -1.4f, 3.2f, 20, 0.9f, 1.1f, 'h'); k.Pair("magma_rock_small", 12f, -1.4f, -7.6f, 80, 1f, 1.1f, 'h');
            k.Pair("lava_rock", 11.4f, -1.3f, 11.6f, 30, 1.2f, 1, 'h'); k.Pair("volcano", 17.6f, -1.3f, 3f, 60, 1.6f);
            k.Lamp2(2.9f, 2.4f, 8.4f, BoardLights.Fire, 2.2f, 5f); k.Lamp(-5.4f, 1.8f, 8.6f, BoardLights.Fire, 3f, 5f); k.Lamp(5.2f, 3.2f, 7f, BoardLights.Fire, 3.4f, 6f);
            k.Lamp(0, 0.8f, 0, BoardLights.Fire, 1.5f, 7f, 2);
            foreach (float z in new[] { 8f, 3f, -2f, -7.4f }) k.Lamp2(11.8f, -0.5f, z, BoardLights.Fire, 2.6f, 6f, 2);
            k.Lamp2(16f, 0.4f, 6f, BoardLights.Fire, 2.6f, 7f, 2); k.Lamp2(16f, 0.4f, -4f, BoardLights.Fire, 2.4f, 7f, 2);
            k.Finish(Rect.MinMaxRect(-16f, -12f, 16f, 15f), 10f);
        }

        /// <summary>White marble and gold above the clouds.</summary>
        private static void SaradominTemple(Kit k)
        {
            Color white = Rgb(0xd8d6d4), grey = Rgb(0xbcbdc4), gap = Rgb(0x8d8c92), gold = Rgb(0xd8a83a), blue = Rgb(0x2f5fae), deep = Rgb(0x1f3f86);
            float Main(float x, float z) => Mathf.Max(Cut(x, z, 9.4f, -10f, 7.8f, 2.2f), Mathf.Max(Disc(x, z, 0, 9.4f, 6.4f), Mathf.Max(Disc(x, z, -9.4f, -1f, 3f), Disc(x, z, 9.4f, -1f, 3f))));
            float Isles(float x, float z) => Mathf.Max(Mathf.Max(Disc(x, z, -15.4f, 6.6f, 2f), Disc(x, z, 15.4f, 6.6f, 2f)), Mathf.Max(Disc(x, z, -16.2f, -5.4f, 1.6f), Disc(x, z, 16.2f, -5.4f, 1.6f)));
            k.Edge = (x, z) => Mathf.Max(Main(x, z), Wild(Isles(x, z), x, z, 0.4f, 0.9f));
            k.Deep = -2.1f; k.Bank = 0.7f;
            float Stairs(float x, float z) { float d = Disc(x, z, 0, 10f, 3.9f); return d > 0.8f ? 0.75f : d > 0.4f ? 0.5f : d > 0 ? 0.25f : 0; }
            k.Ground(Rect.MinMaxRect(-19f, -12f, 19f, 17f), 0.09f, (x, z) => (Main(x, z) < 0.16f && Main(x, z) > 0 ? 0.1f : 0), (x, z) =>
            {
                float e = Main(x, z), r = Mathf.Sqrt(x * x + z * z);
                if (e < 0) return e < -0.8f && Isles(x, z) > -0.8f ? As(Stuff.Grass, Soil(x, z, Rgb(0x6d8a4a), Rgb(0x83a058), 0.8f)) : grey;
                if (e < 0.16f) return Dim(gold, 0.9f + 0.2f * Noise(x * 3f, z * 3f));
                if (e < 0.85f) return Dim(white, 0.9f + 0.1f * Noise(x * 2f, z * 2f));
                if (e < 0.95f) return gold;
                if (Stairs(x, z) > 0) return Paint(Dim(white, 0.96f), gold, Circle(Disc(x, z, 0, 10f, 3.9f), 0.06f, 0.05f) + Circle(Disc(x, z, 0, 10f, 3.9f), 0.86f, 0.05f));
                if (r < 5.7f)
                {
                    // his star, in blue and gold
                    var c = Wheel(x, z, 0, 0, 0.95f, 1.2f, white, grey, gap, out _);
                    float star = Star(x, z, 4, 5f, 1.15f), small = Star(x, z, 4, 2.7f, 1.15f, 0.7854f);
                    c = Paint(c, Dim(blue, 0.9f + 0.25f * Noise(x * 3f, z * 3f)), Mathf.Clamp01(Circle(r, 4.1f, 0.42f)));
                    c = Paint(c, deep, Mathf.Clamp01(small / 0.06f));
                    c = Paint(c, Frac((Mathf.Atan2(x, z) / 6.2832f + 1f) * 4f) < 0.5f ? gold : Dim(gold, 0.82f), Mathf.Clamp01(star / 0.05f));
                    return Paint(c, gold, Mathf.Max(Circle(r, 5.5f, 0.1f), Mathf.Max(Circle(r, 4.55f, 0.04f), Circle(r, 3.65f, 0.04f)) * (star > 0 ? 0 : 1)));
                }
                int tile = (Mathf.FloorToInt(x / 1.5f + 50.5f) + Mathf.FloorToInt(z / 1.5f + 50.5f)) & 1;
                float u = Mathf.Abs(Frac(x / 1.5f + 0.5f) - 0.5f) * 1.5f, v = Mathf.Abs(Frac(z / 1.5f + 0.5f) - 0.5f) * 1.5f;
                var m = Dim(tile == 0 ? white : grey, 0.93f + 0.12f * Fbm(x * 1.4f, z * 1.4f));
                m = Paint(m, Dim(grey, 0.9f), Smooth(0.06f, 0f, Mathf.Abs(Fbm(x * 0.7f, z * 1.1f) - 0.5f)) * 0.35f); // veins
                return Paint(m, gap, Smooth(0.715f, 0.745f, Mathf.Max(u, v)) * 0.8f);
            }, Rgb(0xa9a7a6), Stuff.Marble);
            k.Blades(Rect.MinMaxRect(-18f, -7.5f, 18f, 9f), 70f);
            k.Steps(0, 10f, 0.25f, white, Stuff.Marble, 3.9f, 3.5f, 3.1f);
            k.Around(Round.Clouds, Color.white, 0.4f);
            k.Put("saradomin_altar", 0, 0.7f, 10.4f, 0, 0.95f, 1.15f);
            k.Pair("saradomin", 5.2f, 0, 8.6f, -16, 1.05f, 1.2f);
            k.Pair("gold_lion", 2.9f, 0, 7.5f, 0, 0.62f, 1.1f);
            foreach (float z in new[] { 5.9f, 2.7f, -4.7f, -8f }) foreach (int s in new[] { -1, 1 }) k.Column(s * 8.75f, -0.05f, z, 0.36f, 3.3f, Rgb(0xe2e0dc), Rgb(0xdcb45a), of: Stuff.Marble);
            k.Pair("unicorn", 10.4f, 0, 0.7f, -70, 0.8f, 1.15f);
            k.Put("blue_brazier_l", -10.3f, 0, -2f, -60, 0.8f, 1.2f); k.Put("blue_brazier_r", 10.3f, 0, -2f, 60, 0.8f, 1.2f);
            k.Pair("banner_blue", 8.1f, 0, 7.4f, 0, 0.95f, 1.5f);
            foreach (int s in new[] { -1, 1 }) { k.Column(s * 15.4f, -0.05f, 6.6f, 0.4f, 3.6f, Rgb(0xe2e0dc), Rgb(0xdcb45a), s < 0 ? 0.7f : 1f, Stuff.Marble); k.Column(s * 16.2f, -0.05f, -5.4f, 0.36f, 3f, Rgb(0xe2e0dc), Rgb(0xdcb45a), s < 0 ? 1f : 0.6f, Stuff.Marble); }
            foreach (int s in new[] { -1, 1 }) k.Tree(s * 14.6f, 7.6f, 0.65f, 40 + s, Rgb(0x6d9a3c));
            k.Lamp2(10.3f, 2.4f, -2f, BoardLights.Ice, 1.5f, 5f); k.Lamp(0, 2.6f, 8.6f, BoardLights.Gold, 1.2f, 5f, 2); k.Lamp2(5.2f, 2.8f, 7.4f, BoardLights.Gold, 0.8f, 4f, 2);
            k.Finish();
        }

        // ---------------- won in the campaign ----------------

        /// <summary>Elvarg's lair: rivers of lava under the volcano, and the ship that never left.</summary>
        private static void Crandor(Kit k)
        {
            Color a1 = Rgb(0x6b4f3c), b1 = Rgb(0x4d382d), ash = Rgb(0x3a322f), dark = Rgb(0x1e1512);
            float Left(float z) => -11.2f + Mathf.Sin(z * 0.42f) * 1.1f;
            float Right(float z) => 11f + Mathf.Sin(z * 0.36f + 1.6f) * 1.2f;
            float River(float x, float z) => Mathf.Max(1.25f - Mathf.Abs(x - Left(z)), 1.35f - Mathf.Abs(x - Right(z)));
            k.Edge = (x, z) => -Wild(River(x, z), x, z, 0.45f, 0.9f);
            k.Deep = -0.6f; k.Bank = 0.5f;
            k.Ground(Field, 0.14f, (x, z) =>
            {
                float rim = Mathf.Max(Mathf.Abs(x) - 14f, z - 12.6f) + (Fbm(x * 0.4f, z * 0.4f) - 0.5f) * 3f;
                float ledge = Mathf.Max(Disc(x, z, 6.2f, 11f, 3.4f), Disc(x, z, -5.8f, 11.6f, 3.4f));
                return Smooth(0f, 5f, rim) * 5f + Smooth(0f, 0.5f, ledge) * 0.4f + (Fbm(x, z) - 0.5f) * 0.5f * Smooth(7.6f, 10f, Mathf.Max(Mathf.Abs(x), z));
            }, (x, z) =>
            {
                float crack = Cells(x * 0.62f, z * 0.62f, out float id), near = Smooth(1.6f, 0f, k.Edge(x, z));
                var c = Paint(Soil(x, z, a1, b1, 0.5f), ash, Smooth(0.5f, 0.75f, Fbm(x * 0.3f + 8f, z * 0.3f)) * 0.9f);
                c = Dim(c, 0.85f + 0.3f * id);
                float seam = Smooth(0.12f, 0.02f, crack);
                if (crack < 0.05f && near > 0.05f && Noise(x * 0.45f + 2f, z * 0.45f) > 0.45f) return Shine(new Color(0.95f, 0.26f, 0.03f));
                c = Paint(c, dark, seam * 0.75f);
                _dent = seam * 0.8f;
                return Paint(c, Rgb(0x7a2a10), near * 0.7f);
            }, Rgb(0x6a2410), Stuff.Cliff);
            k.Around(Round.Lava, Color.red, 0.3f);
            k.Watcher("camp_elvarg", 6f, 0.35f, 8.8f, 20, 1.7f);
            k.Put("volcano", -6f, 0.3f, 10.8f, 20, 2.1f, 1.2f);
            k.Put("wreck", -9.2f, -0.05f, 6f, 60, 1.3f, 1.1f); k.Put("barrel", -8.2f, 0, 3.9f, 0, 1f); k.Put("anchor", -8.5f, 0, 1.7f, 70, 0.8f); k.Put("wreck", 13.9f, 0, 4.6f, 200, 1.1f);
            k.Put("dragon_skull", 8.9f, 0, 5.2f, -50, 1.7f, 0.9f); k.Put("skeleton", 8.7f, 0, -2f, -70, 1.1f, 1.5f); k.Put("skeleton", -8.6f, 0, -5.6f, 60, 1.1f, 1.5f); k.Put("skeleton", 2.6f, 0, 7.6f, 10, 1f, 1.5f);
            k.Put("chest", -2.7f, 0, 8f, 12, 0.55f); k.Put("gold_pile", -1f, 0, 7.6f, 0, 0.6f);
            k.Put("spires", -13.6f, 0, 8.4f, 30, 1.9f, 1.5f); k.Put("spires", 13.6f, 0, 9f, 100, 2f, 1.5f); k.Put("spires", -14f, 0, 0f, 60, 1.7f, 1.5f); k.Put("spires", 14f, 0, -3.6f, 10, 1.8f, 1.5f); k.Put("spires", 9f, 0, -7.4f, 10, 0.9f, 1.5f);
            k.Pair("magma_rock_small", 13.6f, 0, -7.4f, 30, 0.9f, 1f, 'h');
            foreach (float z in new[] { 8.6f, 4.4f, 0.2f, -4f, -8f }) { k.Lamp(Left(z), 0.6f, z, BoardLights.Fire, 2.5f, 5.5f, 2); k.Lamp(Right(z), 0.6f, z, BoardLights.Fire, 2.5f, 5.5f, 2); }
            k.Lamp(-5.6f, 2.6f, 9f, BoardLights.Fire, 2.8f, 6f); k.Lamp(5.4f, 3.4f, 7.4f, BoardLights.Fire, 3.6f, 6f); k.Lamp(0, 2.6f, 7.4f, BoardLights.Fire, 1.4f, 5f);
            k.Finish(Rect.MinMaxRect(-15f, -11f, 15f, 14f), 7f);
        }

        /// <summary>The throne room of Senntisten, drifting in the dark.</summary>
        private static void Senntisten(Kit k)
        {
            Color a1 = Rgb(0x5b5160), b1 = Rgb(0x4a4250), gap = Rgb(0x1e1924), gold = Rgb(0xc79a34), cloth = Rgb(0x54247a), zaros = new Color(0.62f, 0.22f, 1f);
            float Main(float x, float z) => Mathf.Max(Cut(x, z, 9.6f, -10f, 13.2f, 1.6f), -99f);
            k.Edge = (x, z) => Mathf.Max(Main(x, z), Wild(Mathf.Max(Mathf.Max(Disc(x, z, -14f, 5f, 1.6f), Disc(x, z, 14.2f, 3.4f, 1.8f)), Mathf.Max(Disc(x, z, -14.4f, -4.6f, 1.9f), Disc(x, z, 14f, -6f, 1.5f))), x, z, 0.5f, 0.9f));
            k.Deep = -4f; k.Bank = 0.8f;
            float Stairs(float x, float z) { float d = Cut(x, z, 4.6f, 7.2f, 15f, 0.9f); return d > 0.9f ? 0.75f : d > 0.45f ? 0.5f : d > 0 ? 0.25f : 0; }
            k.Ground(Rect.MinMaxRect(-17f, -12f, 17f, 15f), 0.09f, Stairs, (x, z) =>
            {
                float e = Main(x, z), r = Mathf.Sqrt(x * x + z * z), ax = Mathf.Abs(x);
                if (e < 0) return Slabs(x, z, 1.2f, 0.9f, a1, b1, gap);
                if (e < 0.5f) return Dim(b1, 0.8f);
                if (e < 0.62f) return gold;
                float line = Mathf.Max(0.075f - Mathf.Abs(r - 4.5f), 0.05f - Mathf.Abs(r - 3.4f));
                float spoke = Mathf.Abs(Frac(Mathf.Atan2(x, z) / 6.2832f * 8f + 0.5f) - 0.5f) * 6.2832f / 8f * r;
                line = Mathf.Max(line, r < 3.4f && r > 0.9f ? 0.06f - spoke : -1f);
                line = Mathf.Max(line, r > 3.4f && r < 4.5f ? Mathf.Min(0.26f - spoke * 1.4f, (4.35f - r) * 0.4f - spoke * 0.9f) : -1f);
                line = Mathf.Max(line, 0.06f - Mathf.Abs(r - 0.9f));
                if (line > 0) return Shine(Dim(zaros, 0.85f));
                if (ax < 1.55f && (r > 4.9f || r < 0)) return As(Stuff.None, ax > 1.35f ? gold : ax > 1.22f ? Dim(cloth, 0.7f) : Dim(cloth, 0.9f + 0.25f * Noise(x * 6f, z * 2f)));
                if (ax < 1.7f && r > 4.9f) return gap;
                return Paint(Slabs(x, z, 1.7f, 1.7f, a1, b1, gap, 0.3f, 0f), cloth, Smooth(-0.5f, 0f, line) * 0.6f);
            }, Rgb(0x2a2233));
            k.Around(Round.Void, new Color(0.36f, 0.12f, 0.62f), 1f);
            k.Put("zaros_throne", 0, 0.7f, 10.2f, 0, 0.82f, 1.2f);
            foreach (int s in new[] { -1, 1 })
            {
                k.Put("zaros_window", s * 5.6f, -0.1f, 12.6f, 0, 0.56f, 1.35f, 'c');
                k.Put("zaros_window", s * 8.4f, -0.1f, 12.1f, s * 12, 0.5f, 1.35f, 'c');
                k.Put("gothic_pillar", s * 4f, 0.2f, 12f, 0, 0.6f, 1.3f);
                foreach (float z in new[] { 6.2f, 1.6f, -3f, -7.6f }) k.Put("gothic_pillar", s * 8.75f, -0.05f, z, 0, 0.5f, 1.35f);
                k.Put("mourner", s * 6.4f, 0, 8.6f, s * -14, 0.72f, 1.5f);
                k.Put("gothic_pillar", s * 14.1f, -0.1f, 4.2f, 20, 0.5f, 1.2f); k.Put("mourner", s * 14.2f, -0.1f, -5.2f, s * -40, 0.7f, 1.4f);
            }
            k.Pair("zaros_altar", 3.2f, 0.2f, 8.3f, -10, 0.8f, 1.3f);
            k.Pair("shadow_crystal", 8.7f, 0, 3.9f, 0, 0.5f, 1.2f, 'c'); k.Pair("shadow_crystal", 8.7f, 0, -5.3f, 0, 0.5f, 1.2f, 'c');
            k.Lamp2(8.6f, 1.9f, 3.9f, BoardLights.Zaros, 3f, 5.5f, 2); k.Lamp2(8.6f, 1.9f, -5.3f, BoardLights.Zaros, 3f, 5.5f, 2); k.Lamp2(5.6f, 2.6f, 11f, BoardLights.Zaros, 3f, 5.5f, 2);
            k.Lamp(0, 2.8f, 8.4f, BoardLights.Gold, 1.6f, 5f); k.Lamp2(3.2f, 1.9f, 7.6f, BoardLights.Fire, 1.4f, 3.5f); k.Lamp(0, 0.9f, 0, BoardLights.Zaros, 1.5f, 6.5f, 2); k.Lamp2(8.4f, 2.4f, -0.8f, BoardLights.Fire, 1.4f, 4f); k.Lamp2(14f, 2f, 0, BoardLights.Zaros, 2f, 7f, 2);
            k.Finish();
        }

        /// <summary>Nex's prison: ice over black water, and an empty throne.</summary>
        private static void AncientPrison(Kit k)
        {
            Color ice = Rgb(0xa9cbe0), blue = Rgb(0x7fa9cb), snow = Rgb(0xe4ecf4), gap = Rgb(0x3f6488), zaros = new Color(0.58f, 0.25f, 1f);
            float Main(float x, float z) => Wild(Mathf.Max(Cut(x, z, 9.8f, -10.4f, 8.2f, 3f), Disc(x, z, 0, 10f, 6f)), x, z, 0.5f, 0.8f);
            float Floes(float x, float z) { float d = Cells(x * 0.32f, z * 0.32f, out float id); return id > 0.45f ? d * 2.4f - 0.9f : -1f; }
            k.Edge = (x, z) => { float m = Main(x, z); return m > -1.5f ? m : Mathf.Max(m, Mathf.Min(Wild(Floes(x, z), x, z, 0.2f, 1f), -m - 1.5f)); };
            k.Deep = -0.5f; k.Bank = 0.35f;
            float Stairs(float x, float z) { float d = Disc(x, z, 0, 11f, 4.3f); return d > 0.5f ? 0.5f : d > 0 ? 0.25f : 0; }
            k.Ground(Field, 0.12f, (x, z) => Stairs(x, z) + (Main(x, z) < -0.5f ? -0.2f : 0), (x, z) =>
            {
                float r = Mathf.Sqrt(x * x + z * z), drift = Smooth(0.52f, 0.72f, Fbm(x * 0.35f + 3f, z * 0.35f)) + Smooth(1.8f, 0.2f, Main(x, z)) * 0.7f;
                var c = Slabs(x, z, 2f, 2f, ice, blue, gap, 0.35f, 0f);
                c = Paint(c, snow, Smooth(0.035f, 0f, Cells(x * 0.45f, z * 0.45f + 4f, out _)) * 0.8f); // cracks in the ice
                float line = Mathf.Max(0.08f - Mathf.Abs(r - 4.4f), 0.05f - Mathf.Abs(r - 4.05f));
                float spoke = Mathf.Abs(Frac(Mathf.Atan2(x, z) / 6.2832f * 4f + 0.5f) - 0.5f) * 6.2832f / 4f * r;
                line = Mathf.Max(line, r > 0.8f && r < 4.4f ? (4.4f - r) * 0.16f * Smooth(0.8f, 1.6f, r) - spoke : -1f);
                if (line > 0 && drift < 0.8f) return Shine(Dim(zaros, 0.8f));
                return As(drift > 0.55f ? Stuff.Snow : Stuff.Marble, Paint(Paint(c, Dim(zaros, 0.8f), Smooth(-0.4f, 0f, line) * 0.3f), Dim(snow, 0.94f + 0.08f * Noise(x * 4f, z * 4f)), drift * (r < 5f ? 0.45f : 0.95f)));
            }, Rgb(0x5f93bd), Stuff.Marble, Stuff.Snow);
            k.Around(Round.Water, new Color(0.05f, 0.16f, 0.28f));
            k.Put("ice_throne", 0, 0.45f, 10.6f, 0, 0.8f, 1.05f);
            k.Pair("frozen_demon", 5.4f, 0, 8.4f, -18, 0.7f, 0.92f, dye: new Color(0.80f, 0.92f, 1.05f));
            k.Pair("ice_spikes", 9.6f, -0.2f, 5.4f, 30, 0.5f, 1.1f); k.Pair("ice_spikes_low", 10f, -0.2f, -3.2f, 150, 0.55f, 1.1f); k.Pair("ice_spikes", 13.4f, -0.6f, 9.6f, 80, 0.7f, 1.1f); k.Pair("ice_spikes_low", 14.6f, -0.6f, 1f, 10, 0.75f, 1.1f); k.Pair("ice_spikes", 14.2f, -0.6f, -7.6f, 200, 0.5f, 1.1f);
            foreach (float z in new[] { 2.2f, -6.4f }) foreach (int s in new[] { -1, 1 }) k.Column(s * 8.9f, -0.05f, z, 0.42f, 3.4f, Rgb(0xb4d0e4), Rgb(0xe0eaf4), s * z > 0 ? 1f : 0.65f, Stuff.Marble);
            k.Pair("frozen_warrior", 8.8f, 0, -0.9f, -70, 1.15f, 0.9f, dye: new Color(0.80f, 0.92f, 1.05f)); k.Pair("snow_rock", 11f, -0.4f, 8.2f, 60, 0.7f);
            k.Pair("white_brazier", 3.1f, 0, 8f, 0, 0.6f);
            k.Lamp2(3.1f, 2f, 7.8f, BoardLights.Zaros, 3f, 5.5f, 2); k.Lamp(0, 3f, 9f, BoardLights.Ice, 1.6f, 6f, 2); k.Lamp(0, 0.9f, 0, BoardLights.Zaros, 1.2f, 6.5f, 2);
            k.Lamp2(9.4f, 1.8f, 4.6f, BoardLights.Ice, 1.5f, 6f, 2); k.Lamp2(9.4f, 1.8f, -4.6f, BoardLights.Ice, 1.5f, 6f, 2); k.Lamp2(14f, 1.4f, 1f, BoardLights.Ice, 1.5f, 8f, 2);
            k.Finish(Rect.MinMaxRect(-17f, -13f, 17f, 16f), 11f);
        }

        /// <summary>The top terrace of Jaldraocht at dusk; four obelisks for the four Diamonds.</summary>
        private static void Pyramid(Kit k)
        {
            Color a1 = Rgb(0xc8a56c), b1 = Rgb(0xb08d58), gap = Rgb(0x6c5232), sand = Rgb(0xc79d5c), gold = Rgb(0xe0ac38), blue = Rgb(0x2c5f9c), red = Rgb(0xa23a26);
            float Main(float x, float z) => Cut(x, z, 9.9f, -10.2f, 14.5f, 0.3f);
            k.Ground(Field, 0.12f, (x, z) =>
            {
                float e = Main(x, z);
                if (e > 0) return 0;
                int step = Mathf.Min(4, 1 + (int)(-e / 1.15f));
                return step < 4 ? -0.75f * step : -3f + (Fbm(x * 0.2f, z * 0.2f) - 0.6f) * 1.6f * Smooth(3.4f, 8f, -e);
            }, (x, z) =>
            {
                float e = Main(x, z), r = Mathf.Sqrt(x * x + z * z);
                if (e < -3.5f) return As(Stuff.Sand, Soil(x, z, sand, Dim(sand, 0.85f), 0.22f));
                if (e < 0) { float t = Frac(-e / 1.15f); return t < 0.12f ? gap : Dim(Slabs(x, z, 1.1f, 1.15f, a1, b1, gap), 1f - 0.1f * (int)(-e / 1.15f)); }
                if (e < 0.75f) // a border of signs
                {
                    float run = (Mathf.Abs(x) > 9.1f ? z : x) / 0.2f, over = e / 0.15f;
                    if (e > 0.14f && e < 0.62f && Frac(run / 4f) < 0.75f && Hash(Mathf.FloorToInt(run), Mathf.FloorToInt(over)) > 0.5f) return Frac(run / 16f) < 0.5f ? blue : red;
                    return Dim(a1, 1.08f);
                }
                if (e < 0.83f) return gap;
                var c = Slabs(x, z, 2f, 1.4f, a1, b1, gap, 0.35f);
                if (r > 5.2f) return c;
                // a sun of gold and blue
                float rays = Star(x, z, 16, 4.9f, 3.5f);
                c = Paint(c, Frac((Mathf.Atan2(x, z) / 6.2832f + 1f) * 16f + 0.5f) < 0.5f ? blue : red, Mathf.Clamp01(rays / 0.05f));
                c = Paint(c, Dim(a1, 1.05f), Mathf.Clamp01((3.3f - r) / 0.06f));
                c = Paint(c, gold, Mathf.Max(Circle(r, 3.4f, 0.1f), Circle(r, 5.05f, 0.08f)));
                c = Paint(c, gold, Mathf.Clamp01(Star(x, z, 8, 3f, 1.3f) / 0.05f));
                c = Paint(c, blue, Mathf.Clamp01((1.05f - r) / 0.05f));
                return Paint(c, Dim(gap, 1.1f), Smooth(0.62f, 0.8f, Fbm(x * 1.6f, z * 1.6f)) * 0.4f);
            }, sand);
            Color Brick(float a, float b, int f) => f == 4 ? Dim(a1, 1.05f) : Plain(Stuff.Sandstone, a, b, Color.Lerp(a1, b1, 0.4f));
            for (int i = 0; i < 6; i++) k.Block(0, i * 0.8f, 12.4f, 8.4f - i * 1.25f, 0.82f, 5.6f - i * 0.8f, Brick, 0, 0.1f);
            k.Block(0, 4.8f, 12.4f, 1.1f, 1f, 1.1f, (a, b, f) => Shine(gold), 0, 9f, 0.97f);
            k.Block(0, 0, 9.5f, 2.4f, 2.1f, 0.5f, (a, b, f) => f == 0 && Mathf.Abs(a - 1.2f) < 0.75f && b < 1.65f ? Shine(new Color(0.45f, 0.16f, 0.85f)) : f == 0 && b > 1.75f ? gold : Dim(a1, 1.1f), 0, 0.1f);
            // blood, ice, smoke and shadow
            k.Obelisk(-8.6f, 0, 6.4f, 0.95f, 3.4f, Rgb(0x8e7a5e), new Color(1f, 0.12f, 0.08f)); k.Obelisk(8.6f, 0, 6.4f, 0.95f, 3.4f, Rgb(0x8e7a5e), new Color(0.25f, 0.7f, 1f));
            k.Obelisk(-8.8f, 0, -5.4f, 0.95f, 3.4f, Rgb(0x8e7a5e), new Color(0.85f, 0.85f, 0.8f)); k.Obelisk(8.8f, 0, -5.4f, 0.95f, 3.4f, Rgb(0x8e7a5e), new Color(0.6f, 0.2f, 1f));
            k.Lamp(-8.4f, 2.4f, 5.8f, BoardLights.Blood, 2.4f, 5f, 2); k.Lamp(8.4f, 2.4f, 5.8f, BoardLights.Ice, 2.2f, 5f, 2); k.Lamp(-8.5f, 2.4f, -5.4f, new Color(0.8f, 0.8f, 0.75f), 1.2f, 5f, 2); k.Lamp(8.5f, 2.4f, -5.4f, BoardLights.Zaros, 2.6f, 5f, 2);
            k.Put("menaphite_a", -5.2f, 0, 8.6f, 14, 0.9f, 1.15f); k.Put("menaphite_b", 5.2f, 0, 8.6f, -14, 0.9f, 1.15f);
            k.Pair("sphinx", 8.6f, 0, 1.8f, 0, 1.5f, 1.05f); k.Pair("blue_brazier_r", 3f, 0, 8.3f, 0, 0.7f, 1.2f);
            k.Put("sarcophagus", -8.9f, 0, -1.8f, 80, 0.7f); k.Put("sarcophagus", 8.9f, 0, -1.8f, -80, 0.7f);
            k.Lamp2(3f, 2f, 7.9f, BoardLights.Ice, 1.6f, 4f); k.Lamp(0, 1.4f, 8.4f, BoardLights.Zaros, 2.6f, 4.5f, 2);
            foreach (var (x, z, s) in new[] { (-15.4f, 6.6f, 1.5f), (16f, 5f, 1.6f), (-16.4f, -1f, 1.4f), (15.4f, -3.6f, 1.4f), (-15f, -7f, 1.3f), (17f, 10.4f, 1.7f), (-17f, 11f, 1.7f) }) k.Put("palm", x, -3.1f, z, x * 40f, s);
            k.Put("cactus", -14.8f, -3f, 2.6f, 0, 1.3f); k.Put("cactus", 14.9f, -3f, 1f, 50, 1.2f);
            k.Finish();
        }

        /// <summary>The Stone of Jas in its chamber, below everything.</summary>
        private static void StoneOfJas(Kit k)
        {
            Color a1 = Rgb(0x5f6b64), b1 = Rgb(0x4b5651), gap = Rgb(0x1b2422), moss = Rgb(0x4d6b33), glow = new Color(0.22f, 0.95f, 0.50f);
            float Main(float x, float z) => Mathf.Max(Disc(x, z, 0, -1.1f, 10.8f), Mathf.Max(Disc(x, z, 0, 10f, 5.2f), Cut(x, z, 5f, 4f, 11f, 0.4f)));
            k.Edge = (x, z) => Mathf.Max(Wild(Main(x, z), x, z, 0.25f, 1.1f), Wild(Mathf.Max(Mathf.Max(Disc(x, z, -13.8f, 6f, 1.9f), Disc(x, z, 14f, 5f, 1.7f)), Mathf.Max(Disc(x, z, -14f, -4.6f, 1.6f), Disc(x, z, 13.8f, -5.6f, 2f))), x, z, 0.5f, 0.9f));
            k.Deep = -4f; k.Bank = 1f;
            float Stairs(float x, float z) { float d = Disc(x, z, 0, 10f, 3.6f); return d > 0.9f ? 0.6f : d > 0.45f ? 0.4f : d > 0 ? 0.2f : 0; }
            k.Ground(Rect.MinMaxRect(-17f, -13f, 17f, 16f), 0.09f, (x, z) => 0, (x, z) =>
            {
                float r = Mathf.Sqrt(x * x + z * z), r2 = Mathf.Sqrt(x * x + (z - 10f) * (z - 10f));
                var c = Stairs(x, z) > 0 ? Wheel(x, z, 0, 10f, 0.9f, 1.2f, Dim(a1, 1.1f), a1, gap, out _) : Wheel(x, z, 0, 0, 1.5f, 1.9f, a1, b1, gap, out _);
                float a = Mathf.Atan2(x, z) / 6.2832f + 0.5f;
                float line = Mathf.Max(Mathf.Max(0.06f - Mathf.Abs(r - 5.35f), 0.05f - Mathf.Abs(r - 4.4f)), Mathf.Max(0.05f - Mathf.Abs(r - 1.6f), 0.05f - Mathf.Abs(r2 - 3.65f)));
                // two long curves that meet, like leaves
                foreach (int s in new[] { -1, 1 }) for (int q = 0; q < 3; q++)
                {
                    float t = q * 2.0944f, px = x * Mathf.Cos(t) - z * Mathf.Sin(t), pz = x * Mathf.Sin(t) + z * Mathf.Cos(t);
                    if (pz > 1.6f && pz < 4.4f) line = Mathf.Max(line, 0.05f - Mathf.Abs(Mathf.Sqrt((px - s * 1.5f) * (px - s * 1.5f) + (pz - 3f) * (pz - 3f)) - 2.05f) + (px * s > 0.02f ? -1f : 0));
                }
                float u = a * 40f, v = (r - 4.55f) / 0.17f;
                if (r > 4.55f && r < 5.22f && Frac(u) > 0.22f && Frac(u) < 0.78f && Hash(Mathf.FloorToInt(u) * 7 + Mathf.FloorToInt(Frac(u) * 5f), Mathf.FloorToInt(v)) > 0.48f) line = 1f;
                if (line > 0) return Shine(Dim(glow, 0.8f));
                c = Paint(c, moss, Smooth(0.5f, 0.7f, Fbm(x * 0.45f + 3f, z * 0.45f)) * (r < 5.5f ? 0.35f : 0.85f));
                return Paint(c, Dim(glow, 0.5f), Smooth(-0.35f, 0f, line) * 0.35f);
            }, Rgb(0x27302d));
            k.Steps(0, 10f, 0.2f, a1, Stuff.Rock, 3.6f, 3.15f, 2.7f);
            k.Around(Round.Void, new Color(0.10f, 0.46f, 0.40f), 1f);
            k.Put("stone_of_jas", 0, 0.5f, 9.9f, 0, 1.05f, 1.25f);
            foreach (var (x, z, b) in new[] { (-8.3f, 6f, 1f), (8.3f, 6f, 0.75f), (-10f, 0.2f, 0.6f), (10f, 0.2f, 1f), (-8.7f, -6.2f, 1f), (8.7f, -6.2f, 0.5f), (-4.6f, 9.6f, 0.8f), (4.6f, 9.6f, 1f) }) k.Column(x, -0.05f, z, 0.42f, 3.5f, Rgb(0x6f7d74), Rgb(0x5c6a62), b);
            k.Column(-13.8f, -0.1f, 6f, 0.4f, 3.4f, Rgb(0x6f7d74), Rgb(0x5c6a62), 0.6f); k.Column(13.8f, -0.1f, -5.6f, 0.4f, 3.4f, Rgb(0x6f7d74), Rgb(0x5c6a62));
            k.Pair("crystal_green", 6.6f, -0.1f, 8f, 30, 0.9f, 0.95f); k.Put("crystal_green", 14f, -0.1f, 5f, 0, 1.2f, 0.95f); k.Put("crystal_green", -14f, -0.1f, -4.6f, 80, 1.1f, 0.95f);
            foreach (var (n, x, z, s) in new[] { ("glow_mushrooms", -9.3f, 3f, 1.5f), ("glow_mushrooms", 9.5f, 3.2f, 1.4f), ("glow_mushroom", -9.6f, -2.6f, 1.7f), ("glow_mushroom", 9.7f, -3f, 1.8f), ("glow_mushrooms", -6.9f, -8f, 1.2f), ("glow_mushroom", 3.2f, 7.5f, 1.3f), ("glow_mushrooms", -3.3f, 7.6f, 1.1f) }) k.Put(n, x, 0, z, x * 60f, s, 1.1f, 'c');
            k.Put("roots", -10.2f, -0.3f, 4.8f, 70, 0.8f, 1.2f); k.Put("roots", 10f, -0.3f, -4.6f, 250, 0.8f, 1.2f);
            k.Lamp(0, 3.6f, 7.6f, BoardLights.Gold, 2.2f, 6f, 2); k.Lamp(0, 0.9f, 0, BoardLights.Green, 1.2f, 6.5f, 2); k.Lamp2(6.6f, 1.6f, 7.6f, BoardLights.Green, 2.4f, 5f, 2);
            k.Lamp2(9.4f, 1.2f, 3f, BoardLights.Green, 1.8f, 4.5f, 2); k.Lamp2(9.6f, 1.2f, -2.8f, BoardLights.Green, 1.8f, 4.5f, 2); k.Lamp2(7.4f, 1.2f, -8f, BoardLights.Green, 1.3f, 4.5f, 2); k.Lamp2(13.8f, 1.6f, 5f, BoardLights.Green, 2f, 5f, 2); k.Lamp2(13.8f, 1.6f, -5f, BoardLights.Green, 2f, 5f, 2);
            k.Finish();
        }
    }
}
