using System;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The windows for the online account: create, sign in, recover, change and delete. Boot/OnlinePlay decides what follows.</summary>
    public static class AccountScreens
    {
        private const float Width = 700;
        public const int MinPassword = 8;

        private sealed class Form
        {
            public readonly Dialog D;
            private readonly Label _note;
            private bool _complained;
            private Func<string> _check;
            private Action _send;

            public Form(string title, string intro, string note, Action back)
            {
                D = new Dialog(title, Width, back: back);
                if (intro != null) Skin.Paragraph(D.Body, intro, Skin.White).style.marginBottom = 12;
                _note = Skin.Paragraph(D.Body, note ?? "", Skin.Red);
                _note.style.marginBottom = 8;
                _note.style.display = note == null ? DisplayStyle.None : DisplayStyle.Flex;
            }

            public TextField Field(string label, string value, int max, bool secret = false)
            {
                var f = Skin.Field(D.Body, label, value ?? "", Width - 44);
                f.labelElement.style.minWidth = f.labelElement.style.width = 210;
                f.maxLength = max;
                f.style.marginBottom = 8;
                if (secret) { f.textEdition.isPassword = true; f.textEdition.maskChar = '*'; }
                // The button always answers: a dead one doesn't say why. Once it has complained, the text follows the typing.
                f.RegisterValueChangedCallback(_ => { if (_complained) Complain(_check()); });
                SocialPanel.OnEnter(f, () => _send?.Invoke());
                return f;
            }

            /// <param name="check">Null when the form can be sent, else what is wrong (shown in red).</param>
            public void Go(string text, Func<string> check, Action send, float width = 300)
            {
                _check = check;
                _send = () =>
                {
                    var wrong = check();
                    if (wrong == null) { send(); return; }
                    _complained = true;
                    Complain(wrong);
                };
                D.Action(text, _send, width).style.color = Skin.Yellow;
            }

            private void Complain(string wrong)
            {
                _note.text = wrong ?? "";
                _note.style.display = wrong == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private static string Wrong(string password) => password.Length < MinPassword ? $"The password needs at least {MinPassword} characters." : null;

        private static string ShortName(string name) => name.Trim().Length < 3 ? "The name needs at least 3 letters or digits." : null;

        /// <summary>The name is free to choose once; the password has to be typed twice, as nobody can look it up.</summary>
        public static Dialog Create(string note, string name, Action<string, string> create, Action back)
        {
            var f = new Form("Create an account", "Other players see your name: 3 to 20 letters and digits. The password needs at least 8 characters. No email address is needed.", note, back);
            var n = f.Field("Name", name, Profile.NameLength);
            var p = f.Field("Password", "", 100, true);
            var again = f.Field("Password again", "", 100, true);
            f.Go("Create", () => ShortName(n.value) ?? Wrong(p.value) ?? (again.value.Length == 0 ? "Type the password a second time." : again.value != p.value ? "The two passwords are different." : null), () => create(n.value.Trim(), p.value));
            return f.D;
        }

        /// <summary>Turns the guest account into a real one.</summary>
        public static Dialog Register(string note, string name, Action<string, string> register, Action back)
        {
            var f = new Form("Secure your account", "Choose a password of at least 8 characters. The name becomes yours alone: 3 to 20 letters and digits. Everything you have earned stays.", note, back);
            var n = f.Field("Name", name, Profile.NameLength);
            var p = f.Field("Password", "", 100, true);
            f.Go("Save", () => ShortName(n.value) ?? Wrong(p.value), () => register(n.value.Trim(), p.value));
            return f.D;
        }

        public static Dialog Recover(string note, string name, Action<string, string, string> go, Action back)
        {
            var f = new Form("Forgot your password", "Type the recovery code you got when you made the account, and a new password of at least 8 characters.", note, back);
            var n = f.Field("Name", name, Profile.NameLength);
            var c = f.Field("Recovery code", "", 40);
            var p = f.Field("New password", "", 100, true);
            f.Go("Set password", () => n.value.Trim().Length == 0 ? "Type your name." : c.value.Trim().Length == 0 ? "Type your recovery code." : Wrong(p.value), () => go(n.value.Trim(), c.value.Trim(), p.value));
            return f.D;
        }

        /// <summary>Shown once, after registering or recovering.</summary>
        public static Dialog Code(string code, Action done)
        {
            var d = new Dialog("Your recovery code", Width);
            Skin.Paragraph(d.Body, "If you ever forget your password, this code is the only way back into your account. Write it down or save it somewhere safe. It is shown only now.", Skin.White);
            var box = Skin.Well(d.Body, 18);
            box.style.marginTop = box.style.marginBottom = 16;
            box.style.alignItems = Align.Center;
            Skin.Text(box, code, Skin.Head, Skin.Yellow, "b12");
            Button copy = null;
            copy = d.Action("Copy", () => { GUIUtility.systemCopyBuffer = code; copy.text = "Copied"; }, 200);
            d.Action("I have saved it", done, 300).style.color = Skin.Yellow;
            return d;
        }

        public static Dialog Overview(AccountProfile p, Action<string> choose, Action back)
        {
            var d = new Dialog("Account", Width, back: back);
            d.Body.style.alignItems = Align.Center;
            Skin.Text(d.Body, p.Name, Skin.Head, Skin.Yellow, "b12");
            Skin.Paragraph(d.Body, p.Registered ? "You can sign in with this name and your password on any device." : "This account has no password. It exists only on this device, and is lost if its files are.", p.Registered ? Skin.White : Skin.Orange)
                .style.unityTextAlign = TextAnchor.MiddleCenter;
            Skin.Gap(d.Body, 12);
            if (!p.Registered) Do("Set a password", "register").style.color = Skin.Yellow;
            else Do("Change password", "password");
            if (p.Registered) Do("Sign out", "sign_out");
            Do("Delete the account", "delete").style.color = Skin.Red;
            return d;

            Button Do(string text, string what) => Skin.Button(d.Body, text, () => choose(what), 460, 54, size: Skin.Body);
        }

        public static Dialog ChangePassword(string note, Action<string, string> go, Action back)
        {
            var f = new Form("Change password", "Other devices are signed out. The new password needs at least 8 characters.", note, back);
            var o = f.Field("Old password", "", 100, true);
            var p = f.Field("New password", "", 100, true);
            f.Go("Change", () => o.value.Length == 0 ? "Type your old password." : Wrong(p.value), () => go(o.value, p.value));
            return f.D;
        }

        public static Dialog Delete(string note, bool password, Action<string> go, Action back)
        {
            var f = new Form("Delete the account?", "Your name, points, unlocks, friends and games are deleted for good. Nobody can bring them back.", note, back);
            var p = password ? f.Field("Password", "", 100, true) : null;
            f.D.Action("Keep it", back, 220);
            f.Go("Delete", () => password && p.value.Length == 0 ? "Type your password." : null, () => go(p?.value));
            return f.D;
        }

        /// <summary>The server speaks a newer protocol than this build.</summary>
        public static Dialog Update(string how, Action update, Action back)
        {
            var d = new Dialog("A new version is out", Width, back: back);
            var t = Skin.Paragraph(d.Body, "Online games need the newest version. " + how, Skin.White);
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            d.Action("Later", back, 200);
            if (update != null) d.Action("Update now", update, 260).style.color = Skin.Yellow;
            return d;
        }
    }
}
