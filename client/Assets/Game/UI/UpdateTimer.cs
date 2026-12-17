using System;
using Pantheon.Client.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>A small countdown beside the round, in the menu and in games: the server will be updated.</summary>
    public sealed class UpdateTimer
    {
        private static readonly int[] Reminders = { 10, 5, 1 };
        private readonly Ui _ui;
        private readonly VisualElement _box;
        private readonly Label _text;
        private DateTime? _shown;
        private int _minutes;

        public UpdateTimer(Ui ui, VisualElement parent)
        {
            _ui = ui;
            _box = Skin.Panel(parent, FlexDirection.Row, thin: true);
            Skin.Abs(_box, top: 6, left: 0);
            _box.style.left = Length.Percent(50);
            _box.style.marginLeft = 175; // the round takes the middle
            _box.style.alignItems = Align.Center;
            _text = Skin.Text(_box, "", Skin.Body, Skin.Yellow, "b12");
            _box.style.display = DisplayStyle.None;
            ui.TipText(_box, "Server update", Explain);
        }

        /// <summary>For the autopilot, which has no server.</summary>
        public DateTime? Pretend;

        private SocialClient Social => _ui.Online?.Social;

        private string Explain()
        {
            var s = Social;
            if (s?.UpdateAt == null) return "";
            return "A game that is running is played to its end. " + (s.ClosesAt > DateTime.UtcNow
                ? $"New online games start for another {Minutes(s.ClosesAt.Value - DateTime.UtcNow)}, then again after the update."
                : "New online games start again after the update.");
        }

        public static string Minutes(TimeSpan t)
        {
            int n = Math.Max(1, (int)Math.Round(t.TotalMinutes));
            return n == 1 ? "minute" : n + " minutes";
        }

        /// <summary>Call every frame.</summary>
        public void Tick()
        {
            var at = Social?.UpdateAt ?? Pretend;
            if (at != _shown)
            {
                bool told = at != null; // also when it was moved
                _shown = at;
                _box.style.display = told ? DisplayStyle.Flex : DisplayStyle.None;
                _minutes = int.MaxValue;
                if (told)
                {
                    Motion.Appear(_box, 0, -50, 0.35f);
                    var left = at.Value - DateTime.UtcNow;
                    if (left > TimeSpan.Zero) Remind($"The server is updated in {(left.TotalMinutes < 1.5 ? "a minute" : Minutes(left))}");
                    _minutes = (int)Math.Ceiling(left.TotalMinutes);
                }
            }
            if (at == null) return;
            var time = at.Value - DateTime.UtcNow;
            int seconds = Math.Max(0, (int)Math.Ceiling(time.TotalSeconds)), minutes = (seconds + 59) / 60;
            _text.text = seconds == 0 ? "The server is being updated" : "Update in " + (seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}");
            _text.style.color = minutes <= 5 ? Skin.Red : Skin.Yellow;
            if (minutes < _minutes && Array.IndexOf(Reminders, minutes) >= 0) Remind(minutes == 1 ? "The server is updated in a minute" : $"The server is updated in {minutes} minutes");
            _minutes = minutes;
        }

        private void Remind(string text)
        {
            Motion.Punch(_text, 1.3f, 0.5f);
            Audio.Sound.Play("bell", 0.35f);
            _ui.Say?.Invoke(text);
        }
    }
}
