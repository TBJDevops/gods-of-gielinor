using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Sim.Tests;

public class WatchTests
{
    private static readonly LobbyOptions Slow = new() { PatronPickMs = 1000, PlanningMs = 20000, Stage1PlanningMs = 20000, CombatGraceMs = 1000, MsPerTick = 50, WatchDecisionMs = 5000, WatchedPlanningMs = 2000 };

    private readonly List<Dictionary<string, object?>> _in = new();
    private LobbySession _lobby = null!;
    private int _seat;
    private long _now;

    private Dictionary<string, object?> Last(string type) => _in.Last(m => (string)m["type"]! == type);
    private void Watch(int seat) => _lobby.Receive(_seat, "{\"type\":\"watch\",\"seat\":" + seat + "}", _now);

    private void Begin(ulong seed)
    {
        _lobby = new LobbySession("test", TestData.Data, seed, Slow);
        _seat = _lobby.AddHuman("Tester", json => _in.Add((Dictionary<string, object?>)Json.Parse(json)!));
        _lobby.Start(0);
        _lobby.Receive(_seat, "{\"type\":\"pick_patron\",\"god\":\"saradomin\"}", 0);
    }

    private void Until(Func<bool> done)
    {
        for (int i = 0; i < 100000 && !done(); i++)
        {
            if (_lobby.Phase == "planning" && _lobby.Game.Players[_seat].Alive) _lobby.Receive(_seat, "{\"type\":\"ready\"}", _now);
            else _lobby.Tick(_now += 500);
        }
        Assert.True(done());
    }

    [Fact]
    public void Another_fight_can_be_watched_from_where_it_is_now()
    {
        Begin(1);
        Until(() => _lobby.Phase == "combat" && _lobby.Game.RoundNumber > 4);
        Assert.Equal((long)_seat, Last("combat")["seat"]);
        _now += 1500;
        int other = _lobby.Game.AlivePlayers.First(p => p.Id != _seat).Id;
        Watch(other);
        Assert.Equal((long)other, Last("combat")["seat"]);
        Assert.Equal(1500L, Last("combat")["elapsed_ms"]);
        Watch(-1);
        Assert.Equal((long)_seat, Last("combat")["seat"]);
        for (int i = 0; i < 30; i++) Watch(other);
        Assert.Equal(false, Last("ack")["ok"]); // a fight is a long message: not without end
        Watch(99);
        Assert.Equal(false, Last("ack")["ok"]);
    }

    [Fact]
    public void The_shop_and_bench_work_during_a_fight_but_fielded_units_stay()
    {
        Begin(1);
        Until(() => _lobby.Phase == "combat" && _lobby.Game.RoundNumber > 3);
        var me = _lobby.Game.Players[_seat];
        string Send(string json) { _lobby.Receive(_seat, json, _now); return Last("ack").TryGetValue("error", out var e) && e is string code ? code : "ok"; }
        me.Gold = 50;
        while (me.Units.Count(u => !u.OnBoard) < 2)
        {
            int slot = Array.FindIndex(me.Shop, x => x != null);
            Assert.Equal("ok", slot >= 0 ? Send("{\"type\":\"buy\",\"slot\":" + slot + "}") : Send("{\"type\":\"reroll\"}"));
        }
        Assert.Equal("ok", Send("{\"type\":\"buy_xp\"}"));
        Assert.Equal("ok", Send("{\"type\":\"lock\",\"locked\":true}"));
        var bench = me.Units.Where(u => !u.OnBoard).ToList();
        int a = bench[0].BenchSlot, b = bench[1].BenchSlot;
        Assert.Equal("ok", Send($"{{\"type\":\"bench\",\"unit\":{bench[0].InstanceId},\"slot\":{b}}}"));
        Assert.Equal((b, a), (bench[0].BenchSlot, bench[1].BenchSlot)); // they changed places
        Assert.Equal("ok", Send($"{{\"type\":\"bench\",\"unit\":{bench[0].InstanceId},\"slot\":8}}"));
        Assert.Equal(8, bench[0].BenchSlot);
        Assert.Equal("invalid_slot", Send($"{{\"type\":\"bench\",\"unit\":{bench[0].InstanceId},\"slot\":9}}"));
        Assert.Equal("wrong_phase", Send($"{{\"type\":\"place\",\"unit\":{bench[0].InstanceId},\"col\":0,\"row\":0}}"));
        bench[1].OnBoard = true;
        Assert.Equal("unit_is_fighting", Send($"{{\"type\":\"sell\",\"unit\":{bench[1].InstanceId}}}"));
        Assert.Equal("unit_is_fighting", Send($"{{\"type\":\"bench\",\"unit\":{bench[1].InstanceId}}}"));
    }

    [Fact]
    public void A_knocked_out_human_can_stay_to_the_end()
    {
        Begin(2);
        Until(() => !_lobby.Game.Players[_seat].Alive);
        Assert.Equal("combat", _lobby.Phase); // not rushed to the end
        Watch(_lobby.Game.AlivePlayers.First().Id);
        int fights = _in.Count(m => (string)m["type"]! == "combat");
        long before = _now;
        Until(() => _lobby.IsFinished);
        Assert.True(_now - before > 10000);
        Assert.True(_in.Count(m => (string)m["type"]! == "combat") > fights);
        Assert.Equal("game_over", _in[^1]["type"]);
    }

    [Fact]
    public void A_knocked_out_human_who_leaves_or_says_nothing_does_not_hold_up_bots()
    {
        Begin(2);
        Until(() => !_lobby.Game.Players[_seat].Alive);
        _lobby.Disconnect(_seat, _now);
        _lobby.Tick(_now);
        Assert.True(_lobby.IsFinished);

        Begin(2);
        Until(() => !_lobby.Game.Players[_seat].Alive);
        long before = _now;
        Until(() => _lobby.IsFinished);
        Assert.True(_now - before < 120000);
    }
}
