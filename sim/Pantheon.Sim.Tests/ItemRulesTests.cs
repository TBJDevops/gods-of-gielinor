using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Tests;

/// <summary>Inventory, combining, merging, loot, the Grand Exchange, favors, the shop lock and the fight report.</summary>
public class ItemRulesTests
{
    private static readonly GameData Data = TestData.Data;
    private static ItemDef Item(string id) => Data.Items.Get(id);
    private static List<string> Ids(IEnumerable<ItemDef> items) => items.Select(i => i.Id).ToList();

    private static Game NewGame(ulong seed = 1, int players = 2)
    {
        var g = new Game(Data, seed, players);
        foreach (var p in g.Players) g.PickPatron(p.Id, "saradomin");
        g.StartGame();
        return g;
    }

    private static OwnedUnit Give(Player p, string id, params string[] items)
    {
        var u = new OwnedUnit(1000 + p.Units.Count, Data.Unit(id)) { BenchSlot = Enumerable.Range(0, 9).First(i => p.Units.All(x => x.OnBoard || x.BenchSlot != i)) };
        u.Items.AddRange(items.Select(Item));
        p.Units.Add(u);
        return u;
    }

    private static void SkipTo(Game g, string round)
    {
        while (g.Phase == GamePhase.Planning && g.RoundName != round)
        {
            foreach (var p in g.Players) p.Hp = 100; // nobody drops out on the way
            g.EndPlanning();
        }
        Assert.Equal(round, g.RoundName);
    }

    // ---------------- Equipping ----------------

    [Fact]
    public void Components_combine_in_the_inventory_and_on_a_unit()
    {
        var g = NewGame();
        var p = g.Players[0];
        var u = Give(p, "saradomin_knight");
        p.Inventory.AddRange(new[] { "shark", "dragon_dagger", "bow_string", "abyssal_whip" }.Select(Item));
        Assert.Equal(ActionError.InvalidSlot, g.Combine(0, 1, 1));
        Assert.Equal(ActionError.NotCombinable, g.Combine(0, 0, 3));
        Assert.Equal(ActionError.None, g.Combine(0, 2, 1));
        Assert.Equal(new List<string> { "shark", "abyssal_whip", "abyssal_whip" }, Ids(p.Inventory));

        p.Inventory.Add(Item("shark"));
        Assert.Equal(ActionError.None, g.Equip(0, 0, u.InstanceId));
        Assert.Equal(new List<string> { "shark" }, Ids(u.Items));
        Assert.Equal(ActionError.None, g.Equip(0, 2, u.InstanceId));
        Assert.Equal(new List<string> { "saradomin_brew" }, Ids(u.Items)); // at once
    }

    [Fact]
    public void A_unit_holds_three_items_but_a_component_can_still_complete_the_last()
    {
        var g = NewGame();
        var p = g.Players[0];
        var u = Give(p, "saradomin_knight", "abyssal_whip", "abyssal_whip", "shark");
        p.Inventory.AddRange(new[] { "twisted_bow", "shark" }.Select(Item));
        Assert.Equal(ActionError.ItemSlotsFull, g.Equip(0, 0, u.InstanceId));
        Assert.Equal(ActionError.None, g.Equip(0, 1, u.InstanceId));
        Assert.Equal("saradomin_brew", u.Items[2].Id);
        Assert.Equal(ActionError.UnknownUnit, g.Equip(0, 0, 5));
        Assert.Equal(ActionError.InvalidSlot, g.Equip(0, 7, u.InstanceId));
    }

    [Fact]
    public void A_symbol_needs_a_unit_without_that_domain()
    {
        var g = NewGame();
        var p = g.Players[0];
        var saradominist = Give(p, "saradomin_knight");
        var other = Give(p, "thief");
        p.Inventory.AddRange(new[] { "symbol_of_saradomin", "symbol_of_saradomin" }.Select(Item));
        Assert.Equal(ActionError.AlreadyHasDomain, g.Equip(0, 0, saradominist.InstanceId));
        Assert.Equal(ActionError.None, g.Equip(0, 0, other.InstanceId));
        Assert.Equal(ActionError.AlreadyHasDomain, g.Equip(0, 0, other.InstanceId)); // and not twice
        Assert.Equal(2, p.TraitCount(p.Units, "holy_light"));
    }

