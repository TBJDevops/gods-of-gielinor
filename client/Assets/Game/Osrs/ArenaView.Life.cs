using System;
using System.Collections.Generic;
using Pantheon.Client.Effects;
using UnityEngine;
using Is = Pantheon.Client.Osrs.BoardLife.Kind;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// What makes a board alive (docs/06): which pieces burn, glow or sparkle by themselves, the tools for crowds, flags and floating
    /// stones, and what every board gets of them. The layouts are in ArenaView.Boards.cs; the moving is done by BoardLife.
    /// </summary>
    public sealed partial class ArenaView
    {
        private static readonly Color Flame = new Color(1f, 0.44f, 0.10f), Red = new Color(1f, 0.20f, 0.07f), Poison = new Color(0.35f, 1f, 0.14f), Pale = new Color(0.62f, 0.52f, 1f),
            Frost = new Color(0.30f, 0.66f, 1f), Violet = new Color(0.62f, 0.24f, 1f), Gilt = new Color(1f, 0.76f, 0.24f), Jade = new Color(0.22f, 1f, 0.52f), Spray = new Color(0.72f, 0.88f, 1f);

        /// <summary>Pieces with an effect of their own: where on them (share of their height), its colour and its size at scale 1.</summary>
        private static readonly Dictionary<string, (Is kind, float up, Color colour, float size)> Living = new Dictionary<string, (Is, float, Color, float)>
        {
            ["brazier"] = (Is.Fire, 0.62f, Flame, 0.95f), ["red_brazier"] = (Is.Fire, 0.66f, Red, 1.0f), ["green_brazier"] = (Is.Fire, 0.55f, Poison, 1.3f), ["white_brazier"] = (Is.Fire, 0.55f, Pale, 1.3f),
            ["blue_brazier_l"] = (Is.Fire, 0.82f, Frost, 1.0f), ["blue_brazier_r"] = (Is.Fire, 0.82f, Frost, 1.0f), ["fire"] = (Is.Fire, 0.15f, Flame, 1.2f), ["volcano"] = (Is.Volcano, 0.92f, Flame, 0.8f),
            ["tzhaar_statue"] = (Is.Fire, 0.92f, Flame, 0.8f), ["tzhaar_furnace"] = (Is.Smoke, 1f, new Color(0.12f, 0.09f, 0.08f, 0.22f), 1f), ["zaros_altar"] = (Is.Magic, 0.95f, Violet, 0.6f),
            ["fountain"] = (Is.Spring, 0.85f, Spray, 1f), ["blood_fountain"] = (Is.Spring, 0.7f, new Color(0.8f, 0.04f, 0.03f), 0.8f),
            ["crystal_green"] = (Is.Magic, 0.5f, new Color(0.25f, 1f, 0.85f), 0.9f), ["shadow_crystal"] = (Is.Magic, 0.5f, Violet, 1.6f), ["chaos_altar"] = (Is.Magic, 0.6f, Red, 1.1f), ["cursed_stones"] = (Is.Motes, 0.4f, Red, 1.5f),
            ["glow_mushroom"] = (Is.Magic, 0.6f, Jade, 0.45f), ["glow_mushrooms"] = (Is.Magic, 0.6f, Jade, 0.5f), ["stone_of_jas"] = (Is.Magic, 0.5f, Gilt, 1.9f), ["ice_throne"] = (Is.Magic, 0.5f, Frost, 2f),
            ["zaros_window"] = (Is.Glow, 0.5f, Violet, 1.6f), ["zaros_throne"] = (Is.Glint, 0.5f, Gilt, 1f), ["coins"] = (Is.Glint, 0.4f, Gilt, 0.8f), ["gold_pile"] = (Is.Glint, 0.5f, Gilt, 0.7f), ["chest"] = (Is.Glint, 0.6f, Gilt, 0.6f),
            ["sarcophagus"] = (Is.Glint, 0.7f, Gilt, 1f), ["skull_throne"] = (Is.Motes, 0.6f, Red, 2f), ["lava_rock"] = (Is.Motes, 0.7f, Flame, 1.6f), ["magma_rock"] = (Is.Motes, 0.6f, Flame, 1.8f),
            ["magma_rock_small"] = (Is.Motes, 0.6f, Flame, 1.2f), ["ice_spikes"] = (Is.Glint, 0.5f, Color.white, 1.8f), ["ice_spikes_low"] = (Is.Glint, 0.5f, Color.white, 1.6f), ["saradomin_altar"] = (Is.Motes, 0.7f, Gilt, 1.6f),
        };

        /// <summary>What a board has beyond its layout. Called by Kit.Finish.</summary>
        private static void Dress(string id, Kit k)
        {
            Color wood = Rgb(0x5d4128);
            switch (id)
            {
                case "duel_arena":
                {
                    var crowd = new[] { "khazard_trooper", "barbarian", "thief", "varrock_guard", "druid", "menaphite_guard", "fremennik_warrior", "camp_bandit", "camp_stranger", "dark_wizard", "camp_khazard_guard" };
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Stands(s * 11.7f, -0.2f, 9.6f, s * 90f, 3, Rgb(0xb59a70), crowd, 40 + s);
                        foreach (float z in new[] { 5.7f, -6.1f }) k.Flag(s * 11.5f, 0.1f, z, 3.5f, 0.95f, 1.7f, Rgb(0x9a2418), Rgb(0xe0b040));
                        k.Crates(s * 12.6f, 0.15f, 7.8f, 3, 7 + s);
                        k.Crates(s * 12.2f, 0.15f, -7.9f, 2, 9 + s);
                    }
                    k.Life.Fly(3, new Vector3(0, 4.6f, 4.5f), 13f, 3.8f, 0.62f, Rgb(0x4a3626), Rgb(0x6b5138), 0.22f, 5f, false);
                    break;
                }
                case "lumbridge_castle":
                    k.Fence(-15.1f, 7f, -14.8f, 1.4f, wood); k.Fence(-14.9f, -0.6f, -15.1f, -7.4f, wood);
                    k.Fence(15.3f, 6.6f, 15f, 0.6f, wood); k.Fence(15f, -1.4f, 15.4f, -7.6f, wood);
                    k.Guest("cow", -16.5f, k.Y(-16.5f, 5.6f), 5.6f, -60, 1f); k.Guest("cow", -16.2f, k.Y(-16.2f, 1.2f), 1.2f, 30, 1f); k.Guest("cow", 16.6f, k.Y(16.6f, 5.4f), 5.4f, 70, 1f);
                    k.Stroll("varrock_guard", 0.9f, 1.1f, new Vector3(3.4f, 0.05f, 10.8f), new Vector3(9.4f, 0.05f, 10.8f));
                    k.Stroll("varrock_guard", 0.9f, 1.0f, new Vector3(-9.4f, 0.05f, 10.8f), new Vector3(-3.4f, 0.05f, 10.8f));
                    k.Life.Fly(5, new Vector3(0, 4.4f, 4.5f), 14f, 3.8f, 0.46f, Rgb(0xe8e8ea), Rgb(0xf6f6f8), 0.26f, 9f, false);
                    k.Life.Fly(2, new Vector3(-8.8f, 0.9f, 1.6f), 1.5f, 2.4f, 0.17f, Rgb(0x2b2018), Rgb(0xf0c030), 0.5f, 16f, true);
                    k.Life.Fly(2, new Vector3(9f, 0.9f, 2.2f), 1.4f, 2.8f, 0.17f, Rgb(0x2b2018), Rgb(0x7fc4ff), 0.5f, 16f, true);
                    k.Life.Fly(2, new Vector3(8.8f, 0.8f, -6f), 1.3f, 1.2f, 0.16f, Rgb(0x2b2018), Rgb(0xf6f0ff), 0.5f, 16f, true);
                    break;

                case "varrock_square":
                {
                    Color[] cloth = { Rgb(0xb8342a), Rgb(0xe6c050), Rgb(0x3c6fb0), Rgb(0xe8e0d0) };
                    Vector3 a = new Vector3(-8.6f, 3.3f, 10.4f), b = new Vector3(-2.7f, 3.1f, 11.1f), c = new Vector3(2.7f, 3.1f, 11.1f), d = new Vector3(8.6f, 3.3f, 10.4f);
                    k.Bunting(a, b, 0.5f, cloth); k.Bunting(b, c, 0.45f, cloth); k.Bunting(c, d, 0.5f, cloth);
                    // Baraek at his fur stall, Benny selling the Varrock Herald, Romeo wandering the square (OSRS Wiki: Varrock Square)
                    k.Guest("life_baraek", -5.6f, 0, 7.4f, 10, 0.9f); k.Guest("life_benny", 5.6f, 0, 7.4f, -10, 0.9f); // in front of their stalls, where the camera sees them
                    k.Stroll("life_romeo", 0.9f, 0.8f, new Vector3(-7.6f, 0, 5.7f), new Vector3(-4.2f, 0, 6.3f));
                    k.Stroll("varrock_guard", 0.9f, 1.2f, new Vector3(-14.7f, 0, -7.5f), new Vector3(-14.7f, 0, 4.4f));
                    k.Stroll("varrock_guard", 0.9f, 1.1f, new Vector3(14.7f, 0, 4.4f), new Vector3(14.7f, 0, -7.5f));
                    k.Stroll("aubury", 0.9f, 1f, new Vector3(-2.4f, 0, 6.2f), new Vector3(3.6f, 0, 6.0f));
                    k.Stroll("life_varrock_guard_b", 0.9f, 1.1f, new Vector3(14.6f, 0, -3f), new Vector3(14.6f, 0, 7.4f), new Vector3(11f, 0, 8.6f), new Vector3(14.6f, 0, 7.4f));
                    k.Crates(-14.4f, 0, 8.2f, 3, 3); k.Crates(14f, 0, 9f, 2, 5);
                    foreach (var p in new[] { new Vector3(-5.3f, 6.2f, 12.8f), new Vector3(-17f, 5.4f, 6f), new Vector3(17.4f, 5.4f, 0f), new Vector3(-17.6f, 5.2f, -6f) }) k.Life.Add(Is.Smoke, p, new Color(0.62f, 0.60f, 0.62f, 0.16f), 1.1f);
                    k.Life.Fly(4, new Vector3(0, 4.2f, 4.5f), 12f, 3.8f, 0.36f, Rgb(0x6a6c78), Rgb(0x8d909c), 0.36f, 11f, false);
                    foreach (int s in new[] { -1, 1 }) k.Life.Fly(2, new Vector3(s * 11.4f, 0.9f, -0.6f), 1.4f, 3.4f, 0.16f, Rgb(0x2b2018), s < 0 ? Rgb(0xff9a3c) : Rgb(0xf4ecff), 0.45f, 16f, true);
                    break;
                }
                case "chaos_temple":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("zamorak_monk", s * 1.9f, 0.45f, 9.3f, 180 - s * 70, 0.9f);
                        k.Guest("dark_wizard", s * 11.7f, -0.05f, 7.3f, s * 70, 0.9f);
                        k.Guest("zamorak_monk", s < 0 ? -12.6f : 12.5f, -0.05f, s < 0 ? -4.0f : -6.3f, s * 110, 0.9f); // on its island, beside the tree
                        k.Drift(s * 11.4f, 1.0f, 8.8f, 0.75f, Rgb(0x57505a), Red, 11 + s);
                        k.Drift(s * 12.6f, 0.4f, 0.6f, 0.95f, Rgb(0x57505a), Red, 21 + s);
                        k.Drift(s * 15f, 1.2f, 1.6f, 0.55f, Rgb(0x57505a), Red, 31 + s);
                    }
                    k.Haze(new Color(0.42f, 0.05f, 0.07f, 0.10f), 1f);
                    foreach (int side in new[] { -1, 1 }) k.Life.Fly(3, new Vector3(side * 10.5f, 3.2f, 0.5f), 3f, 6.5f, 0.34f, Rgb(0x1c1418), Rgb(0x35222c), 0.5f, 17f, false);
                    break;

                case "kbd_lair":
                    foreach (var (n, x, z, s) in new[] { ("glow_mushroom", -9.4f, -2.4f, 1.5f), ("glow_mushrooms", 9.3f, -5.6f, 1.3f), ("glow_mushrooms", -9f, -8.6f, 1.3f), ("glow_mushroom", 13.8f, -6.4f, 1.8f), ("glow_mushrooms", -13.8f, -2.2f, 1.7f), ("glow_mushroom", 9.2f, 6.2f, 1.2f) })
                        k.Put(n, x, -0.05f, z, x * 50f, s, 1.1f, 'c');
                    k.Haze(new Color(0.16f, 0.34f, 0.10f, 0.10f), 0.8f);
                    k.Shaft(1.5f, 9f, 3.4f, 8f, new Color(0.75f, 0.85f, 0.7f, 0.10f));
                    foreach (int side in new[] { -1, 1 }) k.Life.Fly(3, new Vector3(side * 10.5f, 3.2f, 0.5f), 3f, 6.5f, 0.32f, Rgb(0x1a1614), Rgb(0x3a2e2a), 0.5f, 17f, false);
                    break;

                case "fight_caves":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("tzhaar_ket", s * 9.2f, 0, 2.1f, s * 90, 0.8f); k.Guest("tzhaar_xil", s * 9.6f, 0, 0.1f, s * 90, 0.8f); k.Guest("tzhaar_mej", s * 8.4f, 0, -6.6f, s * 100, 0.8f);
                        k.Drift(s * 12.8f, -0.4f, 9.2f, 0.7f, Rgb(0x4a3a38), Flame, 41 + s);
                    }
                    k.Life.Add(Is.Fire, new Vector3(-5.35f, 1.15f, 9.5f), Flame, 0.9f);
                    break;

                case "saradomin_encampment":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("saradomin_priest", s * 1.35f, 0.22f, 7.5f, 180, 0.9f);
                        k.Guest("saradomin_knight", s * 11.2f, 0, -0.9f, s * 90, 0.9f);
                        k.Drift(s * 13.7f, 0.2f, -1.9f, 0.7f, Rgb(0xd8d6d4), Gilt, 51 + s, Rgb(0x83a058));
                        k.Drift(s * 12.6f, -0.6f, 10f, 0.95f, Rgb(0xd8d6d4), Gilt, 61 + s, Rgb(0x83a058));
                        k.Shaft(s * 4.2f, 10.5f, 2.6f, 8f, new Color(1f, 0.9f, 0.6f, 0.10f));
                    }
                    k.Shaft(0, 11f, 4f, 9f, new Color(1f, 0.92f, 0.66f, 0.13f));
                    // white birds read against the green of the floating islands, not the clouds and marble
                    foreach (int side in new[] { -1, 1 }) k.Life.Fly(3, new Vector3(side * 12f, 2.9f, 2.2f), 2.8f, 4.2f, 0.42f, Rgb(0xf2f2f6), Rgb(0xffffff), 0.3f, 9f, false);
                    break;

                case "infernal_temple":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("zamorak_monk", s * 2.3f, 0.86f, 8.3f, s * -20, 0.9f);
                        k.Guest("imp", s * 7.4f, 0, 6.4f, s * 40, 0.8f);
                        k.Guest("bloodveld", s * 8.6f, 0, 3.6f, s * 80, 0.75f);
                        k.Flag(s * 4.4f, 0.8f, 10.2f, 3.4f, 1.0f, 2f, Rgb(0x7a1410), Rgb(0x1c1210));
                    }
                    foreach (int side in new[] { -1, 1 }) k.Life.Fly(3, new Vector3(side * 10.5f, 3.2f, 0.5f), 3f, 6.5f, 0.36f, Rgb(0x2a0e0c), Rgb(0x5a1a14), 0.5f, 16f, false);
                    break;

                case "crandor_dungeon":
                    foreach (var (x, z) in new[] { (-8.5f, -2.2f), (8.6f, 2.2f), (-8.7f, -8.2f), (2.4f, 8.4f) }) k.Torch(x, 0, z, 1.5f, Flame);
                    k.Crates(-8f, 0, 4.9f, 3, 12);
                    k.Guest("skeleton", -12.9f, 0, 3.4f, -80, 0.9f); k.Guest("camp_skeleton", 13.2f, 0, -0.6f, 80, 0.9f);
                    k.Shaft(1f, 9.6f, 3.6f, 8f, new Color(1f, 0.7f, 0.45f, 0.10f));
                    foreach (int side in new[] { -1, 1 }) k.Life.Fly(3, new Vector3(side * 10.5f, 3.2f, 0.5f), 3f, 6.5f, 0.32f, Rgb(0x1a1210), Rgb(0x3a2620), 0.5f, 17f, false);
                    break;

                case "senntisten_ruins":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("camp_legionary", s * 2.0f, 0.5f, 9.0f, 0, 0.9f);
                        k.Guest("camp_legionary", s * 8.0f, 0, -1f, s * 90, 0.9f);
                        k.Guest("camp_praetor", s * 13.2f, -0.1f, 2.6f, s * 80, 0.9f);
                        k.Flag(s * 7.2f, 0, 10.6f, 3.6f, 1f, 2.1f, Rgb(0x54247a), Rgb(0xc79a34));
                        k.Candles(s * 4.6f, 0.0f, 7.2f, 5, Pale, 70 + s); k.Candles(s * 8.3f, 0, 5.1f, 3, Pale, 80 + s);
                        k.Drift(s * 12f, 0.6f, 8.6f, 0.8f, Rgb(0x5b5160), Violet, 81 + s);
                        k.Drift(s * 12.4f, -0.4f, -1.6f, 1.0f, Rgb(0x5b5160), Violet, 91 + s);
                        k.Drift(s * 15.6f, 1.4f, 0.4f, 0.6f, Rgb(0x5b5160), Violet, 101 + s);
                    }
                    break;

                case "ancient_prison":
                    foreach (int s in new[] { -1, 1 }) k.Guest("camp_ice_warrior", s * 7.6f, 0, 6.5f, s * 14, 0.95f);
                    k.Haze(new Color(0.55f, 0.72f, 0.9f, 0.07f), 1f);
                    k.Shaft(0, 11f, 4f, 9f, new Color(0.55f, 0.8f, 1f, 0.12f));
                    break;

                case "ancient_pyramid":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Guest("menaphite_guard", s * 1.7f, 0, 8.9f, 0, 0.9f);
                        k.Guest("camp_mummy", s * 8.4f, 0, -8.3f, s * 90, 0.9f);
                        foreach (float z in new[] { 4.2f, -2.2f, -8.4f }) k.Torch(s * 10.5f, -0.79f, z, 1.7f, Flame);
                        k.Column(s * 14.4f, -3.2f, 7.8f, 0.55f, 4.6f, Rgb(0xc8a56c), Rgb(0xb08d58), 0.8f, Stuff.Sandstone);
                        k.Column(s * 14.6f, -3.2f, 3.6f, 0.55f, 4.6f, Rgb(0xc8a56c), Rgb(0xb08d58), s < 0 ? 0.45f : 1f, Stuff.Sandstone);
                        k.Column(s * 14.8f, -3.2f, -1.0f, 0.55f, 4.6f, Rgb(0xc8a56c), Rgb(0xb08d58), s < 0 ? 1f : 0.5f, Stuff.Sandstone);
                        k.Flag(s * 6.9f, 0, 8.9f, 3.4f, 0.9f, 1.7f, s < 0 ? Rgb(0xa23a26) : Rgb(0x2c5f9c), Rgb(0xe0ac38));
                    }
                    k.Life.Add(Is.Magic, new Vector3(0, 0.9f, 9f), Violet, 1f);
                    k.Life.Add(Is.Glint, new Vector3(0, 5.3f, 12.2f), Gilt, 0.8f);
                    k.Life.Fly(3, new Vector3(0, 4.6f, 4.5f), 13f, 3.8f, 0.6f, Rgb(0x3c2c22), Rgb(0x6b5138), 0.22f, 5f, false);
                    break;

                case "stone_of_jas":
                    foreach (int s in new[] { -1, 1 })
                    {
                        k.Drift(s * 12.2f, 0.7f, 9f, 0.85f, Rgb(0x5f6b64), Jade, 111 + s, Rgb(0x4d6b33));
                        k.Drift(s * 12.8f, -0.3f, 0.6f, 1.05f, Rgb(0x5f6b64), Jade, 121 + s, Rgb(0x4d6b33));
                        k.Drift(s * 15.8f, 1.3f, 2.2f, 0.6f, Rgb(0x5f6b64), Jade, 131 + s, Rgb(0x4d6b33));
                        k.Candles(s * 3.2f, 0, 6.6f, 4, Gilt, 90 + s);
                        k.Life.Fly(2, new Vector3(s * 9.6f, 1.1f, 0.5f), 1.4f, 4.6f, 0.17f, Rgb(0x20463a), Rgb(0x74ffc0), 0.4f, 15f, true);
                    }
                    k.Shaft(0, 10.8f, 3.6f, 9f, new Color(1f, 0.85f, 0.5f, 0.15f));
                    break;
            }
        }

        private sealed partial class Kit
        {
            private static readonly Dictionary<Round, Is> Moves = new Dictionary<Round, Is> { [Round.Lava] = Is.Lava, [Round.Water] = Is.Ripples };
            public BoardLife Life;
            private Round _round = Round.None;
            private Color _wet;

            /// <summary>For a board that makes its own lava.</summary>
            public void Surround(Round kind) => _round = kind;

            public float Y(float x, float z) => _height == null ? 0 : _height(x, z);

            /// <summary>Gives a piece the effect it has everywhere.</summary>
            public void Alive(string piece, OsrsModel m, Vector3 at, float scale)
            {
                if (!Living.TryGetValue(piece, out var l)) return;
                Life.Add(l.kind, at + Vector3.up * (m.Bounds.max.y * l.up * scale), l.colour, l.size * scale);
            }

            /// <summary>What lies round the board bubbles and ripples; blood and poison are thick.</summary>
            private void Stir()
            {
                if (_round == Round.None || !Moves.TryGetValue(_round, out var kind)) return;
                float most = Mathf.Max(0.01f, Mathf.Max(_wet.r, Mathf.Max(_wet.g, _wet.b)));
                bool pool = _round == Round.Water && _wet.b < most * 0.5f;
                if (pool) kind = Is.Pool;
                var shine = pool ? new Color(_wet.r / most, _wet.g / most, _wet.b / most) : kind == Is.Lava ? Flame : new Color(0.85f, 0.95f, 1f);
                var places = new List<Vector3>();
                for (float x = -15.5f; x <= 15.5f; x += 0.45f)
                    for (float z = -9.5f; z <= 13f; z += 0.45f)
                    {
                        float a = x + Hash((int)(x * 9f), (int)(z * 9f)) * 0.4f, b = z + Hash((int)(z * 7f), (int)(x * 5f)) * 0.4f;
                        if (Edge(a, b) < -0.55f) places.Add(new Vector3(a, Deep, b));
                    }
                Life.Around(kind, shine, Edge, Deep);
                if (places.Count > 0) Life.Add(kind, Vector3.zero, shine, Mathf.Clamp(places.Count / 420f, 0.5f, 2.4f), places.ToArray());
            }

            /// <summary>Low mist beside the fighting area; never over it.</summary>
            public void Haze(Color c, float much)
            {
                var places = new List<Vector3>();
                foreach (int s in new[] { -1, 1 })
                    for (float z = -7f; z <= 11f; z += 1.5f)
                    {
                        places.Add(new Vector3(s * 12.5f, 0.3f, z));
                        places.Add(new Vector3(s * 15f, 0.5f, z));
                    }
                for (float x = -10f; x <= 10f; x += 2f) places.Add(new Vector3(x, 0.5f, 12.5f));
                Life.Add(Is.Mist, Vector3.zero, c, much, places.ToArray());
            }

            /// <summary>A beam of light from above, wide at its foot.</summary>
            public void Shaft(float x, float z, float w, float h, Color c) => Life.Beam(new Vector3(x, 0, z), w, h, c);

            /// <summary>Someone who watches the fight, and jumps when it is won.</summary>
            public void Guest(string unit, float x, float y, float z, float turn, float scale)
            {
                var m = OsrsFiles.Model("model.unit." + unit);
                if (m != null) Life.Watch(Stand(m, new Vector3(x, y - 0.04f, z), Quaternion.Euler(0, turn + 180f, 0), scale));
            }

            /// <summary>Someone who walks from place to place, and round again.</summary>
            public void Stroll(string unit, float scale, float speed, params Vector3[] way)
            {
                var m = OsrsFiles.Model("model.unit." + unit);
                if (m != null) Life.Walk(Stand(m, way[0], Quaternion.identity, scale), way, speed);
            }

            /// <summary>Stone rows with people on them. The turn is where they are: -90 left of the board, 90 right of it.</summary>
            public void Stands(float x, float z, float wide, float turn, int rows, Color stone, string[] who, int seed)
            {
                const float deep = 0.95f, high = 0.48f;
                var rot = Quaternion.Euler(0, turn, 0);
                Vector3 P(float along, float up, float out_) => new Vector3(x, 0, z) + rot * new Vector3(along, up, out_);
                for (int r = 0; r < rows; r++)
                {
                    var at = P(0, 0, r * deep);
                    float h = 0.35f + high * (r + 1);
                    Block(at.x, 0, at.z, wide, h, deep, (a, b, f) => f == 4 ? Dim(stone, 1.06f) : Plain(Stuff.Sandstone, a, b, Dim(stone, 0.9f)), turn, 0.12f);
                    int n = Mathf.FloorToInt(wide / 1.15f);
                    for (int i = 0; i < n; i++)
                    {
                        if (Hash(seed + i * 3, r * 7 + 1) < 0.22f) continue; // an empty place
                        var p = P((i + 0.5f + 0.5f * (Hash(seed + i, r + 5) - 0.5f)) * wide / n - wide / 2f, h, r * deep - 0.05f);
                        Guest(who[(int)(Hash(seed + i * 11, r * 5) * who.Length) % who.Length], p.x, p.y, p.z, turn + (Hash(i, seed) - 0.5f) * 30f, 0.85f);
                    }
                }
                var back = P(0, 0, rows * deep - 0.2f);
                float top = 0.35f + high * rows + 1.1f;
                Block(back.x, 0, back.z, wide + 0.5f, top, 0.5f, (a, b, f) => f == 4 ? Dim(stone, 1.08f) : Plain(Stuff.Sandstone, a, b, stone), turn, 0.14f);
            }

            /// <summary>A pole with a cloth that moves in the wind, forked at its end.</summary>
            public void Flag(float x, float y, float z, float h, float w, float cloth, Color colour, Color trim, float turn = 0)
            {
                Color wood = Rgb(0x4a3524);
                Block(x, y, z, 0.34f, 0.16f, 0.34f, (a, b, f) => Dim(wood, 0.8f), turn, 9f);
                Block(x, y, z, 0.11f, h, 0.11f, (a, b, f) => As(Stuff.Planks, wood), turn, 9f);
                Block(x, y + h - 0.08f, z, w + 0.2f, 0.08f, 0.08f, (a, b, f) => As(Stuff.Planks, wood), turn, 9f);
                Block(x, y + h, z, 0.17f, 0.26f, 0.17f, (a, b, f) => trim, turn, 9f, 0.9f);
                var rot = Quaternion.Euler(0, turn, 0);
                _leaves.Cloth(8, 14, (a, b) =>
                {
                    float fork = b * (cloth - 0.28f * (1f - Mathf.Abs(a - 0.5f) * 2f));
                    return new Vector3(x, y + h - 0.06f, z) + rot * new Vector3((a - 0.5f) * w, -fork, -0.09f - 0.03f * Mathf.Sin(a * 9f) * b);
                }, rot * new Vector3(0, 0.35f, -0.94f), (a, b) =>
                {
                    float side = Mathf.Min(a, 1f - a) * w, end = (1f - b) * cloth;
                    if (side < 0.11f || end < 0.13f || b < 0.05f) return trim;
                    float mx = (a - 0.5f) * w, my = (b - 0.42f) * cloth, diamond = Mathf.Abs(mx) * 1.2f + Mathf.Abs(my);
                    return diamond < 0.3f && diamond > 0.14f ? trim : Dim(colour, 0.9f + 0.14f * Mathf.Sin(a * 9f));
                }, (a, b) => 0.24f * b * b);
            }

            /// <summary>A line with small pennants between two places.</summary>
            public void Bunting(Vector3 a, Vector3 b, float sag, Color[] colours)
            {
                Vector3 On(float t) => Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
                _m.Limb(On, t => 0.018f, 4, 14, Rgb(0x5a4a38));
                int n = Mathf.RoundToInt((b - a).magnitude / 0.36f);
                for (int i = 0; i < n; i++)
                {
                    Vector3 l = On((i + 0.12f) / n), r = On((i + 0.88f) / n);
                    var c = colours[i % colours.Length];
                    _leaves.Blade(l, r, (l + r) / 2f + Vector3.down * 0.36f + Vector3.back * 0.03f, c, Dim(c, 0.82f), 0.16f);
                }
            }

            /// <summary>A post with a fire in an iron cup.</summary>
            public void Torch(float x, float y, float z, float h, Color c)
            {
                Color iron = Rgb(0x2f2d30), wood = Rgb(0x4a3524);
                Block(x, y, z, 0.3f, 0.14f, 0.3f, (a, b, f) => iron, 0, 9f);
                Block(x, y, z, 0.12f, h, 0.12f, (a, b, f) => As(Stuff.Planks, wood), 0, 9f);
                Block(x, y + h, z, 0.2f, 0.24f, 0.2f, (a, b, f) => f == 4 ? Shine(c) : iron, 0, 9f, -0.7f);
                Life.Add(Is.Fire, new Vector3(x, y + h + 0.26f, z), c, 0.75f);
                Lamp(x, y + h + 0.5f, z, c, 1.5f, 4f);
            }

            /// <summary>A few candles of different height on the floor.</summary>
            public void Candles(float x, float y, float z, int count, Color flame, int seed)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = i * 2.4f + seed, r = 0.13f + 0.11f * i * 0.7f, h = 0.16f + 0.34f * Hash(seed, i);
                    float px = x + Mathf.Cos(a) * r, pz = z + Mathf.Sin(a) * r;
                    Block(px, y - 0.03f, pz, 0.11f, h, 0.11f, (u, v, f) => Rgb(0xd8cfb8), i * 30f, 9f);
                    Life.Add(Is.Candle, new Vector3(px, y + h + 0.03f, pz), flame, 0.46f);
                }
            }

            public void Crates(float x, float y, float z, int count, int seed)
            {
                var spots = new[] { new Vector3(0, 0, 0), new Vector3(0.95f, 0, 0.15f), new Vector3(0.42f, 0.78f, 0.06f) };
                for (int i = 0; i < Mathf.Min(count, spots.Length); i++)
                {
                    float s = 0.78f + 0.08f * Hash(seed, i), turn = (Hash(seed, i + 9) - 0.5f) * 34f;
                    Color wood = Dim(Rgb(0x8a6238), 0.9f + 0.2f * Hash(seed, i + 4)), edge = Dim(wood, 0.62f);
                    Block(x + spots[i].x, y + spots[i].y, z + spots[i].z, s, s, s, (a, b, f) =>
                    {
                        float u = Mathf.Min(a, s - a), v = Mathf.Min(b, s - b);
                        if (u < 0.1f || v < 0.1f || f != 4 && Mathf.Abs(a - b) < 0.08f) return As(Stuff.Planks, Dim(wood, 1.12f));
                        return As(Stuff.Planks, Frac(b / 0.2f) < 0.1f ? Dim(edge, 0.7f) : edge);
                    }, turn, 0.05f);
                }
            }

            /// <summary>Posts and two rails that follow the ground.</summary>
            public void Fence(float x0, float z0, float x1, float z1, Color wood)
            {
                float far = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                int n = Mathf.Max(1, Mathf.RoundToInt(far / 1.5f));
                Vector3 P(int i) { float x = Mathf.Lerp(x0, x1, i / (float)n), z = Mathf.Lerp(z0, z1, i / (float)n); return new Vector3(x, Y(x, z), z); }
                for (int i = 0; i <= n; i++)
                {
                    var p = P(i);
                    Block(p.x, p.y - 0.1f, p.z, 0.15f, 0.95f, 0.15f, (a, b, f) => As(Stuff.Planks, Dim(wood, f == 4 ? 1.3f : 1f)), i * 23f, 9f);
                    if (i == n) break;
                    var q = P(i + 1);
                    foreach (float up in new[] { 0.35f, 0.68f }) _m.Limb(t => Vector3.Lerp(p, q, t) + Vector3.up * (up + 0.03f * Hash(i, (int)(up * 10))), t => 0.045f, 5, 1, Dim(wood, 1.15f));
                }
            }

            /// <summary>A stone that hangs in the air, slowly rising, sinking and turning.</summary>
            /// <param name="glow">The light that keeps it up.</param>
            public void Drift(float x, float y, float z, float size, Color stone, Color glow, int seed, Color? top = null)
            {
                var m = new Merge();
                const int sides = 11, rows = 7;
                float R(int i, int j) => 0.78f + 0.44f * Hash(seed * 7 + i % sides, j * 13 + seed);
                m.Sheet(sides, rows, (a, b) =>
                {
                    int i = Mathf.RoundToInt(a * sides), j = Mathf.RoundToInt(b * rows);
                    bool end = j == 0 || j == rows;
                    float up = j == rows ? 0.30f : Mathf.Lerp(-1.5f, 0.32f, b), wide = top == null ? Mathf.Pow(Mathf.Sin(3.1416f * Mathf.Pow(b, 1.5f)), 0.7f) + 0.06f : b < 0.72f ? Mathf.Pow(b / 0.72f, 0.75f) : 1f;
                    if (top == null) up = Mathf.Lerp(-1.3f, 0.75f, b);
                    float t = a * 6.2832f, k = j == rows ? 0 : j == 0 ? size * 0.1f : size * wide * R(i, j);
                    return new Vector3(Mathf.Cos(t) * k, up * size + (end ? 0 : 0.12f * size * (R(i + 3, j) - 1f)), Mathf.Sin(t) * k);
                }, a => new Vector3(Mathf.Cos(a * 6.2832f), 0.35f, Mathf.Sin(a * 6.2832f)).normalized, (a, b) =>
                {
                    if (b > 0.8f) return As(top == null ? Stuff.Rock : Stuff.Grass, top ?? Dim(stone, 1.2f));
                    return As(Stuff.Cliff, Paint(Dim(stone, 0.62f + 0.4f * b), Dim(glow, 0.8f), Smooth(0.35f, 0f, b) * 0.6f));
                }, size * 5f, size * 2f, Stuff.Rock);
                var body = new GameObject("Drift").transform;
                body.SetParent(Root.transform, false);
                body.localPosition = new Vector3(x, y, z);
                m.Make(body, null, 0, "Stone");
                Life.Float(body, 0.16f + 0.1f * Hash(seed, 2), (Hash(seed, 3) - 0.5f) * 16f);
                Life.Add(Is.Glow, new Vector3(x, y - size * 1.2f, z), glow, 0.8f * size);
                Life.Add(Is.Motes, new Vector3(x, y - size * 1.1f, z), glow, size);
            }
        }

        private sealed partial class Merge
        {
            /// <summary>A cloth of w by h squares, seen from both sides. The share b runs from where it hangs to its free end.</summary>
            public void Cloth(int w, int h, Func<float, float, Vector3> at, Vector3 normal, Func<float, float, Color> colour, Func<float, float, float> sway)
            {
                int start = _pos.Count;
                for (int j = 0; j <= h; j++)
                    for (int i = 0; i <= w; i++)
                    {
                        float a = i / (float)w, b = j / (float)h;
                        var c = colour(a, b);
                        c.a = 1;
                        Point(at(a, b), normal, c, sway(a, b));
                    }
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int a = start + j * (w + 1) + i, b = a + w + 1;
                        Both(a, b, b + 1);
                        Both(a, b + 1, a + 1);
                    }
            }
        }
    }
}
