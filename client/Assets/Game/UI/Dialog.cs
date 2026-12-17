using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>A window over the screen: a title, a body, and a row of buttons at the bottom. Screens fill <see cref="Body"/>.</summary>
    public class Dialog : VisualElement
    {
        public readonly VisualElement Body, Footer, Window;
        /// <summary>What Escape and the close button do; null when it can't be closed.</summary>
        public Action Back;
        /// <summary>The bottom buttons by their text (for the autopilot).</summary>
        public readonly System.Collections.Generic.Dictionary<string, Action> Actions = new System.Collections.Generic.Dictionary<string, Action>();
        /// <summary>Friends and chat stay on screen beside it.</summary>
        public bool ShowsSocial;

        /// <param name="width">0 = as wide as its content.</param>
        /// <param name="left">Docks it to the left, so the scene behind can be seen.</param>
        public Dialog(string title, float width = 0, float height = 0, bool left = false, float dim = 0.5f, Action back = null, int titleSize = 48)
        {
            Back = back;
            Skin.Abs(this, top: 0, left: 0, right: 0, bottom: 0);
            style.backgroundColor = new Color(0, 0, 0, left ? 0 : dim);
            style.alignItems = left ? Align.FlexStart : Align.Center;
            style.justifyContent = Justify.Center;
            if (left) { style.paddingLeft = 48; pickingMode = PickingMode.Ignore; }

            Window = Skin.Panel(this, FlexDirection.Column);
            Window.style.flexShrink = 0;
            // With a large interface size a big window may not fit: then it is shown smaller.
            if (left) Window.style.transformOrigin = new TransformOrigin(Length.Percent(0), Length.Percent(50));
            EventCallback<GeometryChangedEvent> fit = _ =>
            {
                float w = Window.layout.width, h = Window.layout.height;
                if (!(w > 1) || !(h > 1)) return;
                float s = Mathf.Min(1f, layout.width * 0.99f / (w + (left ? 48 : 0)), layout.height * 0.98f / h);
                Window.style.scale = new Scale(new Vector2(s, s));
            };
            RegisterCallback(fit);
            Window.RegisterCallback(fit);
            if (width > 0) { Window.style.width = width; Window.style.flexShrink = 0; }
            if (height > 0) Window.style.height = height;
            Skin.Pad(Window, 22);

            if (title != null)
            {
                var head = Skin.Row(Window, Justify.Center);
                head.style.flexShrink = 0;
                head.style.marginTop = -6;
                head.style.marginBottom = 10;
                Skin.Text(head, title, titleSize, Skin.Orange, "q8");
                if (back != null)
                {
                    var close = Skin.Button(Window, "", back, 44, 44);
                    Skin.Abs(close, top: 10, right: 10);
                    close.style.alignItems = Align.Center;
                    close.style.justifyContent = Justify.Center;
                    Skin.Icon(close, Glyphs.Icon("close", Skin.Orange), 22);
                }
            }
            Body = Skin.Column(Window);
            Body.style.flexGrow = 1;
            Body.style.flexShrink = 1;
            Footer = Skin.Row(Window, Justify.Center);
            Footer.style.flexShrink = 0;
        }

        /// <summary>Comes up instead of just being there. Not for a window that takes the place of another.</summary>
        public void Enter()
        {
            Motion.Run(this, 0.15f, t => style.opacity = t);
            Motion.Appear(Window, 0, 36, 0.24f);
        }

        /// <summary>A button in the bottom row.</summary>
        public Button Action(string text, Action click, float width = 240)
        {
            Footer.style.marginTop = 12;
            Actions[text] = click;
            return Skin.Button(Footer, text, click, width, 54);
        }
    }
}
