using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>A scrolling collection of tiles under headings, for long lists: units, avatar items, and items later.</summary>
    public sealed class CardGrid
    {
        private readonly ScrollView _scroll;

        public CardGrid(VisualElement parent)
        {
            var well = Skin.Well(parent, 10);
            well.style.flexGrow = 1;
            well.style.flexShrink = 1;
            well.style.flexBasis = 0;
            _scroll = Skin.Scroll(well);
        }

        public Vector2 Offset { get => _scroll.scrollOffset; set => _scroll.schedule.Execute(() => _scroll.scrollOffset = value); }

        public void Clear() => _scroll.Clear();

        /// <summary>Starts a group and returns where its tiles go.</summary>
        public VisualElement Group(string title = null, Texture2D icon = null, string note = null)
        {
            if (title != null)
            {
                var head = Skin.Row(_scroll.contentContainer);
                head.style.marginTop = _scroll.contentContainer.childCount > 1 ? 10 : 0;
                head.style.marginBottom = 6;
                if (icon != null) Skin.Icon(head, icon, 32).style.marginRight = 8;
                Skin.Text(head, title, Skin.Head, Skin.Orange, "b12");
                if (note != null) Skin.Text(head, note, Skin.Body, Skin.Grey).style.marginLeft = 12;
            }
            return Skin.Wrap(_scroll.contentContainer);
        }
    }
}
