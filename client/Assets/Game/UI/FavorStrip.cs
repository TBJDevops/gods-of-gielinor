using Pantheon.Client.State;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The player's favors, in the left column under the champion. Hidden until there is one.</summary>
    public sealed class FavorStrip
    {
        public readonly VisualElement Root;
        private readonly Ui _ui;

        public FavorStrip(Ui ui, VisualElement parent)
        {
            _ui = ui;
            Root = Skin.Panel(parent, FlexDirection.Row, thin: true);
            Root.style.alignItems = Align.Center;
            Root.style.alignSelf = Align.FlexStart;
            Root.style.paddingRight = 6;
            Root.style.paddingBottom = 6;
            Root.style.marginTop = 6;
            Root.style.display = DisplayStyle.None;
        }

        public void Render(ClientState s)
        {
            Root.Clear();
            Root.style.display = s.Favors.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var f in s.Favors) FavorView.Tile(_ui, Root, f, 48);
        }
    }
}
