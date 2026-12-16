using System;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Sim.Campaign;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>In a campaign this stands where the scoreboard is: the chapter's goal, lives, rules of this round and the third star. Short during a fight.</summary>
    public sealed class CampaignPanel
    {
        public const float Width = 330;
        public readonly VisualElement Root;
        /// <summary>Opens a choice again, to change the answer.</summary>
        public Action<CampaignInfo.Choice> OnChange;
        private readonly Ui _ui;

        public CampaignPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
            Root.style.display = DisplayStyle.None;
        }

        public void Render(CampaignInfo c, bool fighting)
        {
            Root.Clear();
            Root.style.display = c == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (c == null) return;
            var name = Skin.Paragraph(Root, c.RoundName, c.Boss ? Skin.Red : Skin.Orange, Skin.Body, "b12");
            _ui.TipText(name, c.Chapter?.Name, () => c.Goal);
            var line = Skin.Row(Root, Justify.SpaceBetween);
            line.style.marginTop = 2;
            Skin.Text(line, (c.Boss ? "Boss, round " : "Round ") + $"{c.Number} of {c.Rounds}", Skin.Body, Skin.White);
            var lives = Skin.Row(line);
            for (int i = 0; i < c.MaxLives; i++)
            {
                var h = Skin.Icon(lives, Osrs.OsrsFiles.Crisp("ui.skill.hitpoints") ?? Glyphs.Icon("star", Skin.Red), 26);
                h.style.marginLeft = 2;
                if (i >= c.Lives) h.style.unityBackgroundImageTintColor = new Color(0.16f, 0.14f, 0.13f);
            }
            _ui.TipText(lives, "Lives", () => _ui.Guide.Tip("lives"));
            if (!fighting)
            {
                Skin.Line(Root, 6);
                Skin.Paragraph(Root, c.Goal, Skin.White);
            }
            if (c.Twists.Count > 0 || c.HiddenFoes > 0) Skin.Line(Root, 6);
            foreach (var (title, text) in c.Twists)
            {
                var t = Skin.Text(Root, title, Skin.Body, Skin.Cyan, "b12");
                if (fighting) _ui.TipText(t, title, () => text);
                else Skin.Paragraph(Root, text, Skin.White).style.marginBottom = 4;
            }
            if (fighting) return;
            if (c.HiddenFoes > 0) Skin.Paragraph(Root, c.HiddenFoes == 1 ? "One foe is out of sight." : c.HiddenFoes + " foes are out of sight.", Skin.Red);
            foreach (var choice in c.Choices)
            {
                var o = choice.Options.Find(x => x.Id == choice.Picked);
                if (o == null) continue;
                var row = Skin.Row(Root);
                row.style.marginTop = 6;
                if (o.Unit != null) _ui.UnitTile(row, o.Unit, 48).style.marginRight = 8;
                var label = Skin.Paragraph(row, o.Name, Skin.Yellow, Skin.Body, "b12");
                label.style.flexGrow = 1;
                label.style.flexShrink = 1;
                _ui.TipText(label, o.Name, () => o.Text);
                var which = choice;
                if (choice.Options.Count > 1) Skin.Button(row, "Change", () => OnChange?.Invoke(which), 96, 42);
            }
            if (c.NextFoes.Count > 0)
            {
                Skin.Line(Root, 6);
                Skin.Text(Root, "In the next round", Skin.Body, Skin.Orange, "b12").style.marginBottom = 4;
                var wrap = Skin.Wrap(Root);
                foreach (var g in c.NextFoes.GroupBy(u => (u.UnitId, u.Star)))
                {
                    var tile = _ui.UnitTile(wrap, g.Key.UnitId, 58, g.Key.Star);
                    if (g.Count() > 1) Skin.Abs(Skin.Text(tile, "x" + g.Count(), Skin.Body, Skin.White, "b12"), top: -4, right: 3);
                }
            }
            Skin.Line(Root, 6);
            var star = Skin.Row(Root);
            star.style.alignItems = Align.FlexStart;
            Skin.Icon(star, Glyphs.Icon("star", Ui.Gold), 24).style.marginRight = 7;
            Skin.Paragraph(star, c.Challenge, Skin.Grey).style.flexShrink = 1;
            if (c.Difficulty == Difficulties.Legend) Skin.Text(Root, "Legend", Skin.Body, Skin.Red, "b12");
        }
    }
}
