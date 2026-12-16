using Pantheon.Sim.Combat;
using Pantheon.Sim.Samples;

namespace Pantheon.Sim.Tests;

/// <summary>
/// Fixed seed + fixed boards must produce exactly the stored event log.
/// A failure means combat results changed: either a bug (non-determinism) or an intended rules/data change.
/// For an intended change, regenerate with:  $env:UPDATE_GOLDEN = "1"; dotnet test   (then review the diff).
/// </summary>
public class GoldenReplayTests
{
    [Theory]
    [InlineData(42UL)]
    [InlineData(1337UL)]
    public void Saradomin_vs_Zamorak_matches_golden_log(ulong seed)
    {
        Check($"saradomin_vs_zamorak_seed{seed}.jsonl", SampleBoards.SaradominVsZamorak(seed));
    }

    [Fact]
    public void Bandos_vs_Zaros_matches_golden_log() =>
        Check("bandos_vs_zaros_seed42.jsonl", SampleBoards.BandosVsZaros(TestData.Data, 42));

    private static void Check(string file, CombatSetup setup)
    {
        var path = Path.Combine(TestData.RepoRoot, "sim", "Pantheon.Sim.Tests", "Golden", file);
        var actual = new CombatSim(TestData.Data, setup).Run().ToJsonLines();

        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            return;
        }

        Assert.True(File.Exists(path), $"Golden file missing: {path}. Run with UPDATE_GOLDEN=1 to create it.");
        var expected = File.ReadAllText(path).Replace("\r\n", "\n");
        if (expected == actual) return;

        var e = expected.Split('\n');
        var a = actual.Split('\n');
        int line = 0;
        while (line < Math.Min(e.Length, a.Length) && e[line] == a[line]) line++;
        Assert.Fail($"Event log differs from golden file at line {line + 1}:\n" +
                    $"  expected: {(line < e.Length ? e[line] : "<end>")}\n" +
                    $"  actual:   {(line < a.Length ? a[line] : "<end>")}");
    }
}
