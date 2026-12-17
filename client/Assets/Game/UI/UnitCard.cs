using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Units;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>Everything about one unit, the same wherever it is opened from: shop, board, scoreboard, guide, champion offer.</summary>
    public static class UnitCard
    {
        public const float Width = 430;

        /// <param name="pickStar">In the guide: buttons that show the card for another star.</param>
        /// <param name="live">The unit on the board or in a fight, for its health right now.</param>
        public static VisualElement Build(Ui ui, UnitDef def, int star, Action<int> pickStar = null, UnitView live = null, IList<string> items = null)
        {
            if (live != null) items = live.Items;
            var held = (items ?? new string[0]).Select(i => Explain.FindItem(ui.Data, i)).Where(i => i != null).ToList();
            int slots = live != null && live.OwnedId >= 0 ? ui.State?.Find(live.OwnedId)?.ItemSlots ?? 3 : held.Count;
            var card = new VisualElement();
            card.style.width = Width;

            Header(ui, card, def, star, pickStar, live);
            Skin.Line(card);
            Stats(card, def, star, held);
            if (slots > 0 && def.Category != UnitCategory.Creep) Held(ui, card, held, slots);
            if (def.AllTraits().Any(t => ui.Data.HasTrait(t) && Explain.Shown(ui.Data.Trait(t))))
            {
                Skin.Line(card);
                foreach (var t in def.AllTraits())
                    if (ui.Data.HasTrait(t) && Explain.Shown(ui.Data.Trait(t))) Trait(ui, card, ui.Data.Trait(t));
            }
            if (Explain.HasAbility(def))
            {
                Skin.Line(card);
                Ability(card, def, star);
            }
            return card;
        }

        private static void Header(Ui ui, VisualElement card, UnitDef def, int star, Action<int> pickStar, UnitView live)
        {
            var head = Skin.Row(card);
            head.style.alignItems = Align.FlexStart;
            ui.UnitTile(head, def.Id, 104, card: false).style.marginRight = 12;
            var text = Skin.Column(head);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            var name = Skin.Paragraph(text, def.Name, Skin.Orange, Skin.Head, "b12");
            name.style.marginTop = -4;
            var line = Skin.Row(text);
            if (pickStar == null)
            {
                if (def.Category != UnitCategory.Creep || star > 1) Ui.Stars(line, star, 24).style.marginRight = 10;
            }
            else
                for (int s = 1; s <= 3; s++)
                {
                    int n = s;
                    var b = Skin.Button(line, "", () => pickStar(n), 18 + 18 * s, 36, selected: s == star);
                    b.style.marginLeft = 0;
                    b.style.alignItems = Align.Center;
                    b.style.justifyContent = Justify.Center;
                    Ui.Stars(b, s, 18);
                }
            if (def.Category != UnitCategory.Creep && def.Category != UnitCategory.Hero) Ui.Coins(line, def.Cost.ToString());
            var from = Skin.Text(line, Explain.Origin(ui.Data, def), Skin.Body, Skin.Grey);
            from.style.marginLeft = 10;
            Skin.Paragraph(text, Explain.Role(def), Skin.Cyan);

            if (live != null && live.CombatId >= 0)
                Skin.Text(text, $"{Mathf.Max(0, live.Hp)} of {live.MaxHp} health" + (live.Shield > 0 ? $", {live.Shield} shield" : ""), Skin.Body, Skin.Green);
            else if (live != null && live.HpPm != live.PowerPm) Skin.Paragraph(text, $"A boss: {live.HpPm / 1000f:0.#} times the health and {live.PowerPm / 1000f:0.#} times the damage below", Skin.Red);
            else if (live != null && live.PowerPm != 1000) Skin.Paragraph(text, $"{live.PowerPm / 10f:0.#}% health and damage in this round", live.PowerPm > 1000 ? Skin.Red : Skin.Green);
            else if (live != null && live.OwnedId >= 0 && ui.State?.Find(live.OwnedId)?.Guest == true) Skin.Paragraph(text, ui.Guide.Tip("guest"), Skin.Green);
            else if (ui.State != null && def.Category != UnitCategory.Creep && def.Category != UnitCategory.Hero) Copies(ui, text, def);
        }

        /// <summary>How close the player is to the next star.</summary>
        private static void Copies(Ui ui, VisualElement parent, UnitDef def)
        {
            for (int star = 2; star >= 1; star--)
            {
                int have = ui.State.Units.Count(u => u.UnitId == def.Id && u.Star == star);
                if (have == 0) continue;
                var row = Skin.Row(parent);
                Skin.Text(row, $"You have {have} of 3 for", Skin.Body, Skin.White).style.marginRight = 6;
                Ui.Stars(row, star + 1, 18);
                return;
            }
        }

        /// <summary>The items it holds, and the room left for more.</summary>
        private static void Held(Ui ui, VisualElement card, List<ItemDef> held, int slots)
        {
            var row = Skin.Row(card);
            row.style.marginTop = 8;
            Skin.Text(row, "Items", Skin.Body, Skin.Orange).style.width = 149;
            for (int i = 0; i < Mathf.Max(slots, held.Count); i++)
            {
                if (i < held.Count) { ItemTile.Build(ui, row, held[i].Id, 48).style.marginBottom = 0; continue; }
                var empty = Skin.Well(row, 0);
                empty.style.width = empty.style.height = 48;
                empty.style.marginRight = 4;
            }
        }

        /// <param name="held">What its items add is shown in green behind its own numbers.</param>
        private static void Stats(VisualElement card, UnitDef def, int star, List<ItemDef> held)
        {
            int Sum(StatKind k) => held.Sum(i => i.Stats.Where(b => b.Kind == k).Sum(b => b.Value));
            string More(StatKind k, bool share = false)
            {
                int n = Sum(k);
                return n == 0 ? "" : $" <color=#1fe01f>+{(share ? n / 10 + "%" : n.ToString())}</color>";
            }
            var s = def.Stats;
            Ui.Fact(card, Icon("hitpoints"), "Health", Explain.Health(def, star) + More(StatKind.MaxHp));
            Ui.Fact(card, Icon(s.Range > 1 ? "ranged" : "attack"), "Attack", Explain.Damage(def, star) + More(StatKind.AttackDamage), $"every {1000f / s.AttackSpeedPm:0.0} s{More(StatKind.AttackSpeedPm, true)}");
            Ui.Fact(card, Glyphs.Icon("boot", new Color(0.75f, 0.55f, 0.35f)), "Range", s.Range.ToString(), s.Range <= 1 ? "next to the target" : $"up to {s.Range} hexes away");
            Ui.Fact(card, Icon("defence"), "Armour", s.Armor + More(StatKind.Armor), $"blocks {Explain.Blocked(s.Armor + Sum(StatKind.Armor))}% of physical hits");
            Ui.Fact(card, Icon("magic"), "Magic def.", s.MagicResist + More(StatKind.MagicResist), $"blocks {Explain.Blocked(s.MagicResist + Sum(StatKind.MagicResist))}% of magic");
        }

        private static Texture2D Icon(string skill) => Osrs.OsrsFiles.Crisp("ui.skill." + skill);

        private static void Trait(Ui ui, VisualElement card, TraitDef t)
        {
            int count = ui.State != null ? ui.CountOf(t.Id) : 0, tier = t.TierFor(count);
            var box = Skin.Column(card);
            box.style.marginBottom = 4;
            var row = Skin.Row(box);
            ui.TraitIcon(row, t.Id, 28).style.marginRight = 7;
            Skin.Text(row, t.Name, Skin.Body, tier > 0 ? Skin.Yellow : Skin.Orange, "b12").style.flexGrow = 1;
            TraitCard.Steps(row, t, count);
            // The breakpoint that counts now, or the first one to reach.
            Skin.Paragraph(box, Explain.Tier(t, Mathf.Max(1, tier), tier > 0), tier > 0 ? Skin.White : Skin.Grey).style.marginLeft = 35;
            Skin.Lit(box);
            ui.Tip.On(box, () => TraitCard.Build(ui, t));
        }

        private static void Ability(VisualElement card, UnitDef def, int star)
        {
            var row = Skin.Row(card);
            Skin.Icon(row, Glyphs.Icon("bolt", new Color(1f, 0.85f, 0.2f)), 26).style.marginRight = 7;
            Skin.OneLine(Skin.Text(row, Explain.AbilityName(def), Skin.Body, Skin.Yellow, "b12"));
            Skin.Icon(row, Glyphs.Icon("drop", new Color(0.3f, 0.6f, 1f)), 22).style.marginRight = 4;
            Skin.Text(row, def.Stats.ManaStart > 0 ? $"{def.Stats.ManaStart}/{def.Stats.ManaMax} mana" : $"{def.Stats.ManaMax} mana", Skin.Body, new Color(0.55f, 0.78f, 1f));
            Skin.Paragraph(card, Explain.Ability(def, star), Skin.White).style.marginTop = 3;
        }
    }
}
