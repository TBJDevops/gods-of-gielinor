using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Net;

namespace Pantheon.Sim.Tests;

public class JsonWriterTests
{
    [Fact]
    public void Writes_json_that_the_reader_parses_back()
    {
        var json = new JsonWriter().Obj()
            .Prop("type", "x").Prop("n", -5).Prop("ok", true).PropNull("none").Prop("text", "a \"quoted\"\nline")
            .Arr("list").Value(1).Value("two").Obj().Prop("k", 3).End().End()
            .Obj("inner").Arr("empty").End().End()
            .PropRaw("raw", "{\"z\":1}")
            .End().ToString();
        var o = (Dictionary<string, object?>)Json.Parse(json)!;
        Assert.Equal("x", o["type"]);
        Assert.Equal(-5L, o["n"]);
        Assert.Equal(true, o["ok"]);
        Assert.Null(o["none"]);
        Assert.Equal("a \"quoted\"\nline", o["text"]);
        var list = (List<object?>)o["list"]!;
        Assert.Equal(3, list.Count);
        Assert.Equal(3L, ((Dictionary<string, object?>)list[2]!)["k"]);
        Assert.Empty((List<object?>)((Dictionary<string, object?>)o["inner"]!)["empty"]!);
        Assert.Equal(1L, ((Dictionary<string, object?>)o["raw"]!)["z"]);
    }

    [Fact]
    public void Error_codes_are_snake_case()
    {
        Assert.Equal("not_enough_gold", ServerMessages.ErrorCode(ActionError.NotEnoughGold));
        Assert.Equal("none", ServerMessages.ErrorCode(ActionError.None));
    }
}

public class LobbySessionTests
{
    /// <summary>Collects messages sent to one seat, parsed.</summary>
    private sealed class Inbox
    {
        public readonly List<Dictionary<string, object?>> All = new();
        public void Receive(string json) => All.Add((Dictionary<string, object?>)Json.Parse(json)!);
        public IEnumerable<Dictionary<string, object?>> OfType(string type) => All.Where(m => (string)m["type"]! == type);
        public Dictionary<string, object?> Last(string type) => OfType(type).Last();
        public string? LastPhase => OfType("phase").LastOrDefault()?["phase"] as string;
    }

    private static readonly LobbyOptions Fast = new() { PatronPickMs = 1000, PlanningMs = 1000, Stage1PlanningMs = 1000, CombatGraceMs = 0, MsPerTick = 1 };

    private static (LobbySession lobby, Inbox inbox, int seat) Solo(ulong seed = 1)
    {
        var lobby = new LobbySession("test", TestData.Data, seed, Fast);
        var inbox = new Inbox();
        int seat = lobby.AddHuman("Tester", inbox.Receive);
        lobby.Start(0);
        return (lobby, inbox, seat);
    }

    [Fact]
    public void Start_fills_bots_and_opens_the_patron_pick()
    {
        var (lobby, inbox, seat) = Solo();
        Assert.Equal(0, seat);
        var welcome = inbox.Last("welcome");
        Assert.Equal(8, ((List<object?>)welcome["seats"]!).Count);
        Assert.Equal("patron_pick", inbox.LastPhase);
        Assert.Equal(TestData.Data.PlayableGods(), ((List<object?>)inbox.Last("phase")["gods"]!).Cast<string>());
        Assert.Equal(1, lobby.HumanCount);
    }

