using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Pantheon.Common;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

/// <summary>What others may see of a player.</summary>
public sealed record PlayerCard(string Id, string Name, PlayerLook Look, int Rating, int Games, int Wins, int Top4)
{
    /// <summary>Wins against at least one other person; these count for the leaderboard.</summary>
    [JsonIgnore] public int RatedWins { get; init; }
}

public sealed record Relations(List<PlayerCard> Friends, List<PlayerCard> Incoming, List<PlayerCard> Outgoing, List<PlayerCard> Blocked);

public sealed record DirectMessage(long Id, string From, string To, string Text, long SentAt);

public sealed record RankedPlayer(int Place, PlayerCard Player);

public sealed record ChatReport(long Id, string Reporter, string Reported, string Said, long At);

/// <summary>Friends, blocks, direct messages, reports and leaderboards.</summary>
public sealed partial class Store
{
    public const int MaxFriends = 100;
    private const int MaxRequests = 50;
    /// <summary>Direct messages are kept this long, so that friends can read what was said while they were away.</summary>
    private static readonly TimeSpan KeepMessages = TimeSpan.FromDays(30), KeepReports = TimeSpan.FromDays(60);
    private const int MessagesKept = 100; // from one player to another
    private const int ReportsEach = 20;

    private const string CardColumns = "a.id, a.name, a.icon, a.frame, a.backdrop, a.title, a.rating, a.games, a.wins, a.top4, a.rated_wins";

