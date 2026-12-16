using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The guide: every unit by faction and cost, every trait, the champions, and how to play. A list on the left, the same card
    /// as in the game on the right; clicking a unit in a trait, or a trait under a unit, jumps there.
    /// </summary>
    public sealed class GuideScreen
    {
        public static readonly string[] Tabs = { "Units", "Traits", "Items", "Favors", "Champions", "How to play" };

        private sealed class Faction
        {
            public string Id, Name;
            public bool People;
            public Texture2D Icon;
            public Func<UnitDef, bool> Has;
        }

        private readonly Ui _ui;
        private readonly Action<Dialog> _show;
        private readonly Action _back;
        private int _tab, _star = 1, _cost;
        private string _faction = "", _unit, _trait, _champion, _class, _item, _favor;
        private CardGrid _grid;
        private Vector2 _scroll;

        /// <param name="show">Puts the window on screen, replacing the last one.</param>
        public GuideScreen(Ui ui, Action<Dialog> show, Action back)
        {
            _ui = ui;
            _show = show;
            _back = back;
        }

        /// <param name="id">A unit or trait to open at, a tab's name, or nothing.</param>
        public void Open(string id = null)
        {
            int tab = Array.IndexOf(Tabs, id);
            if (tab >= 0) _tab = tab;
            else if (id != null && _ui.Data.HasTrait(id)) { _tab = 1; _trait = id; }
            else if (id != null && _ui.Data.HasUnit(id)) { _tab = 0; _unit = id; _faction = ""; _cost = 0; _class = null; }
            else if (Explain.FindItem(_ui.Data, id) != null) { _tab = 2; _item = id; }
            else if (Explain.FindFavor(_ui.Data, id) != null) { _tab = 3; _favor = id; }
            _grid = null;
            _scroll = Vector2.zero;
            Draw();
        }

        private void Draw()
        {
            if (_grid != null) _scroll = _grid.Offset;
            _grid = null;
            var d = new Dialog("Guide", 1560, 960, back: _back);
            var tabs = Skin.Choice(d.Body, Tabs, _tab, i => Open(Tabs[i]), 200, 48);
            tabs.style.justifyContent = Justify.Center;
            tabs.style.marginBottom = 8;
            var columns = Skin.Row(d.Body);
            columns.style.flexGrow = 1;
            columns.style.flexShrink = 1;
            columns.style.flexBasis = 0;
            columns.style.alignItems = Align.Stretch;
            var left = Skin.Column(columns);
            left.style.flexGrow = 1;
            left.style.flexBasis = 0;
            if (_tab == 0) Units(left, columns);
            else if (_tab == 1) Traits(left, columns);
            else if (_tab == 2) Items(left, columns);
            else if (_tab == 3) Favors(left, columns);
            else if (_tab == 4) Champions(left, columns);
            else Rules(left);
            if (_grid != null && _scroll.y > 0) _grid.Offset = _scroll;
            _show(d);
        }

        /// <summary>The details on the right.</summary>
        private static VisualElement Side(VisualElement columns, float width)
        {
            var well = Skin.Well(columns, 12);
            well.style.width = width + 46;
            well.style.marginLeft = 12;
            return Skin.Scroll(well).contentContainer;
        }

        // ---------------- units ----------------

        /// <summary>Gods, then neutral, the peoples and places, each champion with their followers, and monsters.</summary>
        private List<Faction> Factions()
        {
            var list = new List<Faction>();
            foreach (var g in _ui.Data.PlayableGods())
                list.Add(new Faction { Id = g, Name = Hud.Cap(g), Icon = Glyphs.God(g), Has = u => u.Category == UnitCategory.God && _ui.Data.GodOfUnit(u) == g });
            list.Add(new Faction { Id = "neutral", Name = "Neutral", Has = u => u.Category == UnitCategory.Neutral && Look.FactionOf(u) == null });
            foreach (var t in _ui.Data.Traits.Where(t => Look.FactionColor(t.Id) != null))
                list.Add(new Faction { Id = t.Id, Name = t.Name, Icon = Glyphs.Faction(t.Id), People = true, Has = u => Look.FactionOf(u) == t.Id });
            // Creeps that are in no monster round only join a fight as a summon.
            var pve = _ui.Data.Pve;
            var monsters = new HashSet<string>(pve == null ? new string[0] : pve.Rounds.Values.Append(pve.Late).SelectMany(v => v).SelectMany(r => r).Select(u => u.UnitId));
            foreach (var c in _ui.Data.Champions)
                list.Add(new Faction { Id = "champions", Name = c.Name + " and followers", Icon = Glyphs.Icon("crown", Ui.Gold), Has = u => u.Id == c.HeroUnit || c.Followers.Any(f => f.Contains(u.Id)) });
            list.Add(new Faction { Id = "monsters", Name = "Monsters", Icon = Osrs.OsrsFiles.Crisp("ui.skill.slayer"), Has = u => u.Category == UnitCategory.Creep && monsters.Contains(u.Id) });
            return list.Where(f => _ui.Data.Units.Any(f.Has)).ToList();
        }

        private void Units(VisualElement left, VisualElement columns)
        {
            var factions = Factions();
            // Where a unit is from: gods and the rest by name, the peoples and places by symbol.
            var filter = Skin.Wrap(left);
            Filter(filter, "All", null, _faction == "", () => { _faction = ""; Open(); }, 70);
            foreach (var f in factions.Where(f => !f.People).GroupBy(f => f.Id).Select(g => g.First()))
                Filter(filter, f.Id == "champions" ? "Champions" : f.Name, f.Icon, _faction == f.Id, () => { _faction = f.Id; Open(); });
            if (factions.Any(f => f.People))
            {
                var peoples = Skin.Row(left);
                Skin.Text(peoples, "Faction", Skin.Body, Skin.Orange, "b12").style.width = 100;
                foreach (var f in factions.Where(f => f.People)) Symbol(peoples, f.Id, _faction == f.Id, () => { _faction = _faction == f.Id ? "" : f.Id; Open(); });
            }
            var classes = Skin.Row(left);
            Skin.Text(classes, "Class", Skin.Body, Skin.Orange, "b12").style.width = 100;
            foreach (var t in _ui.Data.Traits.Where(t => t.Type == TraitType.Class && Look.FactionColor(t.Id) == null))
                Symbol(classes, t.Id, _class == t.Id, () => { _class = _class == t.Id ? null : t.Id; Open(); });
            Skin.Text(classes, "Cost", Skin.Body, Skin.Orange, "b12").style.marginLeft = StyleKeyword.Auto;
            Skin.Icon(classes, Glyphs.Icon("coin", Ui.Gold), 24).style.marginRight = classes.style.marginBottom = 6;
            for (int c = 1; c <= 5; c++)
            {
                int n = c;
                Filter(classes, n.ToString(), null, _cost == n, () => { _cost = _cost == n ? 0 : n; Open(); }, 46);
            }

            _grid = new CardGrid(left);
            string first = null;
            foreach (var f in factions)
            {
                if (_faction != "" && f.Id != _faction) continue;
                var units = _ui.Data.Units.Where(f.Has).Where(u => _cost == 0 || u.Cost == _cost && u.Category != UnitCategory.Creep && u.Category != UnitCategory.Hero)
                    .Where(u => _class == null || u.AllTraits().Contains(_class))
                    .OrderByDescending(u => u.Category == UnitCategory.Hero).ThenBy(u => u.Cost).ThenBy(u => u.Name, StringComparer.Ordinal).ToList();
                if (units.Count == 0) continue;
                var group = _grid.Group(f.Name, f.Icon);
                foreach (var u in units)
                {
                    first = first ?? u.Id;
                    if (_unit == null) _unit = u.Id;
                    Named(group, u);
                }
            }
            if (first == null) Skin.Text(_grid.Group(), "No units match.", Skin.Body, Skin.Grey);
            if (_unit == null) return;

            var side = Side(columns, UnitCard.Width);
            var def = _ui.Data.Unit(_unit);
            side.Add(UnitCard.Build(_ui, def, _star, def.Category == UnitCategory.Creep ? (Action<int>)null : s => { _star = s; Draw(); }));
            var traits = def.AllTraits().Where(t => _ui.Data.HasTrait(t) && Explain.Shown(_ui.Data.Trait(t))).ToList();
            if (traits.Count == 0) return;
            Skin.Line(side);
            var jump = Skin.Wrap(side);
            foreach (var t in traits) Filter(jump, _ui.Data.Trait(t).Name + " units", null, false, () => Open(t));
        }

        /// <summary>A portrait with the name under it.</summary>
        private void Named(VisualElement group, UnitDef u)
        {
            bool on = u.Id == _unit;
            var box = new VisualElement();
            box.style.width = 112;
            box.style.alignItems = Align.Center;
            box.style.marginBottom = 4;
            Skin.Pad(box, 4);
            if (on) box.style.backgroundColor = new Color(1f, 0.8f, 0.2f, 0.2f);
            _ui.UnitTile(box, u.Id, 88, card: false).style.marginRight = 0;
            var name = Skin.Paragraph(box, u.Name, on ? Skin.Yellow : Skin.White, Skin.Body, "p11");
            name.style.unityTextAlign = TextAnchor.UpperCenter;
            name.style.height = 50;
            name.style.marginTop = -2;
            name.style.overflow = Overflow.Hidden;
            box.RegisterCallback<ClickEvent>(_ => { _unit = u.Id; Draw(); });
            box.RegisterCallback<PointerEnterEvent>(_ => { if (!on) box.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f); });
            box.RegisterCallback<PointerLeaveEvent>(_ => { if (!on) box.style.backgroundColor = StyleKeyword.Null; });
            group.Add(box);
        }

        /// <summary>A filter shown as a trait's icon; its name and breakpoints are in the tooltip.</summary>
        private void Symbol(VisualElement parent, string trait, bool on, Action click)
        {
            var b = Skin.Button(parent, "", click, 50, 46, selected: on);
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.marginLeft = 0;
            _ui.TraitIcon(b, trait, 30).pickingMode = PickingMode.Ignore;
            _ui.Tip.On(b, () => { var card = new VisualElement(); Skin.Text(card, _ui.Data.Trait(trait).Name, Skin.Body, Skin.Yellow, "b12"); return card; });
        }

        private static void Filter(VisualElement parent, string text, Texture2D icon, bool on, Action click, float width = 0)
        {
            var b = Skin.Button(parent, "", click, width > 0 ? width : 36 + (icon != null ? 30 : 0) + text.Length * 13, 42, selected: on);
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.marginLeft = 0;
            if (icon != null) Skin.Icon(b, icon, 24).style.marginRight = 5;
            Skin.Text(b, text, Skin.Body, on ? Skin.Yellow : Skin.Orange, "b12");
        }

        // ---------------- traits ----------------

        private void Traits(VisualElement left, VisualElement columns)
        {
            _grid = new CardGrid(left);
            var all = _ui.Data.Traits.Where(Explain.Shown).ToList();
            Group("Gods", all.Where(t => t.God != null));
            Group("Factions", all.Where(t => Look.FactionColor(t.Id) != null));
            Group("Classes", all.Where(t => t.God == null && Look.FactionColor(t.Id) == null && t.Type == TraitType.Class));
            Group("Others", all.Where(t => t.God == null && Look.FactionColor(t.Id) == null && t.Type != TraitType.Class));
            if (_trait != null) Side(columns, 510).Add(TraitCard.Build(_ui, _ui.Data.Trait(_trait), click: id => Open(id), width: 510));

            void Group(string title, IEnumerable<TraitDef> traits)
            {
                if (!traits.Any()) return;
                var group = _grid.Group(title);
                foreach (var t in traits)
                {
                    if (_trait == null) _trait = t.Id;
                    bool on = t.Id == _trait;
                    var b = Skin.Button(group, "", () => { _trait = t.Id; Draw(); }, 294, 60, selected: on);
                    b.style.marginLeft = 0;
                    b.style.flexDirection = FlexDirection.Row;
                    b.style.alignItems = Align.Center;
                    b.style.paddingLeft = b.style.paddingRight = 12;
                    _ui.TraitIcon(b, t.Id, 36).style.marginRight = 10;
                    var name = Skin.Text(b, t.Name, Skin.Body, on ? Skin.Yellow : Skin.Orange, t.Name.Length > 14 ? "p11" : "b12");
                    Skin.OneLine(name);
                    name.style.unityTextAlign = TextAnchor.MiddleLeft;
                    TraitCard.Steps(b, t, 99);
                }
            }
        }

        // ---------------- items ----------------

        /// <summary>The table of what every two components make, and the other items below it.</summary>
        private void Items(VisualElement left, VisualElement columns)
        {
            var items = _ui.Data.Items;
            var parts = items.Of(ItemKind.Component);
            if (_item == null && parts.Count > 0) _item = items.Combine(parts[0], parts[0])?.Id ?? parts[0].Id;
            var chosen = items.Find(_item ?? "");
            _grid = new CardGrid(left);
            const float cell = 72;
            var both = Skin.Row(_grid.Group());
            both.style.alignItems = Align.FlexStart;
            var table = Skin.Column(both);
            for (int y = -1; y < parts.Count; y++)
            {
                var row = Skin.Row(table);
                for (int x = -1; x < parts.Count; x++)
                {
                    bool edge = x < 0 || y < 0;
                    var item = x < 0 && y < 0 ? null : x < 0 ? parts[y] : y < 0 ? parts[x] : items.Combine(parts[x], parts[y]);
                    if (item == null)
                    {
                        var corner = Skin.Text(row, "+", Skin.Head, Skin.Grey, "b12");
                        corner.style.width = cell + 14;
                        corner.style.unityTextAlign = TextAnchor.MiddleCenter;
                        continue;
                    }
                    Cell(row, item, cell).style.marginRight = x < 0 ? 14 : 4;
                    // The chosen item's two components lead to it.
                    bool leads = edge && chosen != null && chosen.Kind == ItemKind.Combined && chosen.Recipe.Contains(item.Id);
                    if (leads) row.ElementAt(row.childCount - 1).style.backgroundColor = new Color(1f, 0.8f, 0.2f, 0.45f);
                }
                if (y < 0) row.style.marginBottom = 10;
            }
            var others = Skin.Column(both);
            others.style.marginLeft = 34;
            others.style.width = 200;
            Skin.Text(others, "God symbols", Skin.Body, Skin.Orange, "b12").style.marginBottom = 4;
            var symbols = Skin.Wrap(others);
            foreach (var i in items.Of(ItemKind.Symbol)) Cell(symbols, i, cell);
            Skin.Text(others, "Supplies", Skin.Body, Skin.Orange, "b12").style.marginTop = 14;
            var sacks = Skin.Wrap(others);
            sacks.style.marginTop = 4;
            foreach (var i in items.Of(ItemKind.Sack)) Cell(sacks, i, cell);
            if (chosen == null) return;
            Side(columns, 410).Add(ItemCard.Build(_ui, chosen, width: 410, click: id => Open(id)));
        }

        private VisualElement Cell(VisualElement parent, ItemDef item, float size)
        {
            bool on = item.Id == _item;
            var box = new VisualElement();
            Skin.Pad(box, 3);
            box.style.marginRight = 4;
            box.style.marginBottom = 4;
            box.style.backgroundColor = on ? (Color)Skin.Yellow : Color.clear;
            var tile = ItemTile.Build(_ui, box, item.Id, size);
            tile.style.marginRight = tile.style.marginBottom = 0;
            Ui.Hover(tile);
            box.RegisterCallback<ClickEvent>(_ => { _item = item.Id; Draw(); });
            parent.Add(box);
            return box;
        }

        // ---------------- favors ----------------

        private void Favors(VisualElement left, VisualElement columns)
        {
            _grid = new CardGrid(left);
            foreach (var tier in _ui.Data.Favors.All.GroupBy(f => f.Tier).OrderBy(g => g.Key))
            {
                var group = _grid.Group(FavorView.TierNames[(int)tier.Key]);
                foreach (var f in tier)
                {
                    if (_favor == null) _favor = f.Id;
                    bool on = f.Id == _favor;
                    var b = Skin.Button(group, "", () => { _favor = f.Id; Draw(); }, 318, 72, selected: on);
                    b.style.marginLeft = 0;
                    b.style.flexDirection = FlexDirection.Row;
                    b.style.alignItems = Align.Center;
                    b.style.paddingLeft = 12;
                    b.style.paddingRight = 10;
                    var tile = FavorView.Tile(_ui, b, f.Id, 48, card: false);
                    tile.style.marginBottom = 0;
                    tile.style.marginRight = 10;
                    var name = Skin.Text(b, f.Name, Skin.Body, on ? Skin.Yellow : Skin.Orange, f.Name.Length > 15 ? "p11" : "b12");
                    Skin.OneLine(name);
                    name.style.unityTextAlign = TextAnchor.MiddleLeft;
                }
            }
            if (Explain.FindFavor(_ui.Data, _favor) is FavorDef chosen)
            {
                var side = Side(columns, 400);
                side.Add(FavorView.Card(_ui, chosen));
                Skin.Line(side);
                Skin.Text(side, "Offered in", Skin.Body, Skin.Orange, "b12");
                foreach (var kv in _ui.Data.Favors.Offers.OrderBy(k => k.Key, StringComparer.Ordinal))
                    Ui.Fact(side, null, "Round " + kv.Key, kv.Value[(int)chosen.Tier] + "%", "of all favors");
            }
        }

        // ---------------- champions ----------------

        private void Champions(VisualElement left, VisualElement columns)
        {
            _grid = new CardGrid(left);
            var group = _grid.Group();
            foreach (var c in _ui.Data.Champions.Where(c => _ui.Data.HasUnit(c.HeroUnit)))
            {
                if (_champion == null) _champion = c.Id;
                bool on = c.Id == _champion;
                var b = Skin.Button(group, "", () => { _champion = c.Id; Draw(); }, 250, 266, selected: on);
                b.style.marginLeft = 0;
                b.style.alignItems = Align.Center;
                b.style.paddingTop = 14;
                _ui.UnitTile(b, c.HeroUnit, 160, card: false).pickingMode = PickingMode.Ignore;
                Skin.Text(b, c.Name, Skin.Body, on ? Skin.Yellow : Skin.Orange, "b12");
                var gods = Skin.Row(b);
                foreach (var g in c.Links) Skin.Icon(gods, Glyphs.God(g), 34).style.marginRight = 6;
            }
            var chosen = _ui.Data.Champions.FirstOrDefault(c => c.Id == _champion);
            if (chosen == null) return;
            var card = new PickCard(Side(columns, 590), Look.UnitColor(_ui.Data, chosen.HeroUnit), 574, 200, "All about " + chosen.Name, () => Open(chosen.HeroUnit));
            PickScreens.About(_ui, card, chosen);
        }

        // ---------------- how to play ----------------

        private void Rules(VisualElement left)
        {
            _grid = new CardGrid(left);
            var wrap = _grid.Group();
            wrap.style.alignItems = Align.FlexStart;
            wrap.style.justifyContent = Justify.SpaceBetween;
            Skin.Pad(wrap, 8);
            var columns = new[] { Skin.Column(wrap), Skin.Column(wrap) };
            foreach (var c in columns) c.style.width = Length.Percent(48);
            var size = new int[2];
            foreach (var (title, lines) in _ui.Guide.Chapters)
            {
                int col = size[0] <= size[1] ? 0 : 1;
                Skin.Text(columns[col], title, Skin.Head, Skin.Orange, "b12").style.marginTop = size[col] > 0 ? 14 : 0;
                size[col] += 80 + lines.Sum(l => l.Length);
                foreach (var line in lines) Skin.Paragraph(columns[col], line, Skin.White).style.marginBottom = 6;
            }
        }
    }
}