    [Fact]
    public void Fielded_units_cant_be_given_items_while_a_fight_is_shown()
    {
        var g = NewGame();
        var p = g.Players[0];
        var fielded = Give(p, "saradomin_knight");
        var benched = Give(p, "thief");
        g.PlaceOnBoard(0, fielded.InstanceId, 3, 0);
        p.Inventory.AddRange(new[] { "shark", "shark", "grimy_herb_sack" }.Select(Item));
        g.BoardLocked = true;
        Assert.Equal(ActionError.UnitIsFighting, g.Equip(0, 0, fielded.InstanceId));
        Assert.Equal(ActionError.UnitIsFighting, g.UseSack(0, fielded.InstanceId));
        Assert.Equal(ActionError.None, g.Equip(0, 0, benched.InstanceId));
        g.BoardLocked = false;
        Assert.Equal(ActionError.None, g.Equip(0, 0, fielded.InstanceId));
    }

    [Fact]
    public void A_herb_sack_takes_everything_off_and_is_used_up()
    {
        var g = NewGame();
        var p = g.Players[0];
        var u = Give(p, "thief", "abyssal_whip", "shark");
        Assert.Equal(ActionError.NoSack, g.UseSack(0, u.InstanceId));
        p.Inventory.Add(Item("grimy_herb_sack"));
        Assert.Equal(ActionError.NothingToTakeOff, g.UseSack(0, Give(p, "druid").InstanceId));
        Assert.Equal(ActionError.None, g.Equip(0, 0, u.InstanceId)); // dropping it on the unit is the same thing
        Assert.Empty(u.Items);
        Assert.Equal(new List<string> { "abyssal_whip", "shark" }, Ids(p.Inventory));

        u.Items.AddRange(new[] { "abyssal_whip", "shark" }.Select(Item));
        p.Inventory.Clear();
        for (int i = 0; i < 9; i++) p.Inventory.Add(Item("shark"));
        p.Inventory.Add(Item("grimy_herb_sack"));
        Assert.Equal(ActionError.InventoryFull, g.UseSack(0, u.InstanceId));
    }

    [Fact]
    public void Selling_returns_the_items_even_to_a_full_inventory()
    {
        var g = NewGame();
        var p = g.Players[0];
        var u = Give(p, "saradomin_knight", "abyssal_whip", "shark");
        for (int i = 0; i < 10; i++) p.Inventory.Add(Item("shark"));
        Assert.Equal(ActionError.None, g.Sell(0, u.InstanceId));
        Assert.Equal(12, p.Inventory.Count);
        Assert.Equal("abyssal_whip", p.Inventory[10].Id);
    }

    [Fact]
    public void Merging_moves_items_to_the_new_unit_and_the_rest_to_the_inventory()
    {
        var g = NewGame();
        var p = g.Players[0];
        Give(p, "saradomin_knight", "abyssal_whip", "shark");
        Give(p, "saradomin_knight", "twisted_bow", "shark");
        p.Shop[0] = Data.Unit("saradomin_knight");
        p.Gold = 10;
        Assert.Equal(ActionError.None, g.Buy(0, 0));
        var merged = Assert.Single(p.Units);
        Assert.Equal(2, merged.Star);
        // Two loose components don't combine by themselves: the player decides.
        Assert.Equal(new List<string> { "abyssal_whip", "shark", "twisted_bow" }, Ids(merged.Items));
        Assert.Equal(new List<string> { "shark" }, Ids(p.Inventory));
    }

    [Fact]
    public void Items_go_into_the_fight_with_their_unit()
    {
        var g = NewGame();
        var p = g.Players[0];
        var u = Give(p, "saradomin_knight", "abyssal_whip");
        g.PlaceOnBoard(0, u.InstanceId, 3, 0);
        var fight = g.EndPlanning().Fights.Single(f => f.PlayerA == 0);
        Assert.Contains(fight.Result!.Events, e => e.Type == "spawn" && e.Unit == "saradomin_knight" && e.Items!.Single() == "abyssal_whip");
    }

