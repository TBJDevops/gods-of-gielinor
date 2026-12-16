using System;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The main menu: title and buttons on the left, the player on the right, and the live scene (Board/MenuScene) between.</summary>
    public static class MenuScreen
    {
        public struct Actions
        {
            public Action Solo, Online, Campaign, Guide, Boards, Profile, Settings, Quit, Ranks;
        }

        public static VisualElement Build(Ui ui, Actions go, string message)
        {
            var screen = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(screen, top: 0, left: 0, right: 0, bottom: 0);

            var column = TitleColumn(screen);
            if (!string.IsNullOrEmpty(message))
            {
                var m = Skin.Paragraph(column, message, Skin.Red);
                m.style.marginBottom = 12;
                m.style.width = 420;
            }
            // One entry per way to play.
            Big("Play", "against seven bots", go.Solo);
            Big("Play online", "against other players", go.Online);
            var left = ui.Book?.Latest;
            var chapter = left == null ? null : ui.Data.Campaigns.Find(c => c.Id == left.Campaign)?.Chapter(left.Chapter);
            Big("Campaign", chapter != null ? "continue " + chapter.Name : "stories of Gielinor", go.Campaign);
            Skin.Gap(column, 14);
            Small("Guide", go.Guide, "Boards", go.Boards);
            Small("Profile", go.Profile, "Settings", go.Settings);
            if (Application.platform == RuntimePlatform.WebGLPlayer) Small("Leaderboard", go.Ranks, null, null); // a browser tab has its own way out
            else Small("Leaderboard", go.Ranks, "Quit", go.Quit);

            Player(ui, screen, go.Profile);
            Credit(screen);
            return screen;

            void Big(string text, string sub, Action click)
            {
                var b = Skin.Button(column, "", click, 420, 84);
                b.style.marginLeft = 0;
                b.style.alignItems = Align.Center;
                b.style.justifyContent = Justify.Center;
                Skin.Text(b, text, Skin.Head, Skin.Yellow, "b12").style.marginBottom = -6;
                Skin.Text(b, sub, Skin.Body, Skin.White);
            }

            void Small(string a, Action first, string b, Action second)
            {
                var row = Skin.Row(column);
                Skin.Button(row, a, first, b == null ? 420 : 206, 56, size: Skin.Body).style.marginLeft = 0;
                if (b != null) Skin.Button(row, b, second, 206, 56, size: Skin.Body);
            }
        }

        /// <summary>The left side with the game's title, where the buttons go.</summary>
        public static VisualElement TitleColumn(VisualElement screen)
        {
            // A shade behind it, so the title reads on any board.
            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(shade, top: 0, left: 0, bottom: 0);
            shade.style.width = 792;
            shade.style.backgroundImage = Shade();
            shade.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            screen.Add(shade);
            var column = Skin.Column(screen);
            Skin.Abs(column, top: 0, left: 84, bottom: 0);
            column.style.justifyContent = Justify.Center;
            column.style.width = 560;
            // Made by tools/press/logo.py.
            var picture = Resources.Load<Texture2D>("Logo");
            var logo = new VisualElement { pickingMode = PickingMode.Ignore };
            logo.style.width = 600;
            logo.style.height = 600f * picture.height / picture.width;
            logo.style.marginLeft = -20;
            logo.style.marginBottom = 24;
            logo.style.flexShrink = 0;
            logo.style.backgroundImage = picture;
            logo.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            column.Add(logo);
            return column;
        }

        public static void Credit(VisualElement screen)
        {
            var note = Skin.Text(screen, "Gods of Gielinor is not affiliated with, endorsed by or sponsored by Jagex Limited. RuneScape and Old School RuneScape are trademarks or registered trademarks of Jagex Limited in the United Kingdom and/or other countries.   Version " + Application.version, Skin.Small, new Color(1, 1, 1, 0.7f));
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.unityTextAlign = TextAnchor.LowerRight;
            note.style.width = 760;
            Skin.Abs(note, right: 16, bottom: 8);
        }

        /// <summary>Avatar, name, title and points; opens the profile.</summary>
        private static void Player(Ui ui, VisualElement screen, Action open)
        {
            var p = Skin.Panel(screen, FlexDirection.Row, thin: true);
            Skin.Abs(p, top: 24, right: 24);
            p.style.alignItems = Align.Center;
            p.style.width = SocialPanel.Width;
            p.style.paddingRight = 24;
            Avatar.Build(ui, p, ui.Profile.Look, 104).style.marginRight = 14;
            var text = Skin.Column(p);
            Skin.Text(text, ui.Profile.Name, Skin.Head, Skin.Orange, "b12");
            Skin.Text(text, Avatar.Title(ui, ui.Profile.Look), Skin.Body, Skin.Cyan);
            Points(text, ui.Profile.Points);
            if (ui.Profile is AccountProfile a) Rank.Badge(text, a.Rating);
            p.RegisterCallback<ClickEvent>(_ => open());
            Ui.Hover(p);
        }

        public static void Points(VisualElement parent, int points, int size = Skin.Body)
        {
            var row = Skin.Row(parent);
            Skin.Icon(row, Glyphs.Icon("star", Ui.Gold), size).style.marginRight = 5;
            Skin.Text(row, points == 1 ? "1 point" : points + " points", size, Skin.Yellow, "b12");
        }

        private static Texture2D _shade;

        private static Texture2D Shade()
        {
            if (_shade != null) return _shade;
            _shade = new Texture2D(256, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "menu shade" };
            for (int x = 0; x < 256; x++)
                for (int y = 0; y < 4; y++) _shade.SetPixel(x, y, new Color(0.03f, 0.02f, 0.01f, 0.9f * Mathf.SmoothStep(1f, 0f, x / 255f)));
            _shade.Apply(false, true);
            return _shade;
        }
    }
}
