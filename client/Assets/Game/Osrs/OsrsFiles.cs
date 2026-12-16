using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// Reads the files Gielinor Survivors' cache-export writes (see tools/osrs-export/README.md) from StreamingAssets/osrs.
    /// Everything there is optional: when a file is missing, callers get null and use their placeholder.
    /// File axes are Y up, -Z north, right-handed, 128 units per tile. In Unity: 1 tile = 1 unit, +Z north,
    /// so Z is negated and triangle winding swapped.
    /// </summary>
    public static class OsrsFiles
    {
        public const float Unit = 1f / 128f;
        private static readonly Dictionary<string, OsrsModel> Models = new Dictionary<string, OsrsModel>();
        private static Dictionary<string, Texture2D> _sprites;
        private static Material _opaque, _blend, _fx, _depth;

        public static string Root => Path.Combine(Files.Root, "osrs");

        /// <summary>A whole file. Builds keep the models compressed (ProjectSetup.Pack), the editor doesn't.</summary>
        internal static byte[] Read(string path)
        {
            var bytes = Files.Bytes(path);
            if (bytes.Length < 18 || bytes[0] != 0x1f || bytes[1] != 0x8b) return bytes;
            var all = new byte[BitConverter.ToInt32(bytes, bytes.Length - 4)]; // gzip ends with the full length
            using (var zip = new System.IO.Compression.GZipStream(new MemoryStream(bytes), System.IO.Compression.CompressionMode.Decompress))
                for (int at = 0, n; at < all.Length && (n = zip.Read(all, at, all.Length - at)) > 0;) at += n;
            return all;
        }

        public static BinaryReader Open(string relative, string magic)
        {
            var path = Path.Combine(Root, relative);
            if (!Files.Exists(path)) return null;
            var r = new BinaryReader(new MemoryStream(Read(path)));
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != magic) throw new InvalidDataException(path + ": not a " + magic + " file");
            return r;
        }

        /// <summary>A model by id (e.g. "model.unit.goblin"), or by file name for scenery. Null if it wasn't exported.</summary>
        public static OsrsModel Model(string id)
        {
            if (Models.TryGetValue(id, out var m)) return m;
            try { m = OsrsModel.Load("npc/" + id + ".gnpc"); }
            catch (Exception e) { Debug.LogError("OSRS model " + id + ": " + e.Message); }
            Models[id] = m;
            return m;
        }

        // ---------------- materials ----------------

        public static Material Opaque { get { EnsureMaterials(); return _opaque; } }
        public static Material Blend { get { EnsureMaterials(); return _blend; } }
        /// <summary>Draws nothing but depth, just before the see-through faces: a ghost then shows its outside only.</summary>
        public static Material Depth { get { EnsureMaterials(); return _depth; } }
        /// <summary>For spell effects: unlit and see-through.</summary>
        public static Material Fx { get { EnsureMaterials(); return _fx; } }

        private static void EnsureMaterials()
        {
            if (_opaque != null) return;
            var shader = Resources.Load<Shader>("Osrs/Osrs");
            _opaque = new Material(shader);
            _blend = MakeBlend(shader, 0f);
            _fx = MakeBlend(shader, 1f);
            _depth = MakeBlend(shader, 1f);
            _depth.SetFloat("_Src", (float)BlendMode.Zero);
            _depth.SetFloat("_Dst", (float)BlendMode.One);
            _depth.SetFloat("_Cutoff", 0.4f); // a thin veil, like the Aberrant Spectre's, must not hide the body in it
            _depth.SetFloat("_ZWrite", 1);
            _depth.renderQueue = (int)RenderQueue.Transparent - 1;
            LoadTextures();
        }

        private static Material MakeBlend(Shader shader, float unlit)
        {
            var m = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
            m.SetFloat("_Src", (float)BlendMode.SrcAlpha);
            m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cutoff", 0.01f);
            m.SetFloat("_Unlit", unlit);
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            return m;
        }

        private static void LoadTextures()
        {
            int size = 1, layers = 1;
            byte[][] data = null;
            var scroll = new Vector4[64];
            using (var r = Open("textures.gtex", "GSTX"))
                if (r != null)
                {
                    r.ReadUInt32();
                    size = r.ReadUInt16();
                    layers = r.ReadUInt16();
                    for (int i = 0; i < layers; i++)
                    {
                        // Pixels per client cycle (50 a second).
                        float u = r.ReadSByte() * 50f / size, v = r.ReadSByte() * 50f / size;
                        int kind = r.ReadByte();
                        r.ReadByte();
                        if (i < scroll.Length) scroll[i] = new Vector4(u, v, (kind & 2) != 0 ? 1 : 0, (kind & 1) != 0 ? 1 : 0); // glows, is water
                    }
                    data = new byte[layers][];
                    for (int i = 0; i < layers; i++) data[i] = r.ReadBytes(size * size * 4);
                }
            var tex = new Texture2DArray(size, size, Mathf.Max(1, layers), TextureFormat.RGBA32, data != null, false)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 12, name = "OSRS textures" };
            for (int i = 0; i < layers; i++)
            {
                if (data != null) tex.SetPixelData(data[i], 0, i);
                else tex.SetPixels32(new[] { new Color32(255, 255, 255, 255) }, i);
            }
            tex.Apply(true, true);
            Shader.SetGlobalTexture("_OsrsTextures", tex);
            Shader.SetGlobalVectorArray("_OsrsScroll", scroll);
        }

        // ---------------- interface sprites ----------------

        /// <summary>An interface sprite (e.g. "ui.background"), or null.</summary>
        public static Texture2D Sprite(string id)
        {
            if (_sprites == null) LoadSprites();
            return _sprites.TryGetValue(id, out var t) ? t : null;
        }

        private static readonly Dictionary<string, Texture2D> _crisp = new Dictionary<string, Texture2D>();

        /// <summary>A sprite for showing at any size: enlarged with hard pixels, then filtered, so its pixels stay even.</summary>
        public static Texture2D Crisp(string id)
        {
            if (_crisp.TryGetValue(id, out var t)) return t;
            var s = Sprite(id);
            return _crisp[id] = s == null ? null : Enlarge(s.GetPixels32(), s.width, s.height);
        }

        /// <summary>An item or favor picture ("item.shark", "favor.wrath") from icons/, crisp at any size, or null.</summary>
        public static Texture2D Icon(string id)
        {
            var key = "icon:" + id;
            if (_crisp.TryGetValue(key, out var t)) return t;
            var path = Path.Combine(Root, "icons", id + ".png");
            if (!Files.Exists(path)) return _crisp[key] = null;
            var s = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t = s.LoadImage(Files.Bytes(path)) ? Enlarge(s.GetPixels32(), s.width, s.height) : null;
            UnityEngine.Object.Destroy(s);
            return _crisp[key] = t;
        }

        /// <summary>Makes a texture from pixels, 4 times as large.</summary>
        public static Texture2D Enlarge(Color32[] src, int w, int h)
        {
            const int n = 4;
            var big = new Color32[w * h * n * n];
            for (int y = 0; y < h * n; y++)
                for (int x = 0; x < w * n; x++)
                    big[y * w * n + x] = src[y / n * w + x / n];
            var t = new Texture2D(w * n, h * n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(big);
            t.Apply();
            return t;
        }

        private static void LoadSprites()
        {
            _sprites = new Dictionary<string, Texture2D>();
            using (var r = Open("ui.gui", "GSUI"))
            {
                if (r == null) return;
                r.ReadUInt32();
                int n = r.ReadUInt16();
                for (int i = 0; i < n; i++)
                {
                    var id = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                    int w = r.ReadUInt16(), h = r.ReadUInt16();
                    var src = r.ReadBytes(w * h * 4);
                    var flipped = new byte[src.Length]; // Unity's first row is the bottom one
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(src, y * w * 4, flipped, (h - 1 - y) * w * 4, w * 4);
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = id };
                    t.LoadRawTextureData(flipped);
                    t.Apply();
                    _sprites[id] = t;
                }
            }
        }
    }

    /// <summary>A triangle soup as the exporter writes it, already in Unity's axes (3 corners per face).</summary>
    public sealed class OsrsSoup
    {
        public int Corners;
        public Color32[] Colors;
        public Vector3[] Uvs; // u, v, texture layer + 1 (0 = none)
        public Vector3[] Positions, Normals;

        /// <summary>Its longest side along the ground, in tiles.</summary>
        public float Width { get; private set; }

        public static OsrsSoup ReadLook(BinaryReader r, int corners)
        {
            var s = new OsrsSoup { Corners = corners, Colors = new Color32[corners], Uvs = new Vector3[corners] };
            for (int i = 0; i < corners; i++) s.Colors[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
            for (int i = 0; i < corners; i++)
            {
                float u = r.ReadInt16() / 256f, v = r.ReadInt16() / 256f;
                int layer = r.ReadUInt16();
                s.Uvs[i] = new Vector3(u, v, layer == 0xFFFF ? 0 : layer + 1);
            }
            return s;
        }

        public static Vector3[] ReadPositions(BinaryReader r, int corners)
        {
            var p = new Vector3[corners];
            for (int i = 0; i < corners; i++)
            {
                float x = r.ReadInt16(), y = r.ReadInt16(), z = r.ReadInt16();
                p[i] = new Vector3(x, y, -z) * OsrsFiles.Unit;
            }
            return p;
        }

        public static Vector3[] ReadNormals(BinaryReader r, int corners)
        {
            var n = new Vector3[corners];
            for (int i = 0; i < corners; i++)
            {
                float x = r.ReadSByte(), y = r.ReadSByte(), z = r.ReadSByte();
                n[i] = new Vector3(x, y, -z).normalized;
            }
            return n;
        }

        public static OsrsSoup ReadMesh(BinaryReader r)
        {
            int c = (int)r.ReadUInt32();
            var s = ReadLook(r, c);
            s.Positions = ReadPositions(r, c);
            s.Normals = ReadNormals(r, c);
            if (c == 0) return s;
            var box = new Bounds(s.Positions[0], Vector3.zero);
            foreach (var p in s.Positions) box.Encapsulate(p);
            s.Width = Mathf.Max(box.size.x, box.size.z);
            return s;
        }
    }

    public sealed class OsrsClip
    {
        public int First, Count;
        public float[] Ends; // when each frame ends, in seconds
        /// <summary>Seconds, without the long hold some death sequences end with.</summary>
        public float Length;
    }

    /// <summary>A keyframed model: one mesh per frame, made when first shown.</summary>
    public sealed class OsrsModel
    {
        public readonly Dictionary<string, OsrsClip> Clips = new Dictionary<string, OsrsClip>();
        /// <summary>Size in the first frame, in tiles.</summary>
        public Bounds Bounds { get; private set; }

        /// <summary>Every face is see-through, as on the Barrows brothers.</summary>
        public bool Ghost { get; private set; }

        /// <summary>The lowest point of the creature itself. Flying ones hang far above the flat shadow their model brings along.</summary>
        public float Feet { get; private set; }

        /// <summary>Where the ground is for a lowered flyer, in the model's own height. Its swoops and falls stop there; lower, they would sink into the board.</summary>
        public float Floor;

        private OsrsSoup _look;
        // The file as it is: frames are unpacked when first shown, because most of them never are.
        private byte[] _file;
        private int _posAt, _nrmAt, _alphaAt; // where they start in it; _alphaAt 0 = none
        private Mesh[] _meshes;
        private int[] _solid, _clear;

        public static OsrsModel Load(string relative)
        {
            var path = Path.Combine(OsrsFiles.Root, relative);
            if (!Files.Exists(path)) return null;
            var file = OsrsFiles.Read(path);
            using (var r = new BinaryReader(new MemoryStream(file)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GSNP") throw new InvalidDataException(path + ": not a GSNP file");
                r.ReadUInt16();
                int flags = r.ReadUInt16();
                int corners = (int)r.ReadUInt32(), frames = (int)r.ReadUInt32(), anims = r.ReadUInt16();
                var m = new OsrsModel { _look = OsrsSoup.ReadLook(r, corners), _file = file, _meshes = new Mesh[frames] };
                m._posAt = (int)r.BaseStream.Position;
                m._nrmAt = m._posAt + frames * corners * 6;
                r.BaseStream.Position = m._nrmAt + frames * corners * 3;
                for (int a = 0; a < anims; a++)
                {
                    var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                    var clip = new OsrsClip { First = (int)r.ReadUInt32(), Count = (int)r.ReadUInt32() };
                    clip.Ends = new float[clip.Count];
                    float t = 0;
                    for (int i = 0; i < clip.Count; i++) clip.Ends[i] = t += Mathf.Min(r.ReadUInt16(), (ushort)60) * 0.02f;
                    clip.Length = t;
                    m.Clips[name] = clip;
                }
                if ((flags & 1) != 0) m._alphaAt = (int)r.BaseStream.Position;
                m.Prepare();
                return m;
            }
        }

        private void Prepare()
        {
            var first = Positions(0);
            var b = new Bounds(first[0], Vector3.zero);
            foreach (var p in first) b.Encapsulate(p);
            Bounds = b;
            float feet = b.max.y;
            foreach (var p in first) if (p.y > b.min.y + 0.15f) feet = Mathf.Min(feet, p.y);
            Feet = feet - b.min.y > 0.5f ? feet : b.min.y;
            // See-through faces go in their own submesh: those faded in the first frame. A model that only fades while
            // dying stays solid, and the alpha test drops its faces as they go.
            var solid = new List<int>();
            var clear = new List<int>();
            for (int i = 0; i < _look.Corners; i += 3)
            {
                bool faded = false;
                for (int k = i; k < i + 3; k++) faded |= (_alphaAt > 0 ? _file[_alphaAt + k] : _look.Colors[k].a) < 250;
                var list = faded ? clear : solid;
                list.Add(i); list.Add(i + 2); list.Add(i + 1);
            }
            Ghost = solid.Count == 0;
            _solid = solid.ToArray();
            _clear = clear.ToArray();
        }

        /// <summary>Its first frame as loose triangles, for building it into a board. A copy: callers may change it.</summary>
        public OsrsSoup Still() => new OsrsSoup { Corners = _look.Corners, Colors = (Color32[])_look.Colors.Clone(), Uvs = (Vector3[])_look.Uvs.Clone(), Positions = Positions(0), Normals = Normals(0) };

        private Vector3[] Positions(int f)
        {
            var p = new Vector3[_look.Corners];
            for (int i = 0, at = _posAt + f * p.Length * 6; i < p.Length; i++, at += 6)
                p[i] = new Vector3(Short(at), Short(at + 2), -Short(at + 4)) * OsrsFiles.Unit;
            return p;
        }

        private short Short(int at) => (short)(_file[at] | _file[at + 1] << 8);

        private Vector3[] Normals(int f)
        {
            var n = new Vector3[_look.Corners];
            for (int i = 0, at = _nrmAt + f * n.Length * 3; i < n.Length; i++, at += 3)
                n[i] = new Vector3((sbyte)_file[at], (sbyte)_file[at + 1], -(sbyte)_file[at + 2]).normalized;
            return n;
        }

        public Mesh Frame(int f)
        {
            if (_meshes[f] != null) return _meshes[f];
            var mesh = new Mesh { name = "osrs", indexFormat = IndexFormat.UInt32 };
            var at = Positions(f);
            if (Floor > 0)
            {
                float shadow = Bounds.min.y + 0.15f, low = float.MaxValue;
                foreach (var p in at) if (p.y > shadow) low = Mathf.Min(low, p.y);
                if (low < Floor)
                    for (int i = 0; i < at.Length; i++) if (at[i].y > shadow) at[i].y += Floor - low;
            }
            mesh.SetVertices(at);
            mesh.SetNormals(Normals(f));
            if (_alphaAt == 0) mesh.SetColors(_look.Colors);
            else
            {
                var c = (Color32[])_look.Colors.Clone();
                for (int i = 0; i < c.Length; i++) c[i].a = _file[_alphaAt + f * c.Length + i];
                mesh.SetColors(c);
            }
            mesh.SetUVs(0, _look.Uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(_solid, 0, false);
            mesh.SetTriangles(_clear, 1, false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return _meshes[f] = mesh;
        }
    }
}
