using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Tests;

public class GameTests
{
    private static Game NewGame(ulong seed = 1, int players = 8, string patron = "saradomin")
    {
        var g = new Game(TestData.Data, seed, players);
        foreach (var p in g.Players) g.PickPatron(p.Id, patron);
        g.StartGame();
        return g;
    }

    /// <summary>Ends planning rounds (no actions) until the given stage starts.</summary>
    private static void SkipTo(Game g, int stage)
    {
        while (g.Phase == GamePhase.Planning && g.Stage < stage) g.EndPlanning();
    }

    // ---------------- Start and phases ----------------

    [Fact]
    public void Game_starts_at_round_1_1_with_first_income_and_a_full_shop()
    {
        var g = NewGame();
        Assert.Equal(GamePhase.Planning, g.Phase);
        Assert.Equal("1-1", g.RoundName);
        Assert.True(g.IsPveRound);
        foreach (var p in g.Players)
        {
            Assert.Equal(2, p.Gold);
            Assert.Equal(100, p.Hp);
            Assert.All(p.Shop, s => Assert.NotNull(s));
            // Level 1 rolls only 1-costs; before a champion only patron (and neutral) units appear.
            Assert.All(p.Shop, s => Assert.Equal(1, s!.Cost));
            Assert.All(p.Shop, s => Assert.True(s!.Category == UnitCategory.Neutral || TestData.Data.GodOfUnit(s) == "saradomin"));
        }
    }

    [Fact]
    public void Actions_are_refused_in_the_wrong_phase_or_with_bad_input()
    {
        var g = new Game(TestData.Data, 1, 2);
        Assert.Equal(ActionError.WrongPhase, g.Buy(0, 0));
        Assert.Equal(ActionError.UnknownGod, g.PickPatron(0, "hermes"));
        Assert.Equal(ActionError.UnknownPlayer, g.PickPatron(5, "saradomin"));
        Assert.Equal(ActionError.None, g.PickPatron(0, "saradomin"));
        Assert.Equal(ActionError.AlreadyChosen, g.PickPatron(0, "zamorak"));
        g.StartGame();
        Assert.NotNull(g.Players[1].Patron); // auto-assigned
        Assert.Equal(ActionError.InvalidSlot, g.Buy(0, 9));
        Assert.Equal(ActionError.UnknownUnit, g.Sell(0, 12345));
        Assert.Equal(ActionError.NotOffered, g.PickChampion(0, "vannaka"));
    }

    // ---------------- Economy ----------------

    [Fact]
    public void Interest_and_streaks_follow_the_economy_table()
    {
        var g = NewGame();
        Assert.Equal(0, g.Interest(9));
        Assert.Equal(1, g.Interest(10));
        Assert.Equal(5, g.Interest(80));
        Assert.Equal(0, g.StreakBonus(1));
        Assert.Equal(1, g.StreakBonus(2));
        Assert.Equal(2, g.StreakBonus(4));
        Assert.Equal(3, g.StreakBonus(9));
    }

    [Fact]
    public void Buying_xp_levels_up_and_carries_over()
    {
        var g = NewGame();
        var p = g.Players[0];
        p.Gold = 100;
        Assert.Equal(ActionError.None, g.BuyXp(0)); // +4 XP: 1→2 (2 XP), 2→3 (2 XP)
        Assert.Equal(3, p.Level);
        Assert.Equal(0, p.Xp);
        Assert.Equal(ActionError.None, g.BuyXp(0)); // 4 of 6 toward level 4
        Assert.Equal(3, p.Level);
        Assert.Equal(4, p.Xp);
        Assert.Equal(92, p.Gold);
    }

    [Fact]
    public void Buy_and_sell_move_gold_and_copies()
    {
        var g = NewGame();
        var p = g.Players[0];
        var def = p.Shop[0]!;
        int poolBefore = g.PoolCount(def.Id);
        Assert.Equal(ActionError.None, g.Buy(0, 0));
        Assert.Equal(2 - def.Cost, p.Gold);
        Assert.Null(p.Shop[0]);
        Assert.Equal(poolBefore, g.PoolCount(def.Id)); // the copy left the pool when the shop rolled
        var unit = p.Units.Single();
        Assert.Equal(ActionError.None, g.Sell(0, unit.InstanceId));
        Assert.Equal(2, p.Gold);
        Assert.Equal(poolBefore + 1, g.PoolCount(def.Id));
        Assert.Empty(p.Units);
    }

