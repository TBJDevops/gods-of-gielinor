using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The book of campaigns: the storylines on the left, one campaign's chapters and rewards in the middle, the chosen chapter on the right.</summary>
    public sealed class CampaignScreen
    {
        /// <summary>Plays a chapter: campaign, chapter, difficulty, and whether to go on from its save.</summary>
        public Action<string, string, string, bool> OnPlay;

        private readonly Ui _ui;
        private readonly Action<Dialog> _show;
        private readonly Action _back;
        private string _campaign, _chapter, _difficulty = Difficulties.Adventurer;

        public CampaignScreen(Ui ui, Action<Dialog> show, Action back)
        {
            _ui = ui;
            _show = show;
            _back = back;
        }

        private CampaignProgress Progress => _ui.Book.Progress;

        /// <param name="campaign">Null: the one played last, or the first.</param>
        /// <param name="chapter">Null: the chapter left halfway, or the first that isn't finished.</param>
        public void Open(string campaign = null, string chapter = null, string difficulty = null)
        {
            var all = _ui.Data.Campaigns.OrderBy(c => c.Order).ToList();
            var c = all.Find(x => x.Id == (campaign ?? _campaign ?? _ui.Book.LastCampaign)) ?? all.FirstOrDefault();
            if (c == null) return;
            if (c.Id != _campaign) _chapter = null;
            _campaign = c.Id;
            if (difficulty != null) _difficulty = difficulty;
            if (_difficulty == Difficulties.Legend && !Progress.IsOpen(c, 0, _difficulty)) { _difficulty = Difficulties.Adventurer; _chapter = null; }
            if (chapter != null) _chapter = chapter;
            int at = c.Chapters.FindIndex(x => x.Id == _chapter);
            if (at < 0 || !Progress.IsOpen(c, at, _difficulty))
            {
                at = c.Chapters.FindIndex(x => _ui.Book.SaveOf(c.Id, x.Id, _difficulty) != null);
                if (at < 0) at = c.Chapters.FindIndex(x => !Progress.Finished(c.Id, x.Id, _difficulty));
                if (at < 0) at = 0;
                _chapter = c.Chapters[at].Id;
            }
            Draw(all, c, at);
        }

        private void Draw(List<CampaignDef> all, CampaignDef c, int at)
        {
            var d = new Dialog("Campaign", 1700, 964, back: _back);
            var columns = Skin.Row(d.Body);
            columns.style.flexGrow = 1;
            columns.style.alignItems = Align.Stretch;

            var left = Skin.Column(columns);
            left.style.width = 376;
            left.style.marginRight = 14;
            foreach (var x in all) Storyline(left, x, x == c);

            var middle = Skin.Well(columns, 18);
            middle.style.width = 690;
            middle.style.marginRight = 14;
            Skin.Text(middle, c.Name, 48, Skin.Orange, "q8").style.marginTop = -10;
            Skin.Text(middle, c.Era, Skin.Body, Skin.Grey).style.marginTop = -6;
            Skin.Paragraph(middle, c.Intro, Skin.White).style.marginTop = 6;
            bool legend = Progress.IsOpen(c, 0, Difficulties.Legend);
            var levels = Skin.Row(middle);
            levels.style.marginTop = 10;
            levels.style.marginBottom = 8;
            Level("Adventurer", Difficulties.Adventurer, true);
            Level("Legend", Difficulties.Legend, legend);
            var about = Skin.Paragraph(levels, legend ? _difficulty == Difficulties.Legend ? Lives(c.LegendLives) + ", stronger foes" : Lives(c.Lives) + " per chapter" : "Legend opens after the story", Skin.Grey);
            about.style.marginLeft = 8;
            about.style.flexShrink = 1;
            for (int i = 0; i < c.Chapters.Count; i++) Chapter(middle, c, i, i == at);
            Rewards(middle, c);

            Card(columns, c, at);
            _show(d);

            void Level(string name, string id, bool open)
            {
                var b = Skin.Button(levels, name, () => Open(difficulty: id), 170, 44, selected: _difficulty == id, size: Skin.Body);
                b.style.marginLeft = 0;
                b.SetEnabled(open);
            }
        }

        private static string Lives(int n) => n == 1 ? "1 life" : n + " lives";

        private void Storyline(VisualElement parent, CampaignDef c, bool on)
        {
            var b = Skin.Button(parent, "", () => Open(c.Id), 376, 146, selected: on);
            b.style.marginLeft = b.style.marginRight = 0;
            b.style.marginTop = 0;
            b.style.marginBottom = 10;
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.paddingLeft = 16;
            b.style.paddingRight = 10;
            var face = _ui.Data.Cosmetics.Slot("icon").Find(i => i.Id == c.Rewards.Find(r => r.Slot == "icon")?.Id)?.Value;
            var tile = new VisualElement();
            tile.style.width = tile.style.height = 104;
            tile.style.flexShrink = 0;
            tile.style.marginRight = 14;
            tile.style.backgroundImage = Skin.Card(Look.GodColor(c.God), new Color(0.5f, 0.45f, 0.36f), 104, 104, 0);
            if (face != null) Ui.Picture(tile, face, 92, c.Name, 6);
            b.Add(tile);
            var text = Skin.Column(b);
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            var name = Skin.Paragraph(text, c.Name, on ? Skin.Yellow : Skin.Orange, Skin.Body, "b12");
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            var stars = Skin.Row(text);
            stars.style.marginTop = 4;
            Skin.Icon(stars, Glyphs.Icon("star", Ui.Gold), 24).style.marginRight = 5;
            Skin.Text(stars, $"{Progress.StarCount(c, Difficulties.Adventurer)} of {c.Chapters.Count * 3}", Skin.Body, Skin.White, "b12");
            if (Progress.CampaignFinished(c, Difficulties.Legend)) Skin.Text(stars, "Legend", Skin.Body, Skin.Cyan).style.marginLeft = 10;
            else if (Progress.CampaignFinished(c, Difficulties.Adventurer)) Skin.Icon(stars, Glyphs.Icon("check", Skin.Green), 22).style.marginLeft = 10;
        }

        private void Chapter(VisualElement parent, CampaignDef c, int i, bool on)
        {
            var ch = c.Chapters[i];
            bool open = Progress.IsOpen(c, i, _difficulty);
            var b = Skin.Button(parent, "", () => Open(chapter: ch.Id), 654, 54, selected: on);
            b.style.marginLeft = b.style.marginRight = 0;
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.paddingLeft = b.style.paddingRight = 18;
            b.SetEnabled(open);
            Skin.Text(b, (i + 1).ToString(), Skin.Body, Skin.Grey, "b12").style.width = 30;
            var name = Skin.Text(b, ch.Name, Skin.Body, on ? Skin.Yellow : open ? Skin.Orange : Skin.Grey, "b12");
            name.style.flexGrow = 1;
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            if (_ui.Book.SaveOf(c.Id, ch.Id, _difficulty) is CampaignBook.Saved s) Skin.Text(b, "Round " + s.Round.Split('-').Last(), Skin.Body, Skin.Cyan).style.marginRight = 14;
            if (!open) { Skin.Icon(b, Glyphs.Icon("lock", new Color(0.8f, 0.7f, 0.5f)), 24); return; }
            StarRow(b, Progress.Stars(c.Id, ch.Id, _difficulty), 26);
        }

        /// <summary>Three stars, each gold when earned.</summary>
        public static VisualElement StarRow(VisualElement parent, bool[] stars, float size)
        {
            var row = Skin.Row(parent);
            foreach (var s in stars)
            {
                var i = Skin.Icon(row, Glyphs.Icon("star", s ? Ui.Gold : new Color(0.28f, 0.26f, 0.22f)), size);
                i.style.marginLeft = 2;
            }
            return row;
        }

        private void Rewards(VisualElement parent, CampaignDef c)
        {
            var foot = Skin.Column(parent);
            foot.style.marginTop = StyleKeyword.Auto;
            Skin.Text(foot, "Rewards", Skin.Body, Skin.Orange, "b12").style.marginBottom = 5;
            var row = Skin.Row(foot, Justify.SpaceBetween);
            foreach (var r in c.Rewards)
            {
                bool got = Progress.HasReward(r.Slot, r.Id);
                var t = RewardTile(_ui, row, r, 120);
                t.style.marginRight = 0;
                if (got) Skin.Abs(Skin.Icon(t, Glyphs.Icon("check", Skin.Green), 30), right: 4, top: 4);
                else t.style.opacity = 0.6f;
                string how = HowTo(c, r);
                _ui.TipText(t, RewardName(_ui, r), () => KindOf(r) + ". " + (got ? "It is yours." : how));
            }
        }

        public static string RewardName(Ui ui, RewardDef r) =>
            r.Slot == Profile.BoardSlot ? ui.Data.Boards.Find(r.Id)?.Name ?? r.Id : ui.Data.Cosmetics.Slot(r.Slot).Find(x => x.Id == r.Id)?.Name ?? r.Id;

        public static string KindOf(RewardDef r) => r.Slot == Profile.BoardSlot ? "A board for your home fights" : r.Slot == "title" ? "A title" : r.Slot == "frame" ? "A frame for your avatar" : r.Slot == "icon" ? "An icon for your avatar" : "A backdrop for your avatar";

        private static string HowTo(CampaignDef c, RewardDef r)
        {
            switch (r.When)
            {
                case "chapter": return $"Finish chapter {r.Chapter} to get it.";
                case "finish": return "Finish the campaign to get it.";
                case "all_stars": return $"Earn all {c.Chapters.Count * 3} stars as an Adventurer to get it.";
                default: return "Finish the campaign on Legend to get it.";
            }
        }

        /// <summary>What a reward looks like: the avatar with it, the title's words, or the board's emblem.</summary>
        public static VisualElement RewardTile(Ui ui, VisualElement parent, RewardDef r, float size)
        {
            var e = new VisualElement();
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.marginRight = 10;
            parent.Add(e);
            if (r.Slot == "icon" || r.Slot == "frame" || r.Slot == "backdrop")
            {
                var look = ui.Profile.Look.Copy();
                look[r.Slot] = r.Id;
                Avatar.Build(ui, e, look, size);
                return e;
            }
            var board = r.Slot == Profile.BoardSlot;
            e.style.backgroundImage = Skin.Card(board ? new Color(0.5f, 0.42f, 0.25f) : new Color(0.15f, 0.45f, 0.5f), new Color(0.5f, 0.45f, 0.36f), size, size, 0);
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            if (board) Skin.Icon(e, Glyphs.Icon("hex", new Color(0.85f, 0.75f, 0.5f)), size * 0.36f);
            var name = Skin.Paragraph(e, RewardName(ui, r), board ? Skin.White : Skin.Cyan, Skin.Body, "p11");
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.marginLeft = name.style.marginRight = 6;
            return e;
        }

        private void Card(VisualElement parent, CampaignDef c, int at)
        {
            var ch = c.Chapters[at];
            var card = Skin.Well(parent, 20);
            card.style.flexGrow = 1;
            card.style.flexBasis = 0;
            Skin.Text(card, "Chapter " + (at + 1), Skin.Body, Skin.Grey);
            Skin.Paragraph(card, ch.Name, Skin.Orange, 48, "q8").style.marginTop = -8;
            Skin.Paragraph(card, ch.Goal, Skin.White).style.marginTop = 2;
            Skin.Line(card, 12);

            Skin.Text(card, "You fight for", Skin.Body, Skin.Orange, "b12");
            var side = Skin.Row(card);
            side.style.marginTop = side.style.marginBottom = 4;
            Skin.Icon(side, Glyphs.God(ch.Patron), 34).style.marginRight = 8;
            var champion = ch.Champion != null ? _ui.Data.Champions.FirstOrDefault(x => x.Id == ch.Champion) : null;
            if (champion != null) Skin.Text(side, Hud.Cap(ch.Patron) + ", with " + champion.Name, Skin.Body, Skin.White);
            else if (ch.ChampionOffer.Count > 0) Skin.Text(side, Hud.Cap(ch.Patron) + ", and you choose a champion", Skin.Body, Skin.White);
            else Skin.Text(side, Hud.Cap(ch.Patron), Skin.Body, Skin.White);

            Skin.Text(card, "Waiting at the end", Skin.Body, Skin.Orange, "b12").style.marginTop = 8;
            var boss = Skin.Wrap(card);
            boss.style.marginTop = 4;
            foreach (var u in ch.Rounds.Last().Units.OrderByDescending(u => CampaignModels.Bosses.Contains(u.UnitId)).ThenByDescending(u => u.Star).GroupBy(u => u.UnitId).Take(4))
                _ui.UnitTile(boss, u.Key, 92);

            var names = ch.Twists.Where(t => t.Name.Length > 0).ToList();
            if (names.Count > 0)
            {
                Skin.Text(card, "What is different", Skin.Body, Skin.Orange, "b12").style.marginTop = 8;
                foreach (var t in names.Take(3)) Skin.Paragraph(card, $"<color=#20f0f0>{t.Name}.</color> {Describe.Fill(t.Text, t.Values, 0)}", Skin.White).style.marginBottom = 4;
            }

            Skin.Text(card, "Stars", Skin.Body, Skin.Orange, "b12").style.marginTop = 8;
            var got = Progress.Stars(c.Id, ch.Id, _difficulty);
            Stars(card, _ui, got, ChallengeText(ch));

            var foot = Skin.Row(card, Justify.Center);
            foot.style.marginTop = StyleKeyword.Auto;
            bool open = Progress.IsOpen(c, at, _difficulty);
            var save = _ui.Book.SaveOf(c.Id, ch.Id, _difficulty);
            if (save != null)
            {
                Skin.Button(foot, "Start again", () => OnPlay?.Invoke(c.Id, ch.Id, _difficulty, false), 200, 60, size: Skin.Body);
                Skin.Button(foot, "Continue", () => OnPlay?.Invoke(c.Id, ch.Id, _difficulty, true), 260, 60).style.color = Skin.Yellow;
            }
            else
            {
                var b = Skin.Button(foot, "Play this chapter", () => OnPlay?.Invoke(c.Id, ch.Id, _difficulty, false), 400, 60);
                b.style.color = Skin.Yellow;
                b.SetEnabled(open);
            }
        }

        public static string ChallengeText(ChapterDef ch) => Describe.Fill(ch.Challenge.Text, ch.Challenge.Values, 0);

        /// <summary>The three stars with what each is for.</summary>
        public static void Stars(VisualElement parent, Ui ui, bool[] got, string challenge, int size = 28)
        {
            string[] what = { "Finish the chapter.", "Lose no life.", challenge };
            for (int i = 0; i < 3; i++)
            {
                var row = Skin.Row(parent);
                row.style.alignItems = Align.FlexStart;
                row.style.marginTop = 3;
                Skin.Icon(row, Glyphs.Icon("star", got[i] ? Ui.Gold : new Color(0.28f, 0.26f, 0.22f)), size).style.marginRight = 9;
                Skin.Paragraph(row, what[i], got[i] ? Skin.Yellow : Skin.White).style.flexShrink = 1;
            }
        }
    }

    /// <summary>The end of a chapter: won or lost, the stars, what was earned, and where to go from here.</summary>
    public static class CampaignResult
    {
        /// <param name="before">The stars the player had already.</param>
        /// <param name="next">Plays the next chapter; null when there is none.</param>
        public static Dialog Build(Ui ui, ChapterDef ch, bool won, bool[] stars, bool[] before, List<RewardDef> rewards, string challenge, Action next, Action again, Action back)
        {
            var d = new Dialog(won ? "Chapter complete" : "The chapter is lost", 900, titleSize: 64);
            d.Body.style.alignItems = Align.Center;
            Skin.Text(d.Body, ch.Name, Skin.Head, Skin.White, "b12").style.marginTop = -8;
            if (won)
            {
                var big = CampaignScreen.StarRow(d.Body, stars, 112);
                big.style.marginTop = 16;
                big.style.marginBottom = 12;
            }
            else Skin.Gap(d.Body, 14);
            var list = Skin.Column(d.Body);
            list.style.width = 640;
            CampaignScreen.Stars(list, ui, won ? stars : new bool[3], challenge);
            if (won && !stars.SequenceEqual(before) && before[0]) Skin.Paragraph(list, "Stars from earlier tries stay yours.", Skin.Grey).style.marginTop = 4;
            if (rewards.Count > 0)
            {
                Skin.Line(d.Body, 14);
                Skin.Text(d.Body, rewards.Count == 1 ? "New reward" : "New rewards", Skin.Head, Skin.Orange, "b12").style.marginBottom = 10;
                var row = Skin.Row(d.Body, Justify.Center);
                foreach (var r in rewards)
                {
                    var col = Skin.Column(row);
                    col.style.alignItems = Align.Center;
                    col.style.width = 250;
                    CampaignScreen.RewardTile(ui, col, r, 120).style.marginRight = 0;
                    Skin.Text(col, CampaignScreen.RewardName(ui, r), Skin.Body, Skin.Yellow, "b12").style.marginTop = 6;
                    Skin.Text(col, r.Slot == Profile.BoardSlot ? "Board" : Hud.Cap(r.Slot), Skin.Body, Skin.White);
                }
                Skin.Text(d.Body, r_use(rewards), Skin.Body, Skin.Grey).style.marginTop = 8;
            }
            d.Action("Back to the campaign", back, 320);
            d.Action(won ? "Play again" : "Try again", again, 200);
            if (next != null) d.Action("Next chapter", next, 240).style.color = Skin.Yellow;
            return d;

            string r_use(List<RewardDef> got) => got.All(r => r.Slot == Profile.BoardSlot) ? "Choose it on the Boards page." : "Choose them in your profile and on the Boards page.";
        }
    }
}
