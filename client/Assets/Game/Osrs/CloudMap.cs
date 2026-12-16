using UnityEngine;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// The map of the clouds that Osrs.shader draws below a board: 40 by 40 units that repeat without a seam.
    /// Red: how high the heaps are, 0 to 1. Green: small lumps that eat into their sides.
    /// </summary>
    internal static class CloudMap
    {
        private const int Size = 384;
        private static Texture2D _map;
        private static float[] _tops;

        public static void Show()
        {
            if (_map == null) Make();
            Shader.SetGlobalTexture("_OsrsClouds", _map);
        }

        /// <summary>Height of the heaps at a place, 0 to 1.</summary>
        public static float Top(float x, float z)
        {
            int i = Mathf.FloorToInt(Mathf.Repeat(x / 40f, 1f) * Size) % Size, j = Mathf.FloorToInt(Mathf.Repeat(z / 40f, 1f) * Size) % Size;
            return _tops[j * Size + i];
        }

        private static void Make()
        {
            _tops = new float[Size * Size];
            var cells = new Color32[Size * Size];
            for (int j = 0; j < Size; j++)
                for (int i = 0; i < Size; i++)
                {
                    float x = i / (float)Size, z = j / (float)Size;
                    float big = Soft(x, z, 8, 1) * 0.6f + Soft(x, z, 17, 2) * 0.4f;
                    big = Mathf.Clamp01((big - 0.30f) / 0.42f);
                    float top = (big * big * (3 - 2 * big) * 3.6f + Heap(x, z, 14, 3) + Heap(x, z, 32, 4) * 0.55f) / 5.15f;
                    float lumps = Soft(x, z, 44, 5) * 0.6f + Soft(x, z, 104, 6) * 0.4f;
                    _tops[j * Size + i] = top;
                    cells[j * Size + i] = new Color32((byte)(top * 255), (byte)(lumps * 255), 0, 255);
                }
            _map = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "clouds" };
            _map.SetPixels32(cells);
            _map.Apply(false, true);
        }

        private static float Hash(int x, int z, int per, int seed)
        {
            x = (x % per + per) % per;
            z = (z % per + per) % per;
            uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        private static float Soft(float x, float z, int per, int seed)
        {
            x *= per; z *= per;
            int i = (int)x, j = (int)z;
            float f = x - i, g = z - j;
            f = f * f * (3 - 2 * f); g = g * g * (3 - 2 * g);
            return Mathf.Lerp(Mathf.Lerp(Hash(i, j, per, seed), Hash(i + 1, j, per, seed), f), Mathf.Lerp(Hash(i, j + 1, per, seed), Hash(i + 1, j + 1, per, seed), f), g);
        }

        /// <summary>Round heaps side by side.</summary>
        private static float Heap(float x, float z, int per, int seed)
        {
            x *= per; z *= per;
            int ci = (int)x, cj = (int)z;
            float near = 1;
            for (int i = ci - 1; i <= ci + 1; i++)
                for (int j = cj - 1; j <= cj + 1; j++)
                {
                    float dx = i + 0.15f + 0.7f * Hash(i, j, per, seed) - x, dz = j + 0.15f + 0.7f * Hash(i, j, per, seed + 50) - z;
                    near = Mathf.Min(near, dx * dx + dz * dz);
                }
            return Mathf.Sqrt(1 - near);
        }
    }
}