    [Fact]
    public void Three_copies_combine_into_a_two_star()
    {
        var g = NewGame(seed: 3, players: 2);
        var p = g.Players[0];
        p.Gold = 1000;
        var target = p.Shop[0]!;
        for (int i = 0; i < 200 && !p.Units.Any(u => u.Star == 2); i++)
        {
            for (int s = 0; s < p.Shop.Length; s++)
                if (p.Shop[s] == target) g.Buy(0, s);
            if (!p.Units.Any(u => u.Star == 2)) g.Reroll(0);
        }
        var two = p.Units.Single(u => u.Def == target && u.Star == 2);
        Assert.Equal(3, two.Copies);
        Assert.Equal(3 * target.Cost - 1, Game.SellValue(two));
        Assert.True(p.Units.Count(u => u.Def == target && u.Star == 1) < 3);
    }

    [Fact]
    public void A_three_star_unit_leaves_its_owners_shop_until_it_is_sold()
    {
        var g = NewGame(players: 2);
        var p = g.Players[0];
        var def = p.Shop[0]!;
        int copies = g.PoolCount(def.Id) + g.Players.Sum(q => q.Shop.Count(s => s == def));
        int Accounted() => g.PoolCount(def.Id) + g.Players.Sum(q => q.Shop.Count(s => s == def) + q.Units.Where(u => u.Def == def).Sum(u => u.Copies));

        // Eight copies first; then a shop with two more, of which only one is needed.
        while (p.Units.Where(u => u.Def == def).Sum(u => u.Copies) < 8)
        {
            p.Gold = 10;
            int slot = Array.IndexOf(p.Shop, def);
            if (slot < 0) g.Reroll(0);
            else Assert.Equal(ActionError.None, g.Buy(0, slot));
        }
        while (p.Shop.Count(s => s == def) < 2) { p.Gold = 10; g.Reroll(0); }
        p.Gold = 10;
        g.Buy(0, Array.IndexOf(p.Shop, def));
        var unit = p.Units.Single(u => u.Def == def);
        Assert.Equal(3, unit.Star);
        Assert.DoesNotContain(def, p.Shop); // the other copy went back
        Assert.Equal(copies, Accounted());

        bool other = false;
        for (int i = 0; i < 100; i++)
        {
            p.Gold = g.Players[1].Gold = 10;
            g.Reroll(0);
            g.Reroll(1);
            Assert.DoesNotContain(def, p.Shop);
            Assert.All(p.Shop, s => Assert.NotNull(s));
            other |= g.Players[1].Shop.Contains(def);
        }
        Assert.True(other); // everyone else can still find it
        Assert.Equal(copies, Accounted());

        g.Sell(0, unit.InstanceId);
        bool back = false;
        for (int i = 0; i < 100 && !back; i++) { p.Gold = 10; g.Reroll(0); back = p.Shop.Contains(def); }
        Assert.True(back);
    }

    [Fact]
    public void Board_slots_equal_level()
    {
        var g = NewGame();
        var p = g.Players[0];
        p.Gold = 10;
        g.Buy(0, 0);
        g.Buy(0, 1);
        var units = p.Units.ToList();
        Assert.Equal(ActionError.None, g.PlaceOnBoard(0, units[0].InstanceId, 3, 0));
        Assert.Equal(ActionError.BoardFull, g.PlaceOnBoard(0, units[1].InstanceId, 4, 0));
        // Placing onto an occupied cell swaps instead.
        Assert.Equal(ActionError.None, g.PlaceOnBoard(0, units[1].InstanceId, 3, 0));
        Assert.True(units[1].OnBoard);
        Assert.False(units[0].OnBoard);
        Assert.Equal(ActionError.OutOfBounds, g.PlaceOnBoard(0, units[0].InstanceId, 3, 4));
    }

    // ---------------- Champions ----------------

