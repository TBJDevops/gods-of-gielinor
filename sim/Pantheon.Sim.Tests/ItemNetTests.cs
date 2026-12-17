using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Net;

namespace Pantheon.Sim.Tests;

/// <summary>Items, favors and the Grand Exchange over the wire.</summary>
public class ItemNetTests
{
    private readonly List<Dictionary<string, object?>> _inbox = new();
    private LobbySession _lobby = null!;
    private int _seat;

    private Dictionary<string, object?> Last(string type) => _inbox.Last(m => (string)m["type"]! == type);
    private Dictionary<string, object?> You => (Dictionary<string, object?>)Last("state")["you"]!;
    private static List<object?> List(object? x) => (List<object?>)x!;
    private static Dictionary<string, object?> Obj(object? x) => (Dictionary<string, object?>)x!;

    private void Start(ulong seed = 1)
    {
        _lobby = new LobbySession("t", TestData.Data, seed, new LobbyOptions { PatronPickMs = 1000, PlanningMs = 1000, Stage1PlanningMs = 1000, FavorMs = 500, CombatGraceMs = 1000, MsPerTick = 1 });
        _seat = _lobby.AddHuman("Tester", json => _inbox.Add(Obj(Json.Parse(json))));
        _lobby.Start(0);
    }

    private long _now;
    private void RunTo(string round, string phase)
    {
        for (int i = 0; i < 100000; i++)
        {
            if (_lobby.Game.RoundName == round && _lobby.Phase == phase) return;
            foreach (var p in _lobby.Game.Players) p.Hp = 100;
            _lobby.Tick(_now += 100);
        }
        Assert.Fail($"never reached {round} {phase}");
    }

    private string? Send(string json)
    {
        _lobby.Receive(_seat, json, _now);
        var ack = Last("ack");
        return (bool)ack["ok"]! ? null : (string)ack["error"]!;
    }

    [Fact]
    public void Items_can_be_used_during_a_fight_on_bench_units_only()
    {
        Start();
        RunTo("1-1", "planning");
        var p = _lobby.Game.Players[_seat];
        Assert.Null(Send("{\"type\":\"buy\",\"slot\":0}"));
        Assert.Null(Send("{\"type\":\"buy\",\"slot\":1}"));
        var (fielded, benched) = (p.Units[0].InstanceId, p.Units[1].InstanceId);
        Assert.Null(Send($"{{\"type\":\"place\",\"unit\":{fielded},\"col\":3,\"row\":0}}"));
        Send("{\"type\":\"ready\"}");
        Assert.Equal("combat", _lobby.Phase);

        var loot = List(Last("round_result")["loot"]);
        Assert.Equal(8, loot.Count);
        var mine = Obj(loot[_seat]);
        Assert.Equal(mine["items"], You["inventory"]);
        Assert.Single(List(You["inventory"]));

        Assert.Equal("unit_is_fighting", Send($"{{\"type\":\"equip\",\"item\":0,\"unit\":{fielded}}}"));
        Assert.Null(Send($"{{\"type\":\"equip\",\"item\":0,\"unit\":{benched}}}"));
        var unit = List(You["units"]).Select(Obj).Single(u => (long)u["id"]! == benched);
        Assert.Single(List(unit["items"]));
        Assert.Equal(3L, unit["item_slots"]);
        Assert.Equal("no_sack", Send($"{{\"type\":\"use_sack\",\"unit\":{benched}}}"));
        Assert.Equal("invalid_slot", Send("{\"type\":\"combine\",\"a\":0,\"b\":1}"));

        var report = List(Last("combat")["report"]).Select(Obj).ToList();
        Assert.Equal(List(Last("combat")["events"]).Select(Obj).Count(e => (string)e["type"]! == "spawn"), report.Count);
        Assert.Contains(report, r => (long)r["taken"]! > 0);
    }

    [Fact]
    public void The_shop_is_refreshed_when_planning_begins_and_not_when_the_fight_does()
    {
        Start();
        RunTo("2-2", "planning");
        var shop = List(You["shop"]);
        var gold = You["gold"];
        Send("{\"type\":\"ready\"}");
        Assert.Equal("combat", _lobby.Phase);
        Assert.Equal(shop, List(You["shop"]));
        Assert.Equal("2-2", Last("state")["round"]);
        _lobby.Game.Players[_seat].Gold += 50;
        Assert.Null(Send("{\"type\":\"reroll\"}")); // still works during the fight
        shop = List(You["shop"]);
        RunTo("2-3", "planning");
        Assert.NotEqual(shop, List(You["shop"]));
        Assert.NotEqual(gold, You["gold"]);

        shop = List(You["shop"]);
        Send("{\"type\":\"ready\"}");
        Assert.Null(Send("{\"type\":\"lock\",\"locked\":true}")); // locked during the fight: it stays
        RunTo("2-4", "exchange");
        Assert.Equal(shop, List(You["shop"]));
    }

