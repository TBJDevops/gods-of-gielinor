using Pantheon.Sim.Abilities;
using Pantheon.Sim.Data;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Tests;

public class DataTests
{
    [Fact]
    public void Real_data_is_valid()
    {
        var errors = TestData.Data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void Economy_and_pve_are_loaded()
    {
        Assert.NotNull(TestData.Data.Economy);
        Assert.NotNull(TestData.Data.Pve);
        Assert.Equal(9, TestData.Data.Economy!.ShopOddsPct.Length);
        Assert.All(TestData.Data.Pve!.ForRound("1-1"), v => Assert.Equal(2, v.Units.Count));
        Assert.Same(TestData.Data.Pve.Late, TestData.Data.Pve.ForRound("9-6"));
    }

    [Fact]
    public void Tier_counts_breakpoints_reached()
    {
        var t = TestData.Data.Trait("holy_light"); // 2 / 4 / 6
        Assert.Equal(0, t.TierFor(1));
        Assert.Equal(1, t.TierFor(2));
        Assert.Equal(1, t.TierFor(3));
        Assert.Equal(2, t.TierFor(4));
        Assert.Equal(3, t.TierFor(6));
        Assert.Equal(3, t.TierFor(9));
    }

    [Fact]
    public void Validation_catches_broken_units()
    {
        var data = new GameData();
        data.AddTraitsJson(File.ReadAllText(Path.Combine(TestData.DataDir, "traits.json")), "traits.json");
        data.AddUnitsJson("""
            { "units": [ {
              "id": "bad_unit", "name": "Bad", "cost": 9,
              "domains": ["holy_light"], "classes": ["not_a_class"], "kin": "holy_light",
              "attack_style": "slash", "stats": { "hp": 100, "ad": 10, "as": 600, "armor": 0, "mr": 0, "windup": 5, "range": 1, "mana_start": 90, "mana_max": 50 },
              "ability": { "id": "no_such_ability", "values": { "damage": [1, 2] } }
            } ] }
            """, "test");
        var errors = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
        Assert.Contains(errors, e => e.Contains("cost must be 1-5"));
        Assert.Contains(errors, e => e.Contains("unknown trait 'not_a_class'"));
        Assert.Contains(errors, e => e.Contains("'holy_light' is not a kin"));
        Assert.Contains(errors, e => e.Contains("mana_start"));
        Assert.Contains(errors, e => e.Contains("'no_such_ability' is not registered"));
        Assert.Contains(errors, e => e.Contains("needs 1 or 3 entries"));
    }

    [Fact]
    public void Texts_show_the_numbers_from_the_data()
    {
        var v = new ValueTable();
        v.Set("damage", new[] { 160, 240, 360 });
        v.Set("slow_pm", new[] { 125 });
        v.Set("duration", new[] { 50, 60, 70 });
        const string text = "Deals {damage} damage and slows by {slow_pm%} for {duration s}.";
        Assert.Equal("Deals 240 damage and slows by 12.5% for 3 s.", Describe.Fill(text, v, 1));
        Assert.Equal("Deals 160/240/360 damage and slows by 12.5% for 2.5/3/3.5 s.", Describe.Fill(text, v, -1));
        Assert.Null(Describe.Check(text, v));
        Assert.NotNull(Describe.Check("{nope}", v));
    }
}
