using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Osrs;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// What every part of the interface can reach: the data, the player's profile and settings, the latest state, the shared
    /// tooltip, and the small pieces used everywhere (trait icons, unit tiles, coins).
    /// </summary>
    public sealed class Ui
    {
        public readonly GameData Data;
        public Profile Profile;
        /// <summary>A short note about the online account for the menu, or null.</summary>
        public CampaignBook Book;
        /// <summary>The campaign chapter being played, or null.</summary>
        public CampaignInfo Campaign;
        /// <summary>Opens the campaign page at a storyline.</summary>
        public Action<string> OpenCampaign;
        public string Link;
        /// <summary>The account, friends, party and chat.</summary>
        public OnlinePlay Online;
        public SocialPanel Social;
        /// <summary>In a game the platform arranged: it has a chat of its own.</summary>
        public bool InMatch;
        /// <summary>Shows a short message.</summary>
        public System.Action<string> Say;
        /// <summary>A right click on an item: keep its card open.</summary>
        public System.Action<string> Inspect;
        public readonly Settings Settings;
        public readonly GuideText Guide;
        public Tooltip Tip;
        /// <summary>Null outside a game.</summary>
        public ClientState State;
        /// <summary>Opens the guide at a unit or trait.</summary>
        public Action<string> OpenGuide;

        public Ui(GameData data, string dataDirectory, Profile profile, Settings settings)
        {
            Data = data;
            Profile = profile;
            Settings = settings;
            Guide = new GuideText(data);
        }

        // ---------------- traits ----------------

        private static readonly Dictionary<string, string> ClassIcons = new Dictionary<string, string>
        {
            ["knight"] = "defence", ["brute"] = "strength", ["ranger"] = "ranged", ["rogue"] = "thieving",
            ["mage"] = "magic", ["priest"] = "prayer", ["commander"] = "attack", ["beast"] = "hunter",
            ["slayer"] = "slayer", ["skirmisher"] = "agility",
        };

        /// <summary>A god's trait shows that god's emblem, a faction its symbol, a class its skill icon, and anything else its first letter on a plate.
        /// An exported sprite "ui.trait.ID" wins.</summary>
        public VisualElement TraitIcon(VisualElement parent, string trait, float size, bool dim = false)
        {
            var def = Data.HasTrait(trait) ? Data.Trait(trait) : null;
            var tex = OsrsFiles.Crisp("ui.trait." + trait);
            if (tex == null && def?.God != null) tex = Glyphs.God(def.God);
            if (tex == null && Look.FactionColor(trait) != null) tex = Glyphs.Faction(trait);
            if (tex == null && ClassIcons.TryGetValue(trait, out var skill)) tex = OsrsFiles.Crisp("ui.skill." + skill);
            if (tex == null) tex = Glyphs.Trait(trait);
            VisualElement e;
            if (tex != null) e = Skin.Icon(parent, tex, size);
            else
            {
                e = Skin.Row(parent, Justify.Center);
                e.style.width = e.style.height = size;
                e.style.flexShrink = 0;
                e.style.backgroundColor = PlateColor(trait);
                Skin.Border(e, 2, Color.black);
                Skin.Round(e, 4);
                Skin.Text(e, Hud.Cap((def?.Name ?? trait).Substring(0, 1)), size >= 40 ? Skin.Head : size >= 24 ? Skin.Body : Skin.Small, Skin.White, "b12").style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            if (dim) e.style.opacity = 0.45f;
            return e;
        }

        private static Color PlateColor(string id)
        {
            uint h = 2166136261;
            foreach (var ch in id) h = (h ^ ch) * 16777619;
            return Color.HSVToRGB(h % 360 / 360f, 0.45f, 0.5f);
        }

        /// <summary>The traits a board has, strongest first. A trait counts each different unit once.</summary>
        public List<(TraitDef def, int count, int tier)> Count(IEnumerable<string> unitsOnBoard)
        {
            var counts = new Dictionary<string, int>();
            foreach (var id in unitsOnBoard.Distinct())
                if (Data.HasUnit(id))
                    foreach (var t in Data.Unit(id).AllTraits()) counts[t] = counts.TryGetValue(t, out var n) ? n + 1 : 1;
            return Count(counts);
        }

        /// <summary>The same from counts the server made, which include symbols and favors.</summary>
        public List<(TraitDef def, int count, int tier)> Count(Dictionary<string, int> counts)
        {
            return counts.Where(kv => Data.HasTrait(kv.Key) && Explain.Shown(Data.Trait(kv.Key)))
                .Select(kv => (def: Data.Trait(kv.Key), count: kv.Value, tier: Data.Trait(kv.Key).TierFor(kv.Value)))
                .OrderByDescending(x => x.tier > 0).ThenByDescending(x => x.tier).ThenByDescending(x => x.count).ThenBy(x => x.def.Name, StringComparer.Ordinal).ToList();
        }

        public IEnumerable<string> MyBoard => State == null ? Enumerable.Empty<string>() : State.Units.Where(u => u.OnBoard).Select(u => u.UnitId);

        public List<(TraitDef def, int count, int tier)> MyTraits => State?.Traits != null ? Count(State.Traits) : Count(MyBoard);

        public int CountOf(string trait) => State?.Traits != null ? (State.Traits.TryGetValue(trait, out var n) ? n : 0) : MyBoard.Distinct().Count(id => Data.HasUnit(id) && Data.Unit(id).AllTraits().Contains(trait));

        // ---------------- units ----------------

        /// <summary>A unit's picture on a tile in its god's colour, framed in the colour of its cost.</summary>
        /// <param name="card">Show the unit's card while the pointer is on it.</param>
        public VisualElement UnitTile(VisualElement parent, string unitId, float size, int star = 0, Action click = null, bool card = true, IList<string> items = null)
        {
            var def = Data.HasUnit(unitId) ? Data.Unit(unitId) : null;
            var e = new VisualElement();
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.marginRight = e.style.marginBottom = 4;
            var frame = def == null || def.Category == UnitCategory.Creep ? new Color(0.45f, 0.42f, 0.36f) : Look.CostColor(def.Cost);
            if (size < 56)
            {
                // Small: a light ground, a thin edge and as much face as possible.
                e.style.backgroundImage = Skin.Ground(Color.Lerp(Look.UnitColor(Data, unitId), new Color(0.8f, 0.76f, 0.68f), 0.45f), size, 0.65f);
                Skin.Border(e, 2, frame);
                Picture(e, unitId, size - 4, def?.Name ?? unitId, 0.01f);
            }
            else
            {
                e.style.backgroundImage = Skin.Card(Look.UnitColor(Data, unitId), frame, size, size, 0);
                Picture(e, unitId, size - 14, def?.Name ?? unitId, 7);
            }
            if (star > 0)
            {
                var row = Stars(e, star, Mathf.Min(18, size * 0.28f));
                Skin.Abs(row, left: 0, right: 0, bottom: 1);
                row.style.justifyContent = Justify.Center;
            }
            parent?.Add(e);
            if (card && def != null) Tip.On(e, () => UnitCard.Build(this, def, Mathf.Max(1, star), items: items));
            if (click != null)
            {
                e.RegisterCallback<ClickEvent>(_ => click());
                Hover(e);
            }
            return e;
        }

        /// <summary>The unit's portrait filling a square inside <paramref name="parent"/>, made when there is time; its initial until then.</summary>
        public static VisualElement Picture(VisualElement parent, string unitId, float size, string name, float inset = 0)
        {
            var e = Skin.Icon(parent, null, size);
            if (inset > 0) Skin.Abs(e, top: inset, left: inset);
            if (Portraits.Has(unitId)) Portraits.Into(e, unitId, now: size >= 80, small: size < 56);
            else
            {
                e.style.alignItems = Align.Center;
                e.style.justifyContent = Justify.Center;
                Skin.Text(e, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1), size >= 80 ? 64 : Skin.Head, Skin.White, "q8");
            }
            return e;
        }

        public static void Hover(VisualElement e)
        {
            e.RegisterCallback<PointerEnterEvent>(_ => e.style.unityBackgroundImageTintColor = new Color(1.35f, 1.2f, 1f));
            e.RegisterCallback<PointerLeaveEvent>(_ => e.style.unityBackgroundImageTintColor = Color.white);
        }

        public static Color StarColor(int star) =>
            star >= 3 ? new Color(1f, 0.8f, 0.15f) : star == 2 ? new Color(0.8f, 0.86f, 0.95f) : new Color(0.85f, 0.52f, 0.28f);

        public static VisualElement Stars(VisualElement parent, int star, float size)
        {
            var row = Skin.Row(parent);
            for (int i = 0; i < star; i++) Skin.Icon(row, Glyphs.Icon("star", StarColor(star)), size).style.marginRight = 1;
            return row;
        }

        // ---------------- small pieces ----------------

        public static readonly Color Gold = new Color(1f, 0.78f, 0.2f);

        /// <summary>A coin and an amount of gold.</summary>
        public static Label Coins(VisualElement parent, string amount, int size = Skin.Body)
        {
            var row = Skin.Row(parent);
            row.style.flexShrink = 0;
            Skin.Icon(row, Glyphs.Icon("coin", Gold), size).style.marginRight = 3;
            return Skin.Text(row, amount, size, Skin.Yellow, "b12");
        }

        /// <summary>An icon, a label and a value on one line.</summary>
        public static VisualElement Fact(VisualElement parent, Texture2D icon, string label, string value, string meaning = null)
        {
            var row = Skin.Row(parent);
            row.style.minHeight = 28;
            Skin.Icon(row, icon, 24).style.marginRight = 7;
            Skin.Text(row, label, Skin.Body, Skin.Orange).style.width = 118;
            Skin.Text(row, value, Skin.Body, Skin.White, "b12");
            if (meaning != null)
            {
                var m = Skin.Text(row, meaning, Skin.Body, Skin.Grey);
                m.style.flexGrow = 1;
                m.style.unityTextAlign = TextAnchor.MiddleRight;
            }
            return row;
        }

        public void TipText(VisualElement target, string title, Func<string> text) => Tip.On(target, () =>
        {
            var box = new VisualElement();
            box.style.maxWidth = 400;
            if (title != null) Skin.Text(box, title, Skin.Body, Skin.Orange, "b12");
            Skin.Paragraph(box, text(), Skin.White);
            return box;
        });
    }
}
