using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Units
{
    /// <summary>Colours per god and cost, shared materials, simple primitives and world text.</summary>
    public static class Look
    {
        private static Material _lit, _unlit;
        private static Font _font;

        /// <summary>URP Lit material (Resources/PantheonLit.mat, made by Pantheon > Set Up Project).</summary>
        public static Material Lit => _lit != null ? _lit : (_lit = Resources.Load<Material>("PantheonLit") ?? MakeMaterial("Universal Render Pipeline/Lit"));
        /// <summary>URP Unlit material, for health bars and markers.</summary>
        public static Material Unlit => _unlit != null ? _unlit : (_unlit = Resources.Load<Material>("PantheonUnlit") ?? MakeMaterial("Universal Render Pipeline/Unlit"));
        public static Font Font => _font != null ? _font : (_font = Resources.Load<Font>("Osrs/osrs_b12") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        private static Material MakeMaterial(string shader)
        {
            var s = Shader.Find(shader);
            return s != null ? new Material(s) : null;
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        public static Color GodColor(string god)
        {
            switch (god)
            {
                case "saradomin": return Hex("#3b6fd6"); // Saradomin blue
                case "bandos": return Hex("#7a6a3a"); // Bandos olive brown
                case "zaros": return Hex("#6b3fa0");
                case "zamorak": return Hex("#b3141f"); // Zamorak red
                case "armadyl": return Hex("#a3b8d4"); // Armadyl's pale sky
                case "guthix": return Hex("#3c8c46");
                default: return Hex("#c8643b"); // neutral terracotta
            }
        }

        /// <summary>The colour of a people or place (docs/13-factions.md), or null if the trait isn't one.</summary>
        public static Color? FactionColor(string trait)
        {
            switch (trait)
            {
                case "dragonkin": return Hex("#c2491d");
                case "wilderness": return Hex("#b9b2a0");
                case "varrock": return Hex("#c9a227");
                case "morytania": return Hex("#8c2f4d");
                case "fremennik": return Hex("#6f93ad");
                case "kharidian": return Hex("#e0b04a");
                case "tzhaar": return Hex("#e8621a");
                case "elves": return Hex("#5fd0c0");
                case "dwarves": return Hex("#a7703a");
                case "gnomes": return Hex("#5fae3c");
                default: return null;
            }
        }

        /// <summary>The faction a unit belongs to, or null.</summary>
        public static string FactionOf(UnitDef def)
        {
            foreach (var t in def.AllTraits()) if (FactionColor(t) != null) return t;
            return null;
        }

        public static Color UnitColor(GameData data, string unitId)
        {
            if (!data.HasUnit(unitId)) return Color.magenta;
            var def = data.Unit(unitId);
            if (def.Category == UnitCategory.Creep) return Hex("#7a7f3a");
            if (def.Category == UnitCategory.Hero || def.Category == UnitCategory.Follower)
            {
                // Champions and followers wear both linked gods; a placeholder can only show one colour, so blend them.
                var gods = new System.Collections.Generic.List<string>();
                foreach (var d in def.Domains)
                    if (data.HasTrait(d) && data.Trait(d).God != null) gods.Add(data.Trait(d).God);
                if (gods.Count >= 2) return Color.Lerp(GodColor(gods[0]), GodColor(gods[1]), 0.5f);
                if (gods.Count == 1) return GodColor(gods[0]);
            }
            var god = data.GodOfUnit(def);
            return god == null && FactionOf(def) is string faction ? FactionColor(faction).Value : GodColor(god);
        }

        /// <summary>A colour strong enough to glow.</summary>
        public static Color Bright(Color c)
        {
            float m = Mathf.Max(0.01f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
            return new Color(Mathf.Lerp(c.r / m, 1, 0.12f), Mathf.Lerp(c.g / m, 1, 0.12f), Mathf.Lerp(c.b / m, 1, 0.12f));
        }

        private static Mesh _star;

        /// <summary>A flat five-pointed star with a dark edge, facing -Z.</summary>
        public static GameObject Star(Transform parent, Color c)
        {
            if (_star == null)
            {
                var v = new Vector3[11];
                var t = new int[30];
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI / 5f, r = i % 2 == 0 ? 1f : 0.45f;
                    v[i + 1] = new Vector3(Mathf.Sin(a) * r, Mathf.Cos(a) * r, 0);
                    t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = (i + 1) % 10 + 1;
                }
                _star = new Mesh { name = "star", vertices = v, triangles = t };
                _star.RecalculateNormals();
                _star.RecalculateBounds();
            }
            var root = new GameObject("Star");
            root.transform.SetParent(parent, false);
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject(k == 0 ? "Edge" : "Face");
                go.transform.SetParent(root.transform, false);
                go.transform.localScale = Vector3.one * (k == 0 ? 1.45f : 1f);
                go.transform.localPosition = new Vector3(0, 0, k == 0 ? 0.02f : 0);
                go.AddComponent<MeshFilter>().sharedMesh = _star;
                go.AddComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Tint(go, k == 0 ? Color.black : c, unlit: true);
            }
            return root;
        }

        public static Color CostColor(int cost)
        {
            switch (cost)
            {
                case 1: return Hex("#8a7f74"); // clay
                case 2: return Hex("#6e9b3a"); // olive
                case 3: return Hex("#2f6fd0"); // lapis
                case 4: return Hex("#8e3fb0"); // porphyry
                default: return Hex("#e0a526"); // gold
            }
        }

        public static void Tint(GameObject go, Color c, bool unlit = false)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var m = unlit ? Unlit : Lit;
            if (m != null) r.sharedMaterial = m;
            // Per-renderer color without creating a material per object.
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }

        public static GameObject Primitive(PrimitiveType type, Transform parent, Color c, bool unlit = false, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            if (!keepCollider) Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            Tint(go, c, unlit);
            return go;
        }

        public static TextMesh Text(Transform parent, string text, Color c, float size)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMesh>();
            tm.font = Font;
            tm.GetComponent<MeshRenderer>().sharedMaterial = Font.material;
            tm.text = text;
            tm.color = c;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = size;
            return tm;
        }
    }
}