    // ---------------- Loot and the Grand Exchange ----------------

    [Fact]
    public void Monster_rounds_give_everyone_the_same_number_of_items()
    {
        var g = NewGame(players: 8);
        foreach (var round in new[] { "1-1", "1-2", "1-3", "2-6", "4-6" })
        {
            SkipTo(g, round);
            var loot = g.EndPlanning().Loot;
            Assert.Equal(8, loot.Count);
            Assert.Single(loot.Select(l => (l.Items.Count, l.Gold, l.Unit != null)).Distinct());
            Assert.True(loot[0].Items.Count >= Data.Loot.ForRound(round)!.Components);
        }
        // Won or lost, with nothing on the board: at least two full items' worth by now, from loot alone.
        Assert.All(g.Players, p => Assert.True(p.Inventory.Count(i => i.Kind == ItemKind.Component) >= 4));
    }

    [Fact]
    public void A_boss_leaves_more_to_whoever_slays_it()
    {
        var g = NewGame(players: 2);
        SkipTo(g, "5-6");
        Assert.NotNull(g.Monsters!.Boss);
        var (a, b) = (g.Players[0], g.Players[1]);
        a.Hp = b.Hp = 100;
        a.Units.Clear(); // loses
        b.Units.Clear();
        b.Level = 9;
        for (int i = 0; i < 9; i++) b.Units.Add(new OwnedUnit(9000 + i, Data.Unit("general_graardor")) { Star = 3, OnBoard = true, Col = i % 7, Row = i / 7 });
        int held = a.Inventory.Count;
        var drop = Data.Loot.ForRound("5-6")!;
        var record = g.Fight();

        Assert.Equal(g.Monsters.Boss, record.Boss);
        var (lost, won) = (record.Loot.Single(l => l.PlayerId == 0), record.Loot.Single(l => l.PlayerId == 1));
        Assert.False(lost.Slain);
        Assert.True(won.Slain);
        Assert.Equal((drop.Components, drop.Gold), (lost.Items.Count, lost.Gold));
        Assert.Equal((drop.Components + drop.Slain!.Components, drop.Gold + drop.Slain.Gold), (won.Items.Count, won.Gold));
        Assert.All(record.Loot, l => Assert.InRange(l.Units.Single().Cost, drop.UnitMinCost, drop.UnitMaxCost));
        Assert.Equal(held + drop.Components, a.Inventory.Count);
        Assert.Equal(drop.Choose, a.ItemOffers.Single().Count); // to choose when planning begins
        g.NextRound();
        Assert.Equal("6-1", g.RoundName);
        Assert.Null(g.Monsters);
        Assert.Equal(ActionError.None, g.PickItem(0, a.ItemOffers[0][1].Id));
    }

    [Fact]
    public void A_boss_is_as_strong_as_the_data_says()
    {
        var def = Data.Unit("cerberus");
        int Hp(int pm) { var p = new Placement("cerberus", 2, 3, 0); p.Strengthen(def, pm, 1000); return p.Bonuses.Where(b => b.Kind == StatKind.MaxHp).Sum(b => b.Value); }
        Assert.Equal(0, Hp(1000));
        Assert.Equal(def.Stats.Hp * CombatRules.StarMultiplierPm[1] / 1000 * 2, Hp(3000));
    }

    [Fact]
    public void Components_come_from_a_bag_so_luck_evens_out()
    {
        var g = NewGame();
        var p = g.Players[0];
        p.ComponentBag.Clear();
        var drawn = Enumerable.Range(0, 16).Select(_ => g.DrawComponent(p).Id).ToList();
        Assert.All(drawn.GroupBy(x => x), x => Assert.Equal(2, x.Count()));
    }

