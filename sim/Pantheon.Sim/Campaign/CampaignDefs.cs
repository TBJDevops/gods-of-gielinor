using System;
using System.Collections.Generic;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Campaign
{
    public static class Difficulties
    {
        public const string Adventurer = "adventurer";
        public const string Legend = "legend";
        public static bool IsKnown(string d) => d == Adventurer || d == Legend;
    }

    /// <summary>One storyline, from data/campaigns/*.json.</summary>
    public sealed class CampaignDef
    {
        public string Id = "", Name = "", Era = "", God = "";
        /// <summary>Place in the menu (recommended order).</summary>
        public int Order;
        /// <summary>Story text on the campaign's page, and after its last chapter.</summary>
        public string Intro = "", Outro = "";
        /// <summary>Lives per chapter on each difficulty.</summary>
        public int Lives = 3, LegendLives = 1;
        /// <summary>Extra gold for trying a lost round again.</summary>
        public int RetryGold;
        public List<SpeakerDef> Speakers = new List<SpeakerDef>();
        public List<ChapterDef> Chapters = new List<ChapterDef>();
        public List<RewardDef> Rewards = new List<RewardDef>();

        public SpeakerDef? Speaker(string id) => Speakers.Find(s => s.Id == id);
        public ChapterDef? Chapter(string id) => Chapters.Find(c => c.Id == id);
    }

    /// <summary>Someone who talks. The portrait is the model "model.unit.{Portrait}": a unit, or "speaker_{id}" exported from NPC <see cref="Npc"/>; empty = no face.</summary>
    public sealed class SpeakerDef
    {
        public string Id = "", Name = "", Portrait = "";
        public int Npc;
    }

    public sealed class LineDef
    {
        public string Speaker = "", Text = "";
    }

    /// <summary>A cosmetic that a campaign gives: when its <see cref="When"/> is met, once.</summary>
    public sealed class RewardDef
    {
        /// <summary>"chapter" (finish chapter <see cref="Chapter"/>), "finish", "all_stars" or "legend".</summary>
        public string When = "";
        public int Chapter;
        /// <summary>"icon", "frame", "backdrop", "title" or "board".</summary>
        public string Slot = "";
        public string Id = "";
    }

    public sealed class ChapterDef
    {
        public string Id = "", Name = "", Goal = "", Intro = "", Outro = "";
        /// <summary>Board (data/boards.json) the chapter is played on.</summary>
        public string Arena = "";
        public string Patron = "";
        /// <summary>Fixed champion, or null.</summary>
        public string? Champion;
        /// <summary>Champions to choose from in round <see cref="ChampionRound"/> (empty = none).</summary>
        public List<string> ChampionOffer = new List<string>();
        public int ChampionRound = 1;
        public int ChampionTier = 1;
        public int Level = 1, Gold;
        /// <summary>Gold per round, before interest.</summary>
        public int Income;
        /// <summary>The stage of a normal game this chapter starts in (bots level by it).</summary>
        public int Stage = 1;
        /// <summary>Foes' HP, damage and ability power in per-mille: the knob to balance a chapter with.</summary>
        public int PowerPm = 1000, LegendPm = 1300;
        public List<PveUnit> Units = new List<PveUnit>();
        /// <summary>Items to start with.</summary>
        public List<ItemGift> Items = new List<ItemGift>();
        /// <summary>The round that offers a divine favor (0 = none), and its tier.</summary>
        public int FavorRound;
        public FavorTier FavorTier;
        public List<TwistDef> Twists = new List<TwistDef>();
        public ChallengeDef Challenge = new ChallengeDef();
        public List<RoundDef> Rounds = new List<RoundDef>();
        /// <summary>Said after the chapter is won / lost.</summary>
        public List<LineDef> Won = new List<LineDef>(), Lost = new List<LineDef>();
    }

    public sealed class RoundDef
    {
        public string Name = "";
        public bool Boss;
        /// <summary>On top of the chapter's power.</summary>
        public int PowerPm = 1000;
        public List<PveUnit> Units = new List<PveUnit>();
        public List<LineDef> Before = new List<LineDef>(), After = new List<LineDef>();
        public List<HintDef> Hints = new List<HintDef>();
        /// <summary>Gold and items found when the round is won.</summary>
        public int Gold;
        public List<ItemGift> Items = new List<ItemGift>();
    }

    /// <summary>An item the story gives: a certain one, or (null) a random component.</summary>
    public sealed class ItemGift
    {
        public ItemDef? Item;
    }

    /// <summary>A tutorial step: shown until the player does <see cref="Until"/>.</summary>
    public sealed class HintDef
    {
        public string Text = "";
        /// <summary>What ends it: "buy", "sell", "reroll", "buy_xp", "place", "bench", "pick_champion", "choose", "star_up", "equip", "combine", "use_sack",
        /// "pick_item", "pick_favor" or "ready".</summary>
        public string Until = "";
    }

    /// <summary>The third star.</summary>
    public sealed class ChallengeDef
    {
        /// <summary>Id in <see cref="Challenges"/>.</summary>
        public string Id = "", Text = "";
        public ValueTable Values = new ValueTable();
        /// <summary>A trait or unit, where the challenge is about one.</summary>
        public string Subject = "";
    }

    /// <summary>A rule of the story for some or all rounds of a chapter. Behaviour: <see cref="Twist"/>, by ID.</summary>
    public sealed class TwistDef
    {
        public string Id = "", Name = "", Text = "";
        public ValueTable Values = new ValueTable();
        /// <summary>1-based rounds it works in; empty = all.</summary>
        public List<int> Rounds = new List<int>();
        /// <summary>Units it brings or is about.</summary>
        public List<PveUnit> Units = new List<PveUnit>();
        /// <summary>Gods it is about.</summary>
        public List<string> Gods = new List<string>();
        /// <summary>Foe that carries a combat effect.</summary>
        public string? Holder;
        /// <summary>Own-side hexes it closes: [col, row].</summary>
        public List<(int col, int row)> Cells = new List<(int, int)>();
        public List<TwistOption> Options = new List<TwistOption>();
        /// <summary>Items to choose one from.</summary>
        public List<ItemDef> Items = new List<ItemDef>();

        public bool ActiveIn(int round) => Rounds.Count == 0 || Rounds.Contains(round);
        public int V(string key, int fallback = 0) => Values.Has(key) ? Values.Get(key, 0) : fallback;
    }

    /// <summary>One answer to a choice twist. It can lend units, work as a combat effect, or bring another army.</summary>
    public sealed class TwistOption
    {
        public string Id = "", Name = "", Text = "";
        public List<PveUnit> Guests = new List<PveUnit>();
        public string? Effect;
        public ValueTable Values = new ValueTable();
        public List<PveUnit> Army = new List<PveUnit>();
        public int Gold;
        /// <summary>Found when the round is won.</summary>
        public List<ItemGift> Items = new List<ItemGift>();
    }
}
