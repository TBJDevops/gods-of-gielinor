using Pantheon.Client.State;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The bar at the top: which round this is, what happens in it, and the time left.</summary>
    public sealed class RoundBar
    {
        public readonly VisualElement Root;
        private readonly Ui _ui;
        private readonly Label _round, _phaseText, _timer;
        private readonly VisualElement _pips, _time;
        private float _length = 1f, _end;
        private string _phase = "", _shown;
        private bool _untimed;

        public RoundBar(Ui ui, VisualElement parent)
        {
            _ui = ui;
            var holder = Skin.Row(parent, Justify.Center);
            Skin.Abs(holder, top: 6, left: 0, right: 0);
            Root = Skin.Panel(holder, FlexDirection.Column, thin: true);
            Root.style.width = 330;
            Root.style.paddingTop = 6;
            var line = Skin.Row(Root);
            _round = Skin.Text(line, "", Skin.Head, Skin.Orange, "b12");
            _phaseText = Skin.Text(line, "", Skin.Body, Skin.White);
            _phaseText.style.flexGrow = 1;
            _phaseText.style.marginLeft = 10;
            _timer = Skin.Text(line, "", Skin.Head, Skin.White, "b12");
            _time = Skin.Bar(Root, 10, new Color(0.95f, 0.6f, 0.12f));
            _pips = Skin.Row(Root, Justify.Center);
            _pips.style.marginTop = 5;
        }

        /// <summary>A campaign chapter: its rounds instead of a stage's, and a limit the story sets on the fight. Null = none.</summary>
        public void SetChapter(CampaignInfo c)
        {
            if (c?.Chapter == null) { if (_chapter) _shown = null; _chapter = false; _limit = null; return; }
            _chapter = true;
            _limit = c.Limit;
            if (_shown == c.Round + c.Chapter.Id) return;
            _shown = c.Round + c.Chapter.Id;
            _pips.Clear();
            _pips.style.display = DisplayStyle.Flex;
            for (int i = 1; i <= c.Rounds; i++)
            {
                var r = c.Chapter.Rounds[i - 1];
                var pip = Pip(i, c.Number);
                Skin.Icon(pip, r.Boss ? Osrs.OsrsFiles.Crisp("ui.skill.slayer") ?? Glyphs.Icon("star", Skin.Red) : Osrs.OsrsFiles.Crisp("ui.skill.attack"), 20);
                string what = i > c.Number ? r.Boss ? "The boss waits here." : "A fight still to come." : r.Name;
                _ui.TipText(pip, "Round " + i, () => what);
            }
        }

        private VisualElement Pip(int i, int now)
        {
            var pip = Skin.Row(_pips, Justify.Center);
            pip.style.width = pip.style.height = 28;
            pip.style.marginLeft = pip.style.marginRight = 2;
            pip.style.backgroundColor = i == now ? new Color(0.55f, 0.36f, 0.06f) : new Color(0.12f, 0.1f, 0.08f);
            Skin.Border(pip, 2, i == now ? new Color(0.95f, 0.72f, 0.2f) : new Color(0.3f, 0.26f, 0.21f));
            if (i != now) pip.style.opacity = i < now ? 0.35f : 0.8f;
            else pip.schedule.Execute(() => Skin.Border(pip, 2, Color.Lerp(new Color(0.7f, 0.46f, 0.1f), new Color(1f, 0.92f, 0.5f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.5f)))).Every(50);
            return pip;
        }

        private bool _chapter;
        private (string name, float seconds)? _limit;
        /// <summary>Seconds of the fight shown so far.</summary>
        public System.Func<float> FightTime;

        public void Set(string phase, int msLeft, string round, bool untimed = false)
        {
            _untimed = untimed;
            _phase = phase;
            _length = Mathf.Max(0.1f, msLeft / 1000f);
            _end = Time.time + _length;
            _round.text = _chapter && !string.IsNullOrEmpty(round) ? "Round " + round.Substring(round.IndexOf('-') + 1) : round ?? "";
            _round.style.display = string.IsNullOrEmpty(round) ? DisplayStyle.None : DisplayStyle.Flex;
            _phaseText.style.marginLeft = string.IsNullOrEmpty(round) ? 0 : 10;
            _phaseText.text = phase == "planning" ? "Plan" : phase == "combat" ? "Fight" : phase == "exchange" ? "Grand Exchange" : phase == "patron_pick" ? "Choose your god" : "";
            if (!_chapter && round != _shown) Pips(round);
        }

        /// <summary>The rounds of this stage: monsters, champion choice, fights; the current one lit.</summary>
        private void Pips(string round)
        {
            _shown = round;
            _pips.Clear();
            var at = (round ?? "").Split('-');
            var e = _ui.Data.Economy;
            _pips.style.display = at.Length == 2 && e != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (at.Length != 2 || e == null || !int.TryParse(at[0], out int stage) || !int.TryParse(at[1], out int now)) return;
            int count = stage == 1 ? e.Stage1Rounds : e.RoundsPerStage;
            for (int i = 1; i <= count; i++)
            {
                bool boss = _ui.Data.Pve != null && _ui.Data.Pve.IsBossRound(stage + "-" + i);
                bool monsters = stage == 1 || i == count, champion = stage == e.ChampionOfferStage && i == 1;
                var pip = Pip(i, now);
                var ex = _ui.Data.Loot.Exchange;
                bool favor = _ui.Data.Favors.Offers.ContainsKey(stage + "-" + i), trade = ex != null && stage >= ex.FirstStage && i == ex.RoundInStage;
                var tex = champion ? Glyphs.Icon("crown", Ui.Gold) : trade ? Glyphs.Icon("coin", Ui.Gold) : favor ? Osrs.OsrsFiles.Crisp("ui.skill.prayer") ?? Glyphs.Icon("star", Skin.Cyan)
                    : boss ? Glyphs.Icon("star", Skin.Red) : Osrs.OsrsFiles.Crisp(monsters ? "ui.skill.slayer" : "ui.skill.attack");
                Skin.Icon(pip, tex, champion || trade || boss ? 18 : 20);
                if (boss && i != now) Skin.Border(pip, 2, new Color(0.72f, 0.14f, 0.08f));
                string what = champion ? "Choose a champion, then fight another player." : trade ? "The Grand Exchange opens, then you fight another player." : favor ? "Choose a favor, then fight another player."
                    : boss ? "A boss. Everyone fights it on their own board, and it leaves far more behind than other monsters. Slay it for the best of it."
                    : monsters ? "A fight against monsters. They leave items behind." : "A fight against another player.";
                _ui.TipText(pip, $"Round {stage}-{i}", () => what);
            }
        }

        private int _ticked;

        public void Tick()
        {
            if (_phase.Length == 0) return;
            float left = Mathf.Max(0, _end - Time.time), length = _length;
            if (_phase == "combat" && _limit != null && FightTime != null)
            {
                _phaseText.text = _limit.Value.name;
                length = _limit.Value.seconds;
                left = Mathf.Clamp(length - FightTime(), 0, length);
            }
            _time.parent.style.visibility = _untimed ? Visibility.Hidden : Visibility.Visible;
            int seconds = Mathf.CeilToInt(left);
            if (_phase == "planning" && !_untimed && seconds != _ticked && seconds > 0 && seconds <= 5) { Audio.Sound.Play("tick", 0.3f); Motion.Punch(_timer, 1.6f, 0.4f); }
            _ticked = seconds;
            _timer.text = _phaseText.text.Length > 0 && !_untimed ? seconds.ToString() : "";
            _timer.style.color = (_phase == "planning" || _limit != null) && seconds <= 5 ? Skin.Red : Skin.White;
            _time.style.width = Length.Percent(Mathf.Clamp01(left / length) * 100f);
        }
    }
}