    [Fact]
    public void Exchange_goes_from_the_least_healthy_to_the_healthiest()
    {
        var g = NewGame(players: 8);
        SkipTo(g, "2-3");
        for (int i = 0; i < 8; i++) g.Players[i].Hp = 1000 - i * 10;
        g.EndPlanning();
        var ex = g.Exchange!;
        Assert.Equal(9, ex.Slots.Count);
        Assert.All(ex.Slots, s => Assert.Equal(ItemKind.Component, s.Item.Kind));
        Assert.Equal(8, ex.Slots.Select(s => s.Item.Id).Distinct().Count());
        Assert.Equal(new[] { 7, 6, 5, 4, 3, 2, 1, 0 }, ex.Groups.SelectMany(x => x));

        Assert.Equal(ActionError.NotYourTurn, g.PickExchange(0, 0));
        int before = g.Players[7].Inventory.Count;
        Assert.Equal(ActionError.None, g.PickExchange(7, 3));
        Assert.Equal(before + 1, g.Players[7].Inventory.Count);
        Assert.Equal(ActionError.AlreadyChosen, g.PickExchange(7, 4));
        Assert.Equal(ActionError.AlreadyTaken, g.PickExchange(6, 3));
        Assert.Equal(ActionError.InvalidSlot, g.PickExchange(6, 9));
        Assert.Equal(ActionError.None, g.PickExchange(6, 0));
        Assert.Equal(1, ex.Turn); // both have picked: the next two
        g.EndExchangeTurn();
        Assert.Equal(2, ex.Turn);
        g.EndPlanning(); // whoever is left gets something
        Assert.Null(g.Exchange);
        Assert.Equal(8, ex.Slots.Count(s => s.TakenBy >= 0));
        Assert.Equal(8, ex.Slots.Where(s => s.TakenBy >= 0).Select(s => s.TakenBy).Distinct().Count());
    }

    [Fact]
    public void Exchange_offers_finished_items_later_on()
    {
        var g = NewGame();
        SkipTo(g, "4-4");
        Assert.All(g.Exchange!.Slots, s => Assert.Equal(ItemKind.Combined, s.Item.Kind));
    }

