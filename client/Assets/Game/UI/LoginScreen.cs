using System;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The first thing the game shows: sign in or create an account. The menu comes after it. Players who signed in before only
    /// pass by. Without a server it offers the offline game.
    /// </summary>
    public static class LoginScreen
    {
        public enum Stage { Checking, Form, NoServer, Outdated }

        public struct Actions
        {
            public Action<string, string> SignIn;
            public Action Create, Forgot, Again, Offline, Settings, Quit;
            /// <summary>Null if the game can't do it itself.</summary>
            public Action Update;
        }

        private const float Width = 460;

        public static VisualElement Build(Stage stage, string note, string name, Actions go)
        {
            var screen = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(screen, top: 0, left: 0, right: 0, bottom: 0);
            var column = MenuScreen.TitleColumn(screen);

            var box = Skin.Panel(column, FlexDirection.Column);
            box.style.width = Width;
            if (stage == Stage.Outdated) Skin.Text(box, "A new version is out", Skin.Head, Skin.Yellow, "b12").style.marginBottom = 8;
            if (note != null)
            {
                var n = Skin.Paragraph(box, note, stage == Stage.NoServer || stage == Stage.Outdated ? Skin.White : Skin.Red);
                n.style.marginBottom = 10;
            }
            switch (stage)
            {
                case Stage.Checking:
                    Skin.Text(box, "Signing in...", Skin.Head, Skin.Yellow, "b12");
                    break;
                case Stage.Outdated:
                    if (go.Update != null) Wide("Update now", go.Update, true);
                    break;
                case Stage.NoServer:
                    Wide("Try again", go.Again, true);
                    Wide("Play offline", go.Offline);
                    Skin.Paragraph(box, "Offline you have the campaign and games against bots.", Skin.Grey);
                    break;
                default:
                    Form();
                    break;
            }
            Skin.Gap(column, 8);
            var row = Skin.Row(column);
            bool web = Application.platform == RuntimePlatform.WebGLPlayer;
            Skin.Button(row, "Settings", go.Settings, web ? Width : Width / 2 - 4, 52, size: Skin.Body).style.marginLeft = 0;
            if (!web) Skin.Button(row, "Quit", go.Quit, Width / 2 - 4, 52, size: Skin.Body).style.marginRight = 0;
            MenuScreen.Credit(screen);
            return screen;

            void Form()
            {
                Skin.Text(box, "Name", Skin.Body, Skin.Orange, "b12");
                var n = Skin.Field(box, null, name ?? "", Width - 36);
                n.maxLength = Profile.NameLength;
                Skin.Text(box, "Password", Skin.Body, Skin.Orange, "b12").style.marginTop = 6;
                var p = Skin.Field(box, null, "", Width - 36);
                p.maxLength = 100;
                p.textEdition.isPassword = true;
                p.textEdition.maskChar = '*';
                Skin.Gap(box, 8);
                var enter = Wide("Sign in", Send, true);
                bool Ready() => n.value.Trim().Length > 0 && p.value.Length > 0;
                enter.SetEnabled(Ready());
                foreach (var f in new[] { n, p })
                {
                    f.RegisterValueChangedCallback(_ => enter.SetEnabled(Ready()));
                    SocialPanel.OnEnter(f, () => { if (f == n && p.value.Length == 0) p.Focus(); else Send(); });
                }
                Wide("Create an account", go.Create);
                Skin.Button(box, "Forgot your password", go.Forgot, Width - 36, 44).style.marginLeft = 0;
                n.schedule.Execute(() => (n.value.Length == 0 ? n : p).Focus()).StartingIn(50);

                void Send() { if (Ready()) go.SignIn(n.value.Trim(), p.value); }
            }

            Button Wide(string text, Action click, bool first = false)
            {
                var b = Skin.Button(box, text, click, Width - 36, 58, size: Skin.Body);
                b.style.marginLeft = 0;
                if (first) b.style.color = Skin.Yellow;
                return b;
            }
        }
    }
}
