using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pantheon.Client.Osrs
{
    /// <summary>
    /// The place a game is played in (data/boards.json). Every board is laid out by us: ArenaView.Boards.cs and ArenaView.Temple.cs,
    /// with the tools of ArenaView.Kit.cs. Without exported OSRS objects the ground and walls still stand.
    /// </summary>
    public sealed partial class ArenaView : MonoBehaviour
    {
        // The playing area, bench included.
        public static Rect PlayingArea => Floor;
        private static readonly Rect Floor = Rect.MinMaxRect(-7.2f, Board.HexLayout.BenchZ - 1f, 7.2f, 6.2f);

        public string Current { get; private set; }
        private readonly Dictionary<string, Shore> _shores = new Dictionary<string, Shore>();
        private readonly Dictionary<string, List<BoardLights.Lamp>> _lamps = new Dictionary<string, List<BoardLights.Lamp>>();
        private readonly Dictionary<string, GameObject> _built = new Dictionary<string, GameObject>();

        /// <summary>Shows a board. Returns false (and shows nothing) for an id without a layout.</summary>
        public bool Show(string id)
        {
            id = id ?? "";
            if (id == Current) return _built.TryGetValue(id, out var now) && now != null;
            foreach (var g in _built.Values) if (g != null) g.SetActive(false);
            Current = id;
            if (id.Length == 0) return false;
            if (!_built.TryGetValue(id, out var go))
            {
                LoadStuff();
                try { go = id == "infernal_temple" ? Temple(id) : Custom(id); }
                catch (Exception e) { Debug.LogError("Arena " + id + ": " + e); }
                _built[id] = go;
            }
            if (go != null) go.SetActive(true);
            (_shores.TryGetValue(id, out var shore) ? shore : new Shore()).Show();
            BoardLights.Show(id, _lamps.TryGetValue(id, out var lamps) ? lamps : null);
            return go != null;
        }

        /// <summary>How far the water is from its banks, for the shader: shallows, depth and foam.</summary>
        private struct Shore
        {
            public Texture2D Map;
            public Vector4 U, V;

            public void Show()
            {
                Shader.SetGlobalTexture("_OsrsShore", Map != null ? Map : Texture2D.whiteTexture);
                Shader.SetGlobalVector("_OsrsShoreU", U);
                Shader.SetGlobalVector("_OsrsShoreV", V);
            }
        }

        private sealed partial class Merge
        {
            private readonly List<Vector3> _pos = new List<Vector3>(), _nrm = new List<Vector3>(), _uv = new List<Vector3>();
            private readonly List<Color32> _col = new List<Color32>();
            private readonly List<int> _solid = new List<int>(), _clear = new List<int>();

            public void Add(OsrsSoup s, int i, Vector3 a, Vector3 b, Vector3 c, Quaternion rot, Stuff of = Stuff.None)
            {
                // each triangle is seen from the side it faces most; pieces are small, so their stuff is fine
                var face = Vector3.Cross(b - a, c - a);
                float fx = Mathf.Abs(face.x), fy = Mathf.Abs(face.y), fz = Mathf.Abs(face.z);
                Vector4 On(Vector3 p) { p *= 1.7f; return fy > fx && fy > fz ? new Vector4(p.x, p.z, 1, 0) : fx > fz ? new Vector4(p.z, p.y, 1, 0) : new Vector4(p.x, p.y, 1, 0); }
                _at.Add(On(a)); _at.Add(On(b)); _at.Add(On(c));
                int at = _pos.Count;
                _pos.Add(a); _pos.Add(b); _pos.Add(c);
                bool clear = false;
                for (int k = i; k < i + 3; k++)
                {
                    _nrm.Add(rot * s.Normals[k]);
                    _col.Add(s.Colors[k]);
                    _uv.Add(s.Uvs[k].z < 0.5f ? new Vector3(0, (int)of, s.Uvs[k].z) : s.Uvs[k]);
                    clear |= s.Colors[k].a < 250;
                }
                var t = clear ? _clear : _solid;
                t.Add(at); t.Add(at + 2); t.Add(at + 1);
            }

            /// <param name="lit">What lies outside fades to black within <paramref name="fade"/>.</param>
            public Renderer Make(Transform parent, Rect? lit, float fade, string name = "Map", bool sways = false, bool shadows = true)
            {
                if (_pos.Count == 0) return null;
                var mesh = new Mesh { name = "arena", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_pos);
                mesh.SetNormals(_nrm);
                mesh.SetColors(_col);
                mesh.SetUVs(0, _uv);
                mesh.SetUVs(1, _at);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(_solid, 0);
                mesh.SetTriangles(_clear, 1);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new[] { OsrsFiles.Opaque, OsrsFiles.Blend };
                var block = new MaterialPropertyBlock();
                block.SetFloat("_Detail", 1f);
                if (sways) block.SetFloat("_Sway", 1f);
                if (!shadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (lit is Rect room)
                {
                    block.SetVector("_Room", new Vector4(room.xMin, room.yMin, room.xMax, room.yMax));
                    block.SetFloat("_RoomFade", fade);
                }
                renderer.SetPropertyBlock(block);
                return renderer;
            }
        }
    }
}
