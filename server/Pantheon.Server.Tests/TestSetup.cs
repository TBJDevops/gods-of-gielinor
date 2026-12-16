using System.Net;
using System.Net.Sockets;
using Microsoft.Data.Sqlite;
using Pantheon.Common;
using Pantheon.Platform;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>A clock the test moves by hand.</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>A folder that is gone after the test.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("pantheon-test-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(Path, true); } catch (IOException) { }
    }
}

public static class Setup
{
    public static readonly string DataDir = GameData.FindDataDirectory(AppContext.BaseDirectory);
    public static readonly Catalog Catalog = Catalog.Load(DataDir);
    public static readonly PlayerLook Look = new("imp", "bronze", "stone", "adventurer");

    public static Store NewStore(TempDir dir, TimeProvider? clock = null, Catalog? catalog = null) =>
        new(dir.File("platform.db"), catalog ?? Catalog, clock ?? TimeProvider.System, TimeSpan.FromDays(400), new byte[32]);

    /// <summary>A port nothing listens on right now.</summary>
    public static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Puts accounts in a match and reports a result for it: the way points are made.</summary>
    public static MatchResult PlayMatch(Store store, string match, params (string account, int placement, int points, bool stayed)[] players)
    {
        store.CreateMatch(match, players.Select((p, i) => new MatchSeat(i, p.account, "x", Look, "duel_arena")));
        return new MatchResult(match, players.Select((p, i) => new SeatResult(i, p.account, p.placement, "saradomin", "vannaka", p.points, true, p.stayed)).ToList());
    }
}

/// <summary>What runs when this assembly is started as if it were the match server: a process that never answers.</summary>
public static class HangingServer
{
    public static void Main() => Thread.Sleep(TimeSpan.FromSeconds(60));
}
