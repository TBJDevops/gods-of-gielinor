using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>Small movements of the interface: things slide in, jump when they change and shake when they can't. All are short and never in the way.</summary>
    public static class Motion
    {
        /// <param name="step">Gets 0 at once, then up to 1.</param>
        /// <param name="delay">Negative = it began a while ago (for panels that are built again while something moves).</param>
        public static void Run(VisualElement e, float seconds, Action<float> step, float delay = 0)
        {
            float start = Time.unscaledTime + delay;
            float At() => Mathf.Clamp01((Time.unscaledTime - start) / seconds);
            step(At());
            if (At() >= 1) return;
            IVisualElementScheduledItem it = null;
            it = e.schedule.Execute(() =>
            {
                float t = At();
                step(t);
                if (t >= 1) it.Pause();
            }).Every(10);
        }

        private static float Out(float t) => 1 - (1 - t) * (1 - t) * (1 - t);

        /// <summary>Fades in while sliding from an offset to its place.</summary>
        public static void Appear(VisualElement e, float dx, float dy, float seconds = 0.2f, float delay = 0, float opacity = 1) => Run(e, seconds, t =>
        {
            float k = Out(t);
            e.style.translate = new Translate(dx * (1 - k), dy * (1 - k));
            if (t >= 1 && opacity >= 1) e.style.opacity = StyleKeyword.Null; else e.style.opacity = opacity * k;
        }, delay);

        /// <summary>Jumps to a bigger size and settles.</summary>
        public static void Punch(VisualElement e, float by = 1.3f, float seconds = 0.28f) =>
            Run(e, seconds, t => e.style.scale = new Scale(Vector2.one * (1 + (by - 1) * (1 - t) * (1 - t))));

        /// <summary>No: shakes its head and turns red.</summary>
        public static void Deny(Label l, Color usual) => Run(l, 0.4f, t =>
        {
            l.style.translate = new Translate(Mathf.Sin(t * 28f) * 7f * (1 - t), 0);
            l.style.color = t < 1 ? Color.Lerp(Skin.Red, usual, t * t) : usual;
        });

        /// <summary>A light over an element that fades.</summary>
        public static void Flash(VisualElement e, Color c, float seconds = 0.7f, float delay = 0)
        {
            var light = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(light, top: 0, left: 0, right: 0, bottom: 0);
            e.Add(light);
            Run(light, seconds, t =>
            {
                light.style.backgroundColor = new Color(c.r, c.g, c.b, c.a * (1 - t) * (1 - t));
                if (t >= 1) light.schedule.Execute(light.RemoveFromHierarchy);
            }, delay);
        }

        /// <summary>A word that rises from an element and fades: what was won or lost.</summary>
        public static void Float(VisualElement from, string text, Color c, int size = Skin.Head)
        {
            var root = from.panel?.visualTree;
            var at = from.worldBound;
            if (root == null || float.IsNaN(at.x) || at.width < 1 || from.resolvedStyle.display == DisplayStyle.None) return;
            var l = Skin.Text(root, text, size, c, "b12");
            Run(l, 1.1f, t =>
            {
                Skin.Abs(l, top: at.yMin - 18 - 46 * Out(t), left: at.xMin);
                l.style.opacity = t < 0.6f ? 1 : (1 - t) / 0.4f;
                if (t >= 1) l.schedule.Execute(l.RemoveFromHierarchy);
            });
        }
    }
}
