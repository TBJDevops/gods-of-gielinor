using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Campaign
{
    /// <summary>
    /// What a player has done in the campaigns. A plain class: the client keeps it on the player's own computer as JSON, and the
    /// platform keeps a copy with the account. It only ever unlocks cosmetics and never gives points, because what a player's
    /// computer says about a campaign can't be checked.
    /// </summary>
    public sealed class CampaignProgress
    {
        private const int Version = 1;

        /// <summary>"campaign/chapter/difficulty" → best stars: 1 = finished, 2 = no life lost, 4 = challenge (added up).</summary>
        private readonly SortedDictionary<string, int> _stars = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Rewards already given: "slot/id".</summary>
        private readonly SortedSet<string> _rewards = new SortedSet<string>(StringComparer.Ordinal);

        private static string Key(string campaign, string chapter, string difficulty) => campaign + "/" + chapter + "/" + difficulty;

        private int Flags(string campaign, string chapter, string difficulty) =>
            _stars.TryGetValue(Key(campaign, chapter, difficulty), out int f) ? f : 0;

        public bool Finished(string campaign, string chapter, string difficulty) => (Flags(campaign, chapter, difficulty) & 1) != 0;

        /// <summary>The three stars of a chapter, earned in any number of attempts.</summary>
        public bool[] Stars(string campaign, string chapter, string difficulty)
        {
            int f = Flags(campaign, chapter, difficulty);
            return new[] { (f & 1) != 0, (f & 2) != 0, (f & 4) != 0 };
        }

        /// <summary>Stars earned in a campaign on one difficulty (18 at most).</summary>
        public int StarCount(CampaignDef c, string difficulty) => c.Chapters.Sum(ch => Stars(c.Id, ch.Id, difficulty).Count(s => s));

        public bool CampaignFinished(CampaignDef c, string difficulty) => c.Chapters.All(ch => Finished(c.Id, ch.Id, difficulty));

        /// <summary>Chapters open one after the other; Legend opens once the campaign is finished.</summary>
        public bool IsOpen(CampaignDef c, int chapterIndex, string difficulty)
        {
            if (difficulty == Difficulties.Legend && !CampaignFinished(c, Difficulties.Adventurer)) return false;
            return chapterIndex == 0 || Finished(c.Id, c.Chapters[chapterIndex - 1].Id, difficulty);
        }

        public bool HasReward(string slot, string id) => _rewards.Contains(slot + "/" + id);

        /// <summary>Takes in a finished chapter and returns the rewards it gives for the first time.</summary>
        public List<RewardDef> Record(CampaignDef c, string chapterId, string difficulty, bool[] stars)
        {
            if (c.Chapter(chapterId) == null || !Difficulties.IsKnown(difficulty) || !stars[0]) return new List<RewardDef>();
            _stars[Key(c.Id, chapterId, difficulty)] = Flags(c.Id, chapterId, difficulty) | 1 | (stars[1] ? 2 : 0) | (stars[2] ? 4 : 0);
            return c.Rewards.Where(r => Earned(c, r) && _rewards.Add(r.Slot + "/" + r.Id)).ToList();
        }

        /// <summary>
        /// Adds the stars of another copy (another device, or the account) and gives the rewards that follow from them. Only
        /// chapters that exist count, and the other copy's own list of rewards is never believed. True if anything was new.
        /// </summary>
        public bool Merge(IReadOnlyList<CampaignDef> campaigns, CampaignProgress other)
        {
            bool changed = false;
            foreach (var c in campaigns)
            {
                foreach (var difficulty in new[] { Difficulties.Adventurer, Difficulties.Legend })
                    foreach (var ch in c.Chapters)
                    {
                        int mine = Flags(c.Id, ch.Id, difficulty), theirs = other.Flags(c.Id, ch.Id, difficulty);
                        if ((theirs & 1) == 0 || (mine | theirs) == mine) continue;
                        _stars[Key(c.Id, ch.Id, difficulty)] = mine | theirs;
                        changed = true;
                    }
                foreach (var r in EarnedRewards(c)) changed |= _rewards.Add(r.Slot + "/" + r.Id);
            }
            return changed;
        }

        /// <summary>Every reward of a campaign that the stars have earned.</summary>
        public List<RewardDef> EarnedRewards(CampaignDef c) => c.Rewards.Where(r => Earned(c, r)).ToList();

        private bool Earned(CampaignDef c, RewardDef r)
        {
            switch (r.When)
            {
                // A chapter counts on either difficulty; Legend can only be played after Adventurer anyway.
                case "chapter": return Finished(c.Id, c.Chapters[r.Chapter - 1].Id, Difficulties.Adventurer);
                case "finish": return CampaignFinished(c, Difficulties.Adventurer);
                case "all_stars": return StarCount(c, Difficulties.Adventurer) == c.Chapters.Count * 3;
                case "legend": return CampaignFinished(c, Difficulties.Legend);
                default: return false;
            }
        }

        public string ToJson()
        {
            var w = new JsonWriter().Obj().Prop("version", Version).Obj("stars");
            foreach (var kv in _stars) w.Prop(kv.Key, kv.Value);
            w.End().Arr("rewards");
            foreach (var r in _rewards) w.Value(r);
            return w.End().End().ToString();
        }

        /// <summary>Reads stored progress; anything unreadable counts as no progress.</summary>
        public static CampaignProgress Parse(string? json)
        {
            var p = new CampaignProgress();
            try
            {
                if (string.IsNullOrEmpty(json) || !(Json.Parse(json!) is Dictionary<string, object?> o)) return p;
                if (o.TryGetValue("stars", out var s) && s is Dictionary<string, object?> stars)
                    foreach (var kv in stars.OrderBy(k => k.Key, StringComparer.Ordinal))
                        if (kv.Value is long v && v > 0 && v < 8) p._stars[kv.Key] = (int)v;
                if (o.TryGetValue("rewards", out var r) && r is List<object?> rewards)
                    foreach (var x in rewards) if (x is string id) p._rewards.Add(id);
            }
            catch (FormatException) { }
            return p;
        }
    }
}
