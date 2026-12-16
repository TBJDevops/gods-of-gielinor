using System;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// A big card in an overlay where one of several is chosen (gods, champions; augments later): a framed picture area on top,
    /// explanations below, and one button. Add to <see cref="Info"/>; everything in it may have tooltips.
    /// </summary>
    public sealed class PickCard : VisualElement
    {
        public readonly VisualElement Top, Info;

        public PickCard(VisualElement parent, Color colour, float width, float topHeight, string choose, Action pick)
        {
            style.width = width;
            style.marginLeft = style.marginRight = 8;
            style.backgroundColor = new Color(0.1f, 0.085f, 0.065f, 1f);
            Skin.Border(this, 2, Color.black);
            var rim = Skin.Column(this);
            rim.style.flexGrow = 1;
            Skin.Border(rim, 3, Color.Lerp(colour, Color.black, 0.15f));
            rim.style.borderTopColor = rim.style.borderLeftColor = Color.Lerp(colour, Color.white, 0.3f);

            Top = Skin.Row(rim, Justify.Center);
            Top.style.height = topHeight;
            Top.style.flexShrink = 0;
            Top.style.alignItems = Align.FlexEnd;
            Top.style.backgroundImage = Skin.Card(colour, Color.black, width - 10, topHeight, 0);

            Info = Skin.Column(rim);
            Info.style.flexGrow = 1;
            Skin.Pad(Info, 14);

            var foot = Skin.Row(rim, Justify.Center);
            foot.style.marginBottom = 8;
            var b = Skin.Button(foot, choose, pick, width - 40, 58);
            b.style.color = Skin.Yellow;
            parent.Add(this);
        }
    }
}