    private List<PlayerCard> Cards(SqliteConnection db, string rest, params (string, object?)[] args)
    {
        using var r = Query(db, $"SELECT {CardColumns} FROM accounts a " + rest, args);
        var list = new List<PlayerCard>();
        // An item may have left the data since it was chosen.
        string Known(string slot, int column) => _catalog.Find(slot, r.GetString(column)) != null ? r.GetString(column) : _catalog.Default(slot);
        while (r.Read())
            list.Add(new PlayerCard(r.GetString(0), r.GetString(1), new PlayerLook(Known("icon", 2), Known("frame", 3), Known("backdrop", 4), Known("title", 5)),
                r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9)) { RatedWins = r.GetInt32(10) });
        return list;
    }

    public PlayerCard? Card(string account)
    {
        using var db = Open();
        return Cards(db, "WHERE a.id = $id", ("$id", account)).FirstOrDefault();
    }

    /// <summary>A registered player, by name.</summary>
    public PlayerCard? FindPlayer(string name)
    {
        using var db = Open();
        return Cards(db, "WHERE a.login = $login", ("$login", NameRules.Login(name))).FirstOrDefault();
    }

    public bool IsRegistered(string account)
    {
        using var db = Open();
        return LoginOf(db, account) != null;
    }

    public Relations RelationsOf(string account)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: true);
        return new Relations(
            Cards(db, "JOIN friends f ON f.friend_id = a.id WHERE f.account_id = $id ORDER BY a.name COLLATE NOCASE", ("$id", account)),
            Cards(db, "JOIN friend_requests q ON q.from_id = a.id WHERE q.to_id = $id ORDER BY q.sent_at", ("$id", account)),
            Cards(db, "JOIN friend_requests q ON q.to_id = a.id WHERE q.from_id = $id ORDER BY q.sent_at", ("$id", account)),
            Cards(db, "JOIN blocks b ON b.blocked_id = a.id WHERE b.account_id = $id ORDER BY a.name COLLATE NOCASE", ("$id", account)));
    }

    /// <summary>Asks somebody to be friends. If they have asked already, the two are friends now. Somebody who is blocked gets
    /// the same answer as everyone else, and the request goes nowhere.</summary>
    /// <returns>True if they are friends now, false if a new request went out, null if the other has nothing to hear.</returns>
    public bool? Befriend(string from, string to) => Write<bool?>(db =>
    {
        if (from == to) throw new ApiError(400, "thats_you");
        if (Exists(db, "SELECT 1 FROM friends WHERE account_id = $a AND friend_id = $b", ("$a", from), ("$b", to))) throw new ApiError(409, "already_friends");
        Run(db, "DELETE FROM blocks WHERE account_id = $a AND blocked_id = $b", ("$a", from), ("$b", to));
        if (Run(db, "DELETE FROM friend_requests WHERE from_id = $b AND to_id = $a", ("$a", from), ("$b", to)) > 0)
        {
            Run(db, "DELETE FROM friend_requests WHERE from_id = $a AND to_id = $b", ("$a", from), ("$b", to));
            foreach (var (a, b) in new[] { (from, to), (to, from) })
            {
                if ((long)Scalar(db, "SELECT COUNT(*) FROM friends WHERE account_id = $a", ("$a", a))! >= MaxFriends) throw new ApiError(409, "too_many_friends");
                Run(db, "INSERT INTO friends (account_id, friend_id, since) VALUES ($a, $b, $now)", ("$a", a), ("$b", b), ("$now", Now));
            }
            return true;
        }
        if ((long)Scalar(db, "SELECT COUNT(*) FROM friend_requests WHERE from_id = $a", ("$a", from))! >= MaxRequests) throw new ApiError(409, "too_many_requests");
        if (Exists(db, "SELECT 1 FROM blocks WHERE account_id = $b AND blocked_id = $a", ("$a", from), ("$b", to))) return null;
        if ((long)Scalar(db, "SELECT COUNT(*) FROM friend_requests WHERE to_id = $b", ("$b", to))! >= 2 * MaxRequests) throw new ApiError(409, "too_many_requests");
        int added = Run(db, "INSERT OR IGNORE INTO friend_requests (from_id, to_id, sent_at) VALUES ($a, $b, $now)", ("$a", from), ("$b", to), ("$now", Now));
        return added > 0 ? false : null;
    });

    /// <summary>Ends a friendship, refuses a request or takes one back.</summary>
    /// <returns>False if there was nothing to end.</returns>
    public bool Unfriend(string account, string other) => Write(db =>
    {
        int ended = Run(db, "DELETE FROM friends WHERE (account_id = $a AND friend_id = $b) OR (account_id = $b AND friend_id = $a)", ("$a", account), ("$b", other));
        return ended + Run(db, "DELETE FROM friend_requests WHERE (from_id = $a AND to_id = $b) OR (from_id = $b AND to_id = $a)", ("$a", account), ("$b", other)) > 0;
    });

    /// <returns>True if that ended a friendship or a request.</returns>
    public bool Block(string account, string other)
    {
        if (account == other) throw new ApiError(400, "thats_you");
        bool ended = Unfriend(account, other);
        Write(db =>
        {
            if ((long)Scalar(db, "SELECT COUNT(*) FROM blocks WHERE account_id = $a", ("$a", account))! >= 500) throw new ApiError(409, "too_many_requests");
            return Run(db, "INSERT OR IGNORE INTO blocks (account_id, blocked_id) VALUES ($a, $b)", ("$a", account), ("$b", other));
        });
        return ended;
    }

    public void Unblock(string account, string other) => Write(db => Run(db, "DELETE FROM blocks WHERE account_id = $a AND blocked_id = $b", ("$a", account), ("$b", other)));

    public bool AreFriends(string a, string b)
    {
        using var db = Open();
        return Exists(db, "SELECT 1 FROM friends WHERE account_id = $a AND friend_id = $b", ("$a", a), ("$b", b));
    }

    // ---------------- direct messages ----------------

    public DirectMessage AddMessage(string from, string to, string text) => Write(db =>
    {
        long now = Now;
        Run(db, "DELETE FROM messages WHERE sent_at < $old", ("$old", now - (long)KeepMessages.TotalSeconds));
        Run(db, "INSERT INTO messages (from_id, to_id, text, sent_at) VALUES ($from, $to, $text, $now)", ("$from", from), ("$to", to), ("$text", text), ("$now", now));
        long id = (long)Scalar(db, "SELECT last_insert_rowid()")!;
        Run(db, "DELETE FROM messages WHERE from_id = $from AND to_id = $to AND id <= (SELECT id FROM messages WHERE from_id = $from AND to_id = $to ORDER BY id DESC LIMIT 1 OFFSET $keep)", ("$from", from), ("$to", to), ("$keep", MessagesKept));
        return new DirectMessage(id, from, to, text, now);
    });

    /// <summary>The latest messages between two players, oldest first.</summary>
    public List<DirectMessage> Messages(string a, string b, int count = 50)
    {
        using var db = Open();
        using var r = Query(db, """
            SELECT id, from_id, to_id, text, sent_at FROM messages
            WHERE ((from_id = $a AND to_id = $b) OR (from_id = $b AND to_id = $a)) AND sent_at >= $old ORDER BY id DESC LIMIT $n
            """, ("$a", a), ("$b", b), ("$old", Now - (long)KeepMessages.TotalSeconds), ("$n", count));
        var list = new List<DirectMessage>();
        while (r.Read()) list.Add(new DirectMessage(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4)));
        list.Reverse();
        return list;
    }

    // ---------------- reports ----------------

    /// <summary>Counts once, however often it is reported, and nobody can bury the moderators in reports.</summary>
    public void Report(string reporter, string reported, string said) => Write(db =>
    {
        Run(db, "DELETE FROM reports WHERE reported_at < $old", ("$old", Now - (long)KeepReports.TotalSeconds));
        if (Exists(db, "SELECT 1 FROM reports WHERE reporter_id = $a AND reported_id = $b AND said = $said", ("$a", reporter), ("$b", reported), ("$said", said))) return 0;
        if ((long)Scalar(db, "SELECT COUNT(*) FROM reports WHERE reporter_id = $a AND (done = 0 OR reported_at > $day)", ("$a", reporter), ("$day", Now - 86400))! >= ReportsEach) throw new ApiError(429, "rate_limited");
        return Run(db, "INSERT INTO reports (reporter_id, reported_id, said, reported_at) VALUES ($a, $b, $said, $now)", ("$a", reporter), ("$b", reported), ("$said", said), ("$now", Now));
    });

    public List<ChatReport> OpenReports(int count = 10)
    {
        using var db = Open();
        using var r = Query(db, """
            SELECT r.id, a.name, b.name, r.said, r.reported_at FROM reports r JOIN accounts a ON a.id = r.reporter_id JOIN accounts b ON b.id = r.reported_id
            WHERE r.done = 0 ORDER BY r.id LIMIT $n
            """, ("$n", count));
        var list = new List<ChatReport>();
        while (r.Read()) list.Add(new ChatReport(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4)));
        return list;
    }

    /// <param name="id">Null closes all.</param>
    public void CloseReport(long? id) => Write(db => Run(db, "UPDATE reports SET done = 1 WHERE $id IS NULL OR id = $id", ("$id", (object?)id ?? DBNull.Value)));

    // ---------------- leaderboards ----------------

    /// <summary>The first 100 registered players who have played, or the player and their friends.</summary>
    /// <param name="by">"rating" or "wins".</param>
    public List<RankedPlayer> Leaderboard(string? by, string? friendsOf)
    {
        var (column, played) = by switch
        {
            "rating" => ("a.rating", "a.rated_games > 0"),
            "wins" => ("a.rated_wins", "a.rated_wins > 0"),
            _ => throw new ApiError(400, "bad_request"),
        };
        using var db = Open();
        var cards = friendsOf == null
            ? Cards(db, $"WHERE a.login IS NOT NULL AND {played} ORDER BY {column} DESC, a.games, a.id LIMIT 100")
            : Cards(db, $"WHERE {played} AND (a.id = $id OR a.id IN (SELECT friend_id FROM friends WHERE account_id = $id)) ORDER BY {column} DESC, a.games, a.id", ("$id", friendsOf));
        if (by == "wins") cards = cards.ConvertAll(c => c with { Wins = c.RatedWins });
        int Value(PlayerCard c) => by == "rating" ? c.Rating : c.Wins;
        var list = new List<RankedPlayer>();
        for (int i = 0; i < cards.Count; i++) // equal players share a place
            list.Add(new RankedPlayer(i > 0 && Value(cards[i]) == Value(cards[i - 1]) ? list[i - 1].Place : i + 1, cards[i]));
        return list;
    }

    /// <summary>The player's own place among everybody, or 0 if they aren't ranked.</summary>
    public int PlaceOf(string account, string? by)
    {
        var (column, played) = by == "wins" ? ("rated_wins", "rated_wins > 0") : ("rating", "rated_games > 0");
        using var db = Open();
        if (!Exists(db, $"SELECT 1 FROM accounts WHERE id = $id AND login IS NOT NULL AND {played}", ("$id", account))) return 0;
        return (int)(long)Scalar(db, $"SELECT COUNT(*) + 1 FROM accounts WHERE login IS NOT NULL AND {played} AND {column} > (SELECT {column} FROM accounts WHERE id = $id)", ("$id", account))!;
    }
}
