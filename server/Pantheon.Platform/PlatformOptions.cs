using System.Security.Cryptography;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

/// <summary>
/// Settings, with defaults for running everything on one PC. Override any of them with an environment variable
/// (<c>Platform__MaxMatches=10</c>) or an argument (<c>--Platform:MaxMatches=10</c>). Only <see cref="HostKey"/> is a secret; the
/// master key lives in a file in <see cref="StateDir"/>, made on the first start. See docs/09-hosting.md.
/// </summary>
public sealed class PlatformOptions
{
    /// <summary>The public API. Keep it on loopback and put a reverse proxy with TLS in front.</summary>
    public string Bind { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5100;
    /// <summary>Match results, metrics and draining. Never expose this one.</summary>
    public string InternalBind { get; set; } = "127.0.0.1";
    public int InternalPort { get; set; } = 5101;
    /// <summary>Proxies that aren't on loopback (CIDR). Only they may say who the client is (X-Forwarded-For).</summary>
    public List<string> TrustedProxies { get; set; } = new();

    /// <summary>A header in which the edge in front puts the client's address (Railway: X-Real-IP). Only behind such an edge.</summary>
    public string AddressHeader { get; set; } = "";

    /// <summary>Holds the database and the key.</summary>
    public string StateDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PantheonPlatform");
    /// <summary>The game's /data folder. Default: the first one found above the program.</summary>
    public string? GameDataDir { get; set; }

    // Matchmaking
    /// <summary>A match starts when 8 players wait, or when the first has waited this long (bots take the other seats).</summary>
    public int QueueWaitMs { get; set; } = 30000;
    /// <summary>A queued player who hasn't asked for this long is gone.</summary>
    public int QueueTimeoutMs { get; set; } = 20000;
    /// <summary>How long a whole game takes at most. Before a planned update (/update) no match starts that would still run then.</summary>
    public int GameMinutes { get; set; } = 45;
    public int MaxQueuedPerAddress { get; set; } = 16;
    /// <summary>Running matches with players from one address, so that one person can't take up the whole server.</summary>
    public int MaxMatchesPerAddress { get; set; } = 4;

    // Game hosts
    /// <summary>A secret of at least 32 characters. If it is set, matches run on game hosts (Pantheon.Server --host) that know
    /// the same one; otherwise as processes on this machine.</summary>
    public string HostKey { get; set; } = "";

    // Match servers
    /// <summary>Pantheon.Server.dll or its executable. Default: match-server/ beside this program, or the repo's build.</summary>
    public string? MatchServerPath { get; set; }
    public int MatchPortMin { get; set; } = 5200;
    public int MatchPortMax { get; set; } = 5299;
    public string MatchBind { get; set; } = "127.0.0.1";
    /// <summary>The address players are given. Behind a proxy: wss://play.example.com/m/{port}/ws</summary>
    public string MatchPublicUrl { get; set; } = "ws://127.0.0.1:{port}/ws";
    public int MaxMatches { get; set; } = 20;
    /// <summary>Memory limit for a match server's managed heap, in MB.</summary>
    public int MatchHeapMb { get; set; } = 200;
    public int MatchStartTimeoutMs { get; set; } = 20000;
    public int MatchHealthEveryMs { get; set; } = 10000;
    public int MatchMaxMinutes { get; set; } = 120;
    public int MatchJoinWaitMs { get; set; } = 30000;
    /// <summary>True: running matches survive a restart of the platform, which finds them again (systemd setup).
    /// False: they end with it.</summary>
    public bool KeepMatchesOnExit { get; set; }
    public MatchTimings Timings { get; set; } = new();

    // Accounts
    public int AccessTokenMinutes { get; set; } = 15;
    /// <summary>A guest account is lost when its refresh token runs out, so this is long. Every use starts it again.</summary>
    public int RefreshTokenDays { get; set; } = 400;

    // Limits
    public int RequestsPerMinutePerAddress { get; set; } = 600;
    public int RequestsPerMinutePerAccount { get; set; } = 120;
    public int GuestsPerHourPerAddress { get; set; } = 20;

    public int SignInsPer10MinutesPerAddress { get; set; } = 20;

    // Community
    /// <summary>Accounts that may moderate (docs/15-multiplayer.md): their ids, which /me in the chat shows. Not names, as those can change hands.</summary>
    public List<string> Admins { get; set; } = new();
    /// <summary>Words the chat replaces with stars, separated by commas.</summary>
    public string BlockedWords { get; set; } = "";
    /// <summary>Websites that may use this API from a browser, e.g. https://play.example.com</summary>
    public List<string> WebOrigins { get; set; } = new();
    /// <summary>Where players get the newest version; shown by a game that is too old.</summary>
    public string DownloadUrl { get; set; } = "";
    /// <summary>The launchers' list, e.g. https://dl.example.com/latest.json. Games older than its version can't play online.
    /// Empty: every release may (a server of one's own).</summary>
    public string ReleaseUrl { get; set; } = "";
    public int ReleaseCheckMs { get; set; } = 60000;
    /// <summary>How long after a new release appears the old one may still be used.</summary>
    public int ReleaseGraceMs { get; set; } = 600000;

    public string DatabasePath => Path.Combine(StateDir, "platform.db");

    /// <summary>The master key: 32 random bytes in a file only this user can read. Losing it signs nobody out (access tokens
    /// are renewed), but running matches can't report, and a restored backup won't know who has played since.</summary>
    public byte[] LoadOrCreateKey()
    {
        CreateStateDir();
        var path = Path.Combine(StateDir, "platform.key");
        if (!File.Exists(path))
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var file = new FileStream(path, options);
            file.Write(RandomNumberGenerator.GetBytes(32));
        }
        var key = File.ReadAllBytes(path);
        return key.Length == 32 ? key : throw new InvalidOperationException($"{path} is damaged (it must be 32 bytes). Delete it to get a new one.");
    }

    public void CreateStateDir()
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(StateDir);
        else Directory.CreateDirectory(StateDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}

/// <summary>The pace of a match (see <see cref="LobbyOptions"/>); shortened in tests.</summary>
public sealed class MatchTimings
{
    public int PatronPickMs { get; set; } = 20000;
    public int Stage1PlanningMs { get; set; } = 40000;
    public int PlanningMs { get; set; } = 60000;
    public int CombatGraceMs { get; set; } = 2000;
    /// <summary>Grand Exchange: a turn with a human in it, and how long a bot takes at most.</summary>
    public int ExchangeTurnMs { get; set; } = 14000;
    public int ExchangeBotTurnMs { get; set; } = 5500;
    public int MsPerTick { get; set; } = 50;
    public int ReconnectGraceMs { get; set; } = 120000;
    /// <summary>How long a knocked-out player has to choose between watching and leaving, when only bots play on.</summary>
    public int WatchDecisionMs { get; set; } = 30000;

    public LobbyOptions ToLobbyOptions() => new()
    {
        PatronPickMs = PatronPickMs, Stage1PlanningMs = Stage1PlanningMs, PlanningMs = PlanningMs, CombatGraceMs = CombatGraceMs,
        MsPerTick = MsPerTick, ReconnectGraceMs = ReconnectGraceMs, WatchDecisionMs = WatchDecisionMs,
        ExchangeTurnMs = ExchangeTurnMs, ExchangeBotTurnMs = ExchangeBotTurnMs, CosmeticsLocked = true,
    };
}
