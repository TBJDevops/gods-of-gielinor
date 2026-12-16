using System;
using Pantheon.Client.Net;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The windows between "Play online" and the match. What happens in which order is in Boot/OnlinePlay.</summary>
    public static class OnlineScreens
    {
        private const float Width = 660;

        public static Dialog Busy(string text, Action cancel)
        {
            var d = new Dialog("Play online", Width, back: cancel);
            Middle(Skin.Paragraph(d.Body, text, Skin.White), 18);
            d.Action("Cancel", cancel);
            return d;
        }

        public static Dialog Rejoin(Action rejoin, Action search, Action back)
        {
            var d = new Dialog("Play online", Width, back: back);
            Middle(Skin.Paragraph(d.Body, "Your last game is still running.", Skin.White), 12);
            d.Action("New game", search, 220);
            d.Action("Back to that game", rejoin, 300).style.color = Skin.Yellow;
            return d;
        }

        public static Dialog Problem(string text, string server, Action again, Action back, Action settings)
        {
            var d = new Dialog("Play online", Width, back: back);
            Middle(Skin.Paragraph(d.Body, text, Skin.White), 10);
            Middle(Skin.Paragraph(d.Body, "Server: " + server, Skin.Grey), 4);
            d.Action("Other server", settings, 230);
            d.Action("Try again", again, 220).style.color = Skin.Yellow;
            return d;
        }

        /// <summary>In the queue: a seat for each player, filled as they come.</summary>
        public sealed class Searching : Dialog
        {
            private const int Seats = 8;
            private readonly VisualElement[] _seats = new VisualElement[Seats];
            private readonly Label _players, _time;

            public Searching(Ui ui, Action cancel) : base("Looking for players", Width, back: cancel)
            {
                var row = Skin.Row(Body, Justify.Center);
                row.style.marginTop = row.style.marginBottom = 12;
                for (int i = 0; i < Seats; i++)
                {
                    var seat = Skin.Well(row, 4);
                    seat.style.width = seat.style.height = 68;
                    seat.style.marginLeft = seat.style.marginRight = 3;
                    seat.style.alignItems = Align.Center;
                    seat.style.justifyContent = Justify.Center;
                    if (i == 0) _seats[i] = Avatar.Build(ui, seat, ui.Profile.Look, 56);
                    else _seats[i] = Skin.Icon(seat, Glyphs.Trait("human"), 42);
                }
                var line = Skin.Row(Body, Justify.Center);
                _players = Skin.Text(line, "", Skin.Head, Skin.Yellow, "b12");
                _time = Skin.Text(line, "", Skin.Head, Skin.White, "b12");
                _time.style.marginLeft = 2;
                Middle(Skin.Paragraph(Body, "The game starts with eight players, or after a short wait. Bots take the empty seats.", Skin.Grey), 10);
                Action("Cancel", cancel);
                Set(1, TimeSpan.Zero, null);
            }

            /// <param name="startsIn">As the platform tells it; null: only the waiting time is known.</param>
            public void Set(int players, TimeSpan waited, TimeSpan? startsIn)
            {
                players = Mathf.Clamp(players, 1, Seats);
                for (int i = 1; i < Seats; i++) _seats[i].style.opacity = i < players ? 1f : 0.12f;
                _players.text = $"{players} of {Seats} players";
                _time.text = startsIn == null ? $", waiting for {(int)waited.TotalMinutes}:{waited.Seconds:00}"
                    : startsIn.Value.TotalSeconds < 0.5 ? ", starting now" : $", starts in {Math.Ceiling(startsIn.Value.TotalSeconds):0} s";
            }
        }

        private static void Middle(Label l, float gap)
        {
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.marginTop = l.style.marginBottom = gap;
        }

        /// <summary>A platform error code in words.</summary>
        public static string Explain(string error)
        {
            switch (error)
            {
                case PlatformErrors.Offline: return "The game server doesn't answer. It may be down, or your internet connection is. You can still play against bots.";
                case PlatformErrors.Maintenance: return "The server is being updated. Try again in a few minutes.";
                case PlatformErrors.RateLimited: return "That was a bit fast. Wait a moment and try again.";
                case PlatformErrors.SignedOut: return "The server doesn't accept this computer's account any more. Sign in again.";
                case PlatformErrors.NoAccount: return "There is no account on this computer yet.";
                case PlatformErrors.CannotSave: return "The account couldn't be saved on this computer. Is the disk full?";
                case PlatformErrors.MatchFailed: return "The game couldn't be started. Try again.";
                case PlatformErrors.TooManyMatches: return "You are still in other games. Try again when they are over.";
                case PlatformErrors.BadResponse: return "The server answered in a way this version doesn't understand. Is the game up to date?";
                case PlatformErrors.BadName: return "The server doesn't accept that name. Try another.";
                case PlatformErrors.UpdateRequired: return "This version is too old for online games. Update it first.";
                case PlatformErrors.Banned: return "This account is banned for now.";
                case PlatformErrors.WrongPassword: return "That name and password don't belong together.";
                case PlatformErrors.BadPassword: return "The password needs 8 to 100 characters, and can't be your name.";
                case PlatformErrors.NameTaken: return "Somebody else has that name. Try another.";
                case PlatformErrors.NameChangedRecently: return "You can change your name once a week.";
                case PlatformErrors.InMatch: return "Finish your game first.";
                case "unknown_player": return "There is no player with that name.";
                case "not_friends": return "You can only do that with friends.";
                case "member_offline": return "Somebody in your party is not online.";
                case "party_full": return "The party is full.";
                case "no_party": case "invite_gone": return "That party doesn't exist any more.";
                case "not_leader": return "Only the party's leader can do that.";
                case "muted": return "You can't chat for now.";
                case "register_first": return "Set a password for your account first, then you can chat with everyone.";
                case "slow_down": return "That was a bit fast. Wait a moment.";
                case "busy": return "They are in a game.";
                case "no_match": return "You are not in an online game.";
                case "refused": return "That didn't work.";
                case PlatformErrors.NotEnoughPoints: return "Not enough points.";
                case PlatformErrors.AlreadyUnlocked: return "You already have this.";
                case PlatformErrors.NotOwned:
                case PlatformErrors.NotForSale:
                case PlatformErrors.UnknownItem: return "The server doesn't offer this.";
                default: return "Something went wrong (" + error + ").";
            }
        }
    }
}
