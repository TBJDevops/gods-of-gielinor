using Pantheon.Sim.Data;

namespace Pantheon.Sim.Tests;

/// <summary>Loads the real /data folder once for all tests.</summary>
public static class TestData
{
    private static readonly Lazy<GameData> Loaded = new(() => GameData.LoadFromDirectory(DataDir));

    public static string DataDir => GameData.FindDataDirectory(AppContext.BaseDirectory);
    public static string RepoRoot => Directory.GetParent(DataDir)!.FullName;
    public static GameData Data => Loaded.Value;
}