    [Fact]
    public void By_the_end_of_stage_3_bots_have_four_or_five_items_and_by_stage_5_six_or_seven()
    {
        var atThree = new List<int>();
        var atFive = new List<int>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var game = new Game(Data, seed);
            var bots = game.Players.Select(p => new Bot(p.Id, seed)).ToList();
            foreach (var b in bots) b.PickPatron(game);
            game.StartGame();
            while (game.Phase == GamePhase.Planning)
            {
                while (game.Exchange != null) foreach (int id in game.Exchange.Waiting) bots[id].PickFromExchange(game);
                // Halves, so that loose components count as half an item.
                int Halves(Player p) => p.Inventory.Concat(p.Units.SelectMany(u => u.Items)).Sum(i => i.Kind == ItemKind.Component ? 1 : i.Kind == ItemKind.Sack ? 0 : 2);
                if (game.RoundName == "4-1") atThree.AddRange(game.AlivePlayers.Select(Halves));
                if (game.RoundName == "5-6") atFive.AddRange(game.AlivePlayers.Select(Halves));
                foreach (var b in bots) b.Plan(game);
                game.EndPlanning();
            }
        }
        Assert.InRange(atThree.Average() / 2, 3.5, 5.2);
        Assert.InRange(atFive.Average() / 2, 5.5, 8.0);
        Assert.True(atThree.Min() >= 5); // nobody is left without
    }

    // ---------------- Favors ----------------

    [Fact]
    public void Everyone_is_offered_three_favors_of_the_same_tier_and_may_reroll_once()
    {
        var g = NewGame(players: 8);
        SkipTo(g, "2-2");
        Assert.All(g.Players, p => Assert.Equal(3, p.FavorOffer.Count));
        Assert.Single(g.Players.SelectMany(p => p.FavorOffer).Select(f => f.Tier).Distinct());
        var p = g.Players[0];
        var first = p.FavorOffer.ToList();
        Assert.Equal(ActionError.NotOffered, g.PickFavor(0, "nothing"));
        Assert.Equal(ActionError.None, g.RerollFavors(0));
        Assert.Empty(first.Intersect(p.FavorOffer));
        Assert.Equal(first[0].Tier, p.FavorOffer[0].Tier);
        Assert.Equal(ActionError.NoRerollLeft, g.RerollFavors(0));
        var pick = p.FavorOffer[1];
        Assert.Equal(ActionError.None, g.PickFavor(0, pick.Id));
        Assert.Same(pick, Assert.Single(p.Favors).Def);
        Assert.Equal(ActionError.NotOffered, g.RerollFavors(0));
        g.EndPlanning(); // the others get the first one offered
        Assert.All(g.Players, x => Assert.Single(x.Favors));
    }

    [Fact]
    public void Nobody_is_offered_something_they_cant_use_or_already_have()
    {
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var g = NewGame(seed, 8);
            foreach (var round in new[] { "2-2", "3-2", "4-2" })
            {
                SkipTo(g, round);
                foreach (var p in g.Players)
                {
                    Assert.Equal(3, p.FavorOffer.Count);
                    Assert.All(p.FavorOffer, f => Assert.True(FavorRegistry.Get(f.Effect).CanUse(g, p, f)));
                    Assert.Empty(p.FavorOffer.Intersect(p.Favors.Select(o => o.Def)));
                    Assert.Equal(3, p.FavorOffer.Select(f => f.Effect).Distinct().Count());
                }
            }
        }
    }

    /// <summary>A player with a champion at the start of stage 2, offered exactly one favor.</summary>
    private static (Game g, Player p) WithFavor(string id)
    {
        var g = NewGame();
        SkipTo(g, "2-3");
        var p = g.Players[0];
        p.Favors.Clear();
        p.ItemOffers.Clear();
        p.Inventory.Clear();
        (p.FreeRerolls, p.ExtraInterest, p.ExtraBoardSlots, p.ExtraHeroItemSlots, p.GodPowerTier, p.GodPowerCount) = (0, 0, 0, 0, 1, 1);
        p.FavorOffer.Add(Data.Favors.Get(id));
        int gold = p.Gold;
        Assert.Equal(ActionError.None, g.PickFavor(0, id));
        return (g, p);
    }

    private static Placement PlaceOf(Game g, Player p, string unit) =>
        g.SetupFor(p).Teams[0].First(x => x.UnitId == unit);

    private static int Bonus(Game g, Player p, string unit, StatKind kind) => PlaceOf(g, p, unit).Bonuses.Where(b => b.Kind == kind).Sum(b => b.Value);

    [Fact]
    public void Money_and_xp_favors()
    {
        var g = NewGame();
        SkipTo(g, "2-3");
        var p = g.Players[0];
        int V(string id, string key) => Data.Favors.Get(id).V(key);
        void Pick(string id) { p.FavorOffer.Clear(); p.FavorOffer.Add(Data.Favors.Get(id)); Assert.Equal(ActionError.None, g.PickFavor(0, id)); }

        int gold = p.Gold;
        Pick("coin_pouch");
        Assert.Equal(gold + V("coin_pouch", "gold"), p.Gold);

        Pick("bank_interest");
        p.Gold = 200;
        Assert.Equal(g.Econ.InterestMax + V("bank_interest", "interest"), g.Interest(p));

        p.FreeRerolls = 0;
        Pick("stocked_shop");
        Assert.Equal(V("stocked_shop", "rerolls"), p.FreeRerolls);
        gold = p.Gold = 0;
        Assert.Equal(ActionError.None, g.Reroll(0));
        Assert.Equal(V("stocked_shop", "rerolls") - 1, p.FreeRerolls);
        p.FreeRerolls = 0;
        Assert.Equal(ActionError.NotEnoughGold, g.Reroll(0));

        int level = p.Level;
        Pick("student_of_war");
        Assert.True(p.Level > level);

        int renown = p.Renown;
        Pick("double_slayer_points");
        Assert.Equal(renown + V("double_slayer_points", "renown"), p.Renown);

        int slots = p.BoardSlots;
        Pick("extra_slot");
        Assert.Equal(slots + 1, p.BoardSlots);
    }

    [Fact]
    public void Rune_pack_gives_a_component_now_and_one_next_stage()
    {
        var (g, p) = WithFavor("rune_pack");
        Assert.Single(p.Inventory);
        var pack = p.Favors.Single();
        Assert.Equal(0, pack.Count);
        g.EndPlanning();
        Assert.Equal(0, pack.Count);
        SkipTo(g, "3-1");
        Assert.Equal(1, pack.Count);
        SkipTo(g, "4-1");
        Assert.Equal(1, pack.Count);
    }

    [Fact]
    public void Item_favors_let_you_choose()
    {
        var (g, p) = WithFavor("master_smith");
        var choice = Assert.Single(p.ItemOffers);
        Assert.Equal(4, choice.Select(i => i.Id).Distinct().Count());
        Assert.Equal(ActionError.NotOffered, g.PickItem(0, "shark"));
        Assert.Equal(ActionError.None, g.PickItem(0, choice[2].Id));
        Assert.Same(choice[2], Assert.Single(p.Inventory));
        Assert.Equal(ActionError.NotOffered, g.PickItem(0, choice[2].Id));

        (g, p) = WithFavor("god_symbol");
        Assert.All(p.ItemOffers.Single(), i => Assert.Equal(ItemKind.Symbol, i.Kind));
        g.EndPlanning(); // didn't choose: gets the first
        Assert.Contains(p.Inventory, i => i.Kind == ItemKind.Symbol);

        (g, p) = WithFavor("full_set");
        Assert.Equal(3, p.Inventory.Count(i => i.Kind == ItemKind.Component));
        Assert.Contains(p.Inventory, i => i.Kind == ItemKind.Sack);
    }

    [Fact]
    public void Heroic_gives_the_champion_a_fourth_slot()
    {
        var (g, p) = WithFavor("heroic");
        Assert.Equal(4, g.ItemSlots(p, p.Hero!));
        Assert.Equal(3, g.ItemSlots(p, Give(p, "thief")));
        Assert.Equal(Data.Favors.Get("heroic").V("hp") + p.HeroBonusHp, Bonus(g, p, p.Hero!.Def.Id, StatKind.MaxHp));
    }

    [Fact]
    public void Team_favors_strengthen_the_right_units()
    {
        void Field(Player p, string id, int col, int row) { var u = Give(p, id); u.OnBoard = true; u.BenchSlot = -1; u.Col = col; u.Row = row; }
        (Game, Player) Board(string favor)
        {
            var (g, p) = WithFavor(favor);
            Field(p, "thief", 0, 0);
            Field(p, "azzanadra", 0, 3);
            Field(p, "moss_giant", 1, 1);
            return (g, p);
        }
        var f = Data.Favors;
        var (g, p) = Board("front_line");
        Assert.Equal(f.Get("front_line").V("armor"), Bonus(g, p, "thief", StatKind.Armor));
        Assert.Equal(0, Bonus(g, p, "azzanadra", StatKind.Armor));
        (g, p) = Board("back_line");
        Assert.Equal(0, Bonus(g, p, "thief", StatKind.AttackSpeedPm));
        Assert.Equal(f.Get("back_line").V("attack_speed_pm"), Bonus(g, p, "azzanadra", StatKind.AttackSpeedPm));
        (g, p) = Board("small_but_quick");
        Assert.Equal(f.Get("small_but_quick").V("attack_speed_pm"), Bonus(g, p, "thief", StatKind.AttackSpeedPm));
        Assert.Equal(0, Bonus(g, p, "azzanadra", StatKind.AttackSpeedPm));
        (g, p) = Board("heavy_hitters");
        Assert.Equal(f.Get("heavy_hitters").V("damage_pm"), Bonus(g, p, "moss_giant", StatKind.DamageAmpPm));
        Assert.Equal(0, Bonus(g, p, "thief", StatKind.DamageAmpPm));
        Assert.Equal(600, f.Get("heavy_hitters").V("slow_pm")); // the text says 0.6
        (g, p) = Board("elite_guard");
        Assert.Equal(f.Get("elite_guard").V("hp"), Bonus(g, p, "azzanadra", StatKind.MaxHp));
        Assert.Equal(0, Bonus(g, p, "thief", StatKind.MaxHp));
        (g, p) = Board("loyal_band");
        Assert.Equal(f.Get("loyal_band").V("hp") + p.HeroBonusHp, Bonus(g, p, p.Hero!.Def.Id, StatKind.MaxHp));
        Assert.Equal(0, Bonus(g, p, "thief", StatKind.MaxHp));
    }

    [Fact]
    public void A_drill_makes_a_class_count_one_higher()
    {
        var (g, p) = WithFavor("drill_mage");
        foreach (var id in new[] { "armadyl_mage", "mercenary_mage" }) { var u = Give(p, id); u.OnBoard = true; u.BenchSlot = -1; u.Col = p.Units.Count % 7; u.Row = 3; }
        int units = p.Board.Where(u => u.HasTrait("mage")).Select(u => u.Def).Distinct().Count();
        Assert.Equal(units + 1, p.TraitCount(p.Board, "mage"));
        Assert.Equal(1, g.SetupFor(p).TraitBonus[0]["mage"]);
        var r = new CombatSim(Data, g.SetupFor(p).Add(1, "thief", 1, 3, 0)).Run();
        Assert.Equal(units + 1, r.Events.Single(e => e.Type == "trait_active" && e.Team == 0 && e.Trait == "mage").Count);
        p.Units.RemoveAll(u => u.HasTrait("mage"));
        Assert.Equal(0, p.TraitCount(p.Board, "mage")); // nothing to drill
    }

    [Theory]
    [InlineData("saradomin")]
    [InlineData("zamorak")]
    [InlineData("bandos")]
    [InlineData("zaros")]
    [InlineData("armadyl")]
    public void Whisper_and_wrath_strengthen_every_gods_power(string god)
    {
        var def = Data.God(god)!;
        Assert.NotEqual(Describe.Power(def), Describe.Power(def, 2));
        CombatResult Run(ulong seed, int tier, int times)
        {
            var setup = new CombatSetup(seed).Team(0, "saradomin_knight", "barbarian", "cyclops", "thief").Team(1, "gargoyle", "zaros_warrior", "hobgoblin", "bloodveld");
            for (int i = 0; i < times; i++) setup.AddEffect(0, new EffectRef(god, def.Values, tier));
            return new CombatSim(Data, setup).Run();
        }
        int Seen(CombatResult r) => god switch
        {
            "saradomin" => r.Events.Where(e => e.Type == "damage" && e.Ability == god).Sum(e => e.Amount!.Value),
            "zamorak" => r.Events.Where(e => e.Type == "attack").Max(e => e.Tick) * -1,
            "bandos" => r.Events.Where(e => e.Type == "shield" && e.Status == god).Sum(e => e.Amount!.Value),
            "zaros" => r.Events.Where(e => e.Type == "spawn" && e.Kind == "shade").Sum(e => e.Amount!.Value),
            _ => r.Events.Count(e => e.Type == "damage" && e.Amount == 0),
        };
        // Over several fights: in a single one, hitting faster can also make it last longer.
        int Total(int tier, int times) => Enumerable.Range(1, 20).Sum(seed => Seen(Run((ulong)seed, tier, times)));
        Assert.True(Total(2, 1) > Total(1, 1), "whisper");
        Assert.True(Total(1, 2) > Total(1, 1), "wrath");
    }

    [Fact]
    public void Fight_favors_heal()
    {
        CombatResult Run(string id)
        {
            var setup = new CombatSetup(5).Team(0, "saradomin_knight", "druid", "cyclops", "thief").Team(1, "gargoyle", "zaros_warrior", "hobgoblin", "bloodveld");
            setup.AddEffect(0, new EffectRef(id, Data.Favors.Get(id).Values));
            return new CombatSim(Data, setup).Run();
        }
        var wind = Run("second_wind");
        Assert.Single(wind.Events, e => e.Type == "trait_proc" && e.Trait == "second_wind"); // once
        Assert.Single(wind.Events.Where(e => e.Type == "heal" && e.Ability == "second_wind").Select(e => e.Tick).Distinct());
        Assert.Contains(Run("prayer_group").Events, e => e.Type == "heal" && e.Ability == "prayer_group");
    }

    [Fact]
    public void Blood_money_and_iron_rations_pay_after_fights()
    {
        var (g, p) = WithFavor("blood_money");
        p.Favors.Add(new OwnedFavor(Data.Favors.Get("iron_rations"), 2));
        p.HeroBonusHp = 100000;
        p.HeroBonusAttackDamage = 1000;
        var enemy = g.Players[1];
        foreach (var id in new[] { "thief", "druid", "barbarian" }) { var u = Give(enemy, id); u.OnBoard = true; u.BenchSlot = -1; u.Col = enemy.Units.Count; u.Row = 2; }
        int hp = p.Hp;
        var r = g.EndPlanning().Fights.Single();
        Assert.Equal(0, r.Winner);
        Assert.Equal(hp + Data.Favors.Get("iron_rations").V("hp"), p.Hp);
        int kills = r.Result!.KillsBy(r.PlayerA == 0 ? r.TeamOfA : 1 - r.TeamOfA);
        Assert.True(kills > 0);
        Assert.Equal(kills % Data.Favors.Get("blood_money").V("kills"), p.Favors[0].Count);
    }

    [Fact]
    public void Three_of_a_kind_gives_a_two_star_unit_from_your_own_shop_pools()
    {
        var (g, p) = WithFavor("three_of_a_kind");
        var u = Assert.Single(p.Units, x => x.Star == 2 && !x.IsHero);
        Assert.Equal(3, u.Def.Cost);
        if (u.Def.Category != UnitCategory.Follower)
            Assert.Equal(Data.Economy!.PoolCopies[2] - 3, g.PoolCount(u.Def.Id) + g.Players.Sum(x => x.Shop.Count(s => s == u.Def)) + g.Players.Sum(x => x.Units.Where(o => o != u && o.Def == u.Def).Sum(o => o.Copies)));
    }

    // ---------------- Shop lock and report ----------------

    [Fact]
    public void A_locked_shop_stays_for_one_round_and_bought_slots_refill()
    {
        var g = NewGame();
        var p = g.Players[0];
        p.Gold = 50;
        g.Buy(0, 2);
        var kept = p.Shop.ToList();
        Assert.Equal(ActionError.None, g.LockShop(0, true));
        g.EndPlanning();
        Assert.False(p.ShopLocked);
        for (int i = 0; i < p.Shop.Length; i++)
            if (i == 2) Assert.NotNull(p.Shop[i]); else Assert.Same(kept[i], p.Shop[i]);
        var now = p.Shop.ToList();
        g.EndPlanning();
        Assert.NotEqual(now, p.Shop);
    }

    [Fact]
    public void Report_adds_up_the_fight()
    {
        var r = new CombatSim(Data, Pantheon.Sim.Samples.SampleBoards.SaradominVsZamorak(42)).Run();
        var rows = FightReport.Of(r);
        Assert.Equal(r.Units.Count, rows.Count);
        Assert.Equal(r.Events.Where(e => e.Type == "damage").Sum(e => e.Amount!.Value), rows.Sum(x => x.Taken));
        Assert.Equal(r.Events.Where(e => e.Type == "damage" && e.Src != null).Sum(e => e.Amount!.Value), rows.Sum(x => x.Dealt));
        Assert.Equal(r.Events.Where(e => e.Type == "heal" && e.Src != null).Sum(e => e.Amount!.Value), rows.Sum(x => x.Healed));
        Assert.All(rows, x => Assert.True(x.Shielded <= x.Taken));
        Assert.Contains(rows, x => x.Magic > 0);
    }
}
