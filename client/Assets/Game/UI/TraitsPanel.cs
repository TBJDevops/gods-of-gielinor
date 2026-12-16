using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The traits of the player's board: active ones by name, the rest as small icons with their count.</summary>
    public sealed class TraitsPanel
    {
        public readonly VisualElement Root;
        private readonly Ui _ui;

        public TraitsPanel(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Column, thin: true);
            Root.style.width = 234;
        }

        public void Render()
        {
            Root.Clear();
            Fill(_ui, Root, _ui.MyTraits, null);
            if (Root.childCount == 0) Skin.Paragraph(Root, "Units on the board wake up traits", Skin.Grey);
        }

        /// <param name="board">Whose units to count in the tooltips; null = the player's own.</param>
        public static void Fill(Ui ui, VisualElement parent, List<(TraitDef def, int count, int tier)> traits, ICollection<string> board)
        {
            foreach (var (def, count, tier) in traits.Where(t => t.tier > 0))
            {
                var row = Skin.Row(parent);
                row.style.height = 34;
                ui.TraitIcon(row, def.Id, 28).style.marginRight = 7;
                Skin.OneLine(Skin.Text(row, def.Name, Skin.Body, Skin.Yellow, "b12"));
                int next = def.Breakpoints.FirstOrDefault(b => b > count);
                Skin.Text(row, next > 0 ? $"{count}/{next}" : count.ToString(), Skin.Body, next > 0 ? Skin.White : Skin.Yellow, "b12");
                ui.Tip.On(row, () => TraitCard.Build(ui, def, board, counted: count));
            }
            var rest = traits.Where(t => t.tier == 0).ToList();
            if (rest.Count == 0) return;
            var chips = Skin.Wrap(parent);
            if (traits.Count > rest.Count) chips.style.marginTop = 4;
            foreach (var (def, count, _) in rest)
            {
                var chip = Skin.Row(chips);
                chip.style.width = 70;
                chip.style.height = 30;
                ui.TraitIcon(chip, def.Id, 24).style.opacity = 0.75f;
                Skin.Text(chip, $"{count}/{def.Breakpoints[0]}", Skin.Body, Skin.Grey).style.marginLeft = 2;
                ui.Tip.On(chip, () => TraitCard.Build(ui, def, board, counted: count));
            }
        }
    }
}
