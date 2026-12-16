using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The player's champion: rank, renown towards the next one, and the tasks of this round.</summary>
    public sealed class ChampionPanel
    {
        public static readonly string[] Ranks = { "Novice", "Veteran", "Master" };

        public readonly VisualElement Root;
        private readonly Ui _ui;

        public ChampionPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
            Root.style.width = 234;
            Root.style.marginTop = 6;
            Root.style.display = DisplayStyle.None;
        }

        public void Render(ClientState s)
        {
            Root.Clear();
            var d = s.Champion == null ? null : _ui.Data.Champions.FirstOrDefault(x => x.Id == s.Champion);
            Root.style.display = d != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (d == null) return;
            var row = Skin.Row(Root);
            _ui.UnitTile(row, d.HeroUnit, 52, Mathf.Clamp(s.Tier, 1, 3)).style.marginBottom = 0;
            var text = Skin.Column(row);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.style.marginLeft = 4;
            Skin.OneLine(Skin.Text(text, d.Name, Skin.Body, Skin.Orange, "b12"));
            var e = _ui.Data.Economy;
            int from = s.Tier <= 1 ? 0 : e.RenownForVeteran, to = s.Tier <= 1 ? e.RenownForVeteran : e.RenownForMaster;
            var line = Skin.Row(text, Justify.SpaceBetween);
            Skin.Text(line, Ranks[Mathf.Clamp(s.Tier - 1, 0, 2)], Skin.Body, Skin.White);
            if (s.Tier < 3) Skin.Text(line, $"{s.Renown}/{to}", Skin.Body, Skin.Grey);
            var fill = Skin.Bar(Root, 10, new Color(0.85f, 0.62f, 0.15f));
            fill.parent.style.marginTop = 4;
            fill.style.width = Length.Percent(s.Tier >= 3 ? 100 : Mathf.Clamp01((s.Renown - from) / (float)Mathf.Max(1, to - from)) * 100f);
            int tier = Mathf.Clamp(s.Tier, 1, 3);
            _ui.Tip.On(text, () =>
            {
                var box = new VisualElement();
                box.style.width = 420;
                PickScreens.Kit(_ui, box, d, tier);
                if (box.childCount > 0) Skin.Line(box);
                Skin.Text(box, "Renown", Skin.Body, Skin.Orange, "b12");
                Skin.Paragraph(box, _ui.Guide.Tip("renown"), Skin.White);
                return box;
            });
            foreach (var task in s.SlayerTasks)
            {
                var t = Skin.Row(Root);
                t.style.marginTop = 3;
                Skin.Icon(t, Osrs.OsrsFiles.Crisp("ui.skill.slayer"), 26).style.marginRight = 6;
                Skin.OneLine(Skin.Text(t, Explain.Task(d, task), Skin.Body, Skin.Cyan));
                _ui.TipText(t, Explain.Task(d, task), () => _ui.Guide.Tip("tasks"));
            }
        }
    }
}
