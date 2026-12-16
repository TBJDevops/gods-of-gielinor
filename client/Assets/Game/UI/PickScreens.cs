using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The choices a player makes in a game: a god at the start, a champion later. Each option explains itself on a <see cref="PickCard"/>.</summary>
    public static class PickScreens
    {
        public static Dialog Patron(Ui ui, IList<string> gods, Action<string> pick)
        {
            var d = new Dialog("Choose your god");
            Skin.Text(d.Body, "Their followers turn up most in your shop. Point at anything to learn more.", Skin.Body, Skin.White).style.alignSelf = Align.Center;
            var row = Skin.Row(d.Body, Justify.Center);
            row.style.marginTop = 12;
            row.style.alignItems = Align.Stretch;
            float width = gods.Count <= 3 ? 440 : gods.Count == 4 ? 400 : 344;
            foreach (var g in gods)
            {
                var units = ui.Data.Units.Where(u => u.Category == UnitCategory.God && ui.Data.GodOfUnit(u) == g).OrderBy(u => u.Cost).ThenBy(u => u.Name, StringComparer.Ordinal).ToList();
                var card = new PickCard(row, Look.GodColor(g), width, 224, "Serve " + Hud.Cap(g), () => pick(g));
                var face = units.LastOrDefault(u => Osrs.Portraits.Has(u.Id)) ?? units.LastOrDefault();
                if (face != null) Ui.Picture(card.Top, face.Id, 218, face.Name).style.marginLeft = 44; // clear of the emblem
                Skin.Abs(Skin.Icon(card.Top, Glyphs.God(g), 72), top: 10, left: 10);
                var name = Skin.Text(card.Info, Hud.Cap(g), 48, Skin.Orange, "q8");
                name.style.alignSelf = Align.Center;
                name.style.marginTop = -12;
                if (Explain.Power(ui.Data, g) is string power)
                {
                    Skin.Text(card.Info, "In every fight", Skin.Body, Skin.Yellow, "b12");
                    Skin.Paragraph(card.Info, power, Skin.White);
                    Skin.Line(card.Info);
                }
                foreach (var t in ui.Data.Traits.Where(t => t.God == g)) Domain(ui, card.Info, t);
                Skin.Gap(card.Info, 10);
                var wrap = Skin.Wrap(card.Info);
                wrap.style.marginTop = StyleKeyword.Auto;
                wrap.style.justifyContent = Justify.Center;
                foreach (var u in units) ui.UnitTile(wrap, u.Id, width >= 400 ? 88 : 70);
            }
            return d;
        }

        /// <summary>A trait's name, line and breakpoints, with the full card on hover.</summary>
        private static void Domain(Ui ui, VisualElement parent, TraitDef t)
        {
            var box = Skin.Column(parent);
            var row = Skin.Row(box);
            ui.TraitIcon(row, t.Id, 28).style.marginRight = 7;
            Skin.Text(row, t.Name, Skin.Body, Skin.Yellow, "b12").style.flexGrow = 1;
            TraitCard.Steps(row, t, 99);
            Skin.Paragraph(box, t.Text.Length > 0 ? Explain.About(t) : $"With {t.Breakpoints[0]}: {Explain.Tier(t, 1)}", Skin.White);
            ui.Tip.On(box, () => TraitCard.Build(ui, t));
        }

        public static Dialog Champion(Ui ui, IList<string> offer, Action<string> pick)
        {
            var d = new Dialog("Choose a champion");
            Skin.Text(d.Body, "They fight for you, and bring a second god's units and their own followers to your shop.", Skin.Body, Skin.White).style.alignSelf = Align.Center;
            var row = Skin.Row(d.Body, Justify.Center);
            row.style.marginTop = 12;
            row.style.alignItems = Align.Stretch;
            foreach (var id in offer)
            {
                var c = ui.Data.Champions.FirstOrDefault(x => x.Id == id);
                if (c == null || !ui.Data.HasUnit(c.HeroUnit)) Skin.Button(row, Hud.Cap(id), () => pick(id), 300, 60);
                else About(ui, new PickCard(row, Look.UnitColor(ui.Data, c.HeroUnit), 580, 200, "Choose " + c.Name, () => pick(id)), c);
            }
            return d;
        }

        /// <summary>A choice the story asks for.</summary>
        public static Dialog Story(Ui ui, State.CampaignInfo.Choice c, Action<string> pick)
        {
            var d = new Dialog(c.Name);
            var about = Skin.Paragraph(d.Body, c.Text, Skin.White);
            about.style.alignSelf = Align.Center;
            about.style.maxWidth = 1000;
            var row = Skin.Row(d.Body, Justify.Center);
            row.style.marginTop = 12;
            row.style.alignItems = Align.Stretch;
            bool faces = c.Options.Exists(o => o.Unit != null);
            float width = c.Options.Count >= 5 ? 330 : 380;
            foreach (var o in c.Options)
            {
                var card = new PickCard(row, o.Unit != null ? Look.UnitColor(ui.Data, o.Unit) : new Color(0.45f, 0.38f, 0.26f), width, faces ? 190 : 24, o.Id == c.Picked ? "Keep this" : "Choose", () => pick(o.Id));
                if (o.Unit != null)
                {
                    Ui.Picture(card.Top, o.Unit, 180, o.Name);
                    if (ui.Data.HasUnit(o.Unit)) ui.Tip.On(card.Top, () => UnitCard.Build(ui, ui.Data.Unit(o.Unit), 1));
                }
                var name = Skin.Paragraph(card.Info, o.Name, Skin.Orange, Skin.Head, "b12");
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                Skin.Line(card.Info);
                var text = Skin.Paragraph(card.Info, o.Text, Skin.White);
                text.style.unityTextAlign = TextAnchor.UpperCenter;
                text.style.minHeight = 84;
            }
            return d;
        }

        /// <summary>One of three divine favors, or three others once a game.</summary>
        public static Dialog Favor(Ui ui, IList<string> offer, int rerolls, Action<string> pick, Action reroll)
        {
            var defs = offer.Select(id => Explain.FindFavor(ui.Data, id)).Where(f => f != null).ToList();
            var d = new Dialog("Choose a favor");
            Skin.Text(d.Body, ui.Guide.Tip("favor"), Skin.Body, Skin.White).style.alignSelf = Align.Center;
            var row = Skin.Row(d.Body, Justify.Center);
            row.style.marginTop = 12;
            row.style.alignItems = Align.Stretch;
            foreach (var f in defs)
            {
                var c = FavorView.ColorOf(f.Tier);
                var card = new PickCard(row, c, 380, 150, "Take this", () => pick(f.Id));
                card.Top.style.alignItems = Align.Center;
                FavorView.Tile(ui, card.Top, f.Id, 120, card: false).style.marginTop = 4; // three art pixels to one
                var name = Skin.Text(card.Info, f.Name, Skin.Head, Skin.Orange, "b12");
                name.style.alignSelf = Align.Center;
                var tier = Skin.Text(card.Info, FavorView.TierNames[(int)f.Tier], Skin.Body, Color.Lerp(c, Color.white, 0.3f));
                tier.style.alignSelf = Align.Center;
                Skin.Line(card.Info);
                var text = Skin.Paragraph(card.Info, Explain.Favor(f), Skin.White);
                text.style.unityTextAlign = TextAnchor.UpperCenter;
                text.style.minHeight = 112;
                if (f.Trait != null && ui.Data.HasTrait(f.Trait)) ui.Tip.On(card.Info, () => TraitCard.Build(ui, ui.Data.Trait(f.Trait)));
            }
            var again = d.Action(rerolls > 0 ? "Three others" : "No rerolls left", reroll, 260);
            again.SetEnabled(rerolls > 0);
            if (rerolls > 0) ui.TipText(again, null, () => ui.Guide.Tip("favor_reroll"));
            return d;
        }

        /// <summary>One of several items, from a favor.</summary>
        public static Dialog Items(Ui ui, IList<string> offer, Action<string> pick)
        {
            var d = new Dialog("Choose an item");
            var row = Skin.Row(d.Body, Justify.Center);
            row.style.alignItems = Align.Stretch;
            foreach (var id in offer)
            {
                var item = Explain.FindItem(ui.Data, id);
                if (item == null) { Skin.Button(row, Hud.Cap(id), () => pick(id), 300, 60); continue; }
                var card = new PickCard(row, ItemTile.ColorOf(ui, item), 400, 130, "Take this", () => pick(id));
                card.Top.style.alignItems = Align.Center;
                ItemTile.Build(ui, card.Top, id, 116, card: false).style.marginTop = 2;
                card.Info.Add(ItemCard.Build(ui, item, recipes: false, width: 362));
            }
            return d;
        }

        /// <summary>What only this champion does.</summary>
        public static void Kit(Ui ui, VisualElement parent, ChampionDef c, int tier)
        {
            if (!(Explain.Kit(c, tier) is string text)) return;
            var row = Skin.Row(parent);
            row.style.marginTop = 6;
            Skin.Icon(row, Glyphs.Icon("crown", Ui.Gold), 26).style.marginRight = 7;
            Skin.Text(row, c.KitName, Skin.Body, Skin.Yellow, "b12");
            Skin.Paragraph(parent, text, Skin.White);
        }

        /// <summary>Everything about a champion; also used by the guide.</summary>
        public static void About(Ui ui, PickCard card, ChampionDef c)
        {
            var hero = ui.Data.Unit(c.HeroUnit);
            Ui.Picture(card.Top, hero.Id, 196, hero.Name);
            for (int i = 0; i < c.Links.Count; i++)
            {
                var god = Skin.Column(card.Top);
                god.style.alignItems = Align.Center;
                if (i == 0) Skin.Abs(god, left: 16, bottom: 10); else Skin.Abs(god, right: 16, bottom: 10);
                Skin.Icon(god, Glyphs.God(c.Links[i]), 64);
                Skin.Text(god, Hud.Cap(c.Links[i]), Skin.Body, Skin.White, "b12");
            }
            var info = card.Info;
            var head = Skin.Row(info);
            Skin.Text(head, c.Name, 48, Skin.Orange, "q8").style.marginTop = -12;
            var role = Skin.Text(head, Explain.Role(hero).Split(',')[0], Skin.Body, Skin.Cyan);
            role.style.flexGrow = 1;
            role.style.unityTextAlign = TextAnchor.MiddleRight;
            ui.Tip.On(head, () => UnitCard.Build(ui, hero, 1));

            if (Explain.HasAbility(hero))
            {
                var row = Skin.Row(info);
                Skin.Icon(row, Glyphs.Icon("bolt", Ui.Gold), 26).style.marginRight = 7;
                Skin.Text(row, Explain.AbilityName(hero), Skin.Body, Skin.Yellow, "b12");
                Skin.Paragraph(info, Explain.Ability(hero, 1), Skin.White);
            }
            Kit(ui, info, c, 1);
            Skin.Line(info);
            var traits = Skin.Wrap(info);
            foreach (var t in hero.AllTraits().Where(t => ui.Data.HasTrait(t) && Explain.Shown(ui.Data.Trait(t))))
            {
                var def = ui.Data.Trait(t);
                var chip = Skin.Row(traits);
                chip.style.marginRight = 18;
                ui.TraitIcon(chip, t, 28).style.marginRight = 6;
                Skin.Text(chip, def.Name, Skin.Body, Skin.Yellow, "b12");
                ui.Tip.On(chip, () => TraitCard.Build(ui, def));
            }
            Skin.Line(info);
            // Followers by the rank that unlocks them.
            var ranks = Skin.Row(info, Justify.SpaceBetween);
            ranks.style.alignItems = Align.FlexStart;
            float size = c.Followers.Max(f => f.Count) > 2 ? 56 : 78;
            for (int tier = 0; tier < c.Followers.Count; tier++)
            {
                var col = Skin.Column(ranks);
                Skin.Text(col, ChampionPanel.Ranks[Mathf.Min(tier, 2)], Skin.Body, Skin.Grey);
                var wrap = Skin.Row(col);
                foreach (var f in c.Followers[tier]) ui.UnitTile(wrap, f, size);
            }
        }
    }
}
