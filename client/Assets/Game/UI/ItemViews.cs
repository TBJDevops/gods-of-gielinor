using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Osrs;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>How an item looks everywhere: its OSRS picture on a tile framed by what kind it is. Without pictures, its initials.</summary>
    public static class ItemTile
    {
        private static readonly Color Component = new Color(0.5f, 0.47f, 0.42f), Finished = new Color(0.9f, 0.66f, 0.18f), Supplies = new Color(0.4f, 0.55f, 0.3f);

        /// <summary>What every item lies on: light enough for black daggers and dark staffs.</summary>
        public static readonly Color Ground = new Color(0.56f, 0.49f, 0.37f);

        public static Color ColorOf(Ui ui, ItemDef i)
        {
            if (i == null || i.Kind == ItemKind.Component) return Component;
            if (i.Kind == ItemKind.Combined) return Finished;
            if (i.Kind == ItemKind.Sack) return Supplies;
            return i.Domain != null && ui.Data.HasTrait(i.Domain) && ui.Data.Trait(i.Domain).God is string god ? Look.Bright(Look.GodColor(god)) : Finished;
        }

        /// <param name="card">Show the item's card while the pointer is on it.</param>
        public static VisualElement Build(Ui ui, VisualElement parent, string id, float size, bool card = true)
        {
            var item = Explain.FindItem(ui.Data, id);
            var e = new VisualElement();
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.marginRight = e.style.marginBottom = 4;
            var c = ColorOf(ui, item);
            e.style.backgroundImage = Skin.Ground(Ground, size, 0.72f);
            Skin.Border(e, size >= 60 ? 3 : 2, c);
            float inset = size >= 40 ? 3 : 1, inside = size - 2 * inset - (size >= 60 ? 6 : 4);
            Skin.Abs(Icon(ui, e, id, inside), top: inset, left: inset);
            parent?.Add(e);
            if (card && item != null)
            {
                ui.Tip.On(e, () => ItemCard.Build(ui, item));
                // The right button, or a finger that stays for a moment.
                IVisualElementScheduledItem held = null;
                e.RegisterCallback<PointerDownEvent>(d =>
                {
                    if (d.button == 1) { ui.Inspect?.Invoke(id); d.StopPropagation(); }
                    else if (d.pointerType == UnityEngine.UIElements.PointerType.touch) held = e.schedule.Execute(() => ui.Inspect?.Invoke(id)).StartingIn(550);
                });
                e.RegisterCallback<PointerMoveEvent>(d => { if (d.deltaPosition.sqrMagnitude > 9) held?.Pause(); });
                e.RegisterCallback<PointerUpEvent>(_ => held?.Pause());
                e.RegisterCallback<PointerLeaveEvent>(_ => held?.Pause());
            }
            return e;
        }

        /// <summary>The picture alone.</summary>
        public static VisualElement Icon(Ui ui, VisualElement parent, string id, float size)
        {
            var e = Skin.Icon(parent, OsrsFiles.Icon("item." + id), size);
            if (OsrsFiles.Icon("item." + id) == null) Initials(e, Explain.FindItem(ui.Data, id)?.Name ?? id, size);
            return e;
        }

        public static void Initials(VisualElement e, string name, float size)
        {
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            var words = name.Split(' ');
            var text = words.Length > 1 && size >= 30 ? "" + words[0][0] + char.ToUpperInvariant(words[words.Length - 1][0]) : name.Substring(0, 1);
            Skin.Text(e, text, size >= 60 ? Skin.Head : size >= 22 ? Skin.Body : Skin.Small, Skin.White, "b12");
        }
    }

    /// <summary>Everything about one item: what it is made of, its stats, what it does, who it suits, and what a component makes.</summary>
    public static class ItemCard
    {
        public const float Width = 400;

        /// <param name="title">A line above the item ("This makes"), or null.</param>
        /// <param name="recipes">List what a component makes.</param>
        public static VisualElement Build(Ui ui, ItemDef item, string title = null, bool recipes = true, float width = Width, Action<string> click = null)
        {
            var card = new VisualElement();
            card.style.width = width;
            if (title != null) Skin.Paragraph(card, title, Skin.Cyan).style.marginBottom = 6;
            var head = Skin.Row(card);
            head.style.alignItems = Align.FlexStart;
            ItemTile.Build(ui, head, item.Id, 84, card: false).style.marginRight = 12;
            var text = Skin.Column(head);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            Skin.Paragraph(text, item.Name, Skin.Orange, Skin.Head, "b12").style.marginTop = -4;
            Skin.Text(text, Explain.ItemKindName(item), Skin.Body, Skin.Grey);
            if (item.Recipe.Count == 2)
            {
                var made = Skin.Row(card);
                made.style.marginTop = 2;
                for (int i = 0; i < 2; i++)
                {
                    var part = ui.Data.Items.Find(item.Recipe[i]);
                    if (i == 1) Skin.Text(made, "+", Skin.Body, Skin.Grey).style.marginRight = 4;
                    var tile = ItemTile.Build(ui, made, part.Id, 34, card: false);
                    tile.style.marginBottom = 0;
                    if (click != null) tile.RegisterCallback<ClickEvent>(_ => click(part.Id));
                    Skin.OneLine(Skin.Text(made, part.Name, Skin.Body, Skin.White, "p11"));
                }
            }
            if (item.Stats.Count > 0 || item.Text.Length > 0) Skin.Line(card);
            foreach (var s in item.Stats) Stat(card, s);
            if (item.Text.Length > 0)
            {
                var t = Skin.Paragraph(card, Explain.Item(item), Skin.White);
                t.style.marginTop = item.Stats.Count > 0 ? 6 : 0;
            }
            if (item.GoodOn.Count > 0) Skin.Text(card, "Good on: " + string.Join(", ", item.GoodOn), Skin.Body, Skin.Cyan).style.marginTop = 6;
            if (item.Kind == ItemKind.Component && recipes) Recipes(ui, card, item, click);
            if (click == null && recipes && ui.Inspect != null && ui.State != null) Skin.Text(card, "Right-click to keep this open", Skin.Body, Skin.Grey).style.marginTop = 6;
            return card;
        }

        private static void Stat(VisualElement parent, StatBonus s)
        {
            var row = Skin.Row(parent);
            row.style.minHeight = 28;
            Skin.Icon(row, IconOf(s.Kind), 24).style.marginRight = 7;
            var one = new ItemDef();
            one.Stats.Add(s);
            Skin.Text(row, Describe.Stats(one), Skin.Body, Skin.Green);
        }

        private static Texture2D IconOf(StatKind k)
        {
            switch (k)
            {
                case StatKind.MaxHp: return OsrsFiles.Crisp("ui.skill.hitpoints");
                case StatKind.AttackDamage: return OsrsFiles.Crisp("ui.skill.attack");
                case StatKind.Armor: return OsrsFiles.Crisp("ui.skill.defence");
                case StatKind.MagicResist: return OsrsFiles.Crisp("ui.skill.prayer");
                case StatKind.AttackSpeedPm: return OsrsFiles.Crisp("ui.skill.agility");
                case StatKind.AbilityPowerPm: return OsrsFiles.Crisp("ui.skill.magic");
                case StatKind.StartMana: return Glyphs.Icon("drop", new Color(0.3f, 0.6f, 1f));
                default: return Glyphs.Icon("star", Ui.Gold);
            }
        }

        /// <summary>What this component becomes with each other one; those the player can make now are lit.</summary>
        private static void Recipes(Ui ui, VisualElement card, ItemDef item, Action<string> click)
        {
            Skin.Line(card);
            Skin.Text(card, "Combine it with", Skin.Body, Skin.Orange, "b12").style.marginBottom = 3;
            var bag = ui.State?.Inventory;
            foreach (var other in ui.Data.Items.Of(ItemKind.Component))
            {
                var made = ui.Data.Items.Combine(item, other);
                if (made == null) continue;
                bool have = bag != null && bag.Count(x => x == other.Id) > (other == item ? 1 : 0);
                var row = Skin.Row(card);
                row.style.height = 38;
                ItemTile.Build(ui, row, other.Id, 34, card: false).style.marginBottom = 0;
                Skin.Text(row, "=", Skin.Body, Skin.Grey).style.marginRight = 4;
                ItemTile.Build(ui, row, made.Id, 34, card: false).style.marginBottom = 0;
                Skin.OneLine(Skin.Text(row, made.Name, Skin.Body, have ? Skin.Yellow : Skin.White, have ? "b12" : "p11"));
                if (click == null) continue;
                row.pickingMode = PickingMode.Position;
                row.RegisterCallback<ClickEvent>(_ => click(made.Id));
                row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f));
                row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = StyleKeyword.Null);
            }
        }
    }

    /// <summary>Divine favors: their tile and card.</summary>
    public static class FavorView
    {
        public static readonly string[] TierNames = { "Steel", "Rune", "Dragon" };

        public static Color ColorOf(FavorTier t) =>
            t == FavorTier.Dragon ? new Color(0.82f, 0.2f, 0.14f) : t == FavorTier.Rune ? new Color(0.28f, 0.62f, 0.78f) : new Color(0.6f, 0.63f, 0.68f);

        public static VisualElement Tile(Ui ui, VisualElement parent, string id, float size, bool card = true)
        {
            var f = Explain.FindFavor(ui.Data, id);
            var c = f == null ? Color.grey : ColorOf(f.Tier);
            var e = new VisualElement();
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.marginRight = e.style.marginBottom = 4;
            e.style.backgroundImage = Skin.Ground(ItemTile.Ground, size, 0.72f);
            Skin.Border(e, 3, c);
            Skin.Abs(Picture(e, f, size - 12), top: 3, left: 3);
            parent?.Add(e);
            if (card && f != null) ui.Tip.On(e, () => Card(ui, f));
            return e;
        }

        public static VisualElement Picture(VisualElement parent, FavorDef f, float size)
        {
            var tex = f == null ? null : OsrsFiles.Icon("favor." + f.Id);
            var e = Skin.Icon(parent, tex, size);
            if (tex == null && f != null) ItemTile.Initials(e, f.Name, size);
            return e;
        }

        public static VisualElement Card(Ui ui, FavorDef f)
        {
            var card = new VisualElement();
            card.style.width = 380;
            var head = Skin.Row(card);
            Tile(ui, head, f.Id, 64, card: false).style.marginRight = 10;
            var text = Skin.Column(head);
            text.style.flexShrink = 1;
            Skin.Paragraph(text, f.Name, Skin.Orange, Skin.Head, "b12").style.marginTop = -4;
            Skin.Text(text, TierNames[(int)f.Tier] + " favor", Skin.Body, Color.Lerp(ColorOf(f.Tier), Color.white, 0.3f));
            Skin.Line(card);
            Skin.Paragraph(card, Explain.Favor(f), Skin.White);
            return card;
        }
    }

    /// <summary>What giving an item to a unit, or putting it on another item, would do. Only for the preview: the server decides.</summary>
    public readonly struct ItemUse
    {
        /// <summary>The item that comes out of it, or null.</summary>
        public readonly ItemDef Result;
        /// <summary>Why it won't work, or null.</summary>
        public readonly string Problem;
        public readonly bool Combines, Empties;

        private ItemUse(ItemDef result, string problem, bool combines = false, bool empties = false)
        {
            Result = result;
            Problem = problem;
            Combines = combines;
            Empties = empties;
        }

        public static ItemUse OnItem(GameData data, string a, string b)
        {
            var made = data.Items.Combine(data.Items.Get(a), data.Items.Get(b));
            return made != null ? new ItemUse(made, null, combines: true) : new ItemUse(null, "Only two components make an item");
        }

        public static ItemUse OnUnit(GameData data, string id, OwnedUnitInfo u)
        {
            var item = data.Items.Get(id);
            var name = data.HasUnit(u.UnitId) ? data.Unit(u.UnitId).Name : "This unit";
            if (u.Guest) return new ItemUse(null, name + " is a guest and keeps their own gear");
            if (item.Kind == ItemKind.Sack) return u.Items.Count == 0 ? new ItemUse(null, name + " has no items to take off") : new ItemUse(item, null, empties: true);
            var loose = item.Kind != ItemKind.Component ? null : u.Items.Select(i => data.Items.Find(i)).FirstOrDefault(i => i != null && i.Kind == ItemKind.Component);
            if (loose != null) return new ItemUse(data.Items.Combine(loose, item), null, combines: true);
            if (item.Domain != null && (data.Unit(u.UnitId).AllTraits().Contains(item.Domain) || u.Items.Any(i => data.Items.Find(i)?.Domain == item.Domain)))
                return new ItemUse(null, name + " already counts for " + data.Trait(item.Domain).Name);
            if (u.Items.Count >= u.ItemSlots) return new ItemUse(null, name + " can't hold more items");
            return new ItemUse(item, null);
        }
    }
}