    [Fact]
    public void A_boss_is_announced_while_players_plan()
    {
        Start();
        RunTo("3-6", "planning");
        var phase = Last("phase");
        Assert.Contains(List(phase["foes"]), f => List(f)[0]!.Equals(phase["boss"]));
        Assert.True((long)phase["boss_hp_pm"]! > 1000);
        Send("{\"type\":\"ready\"}");
        Assert.Equal(phase["boss"], Last("phase")["boss"]);
        Assert.False(Last("phase").ContainsKey("foes"));
        RunTo("4-1", "planning");
        Assert.False(Last("phase").ContainsKey("boss"));
    }

    [Fact]
    public void Bots_take_their_time_in_the_exchange()
    {
        _lobby = new LobbySession("t", TestData.Data, 1, new LobbyOptions { PatronPickMs = 1000, PlanningMs = 1000, Stage1PlanningMs = 1000, CombatGraceMs = 1000, MsPerTick = 1 });
        _seat = _lobby.AddHuman("Tester", json => _inbox.Add(Obj(Json.Parse(json))));
        _lobby.Start(0);
        RunTo("2-4", "exchange");
        var o = new LobbyOptions();
        var ex = _lobby.Game.Exchange!;
        for (int turn = 0; turn < 4; turn++)
        {
            long began = _now;
            bool mine = ex.Groups[turn].Contains(_seat);
            Assert.Equal(mine ? o.ExchangeTurnMs : o.ExchangeBotTurnMs, (int)(long)Last("phase")["ms_left"]!);
            while (_now < began + o.ExchangeBotMinMs - 100) _lobby.Tick(_now += 100);
            Assert.Equal(turn * 2, ex.Slots.Count(s => s.TakenBy >= 0)); // nobody picks at once
            while (_lobby.Game.Exchange == ex && ex.Turn == turn) _lobby.Tick(_now += 100);
            Assert.InRange(_now - began, o.ExchangeBotMinMs, mine ? o.ExchangeTurnMs : o.ExchangeBotTurnMs);
        }
        Assert.Equal("planning", _lobby.Phase);
    }

    [Fact]
    public void Favors_are_offered_and_picked_over_the_wire()
    {
        Start();
        RunTo("2-2", "planning");
        Assert.Equal(1500L, Last("phase")["ms_left"]);
        var offer = List(You["favor_offer"]);
        Assert.Equal(3, offer.Count);
        Assert.Equal(1L, You["favor_rerolls"]);
        Assert.Null(Send("{\"type\":\"reroll_favors\"}"));
        Assert.Equal("no_reroll_left", Send("{\"type\":\"reroll_favors\"}"));
        var pick = (string)List(You["favor_offer"])[0]!;
        Assert.Null(Send($"{{\"type\":\"pick_favor\",\"id\":\"{pick}\"}}"));
        Assert.Equal(new List<object?> { pick }, You["favors"]);
        Assert.Empty(List(You["favor_offer"]));
        Assert.Null(Send("{\"type\":\"lock\",\"locked\":true}"));
        Assert.Equal(true, You["shop_locked"]);

        var rival = Obj(List(Last("state")["players"])[1]);
        Assert.Single(List(rival["favors"])); // public
        Assert.False(rival.ContainsKey("inventory"));
        Assert.Equal(List(rival["board"]).Count, List(rival["board_units"]).Count);
        Assert.NotEmpty(List(rival["traits"]));
    }

    [Fact]
    public void The_exchange_is_a_phase_with_turns()
    {
        Start();
        RunTo("2-4", "exchange");
        Assert.Equal("exchange", Last("phase")["phase"]);
        int before = List(You["inventory"]).Count;
        for (int i = 0; i < 1000 && !_lobby.Game.Exchange!.Waiting.Contains(_seat); i++) _lobby.Tick(_now += 100);
        var ex = Last("exchange");
        Assert.Contains((object?)(long)_seat, List(ex["waiting"]));
        Assert.Equal("wrong_phase", Send("{\"type\":\"buy\",\"slot\":0}"));
        Send("{\"type\":\"ready\"}"); // doesn't skip anything
        Assert.Contains(_seat, _lobby.Game.Exchange!.Waiting);
        int slot = List(ex["slots"]).Select(Obj).ToList().FindIndex(s => (long)s["taken_by"]! < 0);
        Assert.Null(Send($"{{\"type\":\"exchange_pick\",\"slot\":{slot}}}"));
        Assert.Equal(before + 1, List(You["inventory"]).Count);
        RunTo("2-4", "planning");
        ex = Last("exchange");
        Assert.Equal(true, ex["done"]);
        Assert.Equal((long)_seat, Obj(List(ex["slots"])[slot])["taken_by"]);
        Assert.Equal(8, List(ex["slots"]).Select(Obj).Count(s => (long)s["taken_by"]! >= 0));
    }

    [Fact]
    public void A_player_who_does_nothing_still_gets_through_every_exchange()
    {
        Start(3);
        for (int i = 0; i < 200000 && !_lobby.IsFinished; i++) _lobby.Tick(_now += 500);
        Assert.True(_lobby.IsFinished);
    }
}