    [Fact]
    public void Picking_a_patron_moves_straight_to_planning_with_a_state()
    {
        var (lobby, inbox, seat) = Solo();
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"zamorak\",\"seq\":1}", 10);
        var ack = inbox.Last("ack");
        Assert.Equal(1L, ack["seq"]);
        Assert.Equal(true, ack["ok"]);
        Assert.Equal("planning", inbox.LastPhase);
        var you = (Dictionary<string, object?>)inbox.Last("state")["you"]!;
        Assert.Equal("zamorak", you["patron"]);
        Assert.Equal(2L, you["gold"]);
        Assert.Equal(5, ((List<object?>)you["shop"]!).Count);
    }

    [Fact]
    public void The_state_names_the_factions_of_this_game()
    {
        var (lobby, inbox, seat) = Solo();
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"zaros\"}", 10);
        var factions = ((List<object?>)inbox.Last("state")["factions"]!).Cast<string>().ToList();
        Assert.Equal(TestData.Data.Economy!.FactionsPerGame, factions.Distinct().Count());
        Assert.All(factions, f => Assert.Equal(TraitType.Faction, TestData.Data.Trait(f).Type));
    }

    [Fact]
    public void Bad_actions_are_acked_with_error_codes()
    {
        var (lobby, inbox, seat) = Solo();
        lobby.Receive(seat, "{\"type\":\"buy\",\"slot\":0,\"seq\":4}", 1);
        Assert.Equal("wrong_phase", inbox.Last("ack")["error"]); // still in patron pick
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 2);
        lobby.Receive(seat, "{\"type\":\"buy_xp\",\"seq\":5}", 3);
        Assert.Equal("not_enough_gold", inbox.Last("ack")["error"]);
        lobby.Receive(seat, "not json", 4);
        Assert.Contains("JSON", (string)inbox.Last("error")["message"]!);
        lobby.Receive(seat, "{\"type\":\"dance\"}", 5);
        Assert.Contains("dance", (string)inbox.Last("error")["message"]!);
    }

    [Fact]
    public void Ready_ends_planning_and_sends_the_combat_log()
    {
        var (lobby, inbox, seat) = Solo();
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 1);
        lobby.Receive(seat, "{\"type\":\"buy\",\"slot\":0}", 2);
        var you = (Dictionary<string, object?>)inbox.Last("state")["you"]!;
        var unitId = (long)((Dictionary<string, object?>)((List<object?>)you["units"]!)[0]!)["id"]!;
        lobby.Receive(seat, $"{{\"type\":\"place\",\"unit\":{unitId},\"col\":3,\"row\":0}}", 3);
        Assert.Equal(true, inbox.Last("ack")["ok"]);
        lobby.Receive(seat, "{\"type\":\"ready\"}", 4);

        Assert.Equal("combat", inbox.LastPhase);
        Assert.Equal("1-1", inbox.Last("phase")["round"]); // the round just fought, not the next one
        var combat = inbox.Last("combat");
        Assert.Equal("1-1", combat["round"]);
        Assert.Equal(true, combat["pve"]);
        var events = (List<object?>)combat["events"]!;
        Assert.Contains(events, e => (string)((Dictionary<string, object?>)e!)["type"]! == "spawn");
        Assert.Equal("combat_end", ((Dictionary<string, object?>)events[^1]!)["type"]);
        Assert.Single(inbox.OfType("round_result"));
    }

    [Fact]
    public void Deadlines_advance_the_game_to_the_end()
    {
        var (lobby, inbox, _) = Solo(seed: 4);
        long now = 0;
        // The human never acts: deadlines pick a patron, end planning, and the game plays out.
        for (int i = 0; i < 2000 && !lobby.IsFinished; i++)
        {
            now += 5000;
            lobby.Tick(now);
        }
        Assert.True(lobby.IsFinished);
        var placements = (List<object?>)inbox.Last("game_over")["placements"]!;
        Assert.Equal(8, placements.Count);
        Assert.Equal(GamePhase.Finished, lobby.Game.Phase);
    }

    [Fact]
    public void A_disconnected_human_is_replaced_by_a_bot()
    {
        var (lobby, inbox, seat) = Solo(seed: 6);
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 1);
        int before = inbox.All.Count;
        lobby.Disconnect(seat);
        Assert.Equal(0, lobby.HumanCount);
        lobby.Tick(2); // bots only: runs to the end at once
        Assert.True(lobby.IsFinished);
        Assert.Equal(before, inbox.All.Count); // nothing more is sent to a closed connection
    }

    [Fact]
    public void Lobby_refuses_joins_once_started()
    {
        var (lobby, _, _) = Solo();
        Assert.Equal(-1, lobby.AddHuman("Late", _ => { }));
    }

    [Fact]
    public void Chosen_arena_is_shown_to_the_lobby_and_used_at_home()
    {
        var (lobby, inbox, seat) = Solo();
        lobby.Receive(seat, "{\"type\":\"set_arena\",\"id\":\"nowhere\",\"seq\":1}", 0);
        Assert.Equal("unknown_arena", inbox.Last("ack")["error"]);
        lobby.Receive(seat, "{\"type\":\"set_arena\",\"id\":\"kbd_lair\",\"seq\":2}", 0);
        Assert.Equal(true, inbox.Last("ack")["ok"]);

        for (long now = 0; now < 3_000_000 && !lobby.IsFinished; now += 1000) lobby.Tick(now);
        var players = ((List<object?>)inbox.Last("state")["players"]!).Cast<Dictionary<string, object?>>().ToList();
        Assert.Equal("kbd_lair", players[seat]["arena"]);
        Assert.All(players, p => Assert.NotNull(TestData.Data.Boards.Find((string)p["arena"]!)));
        foreach (var c in inbox.OfType("combat"))
        {
            int home = (bool)c["pve"]! || (long)c["your_team"]! == 0 ? seat : (int)(long)c["opponent"]!;
            Assert.Equal(players[home]["arena"], c["arena"]);
        }
    }

    [Fact]
    public void Points_come_from_wins_and_placement()
    {
        var (lobby, inbox, seat) = Solo(3);
        for (long now = 0; now < 3_000_000 && !lobby.IsFinished; now += 1000) lobby.Tick(now);
        var cfg = TestData.Data.Boards;
        int wins = inbox.OfType("round_result").Where(r => !(bool)r["pve"]!)
            .SelectMany(r => ((List<object?>)r["fights"]!).Cast<Dictionary<string, object?>>())
            .Count(f => (long)f["winner"]! == seat && ((long)f["a"]! == seat || !(bool)f["ghost"]!));
        var me = ((List<object?>)inbox.Last("game_over")["placements"]!).Cast<Dictionary<string, object?>>().Single(p => (long)p["seat"]! == seat);
        Assert.Equal(wins * cfg.WinPoints + cfg.ForPlacement((int)(long)me["placement"]!), (long)me["points"]!);
        // Better places always pay more.
        Assert.Equal(cfg.PlacementPoints.OrderByDescending(x => x), cfg.PlacementPoints);
    }

    // ---------------- looks ----------------

    private static Dictionary<string, object?> LookOf(Dictionary<string, object?> msg, string list, int seat) =>
        (Dictionary<string, object?>)((List<object?>)msg[list]!).Cast<Dictionary<string, object?>>().Single(s => (long)s["seat"]! == seat)["look"]!;

    private static bool IsKnown(Dictionary<string, object?> look) =>
        new PlayerLook((string)look["icon"]!, (string)look["frame"]!, (string)look["backdrop"]!, (string)look["title"]!).IsKnown(TestData.Data.Cosmetics);

    [Fact]
    public void Everyone_has_a_look_and_a_player_can_change_theirs()
    {
        var (lobby, inbox, seat) = Solo();
        for (int i = 0; i < 8; i++) Assert.True(IsKnown(LookOf(inbox.Last("welcome"), "seats", i)));
        Assert.Equal("adventurer", LookOf(inbox.Last("welcome"), "seats", seat)["title"]); // the free one

        lobby.Receive(seat, "{\"type\":\"set_look\",\"icon\":\"imp\",\"frame\":\"rune\",\"backdrop\":\"sky\",\"title\":\"slayer\",\"seq\":1}", 0);
        Assert.Equal(true, inbox.Last("ack")["ok"]);
        lobby.Receive(seat, "{\"type\":\"set_look\",\"icon\":\"nobody\",\"frame\":\"rune\",\"backdrop\":\"sky\",\"title\":\"slayer\",\"seq\":2}", 0);
        Assert.Equal("unknown_look", inbox.Last("ack")["error"]);

        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 1);
        var look = LookOf(inbox.Last("state"), "players", seat);
        Assert.Equal("imp", look["icon"]);
        Assert.Equal("slayer", look["title"]);
        for (int i = 0; i < 8; i++) Assert.True(IsKnown(LookOf(inbox.Last("state"), "players", i)));
    }

    [Fact]
    public void Cosmetics_are_refused_when_accounts_decide_them()
    {
        var options = new LobbyOptions { CosmeticsLocked = true };
        var lobby = new LobbySession("test", TestData.Data, 1, options);
        var inbox = new Inbox();
        int seat = lobby.AddHuman("Tester", inbox.Receive, new PlayerLook("imp", "rune", "sky", "slayer"), "kbd_lair");
        lobby.Start(0);
        Assert.Equal("rune", LookOf(inbox.Last("welcome"), "seats", seat)["frame"]);
        lobby.Receive(seat, "{\"type\":\"set_look\",\"icon\":\"imp\",\"frame\":\"bronze\",\"backdrop\":\"sky\",\"title\":\"slayer\",\"seq\":1}", 0);
        Assert.Equal("not_allowed", inbox.Last("ack")["error"]);
        lobby.Receive(seat, "{\"type\":\"set_arena\",\"id\":\"duel_arena\",\"seq\":2}", 0);
        Assert.Equal("not_allowed", inbox.Last("ack")["error"]);
    }

    // ---------------- reconnecting ----------------

    private static LobbyOptions WithGrace(int ms) => new() { PatronPickMs = 1000, PlanningMs = 1000, Stage1PlanningMs = 1000, CombatGraceMs = 500, MsPerTick = 1, ReconnectGraceMs = ms };

    [Fact]
    public void A_returning_human_gets_their_seat_and_a_snapshot()
    {
        var lobby = new LobbySession("test", TestData.Data, 1, WithGrace(5000));
        var first = new Inbox();
        int seat = lobby.AddHuman("Tester", first.Receive);
        lobby.Start(0);
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 0);
        long gold = (long)((Dictionary<string, object?>)first.Last("state")["you"]!)["gold"]!;

        lobby.Disconnect(seat, 100);
        lobby.Tick(200);
        Assert.Equal("planning", lobby.Phase); // the game doesn't rush on while the human may come back
        var second = new Inbox();
        Assert.True(lobby.Reconnect(seat, second.Receive, 400));
        Assert.Equal(new[] { "welcome", "phase", "state" }, second.All.Select(m => (string)m["type"]!));
        Assert.Equal((long)seat, second.Last("welcome")["seat"]);
        Assert.Equal(600L, second.Last("phase")["ms_left"]);
        // A short drop costs nothing: the bot hadn't touched the shop yet.
        Assert.Equal(gold, ((Dictionary<string, object?>)second.Last("state")["you"]!)["gold"]);

        lobby.Receive(seat, "{\"type\":\"ready\"}", 500);
        Assert.Equal("combat", second.LastPhase);
        var third = new Inbox();
        Assert.True(lobby.Reconnect(seat, third.Receive, 500)); // still connected: the newest connection wins
        Assert.Equal(new[] { "welcome", "phase", "state", "combat" }, third.All.Select(m => (string)m["type"]!));
        Assert.Equal("1-1", third.Last("combat")["round"]);
        Assert.False(lobby.Reconnect(seat + 1, third.Receive, 500)); // a bot's own seat
    }

    [Fact]
    public void A_bot_plays_for_an_absent_human_and_hands_the_seat_back()
    {
        var lobby = new LobbySession("test", TestData.Data, 2, WithGrace(60000));
        var inbox = new Inbox();
        int seat = lobby.AddHuman("Tester", inbox.Receive);
        lobby.Start(0);
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 0);
        lobby.Disconnect(seat, 0);
        long now = 0;
        while (lobby.Game.RoundNumber < 4) lobby.Tick(now += 100);
        Assert.NotEmpty(lobby.Game.Players[seat].Units); // it bought something
        Assert.Equal("saradomin", lobby.Game.Players[seat].Patron);
        Assert.True(lobby.Reconnect(seat, inbox.Receive, now));
        var me = ((List<object?>)inbox.Last("state")["players"]!).Cast<Dictionary<string, object?>>().Single(p => (long)p["seat"]! == seat);
        Assert.Equal("Tester", me["name"]);
        Assert.Equal(false, me["bot"]);
    }

    [Fact]
    public void When_nobody_returns_in_time_the_bots_finish_the_game()
    {
        var lobby = new LobbySession("test", TestData.Data, 3, WithGrace(3000));
        int seat = lobby.AddHuman("Tester", _ => { });
        lobby.Start(0);
        lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 0);
        lobby.Disconnect(seat, 0);
        lobby.Tick(2000);
        Assert.False(lobby.IsFinished);
        lobby.Tick(3000);
        Assert.True(lobby.IsFinished);
        Assert.False(lobby.StayedToTheEnd(seat));

        // Coming back after the end still shows how it ended.
        var late = new Inbox();
        Assert.True(lobby.Reconnect(seat, late.Receive, 4000));
        Assert.Equal("finished", late.LastPhase);
        Assert.Equal(8, ((List<object?>)late.Last("game_over")["placements"]!).Count);
    }

    [Fact]
    public void A_reserved_seat_can_be_taken_after_the_start()
    {
        var lobby = new LobbySession("test", TestData.Data, 4, WithGrace(5000));
        var inbox = new Inbox();
        int here = lobby.ReserveSeat("Here"), late = lobby.ReserveSeat("Late");
        Assert.True(lobby.Reconnect(here, inbox.Receive, 0));
        Assert.Equal(1, lobby.HumanCount);
        Assert.Empty(inbox.All);
        lobby.Start(0);
        Assert.Equal("patron_pick", inbox.LastPhase);
        var other = new Inbox();
        Assert.True(lobby.Reconnect(late, other.Receive, 10));
        Assert.Equal("patron_pick", other.LastPhase);
        Assert.Null(((Dictionary<string, object?>)other.Last("state")["you"]!)["patron"]); // still theirs to pick
        Assert.Equal(2, lobby.HumanCount);
        for (long now = 1000; now < 3_000_000 && !lobby.IsFinished; now += 1000) lobby.Tick(now);
        Assert.True(lobby.StayedToTheEnd(here));
        Assert.True(lobby.StayedToTheEnd(late));
        Assert.False(lobby.StayedToTheEnd(7)); // a bot
    }

    // ---------------- what a client mustn't learn ----------------

    [Fact]
    public void Other_players_patrons_stay_hidden_until_everyone_has_picked()
    {
        var lobby = new LobbySession("test", TestData.Data, 1, WithGrace(5000));
        Inbox first = new(), second = new();
        int a = lobby.AddHuman("A", first.Receive), b = lobby.AddHuman("B", second.Receive);
        lobby.Start(0);
        lobby.Receive(a, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 0);
        var spy = new Inbox();
        lobby.Reconnect(b, spy.Receive, 10); // a reconnect is the only way to get a state this early
        Assert.All((List<object?>)spy.Last("state")["players"]!, p => Assert.Null(((Dictionary<string, object?>)p!)["patron"]));
        lobby.Reconnect(a, first.Receive, 20);
        Assert.Equal("saradomin", ((Dictionary<string, object?>)first.Last("state")["you"]!)["patron"]); // their own they do see
        lobby.Receive(b, "{\"type\":\"pick_patron\",\"god\":\"zamorak\"}", 30);
        Assert.All((List<object?>)spy.Last("state")["players"]!, p => Assert.NotNull(((Dictionary<string, object?>)p!)["patron"]));
    }

    [Fact]
    public void Bots_looks_and_boards_say_nothing_about_the_seed()
    {
        static string Shown(ulong seed)
        {
            var (lobby, inbox, seat) = Solo(seed);
            lobby.Receive(seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 1);
            var players = ((List<object?>)inbox.Last("state")["players"]!).Cast<Dictionary<string, object?>>();
            return string.Join(";", players.Select((p, i) => p["arena"] + "," + string.Join(",", LookOf(inbox.Last("state"), "players", i).Values)));
        }
        Assert.Single(Enumerable.Range(1, 20).Select(i => Shown((ulong)i)).Distinct());
    }

    // ---------------- hostile input ----------------

    [Fact]
    public void The_reader_itself_refuses_deep_nesting()
    {
        // Without a limit this overflows the stack, which no catch can stop.
        Assert.Throws<FormatException>(() => Json.Parse(new string('[', 65) + new string(']', 65)));
        Assert.NotNull(Json.Parse(new string('[', 64) + new string(']', 64)));
    }

    [Theory]
    [InlineData(60000)]
    [InlineData(9)]
    public void Deeply_nested_messages_are_refused(int depth) =>
        Assert.Null(ClientMessage.TryParse("{\"type\":\"buy\",\"x\":" + new string('[', depth) + new string(']', depth) + "}"));

    [Theory]
    [InlineData("{\"type\":\"buy\",\"slot\":99999999999999999999999}")]
    [InlineData("{\"type\":5}")]
    [InlineData("[]")]
    [InlineData("{\"type\":\"buy\"")]
    [InlineData("\"\\")]
    public void Broken_messages_are_refused(string json) => Assert.Null(ClientMessage.TryParse(json));

    [Fact]
    public void Brackets_inside_strings_do_not_count_as_nesting() =>
        Assert.NotNull(ClientMessage.TryParse("{\"type\":\"join\",\"name\":\"" + new string('[', 50) + "\\\"" + new string('{', 50) + "\"}"));
}
