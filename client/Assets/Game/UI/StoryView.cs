using System;
using System.Collections.Generic;
using Pantheon.Client.Osrs;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// Tells the story of a campaign over the board: a page of narration at the start and end of a chapter, and between rounds
    /// one speaker at a time, as OSRS does it. A click or Space goes on; everything waits its turn in a queue.
    /// </summary>
    public sealed class StoryView
    {
        private readonly Ui _ui;
        private readonly VisualElement _layer;
        private readonly Queue<Action> _pages = new Queue<Action>();
        private float _shownAt;

        /// <summary>Something is being told, and the game should wait.</summary>
        public bool Busy => _layer.childCount > 0;

        public StoryView(Ui ui, VisualElement root)
        {
            _ui = ui;
            _layer = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(_layer, top: 0, left: 0, right: 0, bottom: 0);
            root.Add(_layer);
        }

        /// <summary>A "campaign_story" message.</summary>
        public void Add(Dictionary<string, object> m, CampaignInfo info, string campaign, string chapter)
        {
            string when = J.Str(m, "when"), title = J.Str(m, "title"), text = J.Str(m, "text");
            bool start = when == "chapter_intro";
            if (start && text != null) _pages.Enqueue(() => Page(campaign + ", " + chapter, title, text, "Begin"));
            var lines = J.Arr(m, "lines");
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i] as Dictionary<string, object>;
                int left = lines.Count - 1 - i;
                _pages.Enqueue(() => Line(J.Str(l, "speaker"), J.Str(l, "name"), J.Str(l, "portrait"), J.Str(l, "text"), left));
            }
            if (!start && text != null) _pages.Enqueue(() => Page(campaign, title, text, "Continue"));
            if (!Busy) Next();
        }

        /// <summary>A page of our own: the end of a whole campaign.</summary>
        public void AddPage(string caption, string title, string text)
        {
            _pages.Enqueue(() => Page(caption, title, text, "Continue"));
            if (!Busy) Next();
        }

        /// <summary>Does something once everything before it has been told.</summary>
        public void Then(Action act)
        {
            _pages.Enqueue(() => { _layer.Clear(); act(); if (!Busy) Next(); });
            if (!Busy) Next();
        }

        public void Next()
        {
            // The click that ended a fight mustn't skip the first line.
            if (Busy && Time.unscaledTime - _shownAt < 0.15f) return;
            _layer.Clear();
            _shownAt = Time.unscaledTime;
            if (_pages.Count > 0) _pages.Dequeue()();
        }

        /// <summary>On to the next page that isn't someone talking.</summary>
        private void Skip(int lines)
        {
            for (int i = 0; i < lines && _pages.Count > 0; i++) _pages.Dequeue();
            _shownAt = 0;
            Next();
        }

        public void Clear()
        {
            _pages.Clear();
            _layer.Clear();
        }

        private void Page(string caption, string title, string text, string go)
        {
            var d = new Dialog(null, 1040, dim: 0.62f);
            Skin.Pad(d.Window, 40);
            d.Body.style.alignItems = Align.Center;
            Skin.Text(d.Body, caption, Skin.Body, Skin.Grey);
            var t = Skin.Text(d.Body, title, 64, Skin.Orange, "q8");
            t.style.marginTop = -8;
            Skin.Line(d.Body, 14);
            var p = Skin.Paragraph(d.Body, text, Skin.White, Skin.Head);
            p.style.width = 940;
            p.style.marginTop = 4;
            p.style.marginBottom = 14;
            d.Action(go, Next, 300).style.color = Skin.Yellow;
            _layer.Add(d);
        }

        private void Line(string speaker, string name, string portrait, string text, int left)
        {
            var screen = new VisualElement();
            Skin.Abs(screen, top: 0, left: 0, right: 0, bottom: 0);
            screen.style.backgroundColor = new Color(0, 0, 0, 0.25f);
            screen.style.alignItems = Align.Center;
            screen.style.justifyContent = Justify.FlexEnd;
            screen.RegisterCallback<ClickEvent>(_ => Next());
            var box = Skin.Panel(screen, FlexDirection.Row);
            box.style.width = 1240;
            box.style.minHeight = 226;
            box.style.marginBottom = 4;
            Skin.Pad(box, 14);
            const float face = 196;
            bool seen = !string.IsNullOrEmpty(portrait), god = !seen && Array.IndexOf(Faction.Gods, speaker) >= 0;
            var ground = new VisualElement();
            ground.style.width = ground.style.height = face;
            ground.style.flexShrink = 0;
            ground.style.marginRight = 22;
            ground.style.alignItems = Align.Center;
            ground.style.justifyContent = Justify.Center;
            var tint = god ? Look.GodColor(speaker) : new Color(0.42f, 0.36f, 0.28f);
            ground.style.backgroundImage = Skin.Card(tint, new Color(0.5f, 0.45f, 0.36f), face, face, 0);
            if (seen) Ui.Picture(ground, portrait, face - 16, name);
            else if (god) Skin.Icon(ground, Glyphs.God(speaker), 128);
            else Skin.Text(ground, "?", 112, Skin.Grey, "q8"); // no one has seen their face
            box.Add(ground);

            var words = Skin.Column(box);
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            Skin.Text(words, name, Skin.Head, Skin.Orange, "b12").style.marginBottom = 4;
            Skin.Paragraph(words, text, Skin.White, Skin.Head);
            var foot = Skin.Row(words, Justify.SpaceBetween);
            foot.style.marginTop = StyleKeyword.Auto;
            Skin.Text(foot, "Click or press Space to continue", Skin.Body, Skin.Cyan);
            if (left > 0) Skin.Button(foot, "Skip", null, 110, 42).RegisterCallback<ClickEvent>(e => { e.StopPropagation(); Skip(left); });
            _layer.Add(screen);
        }

        private static class Faction
        {
            public static readonly string[] Gods = { "saradomin", "zamorak", "bandos", "armadyl", "zaros" };
        }
    }
}