    [Fact]
    public void Champion_is_offered_at_stage_2_and_brings_hero_and_followers()
    {
        var g = NewGame();
        SkipTo(g, 2);
        Assert.Equal("2-1", g.RoundName);
        var p = g.Players[0];
        Assert.Equal(TestData.Data.Economy!.ChampionOfferCount, p.ChampionOffer.Distinct().Count());
        Assert.Contains("vannaka", p.ChampionOffer);
        Assert.Equal(ActionError.None, g.PickChampion(0, "vannaka"));
        Assert.Equal(1, p.Tier);
        var hero = p.Hero!;
        Assert.True(hero.OnBoard);
        Assert.Equal(ActionError.CannotSellHero, g.Sell(0, hero.InstanceId));
        Assert.Equal(ActionError.CannotBenchHero, g.MoveToBench(0, hero.InstanceId));
        Assert.Equal(9, p.PrivatePool[TestData.Data.Unit("basilisk").Index]);

        // After the pick, shops roll the linked god (Zamorak) and Novice-tier followers, never higher tiers yet.
        p.Gold = 1000;
        var seen = new HashSet<string>();
        for (int i = 0; i < 300; i++)
        {
            g.Reroll(0);
            foreach (var s in p.Shop) if (s != null) seen.Add(s.Id);
        }
        Assert.Contains(seen, id => TestData.Data.GodOfUnit(TestData.Data.Unit(id)) == "zamorak");
        Assert.Contains("basilisk", seen);
        Assert.DoesNotContain("gargoyle", seen);
        Assert.DoesNotContain("dark_beast", seen);
    }

    [Fact]
    public void Unchosen_champion_is_picked_automatically()
    {
        var g = NewGame();
        SkipTo(g, 2);
        g.EndPlanning();
        Assert.All(g.Players.Where(p => p.Alive), p => Assert.Contains("saradomin", p.Champion!.Links));
    }

    [Fact]
    public void Renown_ascends_the_hero_and_unlocks_followers()
    {
        var g = NewGame(players: 2);
        SkipTo(g, 2);
        g.PickChampion(0, "vannaka");
        var p = g.Players[0];
        while (g.Phase == GamePhase.Planning && p.Alive && p.Tier < 2) g.EndPlanning();
        Assert.True(p.Alive); // the hero alone beats the other, empty board
        Assert.True(p.Renown >= TestData.Data.Economy!.RenownForVeteran);
        Assert.Equal(2, p.Hero!.Star);
    }

    // ---------------- Whole games ----------------

    [Fact]
    public void Bot_game_finishes_with_every_placement_once()
    {
        var g = GameRunner.RunBotGame(TestData.Data, 11);
        Assert.Equal(GamePhase.Finished, g.Phase);
        Assert.Equal(Enumerable.Range(1, 8), g.Players.Select(p => p.Placement).OrderBy(x => x));
        Assert.Single(g.Players, p => p.Alive);
        Assert.Equal(1, g.Players.Single(p => p.Alive).Placement);
    }

    [Fact]
    public void Bot_games_are_deterministic()
    {
        string Fingerprint(Game g) => string.Join("|", g.Players.Select(p =>
            $"{p.Patron}:{p.Placement}:{p.Hp}:{p.FinalRound}:{string.Join(",", p.FinalBoard.Select(b => b.unitId + b.star))}"));
        Assert.Equal(Fingerprint(GameRunner.RunBotGame(TestData.Data, 5)), Fingerprint(GameRunner.RunBotGame(TestData.Data, 5)));
        Assert.NotEqual(Fingerprint(GameRunner.RunBotGame(TestData.Data, 5)), Fingerprint(GameRunner.RunBotGame(TestData.Data, 6)));
    }

    [Theory]
    [InlineData(2UL)]
    [InlineData(9UL)]
    public void Shared_pool_copies_are_conserved_all_game(ulong seed)
    {
        var data = TestData.Data;
        var game = new Game(data, seed);
        var bots = game.Players.Select(p => new Bot(p.Id, seed)).ToList();
        foreach (var b in bots) b.PickPatron(game);
        game.StartGame();
        var shopUnits = data.Units.Where(u => u.Category is UnitCategory.God or UnitCategory.Neutral).ToList();

        void Check(string when)
        {
            foreach (var u in shopUnits)
            {
                int inShops = game.Players.Sum(p => p.Shop.Count(s => s == u));
                int owned = game.Players.Sum(p => p.Units.Where(o => o.Def == u).Sum(o => o.Copies));
                int aside = game.Exchange?.Slots.Count(s => s.Unit == u && s.TakenBy < 0) ?? 0;
                int total = game.PoolCount(u.Id) + inShops + owned + aside;
                int copies = u.Faction == null || game.ActiveFactions.Contains(u.Faction) ? data.Economy!.PoolCopies[u.Cost - 1] : 0;
                Assert.True(total == copies, $"{u.Id} at {game.RoundName} ({when}): {total}");
            }
        }

        while (game.Phase == GamePhase.Planning)
        {
            Check("start of planning");
            foreach (var b in bots) b.Plan(game);
            Check("after bots");
            game.EndPlanning();
        }
    }
}
