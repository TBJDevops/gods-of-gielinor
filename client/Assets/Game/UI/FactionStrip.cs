using Pantheon.Client.State;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The factions whose units are in this game, as small icons. Hidden when the server names none.</summary>
    public sealed class FactionStrip
    {
        public readonly VisualElement Root;
        private readonly Ui _ui;

        public FactionStrip(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Row, thin: true);
            Root.style.alignItems = Align.Center;
            Root.style.justifyContent = Justify.SpaceBetween;
            Root.style.marginTop = 6;
            Root.style.display = DisplayStyle.None;
        }

        public void Render(ClientState s)
        {
            Root.Clear();
            Root.style.display = s.Factions.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Skin.Text(Root, "In play", Skin.Body, Skin.Orange);
            foreach (var f in s.Factions)
            {
                var icon = _ui.TraitIcon(Root, f, 34);
                if (_ui.Data.HasTrait(f)) _ui.Tip.On(icon, () => TraitCard.Build(_ui, _ui.Data.Trait(f)));
            }
        }
    }
}
