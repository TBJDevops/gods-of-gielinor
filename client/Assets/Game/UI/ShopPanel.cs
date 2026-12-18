using System;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The bar at the bottom: level and experience, the units for sale, gold, and Ready. Dropping a unit on it sells it.</summary>
    public sealed class ShopPanel
    {
        public Action<int> OnBuy;
        public Action OnReroll, OnBuyXp, OnReady, OnLock;

        public readonly VisualElement Root;
        private const float CardW = 178, CardH = 126, Pic = 96;

        private readonly Ui _ui;
        private readonly VisualElement _cards, _xp;
        private readonly Label _level, _xpText, _gold, _hp, _units, _streak, _xpCost, _rerollCost, _sell;
        private readonly Button _buyXp, _reroll, _ready, _lock;
        private readonly VisualElement _lockIcon;
        private readonly Label _pay;
        private bool _locked;

        public ShopPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            var dock = Skin.Row(parent, Justify.Center);
            Skin.Abs(dock, bottom: 4, left: 0, right: 0);
            Root = Skin.Panel(dock, FlexDirection.Row, thin: true);

            var left = Skin.Column(Root);
            left.style.width = 182;
            left.style.marginRight = 6;
            left.style.justifyContent = Justify.SpaceBetween;
            var top = Skin.Column(left);
            var line = Skin.Row(top, Justify.SpaceBetween);
            _level = Skin.Text(line, "", Skin.Body, Skin.Orange, "b12");
            _xpText = Skin.Text(line, "", Skin.Body, Skin.White);
            _xp = Skin.Bar(top, 12, new Color(0.15f, 0.7f, 0.15f));
            ui.Tip.On(top, LevelTip, keep: false);
            _xp.style.transitionProperty = new System.Collections.Generic.List<StylePropertyName> { "width" };
            _xp.style.transitionDuration = new System.Collections.Generic.List<TimeValue> { new TimeValue(300, TimeUnit.Millisecond) };
            _buyXp = Priced(left, "Buy XP", () => OnBuyXp?.Invoke(), 182, out _xpCost);
            Key(_buyXp, "F");
            ui.Tip.On(_buyXp, LevelTip, keep: false);
            var shop = Skin.Row(left);
            _reroll = Priced(shop, "Reroll", () => OnReroll?.Invoke(), 136, out _rerollCost);
            Key(_reroll, "D");
            ui.TipText(_reroll, "Reroll", () => ui.Guide.Tip("reroll") + (ui.State?.FreeRerolls > 0 ? $" You have {ui.State.FreeRerolls} free." : ""));
            _lock = Skin.Button(shop, "", () => OnLock?.Invoke(), 42, 42);
            _lock.style.marginTop = _lock.style.marginBottom = _lock.style.marginRight = 0;
            _lock.style.alignItems = Align.Center;
            _lock.style.justifyContent = Justify.Center;
            _lockIcon = Skin.Icon(_lock, Glyphs.Icon("lock", Skin.Grey), 24);
            ui.TipText(_lock, "Lock the shop", () => ui.Guide.Tip("lock"));

            _cards = Skin.Row(Root);
            _cards.style.alignItems = Align.Stretch;

            var right = Skin.Column(Root);
            right.style.width = 186;
            right.style.marginLeft = 10;
            right.style.justifyContent = Justify.SpaceBetween;
            var purse = Skin.Row(right, Justify.SpaceBetween);
            var gold = Skin.Row(purse);
            _gold = Ui.Coins(gold, "", Skin.Head);
            _pay = Skin.Text(gold, "", Skin.Body, Skin.Grey);
            _pay.style.marginLeft = 4;
            _streak = Skin.Text(purse, "", Skin.Body, Skin.Green);
            ui.Tip.On(purse, GoldTip, keep: false);
            var facts = Skin.Row(right, Justify.SpaceBetween);
            var health = Skin.Row(facts);
            Skin.Icon(health, Osrs.OsrsFiles.Crisp("ui.skill.hitpoints"), 28);
            _hp = Skin.Text(health, "", Skin.Body, Skin.White, "b12");
            ui.Tip.On(health, () => Told(ui.Campaign != null ? "Lives" : "Health", ui.Guide.Tip(ui.Campaign != null ? "lives" : "health")), keep: false);
            var units = Skin.Row(facts);
            Skin.Icon(units, Glyphs.Icon("hex", new Color(0.75f, 0.68f, 0.5f)), 24).style.marginRight = 3;
            _units = Skin.Text(units, "", Skin.Body, Skin.White, "b12");
            ui.TipText(units, "Units on the board", () => ui.Guide.Tip("units"));
            _ready = Skin.Button(right, "Ready", () => OnReady?.Invoke(), 186, 50, size: Skin.Body);
            _ready.style.marginLeft = 0;
            _ready.style.marginBottom = 0;
            ui.TipText(_ready, null, () => ui.Guide.Tip("ready"));

            _sell = Skin.Text(Root, "", 48, Skin.Yellow, "q8");
            Skin.Abs(_sell, top: 0, left: 0, right: 0, bottom: 0);
            _sell.style.unityTextAlign = TextAnchor.MiddleCenter;
            _sell.style.backgroundColor = new Color(0.2f, 0.05f, 0.03f, 0.92f);
            _sell.style.display = DisplayStyle.None;
        }

        /// <summary>The key that does the same, on the corner of a button.</summary>
        private static void Key(VisualElement b, string key)
        {
            if (Application.isMobilePlatform) return;
            var e = Skin.Row(b, Justify.Center);
            Skin.Abs(e, top: -5, left: -5);
            e.style.width = e.style.height = 20;
            e.style.backgroundColor = new Color(0.1f, 0.08f, 0.06f);
            Skin.Border(e, 1, new Color(0.5f, 0.43f, 0.32f));
            Skin.Text(e, key, Skin.Small, Skin.White);
        }

        private static VisualElement Told(string title, string text)
        {
            var box = new VisualElement();
            box.style.maxWidth = 400;
            Skin.Text(box, title, Skin.Body, Skin.Orange, "b12");
            Skin.Paragraph(box, text, Skin.White);
            return box;
        }

        private static Button Priced(VisualElement parent, string text, Action click, float width, out Label cost)
        {
            var b = Skin.Button(parent, "", click, width, 42);
            b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.paddingLeft = b.style.paddingRight = width > 150 ? 14 : 9;
            Skin.Text(b, text, Skin.Body, Skin.Orange, "b12").style.flexGrow = 1;
            cost = Ui.Coins(b, "");
            return b;
        }

        /// <summary>What the next round pays, and why.</summary>
        private VisualElement GoldTip()
        {
            var box = new VisualElement();
            box.style.width = 420;
            Skin.Text(box, "Gold", Skin.Body, Skin.Orange, "b12");
            var pay = _ui.State?.NextIncome;
            if (pay != null)
            {
                Row("Next round", pay.Total, Skin.Yellow);
                Row("  every round", pay.Base, Skin.White);
                Row($"  for saving (at most {pay.InterestMax})", pay.Interest, Skin.White);
                Row("  for wins or losses in a row", pay.Streak, Skin.White);
                Skin.Line(box);
            }
            int streak = Mathf.Max(_ui.State?.WinStreak ?? 0, _ui.State?.LossStreak ?? 0);
            if (streak > 1) Skin.Text(box, _ui.State.WinStreak > 0 ? $"You won {streak} fights in a row." : $"You lost {streak} fights in a row.", Skin.Body, _ui.State.WinStreak > 0 ? Skin.Green : Skin.Red);
            Skin.Paragraph(box, _ui.Guide.Tip("gold"), Skin.White);
            return box;

            void Row(string name, int n, Color c)
            {
                var row = Skin.Row(box, Justify.SpaceBetween);
                Skin.Text(row, name, Skin.Body, c);
                Skin.Text(row, "+" + n, Skin.Body, c, "b12");
            }
        }

        /// <summary>Chances per cost at this level and the next.</summary>
        private VisualElement LevelTip()
        {
            var box = new VisualElement();
            box.style.width = 420;
            Skin.Text(box, "Level and experience", Skin.Body, Skin.Orange, "b12");
            Skin.Paragraph(box, _ui.Guide.Tip("level"), Skin.White);
            var e = _ui.Data.Economy;
            int level = _ui.State?.Level ?? 1;
            if (e == null) return box;
            Skin.Line(box);
            var head = Skin.Row(box);
            Skin.Text(head, "Chance by cost", Skin.Body, Skin.Grey).style.width = 160;
            for (int c = 1; c <= 5; c++) Cell(head, c.ToString(), Color.Lerp(Look.CostColor(c), Color.white, 0.3f));
            for (int l = level; l <= Mathf.Min(level + 1, e.MaxLevel); l++)
            {
                var row = Skin.Row(box);
                Skin.Text(row, "Level " + l, Skin.Body, l == level ? Skin.Yellow : Skin.Grey).style.width = 160;
                foreach (var pct in e.ShopOddsPct[l - 1]) Cell(row, pct + "%", l == level ? Skin.White : Skin.Grey);
            }
            return box;

            void Cell(VisualElement row, string text, Color c)
            {
                var t = Skin.Text(row, text, Skin.Body, c, "b12");
                t.style.width = 52;
                t.style.unityTextAlign = TextAnchor.MiddleRight;
            }
        }

        /// <summary>A key instead of a click: only when the button would work.</summary>
        public void Press(Action act, bool reroll)
        {
            if ((reroll ? _reroll : _buyXp).enabledInHierarchy) act?.Invoke();
        }

        public bool Locked => _locked;

        /// <param name="planning">Everything works.</param>
        /// <param name="on">The shop works, also during a fight.</param>
        public void SetPlanning(bool planning, bool on)
        {
            Root.SetEnabled(on);
            _ready.SetEnabled(planning);
            Root.style.opacity = on ? 1f : 0.85f; // the theme's default makes it hard to read
        }

        /// <param name="before">During a fight: the state before it, for what would give the result away.</param>
        public void Render(ClientState s, ClientState before = null)
        {
            var told = before ?? s;
            Changes(s, told);
            _level.text = "Level " + s.Level;
            _xpText.text = s.XpToNext > 0 ? $"{s.Xp}/{s.XpToNext}" : "max";
            _xp.style.width = Length.Percent(s.XpToNext > 0 ? Mathf.Clamp(100f * s.Xp / s.XpToNext, 0, 100) : 100);
            _gold.text = s.Gold.ToString();
            _hp.text = Mathf.Max(0, told.Hp).ToString();
            _units.text = $"{s.BoardCount}/{s.BoardSlots}";
            _units.style.color = s.BoardCount < s.BoardSlots ? Skin.Green : Skin.White;
            int streak = Mathf.Max(told.WinStreak, told.LossStreak);
            _streak.text = streak < 2 ? "" : told.WinStreak > 0 ? "W" + streak : "L" + streak;
            _streak.style.color = told.WinStreak > 0 ? Skin.Green : Skin.Red;
            _xpCost.text = s.XpCost.ToString();
            _pay.text = s.NextIncome != null ? "+" + s.NextIncome.Total : "";
            bool free = s.FreeRerolls > 0;
            _rerollCost.text = free ? "free" : s.RerollCost.ToString();
            _rerollCost.style.color = free ? Skin.Green : Skin.Yellow;
            _rerollCost.parent.ElementAt(0).style.display = free ? DisplayStyle.None : DisplayStyle.Flex; // the coin
            if (_locked != s.ShopLocked)
            {
                _locked = s.ShopLocked;
                _lockIcon.style.backgroundImage = Glyphs.Icon("lock", _locked ? Ui.Gold : Skin.Grey);
            }
            _buyXp.SetEnabled(s.Gold >= s.XpCost && s.XpToNext > 0);
            bool open = _ui.Campaign == null || _ui.Campaign.ShopOpen;
            _reroll.SetEnabled(open && (free || s.Gold >= s.RerollCost));
            _lock.SetEnabled(open);
            _cards.Clear();
            if (!open)
            {
                var shut = Skin.Well(_cards, 0);
                shut.style.width = 5 * (CardW + 6) - 6;
                shut.style.height = CardH;
                shut.style.marginLeft = shut.style.marginRight = 3;
                shut.style.alignItems = Align.Center;
                shut.style.justifyContent = Justify.Center;
                Skin.Text(shut, "The shop is closed", Skin.Head, Skin.Grey, "b12");
                Skin.Text(shut, "Fight with what you have", Skin.Body, Skin.Grey);
                return;
            }
            Deal(s);
            for (int i = 0; i < s.Shop.Count; i++) Card(s, i);
        }

        private int _hadGold = -1, _hadHp, _hadLevel;
        private string[] _dealt = new string[0];
        private float _dealtAt = -9;

        /// <summary>A new game: nothing has changed yet.</summary>
        public void Forget() { _hadGold = -1; _dealt = new string[0]; }

        /// <summary>Shows what came and went: gold, health, a level.</summary>
        private void Changes(ClientState s, ClientState told)
        {
            if (_hadGold >= 0)
            {
                int gold = s.Gold - _hadGold, hp = told.Hp - _hadHp;
                if (gold != 0) { Motion.Float(_gold, gold > 0 ? "+" + gold : gold.ToString(), gold > 0 ? Skin.Yellow : Skin.Grey); Motion.Punch(_gold, 1.25f); }
                if (hp < 0) { Motion.Float(_hp, hp.ToString(), Skin.Red); Motion.Deny(_hp, Skin.White); }
                if (s.Level > _hadLevel) { Motion.Punch(_level, 1.6f, 0.6f); Motion.Flash(_level.parent.parent, new Color(1f, 0.85f, 0.3f, 0.6f), 1f); }
            }
            _hadGold = s.Gold;
            _hadHp = told.Hp;
            _hadLevel = s.Level;
        }

        /// <summary>New cards are dealt one after the other; buying one leaves the others in peace.</summary>
        private void Deal(ClientState s)
        {
            for (int i = 0; i < s.Shop.Count; i++)
                if (s.Shop[i] != null && (i >= _dealt.Length || _dealt[i] != s.Shop[i])) { _dealtAt = Time.unscaledTime; break; }
            _dealt = s.Shop.ToArray();
        }

        private void Card(ClientState s, int slot)
        {
            var id = s.Shop[slot];
            if (id == null || !_ui.Data.HasUnit(id))
            {
                var empty = new VisualElement();
                empty.style.width = CardW;
                empty.style.height = CardH;
                empty.style.marginLeft = empty.style.marginRight = 3;
                empty.style.backgroundColor = new Color(0.08f, 0.065f, 0.05f, 0.55f);
                Skin.Border(empty, 2, new Color(0.07f, 0.055f, 0.04f));
                _cards.Add(empty);
                return;
            }
            var def = _ui.Data.Unit(id);
            bool affordable = s.Gold >= def.Cost;
            var card = Skin.Button(_cards, "", () => { if (!affordable) Motion.Deny(_gold, Skin.Yellow); OnBuy?.Invoke(slot); }, CardW, CardH,
                art: Skin.Card(Look.UnitColor(_ui.Data, id), Look.CostColor(def.Cost), CardW, CardH, 34));
            card.style.marginTop = card.style.marginBottom = 0;
            card.style.marginLeft = card.style.marginRight = 3;
            card.style.overflow = Overflow.Hidden;
            // Not disabled when too dear: its card must still explain it.
            int one = s.Units.Count(u => u.UnitId == id && u.Star == 1), two = s.Units.Count(u => u.UnitId == id && u.Star == 2);
            bool owned = s.Units.Any(u => u.UnitId == id);
            Motion.Appear(card, 0, 46, 0.22f, _dealtAt + slot * 0.045f - Time.unscaledTime, affordable ? 1f : owned ? 0.75f : 0.55f);
            if (s.ShopLocked) Skin.Abs(Skin.Icon(card, Glyphs.Icon("lock", Ui.Gold), 22), left: 9, bottom: owned ? 56 : 38);
            _ui.Tip.On(card, () => UnitCard.Build(_ui, def, 1));
            Draggable(card, slot, id, def.Name);
            Skin.Abs(Ui.Picture(card, id, Pic, def.Name), top: 6, left: (CardW - Pic) / 2);

            var traits = Skin.Column(card);
            Skin.Abs(traits, top: 9, left: 9);
            var shown = def.AllTraits().Where(t => _ui.Data.HasTrait(t) && Explain.Shown(_ui.Data.Trait(t))).ToList();
            foreach (var t in shown) _ui.TraitIcon(traits, t, shown.Count > 3 ? 20 : 26).style.marginBottom = 1;
            var cost = Skin.Row(card);
            Skin.Abs(cost, top: 7, right: 9);
            Ui.Coins(cost, def.Cost.ToString());

            if (owned) Mark(card, one, two);
            var name = Skin.Text(card, def.Name, Skin.Body, affordable ? Skin.Orange : Skin.Grey, "p11");
            Skin.Abs(name, left: 6, right: 6, bottom: 3);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            Skin.OneLine(name);
        }

        private static readonly Color Upgrade = new Color(1f, 0.78f, 0.1f), Have = new Color(0.2f, 0.85f, 0.95f);

        /// <summary>A unit the player has: a blue frame and how many, or a pulsing gold frame when buying it makes a star.</summary>
        private static void Mark(VisualElement card, int one, int two)
        {
            bool makes = one >= 2;
            var colour = makes ? Upgrade : Have;
            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            card.Insert(0, frame); // behind the picture
            Skin.Abs(frame, top: 0, left: 0, right: 0, bottom: 0);
            Skin.Border(frame, makes ? 5 : 3, colour);
            frame.style.backgroundColor = new Color(colour.r, colour.g, colour.b, makes ? 0.2f : 0.07f);
            if (makes) frame.schedule.Execute(() => frame.style.opacity = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f)).Every(33);

            var band = Skin.Row(card, Justify.Center);
            band.pickingMode = PickingMode.Ignore;
            Skin.Abs(band, left: makes ? 5 : 3, right: makes ? 5 : 3, bottom: 27);
            band.style.height = 24;
            band.style.alignItems = Align.Center;
            band.style.backgroundColor = makes ? new Color(0.36f, 0.22f, 0f, 0.94f) : new Color(0.02f, 0.17f, 0.21f, 0.9f);
            if (makes)
            {
                Skin.Text(band, "Upgrade", Skin.Body, Skin.Yellow, "b12").style.marginRight = 5;
                Ui.Stars(band, two >= 2 ? 3 : 2, 18);
            }
            else if (one > 0) Skin.Text(band, $"Have {one} of 3", Skin.Body, Skin.Cyan, "b12");
            else
            {
                Skin.Text(band, "Have", Skin.Body, Skin.Cyan, "b12").style.marginRight = 5;
                Ui.Stars(band, two > 0 ? 2 : 3, 18);
            }
        }

        /// <summary>True when a point of the panel is over the world, not the interface.</summary>
        public Func<Vector2, bool> OverWorld;

        /// <summary>The first card with a unit in it, for the autopilot.</summary>
        public VisualElement FirstCard => _cards.Query<Button>().First();
        /// <summary>For the autopilot's pointer: the card in a slot, and the buttons.</summary>
        public VisualElement CardAt(int slot) => slot >= 0 && slot < _cards.childCount ? _cards[slot] : null;
        public VisualElement RerollButton => _reroll;
        public VisualElement XpButton => _buyXp;
        public VisualElement ReadyButton => _ready;
        public VisualElement LockButton => _lock;

        /// <summary>A card can also be dragged out of the shop: let go over the bench or board, it is bought.</summary>
        private void Draggable(VisualElement card, int slot, string id, string name)
        {
            bool down = false;
            Vector2 from = default;
            VisualElement ghost = null;
            void End() { down = false; ghost?.RemoveFromHierarchy(); ghost = null; }
            card.RegisterCallback<PointerDownEvent>(e => { down = e.button == 0; from = e.position; }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerMoveEvent>(e =>
            {
                Vector2 at = e.position;
                if (!down || ghost == null && (at - from).magnitude < 14) return;
                if (ghost == null)
                {
                    _ui.Tip.Hide();
                    ghost = new VisualElement { pickingMode = PickingMode.Ignore };
                    card.panel.visualTree.Add(ghost);
                    Ui.Picture(ghost, id, Pic, name);
                    ghost.Query().ForEach(x => x.pickingMode = PickingMode.Ignore);
                }
                Skin.Abs(ghost, top: at.y - Pic / 2, left: at.x - Pic / 2);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerUpEvent>(e =>
            {
                bool buy = ghost != null && OverWorld != null && OverWorld(e.position);
                End();
                if (buy) OnBuy?.Invoke(slot);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerCaptureOutEvent>(_ => End());
            card.RegisterCallback<DetachFromPanelEvent>(_ => End());
        }

        public void SetSell(bool on, int value)
        {
            _sell.text = value > 0 ? $"Sell for {value} gold" : "Drop here to sell";
            _sell.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
