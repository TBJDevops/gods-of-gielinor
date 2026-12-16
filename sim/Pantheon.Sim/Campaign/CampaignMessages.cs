using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Net;

namespace Pantheon.Sim.Campaign
{
    /// <summary>
    /// What a campaign adds to the wire protocol (<see cref="ServerMessages"/>). Fields are described in docs/12-campaign.md.
    /// Server → client: campaign, campaign_story, campaign_hint, campaign_save, campaign_result.
    /// Client → server: campaign_choose {"option"}.
    /// </summary>
    public static class CampaignMessages
    {
        public const string Campaign = "campaign";
        public const string Story = "campaign_story";
        public const string Hint = "campaign_hint";
        public const string Save = "campaign_save";
        public const string Result = "campaign_result";
        public const string Choose = "campaign_choose";

        /// <summary>The usual phase message, with "untimed" for a planning phase that waits for "ready".</summary>
        public static string Phase(string phase, string round, int stage, int msLeft, bool untimed) =>
            new JsonWriter().Obj().Prop("type", MessageTypes.Phase).Prop("phase", phase).Prop("ms_left", msLeft).Prop("untimed", untimed)
                .Prop("round", round).Prop("stage", stage).Prop("pve", true).End().ToString();

        /// <summary>Everything around the board: where we are in the chapter, lives, the enemy army, twists and choices.</summary>
        public static string State(CampaignRun r)
        {
            var w = new JsonWriter().Obj().Prop("type", Campaign)
                .Prop("campaign", r.Campaign.Id).Prop("chapter", r.Chapter.Id).Prop("chapter_name", r.Chapter.Name).Prop("difficulty", r.Difficulty)
                .Prop("goal", r.Chapter.Goal).Prop("arena", r.Chapter.Arena)
                .Prop("round", r.RoundName).Prop("round_name", r.Now.Name).Prop("round_number", r.Round + 1).Prop("rounds", r.Chapter.Rounds.Count)
                .Prop("boss", r.Now.Boss).Prop("retry", r.Retrying)
                .Prop("lives", r.Lives).Prop("max_lives", r.MaxLives).Prop("shop_open", r.ShopOpen)
                .Prop("challenge", Describe.Fill(r.Chapter.Challenge.Text, r.Chapter.Challenge.Values, 0));

            w.Arr("twists");
            foreach (var t in r.Active)
                if (t.Name != "") w.Obj().Prop("id", t.Id).Prop("name", t.Name).Prop("text", Describe.Fill(t.Text, t.Values, 0)).End();
            w.End();

            var foes = r.Foes(r.Round);
            Army(w, "foes", foes.Where(f => !r.Hides(f)));
            w.Prop("hidden_foes", foes.Count(r.Hides)).Prop("power_pm", r.PowerPm);
            if (r.Scouts && r.Round + 1 < r.Chapter.Rounds.Count) Army(w, "next_foes", r.Foes(r.Round + 1));

            w.Arr("closed");
            for (int row = 0; row < Core.Board<object>.RowsPerTeam; row++)
                for (int col = 0; col < Core.Board<object>.Cols; col++)
                    if (!r.CellOpen(col, row)) w.Arr().Value(col).Value(row).End();
            w.End();
            w.Arr("sits_out");
            foreach (var u in r.Player.Units.Where(u => !r.CanFight(u)).OrderBy(u => u.InstanceId)) w.Value(u.InstanceId);
            w.End();

            w.Arr("choices");
            foreach (var t in r.Choices)
            {
                w.Obj().Prop("name", t.Name).Prop("text", Describe.Fill(t.Text, t.Values, 0)).Prop("picked", r.PickedNow(t)?.Id).Arr("options");
                foreach (var o in r.Available(t))
                    w.Obj().Prop("id", o.Id).Prop("name", o.Name).Prop("text", Describe.Fill(o.Text, o.Values, 0))
                        .Prop("unit", o.Guests.Count > 0 ? o.Guests[0].UnitId : null).End();
                w.End().End();
            }
            return w.End().End().ToString();
        }

        private static void Army(JsonWriter w, string name, IEnumerable<PveUnit> units)
        {
            w.Arr(name);
            foreach (var u in units)
            {
                w.Arr().Value(u.UnitId).Value(u.Star).Value(u.Col).Value(u.Row);
                if (u.Items.Count > 0)
                {
                    w.Arr();
                    foreach (var i in u.Items) w.Value(i.Id);
                    w.End();
                }
                w.End();
            }
            w.End();
        }

        /// <param name="when">"chapter_intro", "before_round", "after_round", "round_lost", "chapter_won" or "chapter_lost".</param>
        /// <param name="text">A paragraph of narration, if any (chapter intro and outro).</param>
        public static string StoryLines(CampaignDef c, string when, string title, string? text, IEnumerable<LineDef> lines)
        {
            var w = new JsonWriter().Obj().Prop("type", Story).Prop("when", when).Prop("title", title).Prop("text", text).Arr("lines");
            foreach (var l in lines)
            {
                var s = c.Speaker(l.Speaker);
                w.Obj().Prop("speaker", l.Speaker).Prop("name", s?.Name ?? l.Speaker).Prop("portrait", string.IsNullOrEmpty(s?.Portrait) ? null : s!.Portrait).Prop("text", l.Text).End();
            }
            return w.End().End().ToString();
        }

        /// <summary>The current tutorial hint; a null text takes it away.</summary>
        public static string HintText(HintDef? h) =>
            new JsonWriter().Obj().Prop("type", Hint).Prop("text", h?.Text).Prop("until", h?.Until).End().ToString();

        public static string SaveMessage(string? save)
        {
            var w = new JsonWriter().Obj().Prop("type", Save);
            return (save == null ? w.PropNull("save") : w.PropRaw("save", save)).End().ToString();
        }

        public static string ResultMessage(CampaignRun r)
        {
            var w = new JsonWriter().Obj().Prop("type", Result).Prop("campaign", r.Campaign.Id).Prop("chapter", r.Chapter.Id).Prop("difficulty", r.Difficulty)
                .Prop("won", r.Won).Prop("round", r.RoundName).Prop("lives", r.Lives).Prop("max_lives", r.MaxLives).Arr("stars");
            foreach (bool s in r.Stars) w.Raw(s ? "true" : "false");
            return w.End().Prop("challenge", Describe.Fill(r.Chapter.Challenge.Text, r.Chapter.Challenge.Values, 0)).End().ToString();
        }
    }
}
