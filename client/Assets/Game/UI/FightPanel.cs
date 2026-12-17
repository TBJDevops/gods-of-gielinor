using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>What each unit did in a fight: counted from the events as they are shown, then replaced by the server's own report.</summary>
    public sealed class FightCount
    {
        public sealed class Row
        {
            public int Id, Team, Star, Physical, Magic, True, Taken, Shielded, Healed, Kills;
            public string Unit;
            public int Dealt => Physical + Magic + True;
        }

        public readonly Dictionary<int, Row> Rows = new Dictionary<int, Row>();
        public int YourTeam;
        public string Round = "";

        public void Add(Dictionary<string, object> e)
        {
            switch (J.Type(e))
            {
                case "spawn":
                    int id = J.Int(e, "src");
                    Rows[id] = new Row { Id = id, Team = J.Int(e, "team"), Unit = J.Str(e, "unit"), Star = J.Int(e, "star", 1) };
                    break;
                case "damage":
                    int amount = J.Int(e, "amount");
                    if (Of(e, "dst") is Row hit) { hit.Taken += amount; hit.Shielded += J.Int(e, "shielded"); }
                    if (!(Of(e, "src") is Row by)) break;
                    if (J.Str(e, "kind") == "physical") by.Physical += amount;
                    else if (J.Str(e, "kind") == "magic") by.Magic += amount;
                    else by.True += amount;
                    break;
                case "heal":
                    if (Of(e, "src") is Row healer) healer.Healed += J.Int(e, "amount");
                    break;
                case "death":
                    if (Of(e, "src") is Row killer) killer.Kills++;
                    break;
            }
        }

        private Row Of(Dictionary<string, object> e, string key) => Rows.TryGetValue(J.Int(e, key, -1), out var r) ? r : null;

        /// <summary>Takes over "report" from the combat message.</summary>
        public void Read(List<object> report)
        {
            if (report.Count == 0) return;
            Rows.Clear();
            foreach (var x in report)
            {
                var o = (Dictionary<string, object>)x;
                int id = J.Int(o, "id");
                Rows[id] = new Row
                {
                    Id = id, Team = J.Int(o, "team"), Unit = J.Str(o, "unit"), Star = J.Int(o, "star", 1), Physical = J.Int(o, "physical"), Magic = J.Int(o, "magic"), True = J.Int(o, "true"),
                    Taken = J.Int(o, "taken"), Shielded = J.Int(o, "shielded"), Healed = J.Int(o, "healed"), Kills = J.Int(o, "kills"),
                };
            }
        }
    }

    /// <summary>Under the scoreboard: damage dealt, taken or healed by each unit. Open during a fight, folded to one button while planning.</summary>
    public sealed class FightPanel
    {
        public readonly VisualElement Root;
        private static readonly Color Physical = new Color(0.86f, 0.36f, 0.2f), Magic = new Color(0.3f, 0.55f, 0.95f), Pure = new Color(0.92f, 0.9f, 0.85f),
            Taken = new Color(0.75f, 0.2f, 0.16f), Blocked = new Color(0.62f, 0.75f, 0.9f), Healed = new Color(0.2f, 0.75f, 0.3f);
        private static readonly string[] Icons = { "attack", "defence", "hitpoints" };
        private static readonly string[] Titles = { "Damage dealt", "Damage taken", "Healing done" };

        private readonly Ui _ui;
        private readonly VisualElement _list, _tabs;
        private readonly Button _fold;
        private readonly List<Line> _lines = new List<Line>();
        private FightCount _count;
        private int _tab;
        private bool _foes, _fighting, _open;
        /// <summary>Somebody else's fight: the sides go by the colour of their health bars.</summary>
        public bool Watching;
        private float _age;

        private sealed class Line
        {
            public VisualElement Box, Tile, Bar;
            public VisualElement[] Parts;
            public Label Number;
            public string Unit;
            public int Star, Id;
        }

        public FightPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
            Root.style.marginTop = 6;
            _fold = Skin.Button(Root, "", () => { _open = !_open; Draw(); }, 242, 40);
            _fold.style.width = StyleKeyword.Auto; // as wide as its column
            _fold.style.marginLeft = _fold.style.marginTop = _fold.style.marginBottom = 0;
            _tabs = Skin.Row(Root, Justify.SpaceBetween);
            _tabs.style.marginTop = 4;
            _list = Skin.Column(Root);
            Root.style.display = DisplayStyle.None;
        }

        /// <summary>A fight begins (shown, counting up) or is over (folded, with the server's numbers).</summary>
        public void Show(FightCount count, bool fighting)
        {
            _count = count;
            _open = _fighting = fighting;
            Draw();
        }

        public void SetOpen(bool open) { _open = open; Draw(); }

        public void SetTab(int tab, bool foes) { _tab = tab; _foes = foes; Draw(); }

        public void Tick()
        {
            if (!_fighting || !_open || (_age += Time.deltaTime) < 0.25f) return;
            _age = 0;
            Fill();
        }

        private void Draw()
        {
            Root.style.display = _count != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (_count == null) return;
            _fold.text = _open ? Titles[_tab] : "Fight report";
            _tabs.Clear();
            _tabs.style.display = _list.style.display = _open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_open) return;
            var kinds = Skin.Row(_tabs);
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var b = Skin.Button(kinds, "", () => { _tab = n; Draw(); }, 42, 38, selected: i == _tab);
                b.style.marginLeft = 0;
                b.style.marginRight = 2;
                b.style.alignItems = Align.Center;
                b.style.justifyContent = Justify.Center;
                Skin.Icon(b, Osrs.OsrsFiles.Crisp("ui.skill." + Icons[i]) ?? Glyphs.Icon(i == 0 ? "bolt" : i == 1 ? "lock" : "drop", Ui.Gold), 24);
                _ui.TipText(b, Titles[i], () => Key(n));
            }
            var side = Skin.Button(_tabs, Watching ? _foes ? "Red" : "Green" : _foes ? "Foe" : "You", () => { _foes = !_foes; Draw(); }, 92, 38);
            side.style.marginRight = 0;
            side.style.color = _foes ? Skin.Red : Skin.Green;
            Fill();
        }

        private static string Key(int tab)
        {
            string C(Color c, string text) => $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{text}</color>";
            return tab == 0 ? $"{C(Physical, "Physical")}, {C(Magic, "magic")} and {C(Pure, "true")} damage." : tab == 1 ? $"{C(Taken, "Health lost")} and {C(Blocked, "stopped by shields")}." : "Health given back, to itself and to others.";
        }

        private void Fill()
        {
            int Sum(FightCount.Row r) => _tab == 0 ? r.Dealt : _tab == 1 ? r.Taken : r.Healed;
            int team = _foes ? 1 - _count.YourTeam : _count.YourTeam;
            // As many as fit above the shop.
            float room = Root.panel == null || float.IsNaN(Root.worldBound.yMin) ? 400 : Root.panel.visualTree.layout.height - Root.worldBound.yMin - 260;
            int max = Mathf.Clamp(Mathf.FloorToInt(room / 42f), 3, 10);
            var rows = _count.Rows.Values.Where(r => r.Team == team).OrderByDescending(Sum).ThenBy(r => r.Id).Take(max).ToList();
            int top = Mathf.Max(1, rows.Select(Sum).DefaultIfEmpty(1).Max());
            while (_lines.Count < rows.Count) _lines.Add(New());
            for (int i = 0; i < _lines.Count; i++)
            {
                var l = _lines[i];
                l.Box.style.display = i < rows.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= rows.Count) continue;
                var r = rows[i];
                l.Id = r.Id;
                if (l.Unit != r.Unit || l.Star != r.Star)
                {
                    l.Unit = r.Unit;
                    l.Star = r.Star;
                    l.Tile.Clear();
                    _ui.UnitTile(l.Tile, r.Unit, 38, r.Star, card: false).pickingMode = PickingMode.Ignore;
                }
                l.Number.text = Sum(r).ToString();
                float full = 100f / top;
                int[] part = _tab == 0 ? new[] { r.Physical, r.Magic, r.True } : _tab == 1 ? new[] { r.Taken - r.Shielded, r.Shielded, 0 } : new[] { r.Healed, 0, 0 };
                Color[] c = _tab == 0 ? new[] { Physical, Magic, Pure } : _tab == 1 ? new[] { Taken, Blocked, Pure } : new[] { Healed, Pure, Pure };
                for (int k = 0; k < 3; k++)
                {
                    l.Parts[k].style.width = Length.Percent(part[k] * full);
                    l.Parts[k].style.backgroundColor = c[k];
                }
            }
        }

        private Line New()
        {
            var l = new Line { Box = Skin.Row(_list), Parts = new VisualElement[3] };
            l.Box.style.height = 42;
            l.Tile = Skin.Column(l.Box);
            l.Tile.style.width = 44;
            l.Tile.style.marginTop = 4;
            var mid = Skin.Column(l.Box);
            mid.style.flexGrow = 1;
            l.Bar = Skin.Row(mid);
            l.Bar.style.height = 16;
            l.Bar.style.backgroundColor = new Color(0.1f, 0.08f, 0.06f);
            Skin.Border(l.Bar, 2, Color.black);
            for (int k = 0; k < 3; k++)
            {
                l.Parts[k] = Skin.Column(l.Bar);
                l.Parts[k].style.height = Length.Percent(100);
            }
            l.Number = Skin.Text(l.Box, "", Skin.Body, Skin.White, "b12");
            l.Number.style.width = 66;
            l.Number.style.unityTextAlign = TextAnchor.MiddleRight;
            _ui.Tip.On(l.Box, () => Tip(l.Id), keep: false);
            return l;
        }

        private VisualElement Tip(int id)
        {
            if (_count == null || !_count.Rows.TryGetValue(id, out var r) || !_ui.Data.HasUnit(r.Unit)) return null;
            var box = new VisualElement();
            box.style.width = 300;
            var head = Skin.Row(box);
            Skin.Text(head, _ui.Data.Unit(r.Unit).Name, Skin.Body, Skin.Orange, "b12").style.flexGrow = 1;
            Ui.Stars(head, r.Star, 18);
            Skin.Line(box);
            Fact("Damage dealt", r.Dealt, Skin.White);
            if (r.Physical > 0) Fact("  physical", r.Physical, Physical);
            if (r.Magic > 0) Fact("  magic", r.Magic, Magic);
            if (r.True > 0) Fact("  true", r.True, Pure);
            Fact("Damage taken", r.Taken, Skin.White);
            if (r.Shielded > 0) Fact("  by shields", r.Shielded, Blocked);
            if (r.Healed > 0) Fact("Healing done", r.Healed, Healed);
            Fact("Kills", r.Kills, Skin.White);
            return box;

            void Fact(string name, int n, Color c)
            {
                var row = Skin.Row(box, Justify.SpaceBetween);
                Skin.Text(row, name, Skin.Body, c);
                Skin.Text(row, n.ToString(), Skin.Body, c, "b12");
            }
        }
    }
}
