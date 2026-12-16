using System;
using Pantheon.Client.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>The boards: each is shown behind the panel as it is picked, and can be unlocked with points or used.</summary>
    public static class BoardsScreen
    {
        public static Dialog Build(Ui ui, string viewing, Action<string> view, Action back)
        {
            var profile = ui.Profile;
            var d = new Dialog("Boards", 560, left: true, back: back);
            MenuScreen.Points(d.Body, profile.Points);
            Skin.Paragraph(d.Body, "The place your home fights are played in. Boards only change the view.", Skin.White).style.marginBottom = 12;
            foreach (var b in ui.Data.Boards.Boards)
            {
                bool seen = b.Id == viewing, owned = profile.Owns(Profile.BoardSlot, b.Id), used = profile.Board == b.Id;
                var row = Skin.Button(d.Body, "", () => view(b.Id), 516, 50, selected: seen);
                row.style.marginLeft = row.style.marginRight = 0;
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = row.style.paddingRight = 16;
                var name = Skin.Text(row, b.Name, Skin.Body, seen ? Skin.Yellow : Skin.Orange, "b12");
                Skin.OneLine(name);
                name.style.unityTextAlign = TextAnchor.MiddleLeft;
                ItemState.Tag(ui, row, Profile.BoardSlot, b.Id, owned, used, b.Price);
            }
            var now = ui.Data.Boards.Find(viewing);
            if (now != null)
                ItemState.Act(ui, d, Profile.BoardSlot, now.Id, now.Price, profile.Board == now.Id, () => profile.Patch(null, now.Id, null, error =>
                {
                    if (error != null) ui.Say(OnlineScreens.Explain(error));
                    else if (d.panel != null) view(now.Id);
                }));
            return d;
        }
    }

    /// <summary>The states of something bought with points: locked, affordable, owned, in use. Shared by boards and avatar items.</summary>
    public static class ItemState
    {
        /// <summary>The campaign that gives an item, or null.</summary>
        private static Sim.Campaign.CampaignDef Giver(Ui ui, string slot, string id) =>
            ui.Data.Campaigns.Find(c => c.Rewards.Exists(r => r.Slot == slot && r.Id == id));

        /// <summary>How an item of a campaign is got: "Campaign: The Frozen Door".</summary>
        public static string Source(Ui ui, string slot, string id) => Giver(ui, slot, id) is Sim.Campaign.CampaignDef c ? "Campaign: " + c.Name : "Campaign";

        public static void Tag(Ui ui, VisualElement parent, string slot, string id, bool owned, bool used, int price)
        {
            int points = ui.Profile.Points;
            if (used)
            {
                Skin.Icon(parent, Glyphs.Icon("check", Skin.Green), 22).style.marginRight = 5;
                Skin.Text(parent, "In use", Skin.Body, Skin.Green);
            }
            else if (owned) Skin.Text(parent, "Owned", Skin.Body, Skin.White);
            else if (ui.Profile.FromCampaign(slot, id))
            {
                Skin.Icon(parent, Glyphs.Icon("lock", new Color(0.8f, 0.7f, 0.5f)), 22).style.marginRight = 5;
                Skin.Text(parent, "Campaign", Skin.Body, Skin.Cyan);
            }
            else
            {
                Skin.Icon(parent, Glyphs.Icon("lock", new Color(0.8f, 0.7f, 0.5f)), 22).style.marginRight = 5;
                Skin.Text(parent, price.ToString(), Skin.Body, points >= price ? Skin.Yellow : Skin.Grey, "b12");
            }
        }

        /// <summary>The button for the item being looked at: use it, unlock it, or how many points are missing.</summary>
        public static void Act(Ui ui, Dialog d, string slot, string id, int price, bool used, Action use)
        {
            int points = ui.Profile.Points;
            if (used) d.Action("In use", null, 360).SetEnabled(false);
            else if (ui.Profile.Owns(slot, id)) d.Action("Use", use, 360);
            else if (ui.Profile.FromCampaign(slot, id)) d.Action(Source(ui, slot, id), () => ui.OpenCampaign?.Invoke(Giver(ui, slot, id)?.Id), 516);
            else if (points >= price) d.Action($"Unlock for {price} points", () => ui.Profile.Unlock(slot, id, error =>
            {
                if (error != null) ui.Say(OnlineScreens.Explain(error));
                else { Audio.Sound.Jingle("unlock"); if (d.panel != null) use(); }
            }), 400);
            else d.Action($"{price - points} more points needed", null, 400).SetEnabled(false);
        }
    }
}
