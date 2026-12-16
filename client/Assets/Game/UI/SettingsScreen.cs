using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>Interface size, graphics, window and shake. Everything takes effect at once. Only controls that do something.</summary>
    public static class SettingsScreen
    {
        /// <param name="inMenu">The server can only be changed outside a game.</param>
        /// <param name="redraw">Shows this window again after a change.</param>
        public static Dialog Build(Ui ui, bool inMenu, Action redraw, Action back)
        {
            var s = ui.Settings;
            var d = new Dialog("Settings", 860, back: back);

            Skin.Choice(Row("Interface size"), Settings.UiScales.Select(v => v + "%").ToList(), Array.IndexOf(Settings.UiScales, s.UiScale),
                i => { s.SetUiScale(Settings.UiScales[i]); redraw(); }, 92);
            Skin.Choice(Row("Graphics"), Settings.Qualities, s.Quality, i => { s.SetQuality(i); redraw(); }, 130);
            Skin.Text(d.Body, s.Quality == 0 ? "For slow computers: no shadows or glow, softer picture." : s.Quality == 1 ? "Simpler shadows and edges." : "Everything on.", Skin.Body, Skin.Grey).style.marginLeft = 230;
            Skin.Choice(Row("Screen shake"), new[] { "Off", "Half", "Full" }, Array.IndexOf(Settings.Shakes, s.Shake), i => { s.SetShake(Settings.Shakes[i]); redraw(); }, 130);

            var volumes = Settings.Volumes.Select(v => v == 0 ? "Off" : v + "%").ToList();
            Skin.Choice(Row("Music"), volumes, Array.IndexOf(Settings.Volumes, s.Music), i => { s.SetMusic(Settings.Volumes[i]); redraw(); }, 92);
            Skin.Choice(Row("Sounds"), volumes, Array.IndexOf(Settings.Volumes, s.Effects), i => { s.SetEffects(Settings.Volumes[i]); redraw(); }, 92);

            if (Application.platform != RuntimePlatform.WebGLPlayer) Display(); // a browser has its own full screen

            if (inMenu)
            {
                Skin.Line(d.Body, 14);
                var server = Row("Online server");
                var field = Skin.Field(server, null, s.Server, 360);
                Skin.Button(server, "Paste", () => Use(GUIUtility.systemCopyBuffer), 104, 44).style.marginLeft = 8;
                field.RegisterCallback<FocusOutEvent>(_ => Use(field.value));
                field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Use(field.value); }, TrickleDown.TrickleDown);
                Skin.Button(server, "Default", () => { s.SetServer(GameClient.DefaultServer); redraw(); }, 116, 44).SetEnabled(s.Server != GameClient.DefaultServer);

                void Use(string typed)
                {
                    var address = Settings.Address(typed);
                    if (address == null) ui.Say("That is not a server address. It looks like https://play.example.com");
                    else if (address != s.Server) { s.SetServer(address); ui.Say("Server changed"); }
                    field.SetValueWithoutNotify(s.Server);
                }
            }
            if (!Application.isMobilePlatform) Keys();
            d.Action("Done", back);
            return d;

            void Display()
            {
                Skin.Line(d.Body, 14);
                bool full = Screen.fullScreen;
                Skin.Choice(Row("Window"), new[] { "Windowed", "Full screen" }, full ? 1 : 0, i =>
                {
                    if (i == (full ? 1 : 0)) return;
                    var desk = Screen.currentResolution;
                    if (i == 1) Screen.SetResolution(desk.width, desk.height, FullScreenMode.FullScreenWindow);
                    else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
                    Later();
                }, 170);

                var row = Row("Resolution");
                var sizes = Sizes();
                int width = Screen.width, less = sizes.FindLastIndex(r => r.x < width), more = sizes.FindIndex(r => r.x > width);
                Skin.Button(row, "<", () => Pick(sizes[less]), 44, 44).SetEnabled(less >= 0);
                var label = Skin.Text(row, $"{width} x {Screen.height}", Skin.Body, Skin.White, "b12");
                label.style.width = 170;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                Skin.Button(row, ">", () => Pick(sizes[more]), 44, 44).SetEnabled(more >= 0);
            }

            void Keys()
            {
                Skin.Line(d.Body, 14);
                var keys = Skin.Wrap(d.Body);
                foreach (var (key, what) in Hud.KeyList)
                {
                    var line = Skin.Row(keys);
                    line.style.width = what.Length > 20 ? 816 : 400;
                    line.style.height = 40;
                    var cap = Skin.Well(line, 0);
                    cap.style.width = 84;
                    cap.style.height = 34;
                    cap.style.marginRight = 12;
                    cap.style.alignItems = Align.Center;
                    cap.style.justifyContent = Justify.Center;
                    Skin.Text(cap, key, Skin.Body, Skin.Yellow, "b12");
                    Skin.Text(line, what, Skin.Body, Skin.White);
                }
            }

            void Pick(Vector2Int size)
            {
                Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
                Later();
            }

            void Later() => d.schedule.Execute(redraw).StartingIn(300); // the window changes at the end of the frame

            VisualElement Row(string name)
            {
                var r = Skin.Row(d.Body);
                r.style.minHeight = 58;
                Skin.Text(r, name, Skin.Body, Skin.Orange, "b12").style.width = 220;
                return r;
            }
        }

        /// <summary>The screen's own sizes from 1280x720 up, smallest first, one for each width.</summary>
        private static List<Vector2Int> Sizes()
        {
            var desk = Screen.currentResolution;
            return Screen.resolutions.Select(r => new Vector2Int(r.width, r.height))
                .Concat(new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) })
                .Where(r => r.x >= 1280 && r.y >= 720 && r.x <= desk.width && r.y <= desk.height)
                .GroupBy(r => r.x).Select(g => g.OrderBy(r => Mathf.Abs(r.x / (float)r.y - 16f / 9f)).First()).OrderBy(r => r.x).ToList();
        }
    }
}
