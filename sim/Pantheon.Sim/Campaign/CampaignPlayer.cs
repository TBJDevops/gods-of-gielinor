using System.Linq;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Campaign
{
    /// <summary>Lets the normal <see cref="Bot"/> play a chapter (campaign runner, tests). It answers choices at random. "rounds": stop after so many.
    /// "saveFrom": from this round on (0-based) it spends nothing, for challenges about gold.</summary>
    public static class CampaignPlayer
    {
        public static CampaignRun Play(GameData data, CampaignDef campaign, ChapterDef chapter, string difficulty, ulong seed, int rounds = int.MaxValue, int saveFrom = int.MaxValue)
        {
            var run = new CampaignRun(data, campaign, chapter, difficulty);
            var game = new Game(data, seed, 1, run);
            var bot = new Bot(0, seed);
            var rng = new Pcg32(seed, 99);
            game.StartGame();
            while (game.Phase == GamePhase.Planning && run.Round < rounds)
            {
                foreach (var t in run.Choices.ToList())
                {
                    var options = run.Available(t).ToList();
                    if (options.Count > 0) run.Choose(options[rng.NextInt(options.Count)].Id);
                }
                if (run.Round < saveFrom) bot.Plan(game);
                game.EndPlanning();
            }
            return run;
        }
    }
}
