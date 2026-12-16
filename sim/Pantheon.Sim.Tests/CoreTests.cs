using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Tests;

public class JsonTests
{
    [Fact]
    public void Parses_objects_arrays_and_scalars()
    {
        var root = (Dictionary<string, object?>)Json.Parse("{\"a\": [1, -2, true, null, \"x\\n\"], \"b\": {}}")!;
        var a = (List<object?>)root["a"]!;
        Assert.Equal(1L, a[0]);
        Assert.Equal(-2L, a[1]);
        Assert.Equal(true, a[2]);
        Assert.Null(a[3]);
        Assert.Equal("x\n", a[4]);
        Assert.Empty((Dictionary<string, object?>)root["b"]!);
    }

    [Theory]
    [InlineData("{\"hp\": 1.5}")]
    [InlineData("{\"hp\": 1e3}")]
    public void Rejects_non_integer_numbers(string json)
    {
        var ex = Assert.Throws<FormatException>(() => Json.Parse(json));
        Assert.Contains("integers", ex.Message);
    }

    [Fact]
    public void Rejects_duplicate_keys_and_trailing_garbage()
    {
        Assert.Throws<FormatException>(() => Json.Parse("{\"a\":1,\"a\":2}"));
        Assert.Throws<FormatException>(() => Json.Parse("{} x"));
    }
}

public class Pcg32Tests
{
    [Fact]
    public void Same_seed_gives_same_sequence()
    {
        var a = new Pcg32(123);
        var b = new Pcg32(123);
        for (int i = 0; i < 1000; i++) Assert.Equal(a.NextUInt(), b.NextUInt());
    }

    [Fact]
    public void Different_seeds_give_different_sequences()
    {
        var a = new Pcg32(1);
        var b = new Pcg32(2);
        Assert.NotEqual(Enumerable.Range(0, 8).Select(_ => a.NextUInt()), Enumerable.Range(0, 8).Select(_ => b.NextUInt()));
    }

    [Fact]
    public void Matches_the_pcg32_reference_output()
    {
        // Official pcg32 demo values for initstate 42, initseq 54 (first is 0xa15c02b7).
        // If this fails, the RNG changed and every golden replay is invalid.
        var rng = new Pcg32(42, 54);
        var first = Enumerable.Range(0, 4).Select(_ => rng.NextUInt()).ToArray();
        Assert.Equal(new uint[] { 2707161783, 2068313097, 3122475824, 2211639955 }, first);
    }

    [Fact]
    public void NextInt_stays_in_range_and_covers_it()
    {
        var rng = new Pcg32(7);
        var seen = new bool[6];
        for (int i = 0; i < 1000; i++)
        {
            int v = rng.NextInt(6);
            Assert.InRange(v, 0, 5);
            seen[v] = true;
        }
        Assert.All(seen, Assert.True);
    }
}

public class HexTests
{
    [Fact]
    public void Neighbours_are_distance_one()
    {
        foreach (var h in new[] { new Hex(3, 3), new Hex(3, 4), new Hex(0, 0), new Hex(6, 7) })
            for (int d = 0; d < 6; d++)
                Assert.Equal(1, Hex.Distance(h, h.Neighbor(d)));
    }

    [Fact]
    public void Distance_is_symmetric_and_zero_on_self()
    {
        for (int c1 = 0; c1 < 7; c1++)
        for (int r1 = 0; r1 < 8; r1++)
        for (int c2 = 0; c2 < 7; c2++)
        for (int r2 = 0; r2 < 8; r2++)
        {
            var a = new Hex(c1, r1);
            var b = new Hex(c2, r2);
            Assert.Equal(Hex.Distance(a, b), Hex.Distance(b, a));
            if (a == b) Assert.Equal(0, Hex.Distance(a, b));
        }
    }

    [Fact]
    public void Straight_line_along_a_row()
    {
        Assert.Equal(6, Hex.Distance(new Hex(0, 2), new Hex(6, 2)));
        Assert.Equal(7, Hex.Distance(new Hex(3, 0), new Hex(3, 7)));
    }

    [Fact]
    public void Pathfinding_walks_around_blockers()
    {
        var board = new Board<object>();
        var wall = new object();
        // Wall across row 2 except column 6.
        for (int c = 0; c < 6; c++) board.Set(new Hex(c, 2), wall);
        var start = new Hex(0, 0);
        var target = new Hex(0, 4);
        var pos = start;
        int steps = 0;
        while (Hex.Distance(pos, target) > 1 && steps < 30)
        {
            var next = board.FirstStepToward(pos, target, 1);
            Assert.NotNull(next);
            Assert.Equal(1, Hex.Distance(pos, next!.Value));
            Assert.True(board.IsFree(next.Value));
            pos = next.Value;
            steps++;
        }
        Assert.True(Hex.Distance(pos, target) <= 1);
        Assert.True(steps > 4, "should have detoured around the wall");
    }

    [Fact]
    public void No_path_returns_null()
    {
        var board = new Board<object>();
        var wall = new object();
        for (int c = 0; c < 7; c++) board.Set(new Hex(c, 3), wall);
        Assert.Null(board.FirstStepToward(new Hex(0, 0), new Hex(0, 6), 1));
    }
}

public class PmTests
{
    [Fact]
    public void Per_mille_math()
    {
        Assert.Equal(500, Pm.Of(1000, 500));
        Assert.Equal(1250, Pm.Boost(1000, 250));
        Assert.Equal(2_000_000_000, Pm.Of(2_000_000_000, 1000)); // no overflow
    }
}
