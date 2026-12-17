using System.Text.Json;
using Pantheon.Sim.Net;

namespace Pantheon.Common;

public static class Wire
{
    /// <summary>snake_case JSON, as everywhere else in the project.</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        IncludeFields = true,
        MaxDepth = 16,
    };
}

/// <summary>A human's seat in a match. Name, look and board come from the account, never from the client.</summary>
public sealed record MatchSeat(int Seat, string AccountId, string Name, PlayerLook Look, string Board);

/// <summary>
/// Everything a match server needs. The platform writes it to the new process's standard input as one JSON line:
/// the key must not be on the command line or in the environment, where other programs could read it.
/// </summary>
public sealed class MatchConfig
{
    public string MatchId = "";
    /// <summary>Signs this match's join tokens and its result (base64).</summary>
    public string Key = "";
    public ulong Seed;
    public int Port;
    /// <summary>Address to listen on: loopback behind a reverse proxy on the same machine.</summary>
    public string Bind = "127.0.0.1";
    public List<MatchSeat> Seats = new();
    /// <summary>Where the result goes: the platform's internal address.</summary>
    public string ResultUrl = "";
    public LobbyOptions Lobby = new();
    /// <summary>The match starts when everyone has joined, or after this long (late players can still take their seat).</summary>
    public int JoinWaitMs = 30000;
    /// <summary>The process ends itself after this long, even if the platform is gone.</summary>
    public int MaxMinutes = 120;
    /// <summary>Networks whose X-Forwarded-For is believed, besides loopback (CIDR).</summary>
    public List<string> TrustedProxies = new();
}

/// <summary>What a join token says. It only proves who may take which seat; the rest is in the match's config.</summary>
public sealed record JoinClaims(string Match, int Seat, string Account)
{
    public const string Purpose = "join";
}

/// <param name="Joined">The player connected at least once.</param>
/// <param name="Stayed">They were still playing when they were knocked out or the game ended. Without it there are no points.</param>
public sealed record SeatResult(int Seat, string AccountId, int Placement, string? Patron, string? Champion, int Points, bool Joined, bool Stayed);

public sealed record MatchResult(string MatchId, List<SeatResult> Seats);

/// <summary>
/// What a game host (a server that runs many matches, <c>--host</c>) tells the platform every few seconds. The platform
/// answers as soon as it has something for the host, or after <see cref="HostSync.WaitMs"/>.
/// </summary>
public sealed class HostReport
{
    /// <summary>Made up by the host at its start.</summary>
    public string HostId = "";
    /// <summary>The address for players, with {match} in the place of the match's id.</summary>
    public string PublicUrl = "";
    public string Region = "";
    /// <summary>The sim's protocol version. The platform gives no matches to a host that speaks another one.</summary>
    public int Protocol;
    public int MaxMatches;
    /// <summary>The host is about to stop: it finishes its matches and takes no new ones.</summary>
    public bool Draining;
    /// <summary>The matches it runs, until their result has been taken.</summary>
    public List<string> Running = new();
    public long MemoryBytes;
    public long CpuMs;
}

/// <summary>The platform's answer: matches to start. A match is repeated until the host lists it as running.</summary>
public sealed class HostOrders
{
    public List<MatchConfig> Start = new();
    /// <summary>Matches that have run far too long.</summary>
    public List<string> Stop = new();
}

public static class HostSync
{
    /// <summary>The host's password for the internal port: the same long random text in both services' environment.</summary>
    public const string Header = "X-Pantheon-Host-Key";
    public const int WaitMs = 4000;
    public const int MinKeyLength = 32;
}
