using Pantheon.Sim.Abilities;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Net;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Tests;

public class CampaignTests
{
    private static GameData Data => TestData.Data;

    public static IEnumerable<object[]> Chapters() => Data.Campaigns.SelectMany(c => c.Chapters.Select(ch => new object[] { c.Id, ch.Id }));

    private static (CampaignDef c, ChapterDef ch) Find(string campaign, string chapter)
    {
        var c = Data.Campaigns.Single(x => x.Id == campaign);
        return (c, c.Chapter(chapter)!);
    }

    [Fact]
    public void Five_campaigns_of_six_chapters_load_and_validate()
    {
        Assert.Empty(Data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists));
        Assert.Equal(new[] { "dragon_of_crandor", "the_empty_lord", "the_frozen_door", "diamonds_of_azzanadra", "while_the_world_sleeps" }, Data.Campaigns.Select(c => c.Id));
        Assert.All(Data.Campaigns, c =>
        {
            Assert.Equal(6, c.Chapters.Count);
            Assert.Equal(new[] { "all_stars", "chapter", "finish", "finish", "legend" }, c.Rewards.Select(r => r.When).OrderBy(x => x, StringComparer.Ordinal));
            Assert.All(c.Speakers, s => Assert.True(s.Portrait == "" || s.Portrait == "speaker_" + s.Id || Data.HasUnit(s.Portrait), s.Id));
        });
    }

    [Theory]
    [MemberData(nameof(Chapters))]
    public void The_bot_can_win_each_chapter(string campaign, string chapter)
    {
        var (c, ch) = Find(campaign, chapter);
        Assert.Contains(Enumerable.Range(1, 40), seed => CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, (ulong)seed).Won);
    }

    [Theory]
    [MemberData(nameof(Chapters))]
    public void The_same_seed_gives_the_same_run(string campaign, string chapter)
    {
        var (c, ch) = Find(campaign, chapter);
        string Play()
        {
            var r = CampaignPlayer.Play(Data, c, ch, Difficulties.Legend, 11);
            return $"{r.Won} {r.Round} {r.Lives} {r.Player.Gold} {r.Player.Level} {r.BossTicks} {string.Join(",", r.Player.Units.Select(u => $"{u.Def.Id}*{u.Star}@{u.Col},{u.Row}"))}";
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void Campaign_units_never_appear_in_a_normal_shop()
    {
        var own = Data.Units.Where(u => u.Id.StartsWith("camp_", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(own);
        Assert.All(own, u => Assert.Equal(UnitCategory.Creep, u.Category));
        for (ulong seed = 1; seed <= 3; seed++)
        {
            var g = new Game(Data, seed);
            var bots = g.Players.Select(p => new Bot(p.Id, seed)).ToList();
            foreach (var b in bots) b.PickPatron(g);
            g.StartGame();
            while (g.Phase == GamePhase.Planning && g.RoundNumber < 25)
            {
                foreach (var p in g.AlivePlayers) Assert.DoesNotContain(p.Shop, u => u != null && u.Category == UnitCategory.Creep);
                foreach (var b in bots) b.Plan(g);
                g.EndPlanning();
            }
        }
    }

    [Fact]
    public void Campaign_cosmetics_cannot_be_bought()
    {
        Assert.All(Data.Campaigns.SelectMany(c => c.Rewards), r =>
            Assert.Equal(int.MaxValue, r.Slot == "board" ? Data.Boards.Find(r.Id)!.Price : Data.Cosmetics.Slot(r.Slot).Single(x => x.Id == r.Id).Price));
    }

    // ---------------- Rewards and progress ----------------

    [Fact]
    public void Rewards_are_given_once()
    {
        var c = Data.Campaigns[0];
        var p = new CampaignProgress();
        var all = new[] { true, true, true };
        var given = new List<string>();
        foreach (var d in new[] { Difficulties.Adventurer, Difficulties.Legend })
            foreach (var ch in c.Chapters)
            {
                Assert.True(p.IsOpen(c, c.Chapters.IndexOf(ch), d));
                given.AddRange(p.Record(c, ch.Id, d, all).Select(r => r.Id));
                Assert.Empty(p.Record(c, ch.Id, d, all));
                p = CampaignProgress.Parse(p.ToJson());
            }
        Assert.Equal(c.Rewards.Select(r => r.Id).OrderBy(x => x, StringComparer.Ordinal), given.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void Two_copies_of_the_progress_add_up()
    {
        var c = Data.Campaigns[0];
        var pc = new CampaignProgress();
        var phone = new CampaignProgress();
        for (int i = 0; i < c.Chapters.Count; i++)
            (i < 3 ? pc : phone).Record(c, c.Chapters[i].Id, Difficulties.Adventurer, new[] { true, i < 3, i >= 3 });
        Assert.True(pc.Merge(Data.Campaigns, phone));
        Assert.True(pc.CampaignFinished(c, Difficulties.Adventurer));
        var board = c.Rewards.First(r => r.When == "finish");
        Assert.True(pc.HasReward(board.Slot, board.Id));
        Assert.False(pc.Merge(Data.Campaigns, phone)); // nothing new

        // Claimed rewards and chapters that don't exist count for nothing.
        var false_ = CampaignProgress.Parse("{\"version\":1,\"stars\":{\"x/y/adventurer\":7,\"" + c.Id + "/nowhere/adventurer\":7,\"" + c.Id + "/" + c.Chapters[0].Id + "/adventurer\":6},\"rewards\":[\"" + board.Slot + "/" + board.Id + "\"]}");
        var clean = new CampaignProgress();
        Assert.False(clean.Merge(Data.Campaigns, false_));
        Assert.Equal(new CampaignProgress().ToJson(), clean.ToJson());
    }

    [Fact]
    public void Chapters_and_legend_open_in_turn_and_stars_add_up()
    {
        var c = Data.Campaigns[1];
        var p = new CampaignProgress();
        Assert.True(p.IsOpen(c, 0, Difficulties.Adventurer));
        Assert.False(p.IsOpen(c, 1, Difficulties.Adventurer));
        Assert.False(p.IsOpen(c, 0, Difficulties.Legend));
        Assert.Empty(p.Record(c, c.Chapters[0].Id, Difficulties.Adventurer, new[] { false, false, false }));
        Assert.False(p.IsOpen(c, 1, Difficulties.Adventurer));
        p.Record(c, c.Chapters[0].Id, Difficulties.Adventurer, new[] { true, false, true });
        p.Record(c, c.Chapters[0].Id, Difficulties.Adventurer, new[] { true, true, false });
        Assert.Equal(new[] { true, true, true }, p.Stars(c.Id, c.Chapters[0].Id, Difficulties.Adventurer));
        Assert.Equal(0, CampaignProgress.Parse("not json").StarCount(c, Difficulties.Adventurer));
    }

    // ---------------- Session ----------------

    /// <summary>Plays a session through messages only, as a client would.</summary>
    private sealed class Client
    {
        public readonly List<Dictionary<string, object?>> All = new();
        public readonly List<string> Raw = new();
        public void Receive(string json) { Raw.Add(json); All.Add((Dictionary<string, object?>)Json.Parse(json)!); }
        public Dictionary<string, object?> Last(string type) => All.Last(m => (string)m["type"]! == type);
        public string? LastSave => Raw.LastOrDefault(x => x.Contains("\"type\":\"campaign_save\""));

        /// <summary>Buys what it can, puts it on the board, fights.</summary>
        public void PlayRound(CampaignSession s)
        {
            for (int i = 0; i < 5; i++) s.Receive($"{{\"type\":\"buy\",\"slot\":{i}}}", 0);
            s.Receive("{\"type\":\"buy_xp\"}", 0);
            foreach (var u in s.Run.Player.Bench.ToList())
                for (int cell = 0; cell < 28 && s.Run.Player.BoardCount < s.Run.Player.BoardSlots && !u.OnBoard; cell++)
                    if (!s.Run.Player.Board.Any(b => b.Col == cell % 7 && b.Row == cell / 7))
                        s.Receive($"{{\"type\":\"place\",\"unit\":{u.InstanceId},\"col\":{cell % 7},\"row\":{cell / 7}}}", 0);
            s.Receive("{\"type\":\"ready\"}", 0);
            if (s.Phase == SessionPhases.Combat) s.Receive("{\"type\":\"ready\"}", 0);
        }
    }

    private static string SaveOf(CampaignSession s) => s.SaveJson();

    [Theory]
    [InlineData("dragon_of_crandor", "melzars_maze")]
    [InlineData("dragon_of_crandor", "thalzars_vault")]
    [InlineData("the_empty_lord", "conspirators")]
    [InlineData("the_frozen_door", "battle_for_the_temple")]
    [InlineData("while_the_world_sleeps", "the_chaos_temple")]
    public void A_saved_chapter_continues_exactly_the_same(string campaign, string chapter)
    {
        var a = new Client();
        var s = CampaignSession.Start(Data, campaign, chapter, Difficulties.Adventurer, 5, "Tester", a.Receive);
        for (int round = 0; round < 12 && !s.IsFinished; round++)
        {
            a.PlayRound(s);
            if (s.IsFinished) break;
            var b = new Client();
            var t = CampaignSession.Resume(Data, SaveOf(s), "Tester", b.Receive)!;
            Assert.False(t.SaveRejected);
            Assert.Equal(SaveOf(s), SaveOf(t));
            int from = a.All.Count, fromB = b.All.Count;
            // One more round on both sides must send the same messages.
            var a2 = new Client();
            var s2 = CampaignSession.Resume(Data, SaveOf(s), "Tester", a2.Receive)!;
            int from2 = a2.Raw.Count;
            a2.PlayRound(s2);
            b.PlayRound(t);
            Assert.Equal(a2.Raw.Skip(from2), b.Raw.Skip(fromB));
            a.PlayRound(s);
            Assert.Equal(a2.Raw.Skip(from2), a.Raw.Skip(from));
        }
    }

    [Fact]
    public void A_save_from_other_rules_starts_the_chapter_again()
    {
        var a = new Client();
        var s = CampaignSession.Start(Data, "dragon_of_crandor", "melzars_maze", Difficulties.Adventurer, 5, "Tester", a.Receive);
        a.PlayRound(s);
        string check = (string)((Dictionary<string, object?>)a.Last("campaign_save")["save"]!)["check"]!;
        var t = CampaignSession.Resume(Data, SaveOf(s).Replace(check, "0"), "Tester", _ => { })!;
        Assert.True(t.SaveRejected);
        Assert.Equal(0, t.Run.Round);
        Assert.Null(CampaignSession.Resume(Data, "{}", "Tester", _ => { }));
        Assert.Null(CampaignSession.Resume(Data, "nonsense", "Tester", _ => { }));
    }

    [Fact]
    public void The_first_chapter_teaches_step_by_step()
    {
        var c = new Client();
        var s = CampaignSession.Start(Data, "dragon_of_crandor", "the_champions_guild", Difficulties.Adventurer, 1, "Tester", c.Receive);
        Assert.Equal("chapter_intro", c.All.First(m => (string)m["type"]! == "campaign_story")["when"]);
        Assert.Equal(true, c.Last("phase")["untimed"]);
        Assert.Equal("buy", c.Last("campaign_hint")["until"]);
        s.Receive("{\"type\":\"buy\",\"slot\":0}", 0);
        Assert.Equal("place", c.Last("campaign_hint")["until"]);
        s.Receive($"{{\"type\":\"place\",\"unit\":{s.Run.Player.Bench.First().InstanceId},\"col\":3,\"row\":0}}", 0);
        Assert.Equal("ready", c.Last("campaign_hint")["until"]);
        s.Receive("{\"type\":\"ready\"}", 0);
        Assert.Equal("combat", c.Last("phase")["phase"]);
        Assert.Null(c.Last("campaign_hint")["text"]);
    }

    [Fact]
    public void A_finished_chapter_sends_its_result_and_clears_the_save()
    {
        var c = new Client();
        var s = CampaignSession.Start(Data, "dragon_of_crandor", "the_champions_guild", Difficulties.Legend, 3, "Tester", c.Receive);
        for (int i = 0; i < 30 && !s.IsFinished; i++) c.PlayRound(s);
        Assert.True(s.IsFinished);
        Assert.Null(c.Last("campaign_save")["save"]);
        Assert.Equal(s.Run.Won, c.Last("campaign_result")["won"]);
        Assert.Equal(3, ((List<object?>)c.Last("campaign_result")["stars"]!).Count);
    }

    [Fact]
    public void A_lost_round_costs_a_life_gives_gold_and_is_tried_again()
    {
        var c = new Client();
        var s = CampaignSession.Start(Data, "the_empty_lord", "betrayal", Difficulties.Adventurer, 1, "Tester", c.Receive);
        foreach (var u in s.Run.Player.Board.Where(u => !u.IsFixed).ToList()) s.Receive($"{{\"type\":\"sell\",\"unit\":{u.InstanceId}}}", 0);
        int gold = s.Run.Player.Gold;
        s.Receive("{\"type\":\"ready\"}", 0);
        s.Receive("{\"type\":\"ready\"}", 0);
        Assert.Equal(2, s.Run.Lives);
        Assert.Equal(0, s.Run.Round);
        Assert.Equal(gold + s.Run.Chapter.Income + s.Game.Interest(gold) + s.Run.Campaign.RetryGold, s.Run.Player.Gold);
        Assert.Equal(true, c.Last("campaign")["retry"]);
    }

    // ---------------- Twists ----------------

    private static CampaignSession At(string campaign, string chapter, Client c, int round, string difficulty = Difficulties.Adventurer)
    {
        // Some seed gets a simple player this far.
        for (ulong seed = 1; seed < 200; seed++)
        {
            var s = CampaignSession.Start(Data, campaign, chapter, difficulty, seed, "Tester", c.Receive);
            while (!s.IsFinished && s.Run.Round < round) c.PlayRound(s);
            if (!s.IsFinished) return s;
        }
        throw new InvalidOperationException("nobody got there");
    }

    private static List<CombatEvent> LastFight(CampaignSession s) => s.Game.History[^1].Fights[0].Result!.Events.ToList();

    [Fact]
    public void Closed_hexes_cannot_be_used()
    {
        var c = new Client();
        var s = At("dragon_of_crandor", "the_lady_lumbridge", c, 0);
        var u = s.Run.Player.Units.First(x => !x.IsFixed);
        s.Receive($"{{\"type\":\"place\",\"unit\":{u.InstanceId},\"col\":0,\"row\":0}}", 0);
        Assert.NotEqual(0, u.Col);
        Assert.Equal(8, ((List<object?>)c.Last("campaign")["closed"]!).Count);
    }

    [Fact]
    public void Dragonfire_spares_those_next_to_the_shield()
    {
        // The twist of the chapter on a board of our own, with the first breath before anyone has walked away.
        var (c, ch) = Find("dragon_of_crandor", "elvarg");
        var run = new CampaignRun(Data, c, ch, Difficulties.Adventurer);
        var fire = ch.Twists.First(t => t.Id == "dragonfire");
        var values = new ValueTable();
        values.Set("interval", new[] { 1 });
        values.Set("damage_pm", new[] { fire.V("damage_pm") });
        var setup = new CombatSetup(1).Add(0, fire.Units[0].UnitId, 1, 1, 0).Add(0, "saradomin_knight", 1, 2, 0).Add(0, "saradomin_knight", 1, 6, 0)
            .Add(1, "giant_rat", 1, 3, 3);
        TwistRegistry.Get("dragonfire").OnSetup(run, new TwistDef { Id = "dragonfire", Values = values, Units = fire.Units }, setup);
        var events = new CombatSim(Data, setup).Run().Events;
        int tick = events.First(e => e.Kind == "dragonfire").Tick;
        var first = events.Where(e => e.Tick == tick).ToList();
        int Id(int col) => events.First(e => e.Type == "spawn" && e.Team == 0 && e.Col == col).Dst ?? events.First(e => e.Type == "spawn" && e.Team == 0 && e.Col == col).Src!.Value;
        var burned = first.Where(e => e.Type == "damage" && e.Ability == "dragonfire").Select(e => e.Dst!.Value);
        var spared = first.Where(e => e.Kind == "dragonfire_blocked").Select(e => e.Dst!.Value);
        Assert.Equal(new[] { Id(6) }, burned);
        Assert.Contains(Id(2), spared);
    }

    [Fact]
    public void A_choice_lends_its_ally_once()
    {
        var c = new Client();
        var s = At("the_empty_lord", "conspirators", c, 0);
        s.Receive("{\"type\":\"campaign_choose\",\"option\":\"drakan\"}", 0);
        Assert.Contains(s.Run.Player.Board, u => u.IsGuest && u.Def.Id == "camp_drakan");
        s.Receive("{\"type\":\"campaign_choose\",\"option\":\"hazeel\"}", 0);
        Assert.DoesNotContain(s.Run.Player.Board, u => u.Def.Id == "camp_drakan");
        Assert.Contains(s.Run.Player.Board, u => u.IsGuest && u.Def.Id == "camp_hazeel");
        c.PlayRound(s);
        if (s.Run.Round == 1) Assert.DoesNotContain("\"hazeel\"", c.Raw.Last(x => x.Contains("\"type\":\"campaign\"")));
    }

    [Fact]
    public void Guests_cannot_be_sold_and_take_no_slot()
    {
        var c = new Client();
        var s = At("the_frozen_door", "the_godsword_convoy", c, 0);
        var cart = s.Run.Player.Board.Single(u => u.Def.Id == "camp_cart");
        int slots = s.Run.Player.BoardSlots;
        s.Receive($"{{\"type\":\"sell\",\"unit\":{cart.InstanceId}}}", 0);
        Assert.Contains(cart, s.Run.Player.Units);
        s.Receive($"{{\"type\":\"place\",\"unit\":{cart.InstanceId},\"col\":6,\"row\":3}}", 0);
        Assert.Equal((6, 3), (cart.Col, cart.Row));
        Assert.Equal(s.Run.Player.Level + 1, slots);
    }

    [Fact]
    public void The_last_round_of_the_pyramid_has_no_shop()
    {
        var run = new CampaignRun(Data, Data.Campaigns[3], Data.Campaigns[3].Chapter("jaldraocht")!, Difficulties.Adventurer);
        Assert.True(run.ShopOpen);
        Assert.Contains(run.Chapter.Twists, t => t.Id == "no_shop" && t.ActiveIn(7) && !t.ActiveIn(6));
    }

    [Fact]
    public void Nex_goes_through_her_phases_with_her_lieutenants()
    {
        var (c, ch) = Find("the_frozen_door", "the_alliance");
        for (ulong seed = 1; seed < 40; seed++)
        {
            var run = CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, seed, 5);
            if (run.Finished) continue;
            run = CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, seed);
            if (!run.Won) continue;
            var kinds = run.LastFight!.Events.Where(e => e.Type == "hazard").Select(e => e.Kind).ToList();
            Assert.Equal(new[] { "phase_smoke", "phase_shadow", "phase_blood", "phase_ice", "phase_zaros" }, kinds.Where(k => k!.StartsWith("phase_", StringComparison.Ordinal)));
            return;
        }
        Assert.Fail("the bot never beat Nex");
    }

    [Fact]
    public void Holding_out_against_Lucien_wins()
    {
        var (c, ch) = Find("while_the_world_sleeps", "the_chaos_temple");
        var won = Enumerable.Range(1, 40).Select(seed => CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, (ulong)seed)).First(r => r.Won);
        Assert.True(won.BossTicks <= 500);
        Assert.Contains(won.LastFight!.Units, u => u.Def.Id == "camp_lucien_staff" && u.Alive);
    }

    // ---------------- Items and favors ----------------

    private static string[] Ids(IEnumerable<ItemDef> items) => items.Select(i => i.Id).ToArray();

    /// <summary>Thalzar's Vault on some seed where a simple player wins the first rounds, with one round played.</summary>
    private static CampaignSession Vault(Client c, int round) => At("dragon_of_crandor", "thalzars_vault", c, round);

    [Fact]
    public void The_vault_teaches_items_with_the_usual_messages()
    {
        var c = new Client();
        var s = Vault(c, 1);
        Assert.Equal(new[] { "dragon_dagger" }, Ids(s.Run.Player.Inventory));
        var loot = (Dictionary<string, object?>)((List<object?>)c.Last("round_result")["loot"]!).Single()!;
        Assert.Equal(new object?[] { "dragon_dagger" }, (List<object?>)loot["items"]!);
        Assert.Equal("equip", c.Last("campaign_hint")["until"]);
        var u = s.Run.Player.Board.First(x => !x.IsFixed);
        s.Receive($"{{\"type\":\"equip\",\"item\":0,\"unit\":{u.InstanceId}}}", 0);
        Assert.Equal(new[] { "dragon_dagger" }, Ids(u.Items));
        Assert.Equal("ready", c.Last("campaign_hint")["until"]);
        // The other half goes to the same unit and completes the whip.
        s.Run.Player.Inventory.Add(Data.Items.Get("bow_string"));
        s.Receive($"{{\"type\":\"equip\",\"item\":0,\"unit\":{u.InstanceId}}}", 0);
        Assert.Equal(new[] { "abyssal_whip" }, Ids(u.Items));
    }

    [Fact]
    public void Treasures_are_an_item_offer()
    {
        var c = new Client();
        var s = Vault(c, 3);
        var twist = s.Run.Chapter.Twists.Single(t => t.Id == "treasures");
        Assert.Equal(Ids(twist.Items), Ids(s.Run.Player.ItemOffers.Single()));
        string pick = twist.Items[2].Id;
        s.Receive($"{{\"type\":\"pick_item\",\"id\":\"{pick}\"}}", 0);
        Assert.Empty(s.Run.Player.ItemOffers);
        Assert.Contains(pick, Ids(s.Run.Player.Inventory));
    }

    [Fact]
    public void Every_chapter_but_the_first_offers_one_favor()
    {
        foreach (var (c, ch) in Data.Campaigns.SelectMany(c => c.Chapters.Select(ch => (c, ch))))
        {
            Assert.Equal(ch == Data.Campaigns[0].Chapters[0], ch.FavorRound == 0);
            if (ch.FavorRound == 0) continue;
            var run = Enumerable.Range(1, 40).Select(seed => CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, (ulong)seed)).First(r => r.Won);
            Assert.Single(run.Player.Favors);
            Assert.Equal(ch.FavorTier, run.Player.Favors[0].Def.Tier);
            Assert.NotEqual("iron_rations", run.Player.Favors[0].Def.Effect);
        }
    }

    [Theory]
    [InlineData("the_frozen_door", "four_banners")]
    [InlineData("the_frozen_door", "the_alliance")]
    [InlineData("the_empty_lord", "betrayal")]
    [InlineData("dragon_of_crandor", "elvarg")]
    public void Saves_replay_items_and_favors(string campaign, string chapter)
    {
        var used = new HashSet<string>();
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var a = new Client();
            var s = CampaignSession.Start(Data, campaign, chapter, Difficulties.Adventurer, seed, "Tester", a.Receive);
            void Send(string json)
            {
                s.Receive(json, 0);
                if ((bool)a.Last("ack")["ok"]!) used.Add(json.Split('"')[3] + (s.Phase == SessionPhases.Combat ? " in a fight" : ""));
            }
            while (!s.IsFinished)
            {
                var p = s.Run.Player;
                if (p.FavorOffer.Count > 0)
                {
                    Send("{\"type\":\"reroll_favors\"}");
                    Send($"{{\"type\":\"pick_favor\",\"id\":\"{p.FavorOffer[^1].Id}\"}}");
                }
                while (p.ItemOffers.Count > 0) Send($"{{\"type\":\"pick_item\",\"id\":\"{p.ItemOffers[0][^1].Id}\"}}");
                Send("{\"type\":\"combine\",\"a\":0,\"b\":1}");
                foreach (var u in p.Board.ToList()) Send($"{{\"type\":\"equip\",\"item\":0,\"unit\":{u.InstanceId}}}");
                foreach (var u in p.Units.ToList()) Send($"{{\"type\":\"use_sack\",\"unit\":{u.InstanceId}}}");
                for (int i = 0; i < 5; i++) Send($"{{\"type\":\"buy\",\"slot\":{i}}}");
                foreach (var u in p.Bench.ToList())
                    for (int cell = 0; cell < 28 && p.BoardCount < p.BoardSlots && !u.OnBoard; cell++)
                        if (!p.Board.Any(b => b.Col == cell % 7 && b.Row == cell / 7))
                            Send($"{{\"type\":\"place\",\"unit\":{u.InstanceId},\"col\":{cell % 7},\"row\":{cell / 7}}}");
                Send("{\"type\":\"lock\",\"locked\":true}");
                s.Receive("{\"type\":\"ready\"}", 0);
                // During the fight: the bench can be given items, the board can't.
                foreach (var u in p.Board.Where(u => !u.IsGuest).Take(1).ToList())
                    if (p.Inventory.Count > 0 && !s.Run.Finished)
                    {
                        s.Receive($"{{\"type\":\"equip\",\"item\":0,\"unit\":{u.InstanceId}}}", 0);
                        Assert.Equal("unit_is_fighting", a.Last("ack")["error"]);
                    }
                foreach (var u in p.Bench.ToList()) Send($"{{\"type\":\"equip\",\"item\":0,\"unit\":{u.InstanceId}}}");

                if (!s.Run.Finished)
                {
                    var t = CampaignSession.Resume(Data, SaveOf(s), "Tester", _ => { })!;
                    Assert.False(t.SaveRejected);
                    Assert.Equal(Ids(p.Inventory), Ids(t.Run.Player.Inventory));
                    Assert.Equal(p.Units.Select(u => string.Join(",", Ids(u.Items))), t.Run.Player.Units.Select(u => string.Join(",", Ids(u.Items))));
                    Assert.Equal(p.Favors.Select(f => f.Def.Id), t.Run.Player.Favors.Select(f => f.Def.Id));
                }
                s.Receive("{\"type\":\"ready\"}", 0);
            }
        }
        foreach (var type in new[] { "reroll_favors", "pick_favor", "combine", "equip", "lock", "equip in a fight" }) Assert.Contains(type, used);
    }

    [Fact]
    public void Lent_units_hold_no_items()
    {
        var c = new Client();
        var s = At("dragon_of_crandor", "elvarg", c, 0);
        var bearer = s.Run.Player.Board.Single(u => u.IsGuest);
        s.Receive($"{{\"type\":\"equip\",\"item\":0,\"unit\":{bearer.InstanceId}}}", 0);
        Assert.Equal("item_slots_full", c.Last("ack")["error"]);
        Assert.Equal(2, s.Run.Player.Inventory.Count);
    }

    [Fact]
    public void Bosses_carry_their_items_and_the_client_is_told()
    {
        var (c, ch) = Find("diamonds_of_azzanadra", "blood");
        Assert.Equal(new[] { "amulet_of_blood_fury" }, Ids(ch.Rounds[^1].Units.Single(u => u.UnitId == "camp_dessous").Items));
        var run = Enumerable.Range(1, 40).Select(seed => CampaignPlayer.Play(Data, c, ch, Difficulties.Adventurer, (ulong)seed)).First(r => r.Won);
        Assert.Equal(new[] { "amulet_of_blood_fury" }, Ids(run.LastFight!.Units.Single(u => u.Def.Id == "camp_dessous").Items));
        Assert.Contains("[\"camp_dessous\",1,", CampaignMessages.State(run));
        Assert.Contains("[\"amulet_of_blood_fury\"]]", CampaignMessages.State(run));
    }
}
