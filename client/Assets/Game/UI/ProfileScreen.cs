using System;
using System.Globalization;
using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The player's profile: a live preview of the avatar with the name on the left, and on the right the items of one slot or
    /// the player's record. Picking an item tries it on; owned items are used at once, others can be unlocked with points.
    /// </summary>
    public sealed class ProfileScreen
    {
        private static readonly (string id, string name)[] Tabs = { ("icon", "Icons"), ("frame", "Frames"), ("backdrop", "Backdrops"), ("title", "Titles"), ("record", "Record") };

        private readonly Ui _ui;
        private readonly Action<Dialog> _show;
        private readonly Action _back;
        private PlayerLook _trying;
        private string _tab = "icon", _picked;
        private Vector2 _scroll;
        private CardGrid _grid;
        private Dialog _shown; // an online account answers later, and the window may be gone by then

        /// <param name="show">Puts the window on screen, replacing the last one.</param>
        public ProfileScreen(Ui ui, Action<Dialog> show, Action back)
        {
            _ui = ui;
            _show = show;
            _back = back;
        }

        /// <param name="pick">An item to try on.</param>
        public void Open(string tab = "icon", string pick = null)
        {
            _tab = tab;
            _scroll = Vector2.zero;
            _grid = null;
            TryOn(pick);
        }

        private void TryOn(string id)
        {
            _trying = _ui.Profile.Look.Copy();
            _picked = id;
            if (id != null) _trying[_tab] = id;
            Draw();
        }

        private void Use(string id)
        {
            var look = _ui.Profile.Look.Copy();
            look[_tab] = id;
            var from = _shown;
            _ui.Profile.Patch(null, null, look, error => { if (Told(error) && from.panel != null) TryOn(id); });
        }

        /// <summary>False after showing what went wrong.</summary>
        private bool Told(string error)
        {
            if (error != null) _ui.Say(OnlineScreens.Explain(error));
            return error == null;
        }

        private void Draw()
        {
            if (_grid != null) _scroll = _grid.Offset;
            var d = new Dialog("Profile", 1356, 880, back: _back);
            var columns = Skin.Row(d.Body);
            columns.style.flexGrow = 1;
            columns.style.flexShrink = 1;
            columns.style.flexBasis = 0;
            columns.style.alignItems = Align.Stretch;
            Left(columns, d);

            var right = Skin.Column(columns);
            right.style.flexGrow = 1;
            right.style.flexBasis = 0;
            var tabs = Skin.Choice(right, Tabs.Select(t => t.name).ToList(), Array.FindIndex(Tabs, t => t.id == _tab), i => Open(Tabs[i].id), 170, 48);
            tabs.style.marginBottom = 6;
            if (_tab == "record") Record(right);
            else Items(right);
            _shown = d;
            _show(d);
        }

        private void Left(VisualElement parent, Dialog d)
        {
            var left = Skin.Well(parent, 18);
            left.style.width = 390;
            left.style.marginRight = 14;
            left.style.alignItems = Align.Center;
            Avatar.Build(_ui, left, _trying, 260).style.marginTop = 6;
            Skin.Text(left, Avatar.Title(_ui, _trying), Skin.Head, Skin.Cyan, "b12").style.marginTop = 10;

            var name = Skin.Field(left, null, _ui.Profile.Name, 320);
            name.maxLength = Profile.NameLength;
            name.style.marginTop = 6;
            name.Q(TextField.textInputUssName).style.unityTextAlign = TextAnchor.MiddleCenter;
            name.RegisterCallback<FocusOutEvent>(_ => Rename(name));
            name.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Rename(name); });
            Skin.Text(left, "Click the name to change it", Skin.Body, Skin.Grey);
            if (_ui.Profile is AccountProfile a)
            {
                Rank.Badge(left, a.Rating, Skin.Head).style.marginTop = 6;
                Skin.Button(left, "Account", () => _ui.Online.Account("overview"), 300, 48).style.color = a.Registered ? Skin.Orange : Skin.Yellow;
            }
            else Skin.Text(left, "Offline profile", Skin.Body, Skin.Grey).style.marginTop = 6;

            // What is being tried on, with the button that unlocks it.
            var item = _picked == null || _tab == "record" ? null : _ui.Data.Cosmetics.Slot(_tab).Find(c => c.Id == _picked);
            VisualElement offer = null;
            if (item != null && !_ui.Profile.Owns(_tab, item.Id))
            {
                offer = Skin.Column(left);
                offer.style.alignItems = Align.Center;
                offer.style.marginTop = StyleKeyword.Auto;
                Skin.Text(offer, item.Name, Skin.Head, Skin.Orange, "b12");
                if (_ui.Profile.FromCampaign(_tab, item.Id))
                {
                    var from = Skin.Paragraph(offer, ItemState.Source(_ui, _tab, item.Id), Skin.Cyan);
                    from.style.unityTextAlign = TextAnchor.MiddleCenter;
                    from.style.maxWidth = 340;
                }
                else Offer();
            }
            void Offer()
            {
                int missing = item.Price - _ui.Profile.Points;
                var b = Skin.Button(offer, missing <= 0 ? $"Unlock for {item.Price} points" : $"{missing} more points needed",
                    () => _ui.Profile.Unlock(_tab, item.Id, error => { if (error == null) Audio.Sound.Jingle("unlock"); if (Told(error) && d.panel != null) Use(item.Id); }), 340, 56, size: Skin.Body);
                b.SetEnabled(missing <= 0);
                if (missing <= 0) b.style.color = Skin.Yellow;
            }
            var purse = Skin.Column(left);
            purse.style.alignItems = Align.Center;
            purse.style.marginTop = item != null ? 10 : StyleKeyword.Auto;
            MenuScreen.Points(purse, _ui.Profile.Points, Skin.Head);
            var how = Skin.Paragraph(purse, "Win fights and finish high to earn more.", Skin.Grey);
            how.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        private void Rename(TextField field)
        {
            if (Profile.CleanName(field.value) == _ui.Profile.Name) { field.SetValueWithoutNotify(_ui.Profile.Name); return; }
            _ui.Profile.Patch(field.value, null, null, error => { Told(error); field.SetValueWithoutNotify(_ui.Profile.Name); });
        }

        private void Items(VisualElement parent)
        {
            _grid = new CardGrid(parent);
            var group = _grid.Group();
            bool title = _tab == "title";
            foreach (var c in _ui.Data.Cosmetics.Slot(_tab))
            {
                bool owned = _ui.Profile.Owns(_tab, c.Id), used = _ui.Profile.Look[_tab] == c.Id, picked = c.Id == _trying[_tab];
                var tile = Skin.Button(group, "", () => { if (owned) Use(c.Id); else TryOn(c.Id); }, title ? 264 : 160, title ? 88 : 196, selected: picked);
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.SpaceBetween;
                tile.style.paddingTop = tile.style.paddingBottom = 12;
                if (!title)
                {
                    var look = _trying.Copy();
                    look[_tab] = c.Id;
                    var a = Avatar.Build(_ui, tile, look, 96);
                    if (!owned) a.style.opacity = 0.75f;
                }
                var name = Skin.Text(tile, c.Name, Skin.Body, picked ? Skin.Yellow : Skin.Orange, title ? "b12" : "p11");
                name.style.marginLeft = name.style.marginRight = -10; // up to the tile's edge
                ItemState.Tag(_ui, Skin.Row(tile), _tab, c.Id, owned, used, c.Price);
            }
            if (_scroll.y > 0) _grid.Offset = _scroll;
        }

        private void Record(VisualElement parent)
        {
            _grid = null;
            var p = _ui.Profile;
            var totals = Skin.Row(parent);
            Total("Games", p.Games.ToString());
            Total("Wins", p.Wins.ToString());
            Total("Top 4", p.Top4.ToString());
            Total("Average place", p.History.Count == 0 ? "-" : p.History.Average(g => g.Placement).ToString("0.0", CultureInfo.InvariantCulture));

            var grid = new CardGrid(parent);
            var list = grid.Group("Recent games");
            list.style.flexDirection = FlexDirection.Column;
            list.style.flexWrap = Wrap.NoWrap;
            if (p.History.Count == 0) Skin.Text(list, "Your finished games appear here.", Skin.Body, Skin.Grey);
            foreach (var g in p.History)
            {
                var row = Skin.Row(list);
                row.style.height = 50;
                row.style.borderBottomWidth = 2;
                row.style.borderBottomColor = new Color(0.3f, 0.26f, 0.21f);
                Skin.Text(row, PlayerCard.Ordinal(g.Placement), Skin.Head, g.Placement == 1 ? Skin.Yellow : g.Placement <= 4 ? Skin.Green : Skin.Grey, "b12").style.width = 84;
                if (g.Patron != null) Skin.Icon(row, Glyphs.God(g.Patron), 32);
                Skin.Text(row, Hud.Cap(g.Patron) ?? "", Skin.Body, Skin.White).style.marginLeft = 8;
                var champion = _ui.Data.Champions.FirstOrDefault(c => c.Id == g.Champion);
                Skin.Text(row, champion == null ? "" : "with " + champion.Name, Skin.Body, Skin.White).style.marginLeft = 8;
                var day = Skin.Text(row, Day(g.EndedAt), Skin.Body, Skin.Grey);
                day.style.flexGrow = 1;
                day.style.unityTextAlign = TextAnchor.MiddleRight;
                if (g.RatingChange != 0)
                {
                    var moved = Skin.Text(row, (g.RatingChange > 0 ? "+" : "") + g.RatingChange + " rating", Skin.Body, g.RatingChange > 0 ? Skin.Green : Skin.Red);
                    moved.style.width = 130;
                    moved.style.unityTextAlign = TextAnchor.MiddleRight;
                }
                var won = Skin.Text(row, "+" + g.Points, Skin.Body, Skin.Yellow, "b12");
                won.style.width = 90;
                won.style.marginRight = 8;
                won.style.unityTextAlign = TextAnchor.MiddleRight;
            }

            void Total(string label, string value)
            {
                var box = Skin.Well(totals, 10);
                box.style.flexGrow = 1;
                box.style.flexBasis = 0;
                box.style.alignItems = Align.Center;
                box.style.marginLeft = box.style.marginRight = 3;
                box.style.marginBottom = 8;
                Skin.Text(box, value, Skin.Head, Skin.Yellow, "b12");
                Skin.Text(box, label, Skin.Body, Skin.White);
            }
        }

        private static string Day(string iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("d MMMM", CultureInfo.InvariantCulture) : "";
    }
}
