using System;
using System.Collections.Generic;
using System.Linq;

namespace Pantheon.Sim.Campaign
{
    /// <summary>The third star of a chapter: each id is one question asked when the chapter has been won.</summary>
    public static class Challenges
    {
        private static readonly Dictionary<string, Func<CampaignRun, ChallengeDef, bool>> ById = new Dictionary<string, Func<CampaignRun, ChallengeDef, bool>>(StringComparer.Ordinal)
        {
            // Beat the boss with at most "units" of your own on the board.
            ["small_army"] = (r, c) => r.BossBoard.Count(u => !u.IsGuest) <= c.Values.Get("units", 0),
            // Beat the boss within "ticks".
            ["swift"] = (r, c) => r.BossTicks <= c.Values.Get("ticks", 0),
            // Pay for at most "rerolls" new shops.
            ["few_rerolls"] = (r, c) => r.Rerolls <= c.Values.Get("rerolls", 0),
            // Never sell a unit.
            ["no_sales"] = (r, c) => r.Sales == 0,
            // Have a unit of "star" stars or more at the boss.
            ["upgraded"] = (r, c) => r.BossBoard.Count(u => !u.IsHero && !u.IsGuest && u.Star >= c.Values.Get("star", 0)) >= c.Values.Get("count", 0),
            // Beat the boss with a trait active at "tier".
            ["trait"] = (r, c) => r.TraitTierAtBoss(c.Subject) >= c.Values.Get("tier", 0),
            // End the chapter with "gold" left.
            ["treasure"] = (r, c) => r.Player.Gold + r.Player.PendingGold >= c.Values.Get("gold", 0),
            // Units the story lent you fell at most "guests" times (none if left out).
            ["no_guest_lost"] = (r, c) => r.GuestsFallen <= (c.Values.Has("guests") ? c.Values.Get("guests", 0) : 0),
            // At least "units" of yours survive the boss fight.
            ["survivors"] = (r, c) => r.BossSurvivors >= c.Values.Get("units", 0),
            // At most "units" of your own fall in all won rounds together.
            ["few_losses"] = (r, c) => r.UnitsFallen <= c.Values.Get("units", 0),
        };

        public static bool Exists(string id) => ById.ContainsKey(id);
        public static bool Met(CampaignRun run) => ById[run.Chapter.Challenge.Id](run, run.Chapter.Challenge);
    }

    /// <summary>What a player can do that ends a tutorial hint.</summary>
    public static class HintSteps
    {
        public static readonly string[] All = { "buy", "sell", "reroll", "buy_xp", "place", "bench", "pick_champion", "choose", "star_up", "equip", "combine", "use_sack", "pick_item", "pick_favor", "ready" };
    }
}
