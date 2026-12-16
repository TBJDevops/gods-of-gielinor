using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Effects;
using Pantheon.Client.Osrs;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Board
{
    /// <summary>
    /// The living picture behind the main menu: a champion and their party on the player's own board, seen from close by.
    /// They breathe, and now and then one shows off. Without exported models only the board is shown.
    /// </summary>
    public sealed class MenuScene : MonoBehaviour
    {
        private sealed class Actor
        {
            public OsrsBody Body;
            public UnitDef Def;
        }

        // Where they stand, front to back; the camera looks from the south, with the menu on its left.
        private static readonly Vector3[] Places =
        {
            new Vector3(0f, 0, -1.2f), new Vector3(-2.0f, 0, -0.3f), new Vector3(2.0f, 0, -0.3f),
            new Vector3(-3.5f, 0, 1.4f), new Vector3(3.6f, 0, 1.3f), new Vector3(-1.2f, 0, 1.9f), new Vector3(1.3f, 0, 2.0f),
        };

        private GameData _data;
        private readonly List<Actor> _cast = new List<Actor>();
        private Transform _root;
        private float _wait;
        private int _next;

        public void Init(GameData data) => _data = data;

        public void Show(int seed)
        {
            if (_root != null) { _root.gameObject.SetActive(true); return; }
            _root = new GameObject("Menu party").transform;
            _root.SetParent(transform, false);
            var rng = new System.Random(seed); // only for the picture
            bool Has(UnitDef u) => Portraits.Has(u.Id);
            float Wide(UnitDef u) { var b = OsrsFiles.Model("model.unit." + u.Id)?.Bounds ?? default; return Mathf.Max(b.size.x, b.size.z) * UnitModels.SizeOf(u.Id); }

            bool Ghostly(UnitDef u) => OsrsFiles.Model("model.unit." + u.Id).Ghost; // poor company on a dark evening

            // A champion in front, people beside them, and the bigger creatures behind.
            var party = new List<UnitDef>();
            var hero = _data.Units.Where(u => u.Category == UnitCategory.Hero && Has(u)).OrderBy(u => rng.Next()).FirstOrDefault(u => !Ghostly(u));
            if (hero != null) party.Add(hero);
            int few = Application.platform == RuntimePlatform.WebGLPlayer ? 10 : 1000; // in a browser every model looked at is fetched first
            var others = _data.Units.Where(u => u.Category != UnitCategory.Hero && u.Category != UnitCategory.Creep && u.Cost >= 2 && Has(u))
                .OrderBy(u => rng.Next()).Take(few).Where(u => !Ghostly(u)).GroupBy(u => string.Join("+", u.Domains)).SelectMany(g => g.Take(3)).Take(Places.Length - party.Count).ToList();
            party.AddRange(others.OrderBy(Wide));

            for (int i = 0; i < party.Count && i < Places.Length; i++)
            {
                var body = OsrsBody.Create(OsrsFiles.Model("model.unit." + party[i].Id), _root);
                body.transform.localScale = Vector3.one * UnitModels.SizeOf(party[i].Id);
                body.transform.localPosition = Places[i];
                body.transform.localRotation = Quaternion.Euler(0, 180f - Places[i].x * 7f, 0);
                _cast.Add(new Actor { Body = body, Def = party[i] });
            }
            _wait = 2.5f;
        }

        public void Hide()
        {
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
            _cast.Clear();
        }

        /// <summary>One of them casts their ability.</summary>
        private void Update()
        {
            if (_root == null || _cast.Count == 0 || (_wait -= Time.deltaTime) > 0) return;
            _wait = Random.Range(3f, 5.5f);
            var a = _cast[_next++ % _cast.Count];
            a.Body.Play(a.Body.Has("cast") ? "cast" : "attack");
            var at = a.Body.transform.position;
            var glow = Look.Bright(Look.UnitColor(_data, a.Def.Id));
            var fx = UnitModels.FxFor(a.Def.Ability.Id);
            if (fx.Caster != null) OsrsFx.At(fx.Caster, _root, at, 1.15f);
            Juice.Motes(at, 0.5f, glow, 8);
        }
    }
}
