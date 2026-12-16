using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Pantheon.Sim.Campaign;
using Pantheon.Common;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

public sealed record Profile(string AccountId, string Name, int Points, int Games, int Wins, int Top4, string Board, PlayerLook Look,
    Dictionary<string, List<string>> Unlocked, List<HistoryEntry> History, int Rating, int RatedGames, bool Registered);

public sealed record HistoryEntry(int Placement, string? Patron, string? Champion, int Points, long EndedAt, int RatingChange);

public sealed record TokenPair(string AccountId, long RefreshId, string RefreshToken);

public sealed record StoredMatch(string Id, int Port, int ProcessId, long ProcessStarted, long CreatedAt);

public enum CreditResult { Credited, AlreadyCredited, Refused }

/// <summary>
/// The platform's SQLite database. Every change is one IMMEDIATE transaction, so checks and writes can't interleave.
///
/// Points: they are created only by <see cref="CreditMatch"/> (a signed match result) and spent only by <see cref="Unlock"/>.
/// So for every account: points = sum of its match points - sum of its unlock prices. Nothing a client claims may ever add
/// points. Rewards the client earns on its own (<see cref="SyncCampaigns"/>) are in <c>unlocks</c> with another <c>source</c> and price 0.
/// </summary>
public sealed partial class Store
{
    /// <summary>One entry per schema version, applied in order. Never edit one that has been released: add another.</summary>
    private static readonly string[] Migrations =
    {
        """
        CREATE TABLE accounts (
            id TEXT PRIMARY KEY, name TEXT NOT NULL,
            points INTEGER NOT NULL DEFAULT 0 CHECK (points >= 0),
            games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, top4 INTEGER NOT NULL DEFAULT 0,
            board TEXT NOT NULL, icon TEXT NOT NULL, frame TEXT NOT NULL, backdrop TEXT NOT NULL, title TEXT NOT NULL,
            created_at INTEGER NOT NULL, seen_at INTEGER NOT NULL);
        CREATE TABLE refresh_tokens (
            id INTEGER PRIMARY KEY AUTOINCREMENT, hash BLOB NOT NULL UNIQUE,
            account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            replaced_by INTEGER, confirmed INTEGER NOT NULL DEFAULT 0, expires_at INTEGER NOT NULL);
        CREATE INDEX refresh_tokens_account ON refresh_tokens (account_id);
        CREATE TABLE unlocks (
            account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, slot TEXT NOT NULL, item TEXT NOT NULL,
            source TEXT NOT NULL, price INTEGER NOT NULL CHECK (price >= 0), unlocked_at INTEGER NOT NULL,
            CHECK (source = 'points' OR price = 0),
            PRIMARY KEY (account_id, slot, item)) WITHOUT ROWID;
        CREATE TABLE matches (
            id TEXT PRIMARY KEY, status TEXT NOT NULL CHECK (status IN ('running', 'finished', 'failed')),
            url TEXT NOT NULL DEFAULT '', port INTEGER NOT NULL DEFAULT 0, pid INTEGER NOT NULL DEFAULT 0, pid_started INTEGER NOT NULL DEFAULT 0,
            created_at INTEGER NOT NULL, ended_at INTEGER);
        CREATE INDEX matches_status ON matches (status);
        CREATE TABLE match_players (
            match_id TEXT NOT NULL REFERENCES matches (id) ON DELETE CASCADE, seat INTEGER NOT NULL,
            account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            joined INTEGER NOT NULL DEFAULT 0, placement INTEGER NOT NULL DEFAULT 0, patron TEXT, champion TEXT, points INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (match_id, seat), UNIQUE (match_id, account_id)) WITHOUT ROWID;
        CREATE TABLE backups (taken_at INTEGER NOT NULL, restored_at INTEGER);
        CREATE INDEX match_players_account ON match_players (account_id);
        """,
        // When the newest token accepted by its signature alone was issued (see AdoptToken).
        "ALTER TABLE accounts ADD COLUMN adopted_at INTEGER NOT NULL DEFAULT 0",
        // Registered accounts, several signed-in computers, the rating, and the social part (Store.Social.cs).
        """
        ALTER TABLE accounts ADD COLUMN login TEXT;
        ALTER TABLE accounts ADD COLUMN password BLOB;
        ALTER TABLE accounts ADD COLUMN recovery BLOB;
        ALTER TABLE accounts ADD COLUMN registered_at INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE accounts ADD COLUMN name_changed_at INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE accounts ADD COLUMN muted_until INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE accounts ADD COLUMN banned_until INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE accounts ADD COLUMN rating INTEGER NOT NULL DEFAULT 1000;
        ALTER TABLE accounts ADD COLUMN rated_games INTEGER NOT NULL DEFAULT 0;
        CREATE UNIQUE INDEX accounts_login ON accounts (login) WHERE login IS NOT NULL;
        CREATE INDEX accounts_rating ON accounts (rating DESC) WHERE login IS NOT NULL;
        CREATE INDEX accounts_wins ON accounts (wins DESC) WHERE login IS NOT NULL;
        ALTER TABLE refresh_tokens ADD COLUMN session INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE matches ADD COLUMN ranked INTEGER NOT NULL DEFAULT 1;
        ALTER TABLE match_players ADD COLUMN rating_change INTEGER NOT NULL DEFAULT 0;
        CREATE TABLE friends (
            account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, friend_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            since INTEGER NOT NULL, PRIMARY KEY (account_id, friend_id)) WITHOUT ROWID;
        CREATE INDEX friends_friend ON friends (friend_id);
        CREATE TABLE friend_requests (
            from_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, to_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            sent_at INTEGER NOT NULL, PRIMARY KEY (from_id, to_id)) WITHOUT ROWID;
        CREATE INDEX friend_requests_to ON friend_requests (to_id);
        CREATE TABLE blocks (
            account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, blocked_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            PRIMARY KEY (account_id, blocked_id)) WITHOUT ROWID;
        CREATE INDEX blocks_blocked ON blocks (blocked_id);
        CREATE TABLE messages (
            id INTEGER PRIMARY KEY AUTOINCREMENT, from_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            to_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, text TEXT NOT NULL, sent_at INTEGER NOT NULL);
        CREATE INDEX messages_pair ON messages (from_id, to_id, id);
        CREATE INDEX messages_to ON messages (to_id);
        CREATE INDEX messages_age ON messages (sent_at);
        CREATE TABLE reports (
            id INTEGER PRIMARY KEY AUTOINCREMENT, reporter_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
            reported_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, said TEXT NOT NULL, reported_at INTEGER NOT NULL, done INTEGER NOT NULL DEFAULT 0);
        """,
        // Who came together (0 = alone), and wins against other people only.
        """
        ALTER TABLE match_players ADD COLUMN party INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE accounts ADD COLUMN rated_wins INTEGER NOT NULL DEFAULT 0;
        DROP INDEX accounts_wins;
        CREATE INDEX accounts_rated_wins ON accounts (rated_wins DESC) WHERE login IS NOT NULL;
        CREATE INDEX reports_reporter ON reports (reporter_id);
        """,
        // What the account has done in the campaigns (CampaignProgress as JSON).
        """
        CREATE TABLE campaign_progress (
            account_id TEXT PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, progress TEXT NOT NULL, updated_at INTEGER NOT NULL) WITHOUT ROWID;
        """,
    };

    private const int HistoryLength = 20;
    /// <summary>Refresh tokens remembered per signed-in computer: the current one, and some old ones to notice when they are used again.</summary>
    private const int TokensKept = 5;

    private readonly string _connectionString;
    private readonly Catalog _catalog;
    private readonly TimeProvider _time;
    private readonly TimeSpan _refreshLifetime;
    private readonly byte[] _refreshKey;
    private readonly object _writeLock = new();

    /// <param name="refreshKey">Signs refresh tokens; only matters after a backup was restored (see <see cref="Restore"/>).</param>
    public Store(string path, Catalog catalog, TimeProvider time, TimeSpan refreshLifetime, byte[] refreshKey)
    {
        _refreshKey = refreshKey;
        _catalog = catalog;
        _time = time;
        _refreshLifetime = refreshLifetime;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, DefaultTimeout = 10 }.ToString();
        using var db = Open();
        Run(db, "PRAGMA journal_mode = WAL");
        Migrate(db);
    }

    private long Now => _time.GetUtcNow().ToUnixTimeSeconds();

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        db.Open();
        return db;
    }

    private static void Migrate(SqliteConnection db)
    {
        long version = (long)Scalar(db, "PRAGMA user_version")!;
        if (version > Migrations.Length) throw new InvalidOperationException($"The database is from a newer version ({version}) than this program ({Migrations.Length})");
        for (; version < Migrations.Length; version++)
        {
            using var tx = db.BeginTransaction();
            Run(db, Migrations[version]);
            Run(db, $"PRAGMA user_version = {version + 1}");
            tx.Commit();
        }
    }

    // ---------------- accounts and tokens ----------------

    public TokenPair CreateGuest(string name) => Write(db =>
    {
        var id = "a" + RandomId();
        Run(db, """
            INSERT INTO accounts (id, name, board, icon, frame, backdrop, title, created_at, seen_at)
            VALUES ($id, $name, $board, $icon, $frame, $backdrop, $title, $now, $now)
            """, ("$id", id), ("$name", name), ("$board", _catalog.Default("board")), ("$icon", _catalog.Default("icon")), ("$frame", _catalog.Default("frame")),
            ("$backdrop", _catalog.Default("backdrop")), ("$title", _catalog.Default("title")), ("$now", Now));
        return NewToken(db, id, NewSession());
    });

    /// <summary>
    /// Swaps a refresh token for a new one. The old one stops working once the new pair has been used
    /// (<see cref="ConfirmToken"/>). Until then it may be swapped again, because the answer may have been lost on the way
    /// and a guest has no other way back into the account. An old token used later than that (a copied file, a restored
    /// backup, a thief) is refused and reported in <paramref name="reused"/>, but the current token keeps working: withdrawing
    /// it too could only destroy a guest account, because nobody could sign in again. An account with a password loses that
    /// session instead: the player signs in again, and a thief can't.
    /// </summary>
    public TokenPair? Refresh(string token, out string? reused)
    {
        string? copied = null;
        var pair = Write(db => Refresh(db, token, ref copied));
        reused = copied;
        return pair;
    }

    private TokenPair? Refresh(SqliteConnection db, string token, ref string? reused)
    {
        if (!Exists(db, "SELECT 1 FROM refresh_tokens WHERE hash = $hash", ("$hash", Hash(token))) && !AdoptToken(db, token)) return null;
        long id, expires, session;
        long? replacedBy;
        string account;
        using (var r = Query(db, "SELECT id, account_id, replaced_by, expires_at, session FROM refresh_tokens WHERE hash = $hash", ("$hash", Hash(token))))
        {
            r.Read();
            (id, account, replacedBy, expires, session) = (r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.GetInt64(3), r.GetInt64(4));
        }
        if (expires <= Now) return null;
        if (replacedBy != null)
        {
            if (Scalar(db, "SELECT confirmed FROM refresh_tokens WHERE id = $id", ("$id", replacedBy)) is not 0L)
            {
                reused = account;
                Run(db, "DELETE FROM refresh_tokens WHERE account_id = $id AND session = $session AND (SELECT login FROM accounts WHERE id = $id) IS NOT NULL", ("$id", account), ("$session", session));
                return null;
            }
            Run(db, "DELETE FROM refresh_tokens WHERE id = $id", ("$id", replacedBy));
        }
        if (BannedUntil(db, account) > Now) throw new ApiError(403, "banned");
        var next = NewToken(db, account, session);
        // Using a token proves it arrived, so the one before it is dead for good.
        Run(db, "UPDATE refresh_tokens SET confirmed = 1, replaced_by = $next WHERE id = $id", ("$next", next.RefreshId), ("$id", id));
        Run(db, "DELETE FROM refresh_tokens WHERE account_id = $account AND session = $session AND id NOT IN (SELECT id FROM refresh_tokens WHERE account_id = $account AND session = $session ORDER BY id DESC LIMIT $n)",
            ("$account", account), ("$session", session), ("$n", TokensKept));
        Run(db, "UPDATE accounts SET seen_at = $now WHERE id = $account", ("$account", account), ("$now", Now));
        return next;
    }

    /// <summary>The client has used the pair this token came with. False if the token has been withdrawn. Ids are given out again
    /// after a restore, so the account must fit too.</summary>
    public bool ConfirmToken(long refreshId, string account)
    {
        // Looked up first: whoever is signed out or banned could otherwise keep the only writer busy.
        using (var db = Open())
            if (!Exists(db, "SELECT 1 FROM refresh_tokens WHERE id = $id AND account_id = $account AND NOT EXISTS (SELECT 1 FROM accounts WHERE id = $account AND banned_until > $now)", ("$id", refreshId), ("$account", account), ("$now", Now))) return false;
        return Write(db => Run(db, "UPDATE refresh_tokens SET confirmed = 1 WHERE id = $id AND account_id = $account AND NOT EXISTS (SELECT 1 FROM accounts WHERE id = $account AND banned_until > $now)", ("$id", refreshId), ("$account", account), ("$now", Now)) == 1);
    }

    private TokenPair NewToken(SqliteConnection db, string account, long session)
    {
        var token = SignedToken.Create(_refreshKey, RefreshPurpose, new RefreshClaims(account, Now, Base64Url.Encode(RandomNumberGenerator.GetBytes(32))), _time.GetUtcNow() + _refreshLifetime);
        return new TokenPair(account, SaveToken(db, account, token, session), token);
    }

    private long SaveToken(SqliteConnection db, string account, string token, long session)
    {
        Run(db, "INSERT INTO refresh_tokens (hash, account_id, expires_at, session) VALUES ($hash, $account, $expires, $session)",
            ("$session", session), ("$hash", Hash(token)), ("$account", account), ("$expires", Now + (long)_refreshLifetime.TotalSeconds));
        return (long)Scalar(db, "SELECT last_insert_rowid()")!;
    }

    private const string RefreshPurpose = "refresh";
    private sealed record RefreshClaims(string Account, long Issued, string Secret);

    /// <summary>
    /// A restored backup doesn't know the tokens given out after it was made, and that is everybody who has played since.
    /// Those tokens are believed by their signature, but only if they're from exactly that time. Some of them had been replaced
    /// already and may be in the wrong hands. The player's own is always the newest, so a newer one ends all others and an
    /// older one is refused.
    /// </summary>
    private bool AdoptToken(SqliteConnection db, string token)
    {
        var claims = SignedToken.TryRead<RefreshClaims>(_refreshKey, RefreshPurpose, token, _time.GetUtcNow());
        if (claims == null
            || !Exists(db, "SELECT 1 FROM backups WHERE restored_at IS NOT NULL AND $issued BETWEEN taken_at AND restored_at", ("$issued", claims.Issued))
            || Run(db, "UPDATE accounts SET adopted_at = $issued WHERE id = $id AND adopted_at < $issued", ("$id", claims.Account), ("$issued", claims.Issued)) == 0) return false;
        Run(db, "DELETE FROM refresh_tokens WHERE account_id = $id", ("$id", claims.Account));
        SaveToken(db, claims.Account, token, NewSession());
        return true;
    }

    /// <summary>A plain hash is enough: the token holds 256 random bits, so it can't be guessed from the hash.</summary>
    private static byte[] Hash(string token) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));

    public static string RandomId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    // ---------------- profiles ----------------

    public Profile? GetProfile(string account)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: true); // one consistent view
        return ReadProfile(db, account);
    }

    private Profile? ReadProfile(SqliteConnection db, string account)
    {
        var unlocked = Catalog.AllSlots.ToDictionary(s => s, s => _catalog.FreeItems.Where(i => i.Slot == s).Select(i => i.Id).ToList());
        using (var r = Query(db, "SELECT slot, item FROM unlocks WHERE account_id = $id ORDER BY slot, item", ("$id", account)))
            while (r.Read())
                if (unlocked.TryGetValue(r.GetString(0), out var list) && !list.Contains(r.GetString(1))) list.Add(r.GetString(1));

        var history = new List<HistoryEntry>();
        using (var r = Query(db, """
            SELECT p.placement, p.patron, p.champion, p.points, m.ended_at, p.rating_change FROM match_players p JOIN matches m ON m.id = p.match_id
            WHERE p.account_id = $id AND p.joined = 1 AND m.status = 'finished' ORDER BY m.ended_at DESC, m.created_at DESC LIMIT $n
            """, ("$id", account), ("$n", HistoryLength)))
            while (r.Read())
                history.Add(new HistoryEntry(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetInt32(3), r.GetInt64(4), r.GetInt32(5)));

        using var a = Query(db, "SELECT name, points, games, wins, top4, board, icon, frame, backdrop, title, rating, rated_games, login FROM accounts WHERE id = $id", ("$id", account));
        if (!a.Read()) return null;
        // An item may have left the data since it was chosen.
        string Known(string slot, int column) => _catalog.Find(slot, a.GetString(column)) != null ? a.GetString(column) : _catalog.Default(slot);
        return new Profile(account, a.GetString(0), a.GetInt32(1), a.GetInt32(2), a.GetInt32(3), a.GetInt32(4), Known("board", 5),
            new PlayerLook(Known("icon", 6), Known("frame", 7), Known("backdrop", 8), Known("title", 9)), unlocked, history, a.GetInt32(10), a.GetInt32(11), !a.IsDBNull(12));
    }

    /// <summary>Changes the name and what the player shows. Null or missing entries stay as they are.</summary>
    /// <param name="choices">Slot → item.</param>
    public Profile UpdateProfile(string account, string? name, IReadOnlyDictionary<string, string?> choices) => Write(db =>
    {
        foreach (var (slot, id) in choices)
        {
            if (id == null) continue;
            var item = _catalog.Find(slot, id) ?? throw new ApiError(404, "unknown_item");
            if (!item.IsFree && !Owns(db, account, item)) throw new ApiError(403, "not_owned");
            // The slot is one of the catalogue's own names by now, never the client's text.
            Run(db, $"UPDATE accounts SET {item.Slot} = $item WHERE id = $id", ("$item", item.Id), ("$id", account));
        }
        if (name != null) Rename(db, account, name);
        return ReadProfile(db, account) ?? throw new ApiError(401, "unauthorized");
    });

    private static bool Owns(SqliteConnection db, string account, CatalogItem item) =>
        Exists(db, "SELECT 1 FROM unlocks WHERE account_id = $id AND slot = $slot AND item = $item", ("$id", account), ("$slot", item.Slot), ("$item", item.Id));

    /// <summary>
    /// Adds what the player's computer says about the campaigns to what the account has, and gives the rewards that follow. A
    /// campaign is played without the server, so this can't be checked. That's why it only ever gives items with the source
    /// "campaign", and never points or anything that has a price.
    /// </summary>
    public (Profile profile, CampaignProgress progress) SyncCampaigns(string account, CampaignProgress sent) => Write(db =>
    {
        if (!Exists(db, "SELECT 1 FROM accounts WHERE id = $id", ("$id", account))) throw new ApiError(401, "unauthorized");
        var progress = CampaignProgress.Parse(Scalar(db, "SELECT progress FROM campaign_progress WHERE account_id = $id", ("$id", account)) as string);
        if (progress.Merge(_catalog.Campaigns, sent))
            Run(db, """
                INSERT INTO campaign_progress (account_id, progress, updated_at) VALUES ($id, $progress, $now)
                ON CONFLICT (account_id) DO UPDATE SET progress = $progress, updated_at = $now
                """, ("$id", account), ("$progress", progress.ToJson()), ("$now", Now));
        foreach (var reward in _catalog.Campaigns.SelectMany(progress.EarnedRewards))
            if (_catalog.Find(reward.Slot, reward.Id) is { Source: "campaign" } item)
                Run(db, "INSERT OR IGNORE INTO unlocks (account_id, slot, item, source, price, unlocked_at) VALUES ($id, $slot, $item, 'campaign', 0, $now)",
                    ("$id", account), ("$slot", item.Slot), ("$item", item.Id), ("$now", Now));
        return (ReadProfile(db, account)!, progress);
    });

    /// <summary>Buys an item with points.</summary>
    public Profile Unlock(string account, string? slot, string? id) => Write(db =>
    {
        var item = _catalog.Find(slot, id) ?? throw new ApiError(404, "unknown_item");
        if (item.IsFree || Owns(db, account, item)) throw new ApiError(409, "already_unlocked");
        if (!item.IsForSale) throw new ApiError(403, "not_for_sale");
        if (Run(db, "UPDATE accounts SET points = points - $price WHERE id = $id AND points >= $price", ("$price", item.Price), ("$id", account)) == 0)
            throw new ApiError(409, "not_enough_points");
        Run(db, "INSERT INTO unlocks (account_id, slot, item, source, price, unlocked_at) VALUES ($id, $slot, $item, 'points', $price, $now)",
            ("$id", account), ("$slot", item.Slot), ("$item", item.Id), ("$price", item.Price), ("$now", Now));
        return ReadProfile(db, account)!;
    });

    // ---------------- matches ----------------

    /// <param name="parties">For each seat a number that friends who came together share; 0 = alone.</param>
    public void CreateMatch(string id, IEnumerable<MatchSeat> seats, bool ranked = true, IReadOnlyList<int>? parties = null) => Write(db =>
    {
        Run(db, "INSERT INTO matches (id, status, created_at, ranked) VALUES ($id, 'running', $now, $ranked)", ("$ranked", ranked ? 1 : 0), ("$id", id), ("$now", Now));
        foreach (var s in seats)
            Run(db, "INSERT INTO match_players (match_id, seat, account_id, party) VALUES ($id, $seat, $account, $party)", ("$party", parties?[s.Seat] ?? 0), ("$id", id), ("$seat", s.Seat), ("$account", s.AccountId));
        return true;
    });

    public void SetMatchProcess(string id, string url, int port, int pid, long pidStarted) => Write(db =>
        Run(db, "UPDATE matches SET url = $url, port = $port, pid = $pid, pid_started = $started WHERE id = $id",
            ("$id", id), ("$url", url), ("$port", port), ("$pid", pid), ("$started", pidStarted)));

    /// <summary>The match's process is gone. If it never reported, the match failed and counts for nobody. True if so.</summary>
    public bool FailMatch(string id) => Write(db =>
        Run(db, "UPDATE matches SET status = 'failed', ended_at = $now WHERE id = $id AND status = 'running'", ("$id", id), ("$now", Now)) == 1);

    public List<StoredMatch> RunningMatches()
    {
        using var db = Open();
        using var r = Query(db, "SELECT id, port, pid, pid_started, created_at FROM matches WHERE status = 'running'");
        var list = new List<StoredMatch>();
        while (r.Read()) list.Add(new StoredMatch(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt64(3), r.GetInt64(4)));
        return list;
    }

    /// <summary>Running matches this account has a seat in, newest first.</summary>
    public List<(string id, string url, int seat)> MatchesOf(string account)
    {
        using var db = Open();
        using var r = Query(db, """
            SELECT m.id, m.url, p.seat FROM matches m JOIN match_players p ON p.match_id = m.id
            WHERE m.status = 'running' AND p.account_id = $id ORDER BY m.created_at DESC, m.rowid DESC
            """, ("$id", account));
        var list = new List<(string, string, int)>();
        while (r.Read()) list.Add((r.GetString(0), r.GetString(1), r.GetInt32(2)));
        return list;
    }

    /// <summary>Everybody who has a seat in a running match.</summary>
    public HashSet<string> PlayersInMatches()
    {
        using var db = Open();
        using var r = Query(db, "SELECT p.account_id FROM matches m JOIN match_players p ON p.match_id = m.id WHERE m.status = 'running'");
        var set = new HashSet<string>();
        while (r.Read()) set.Add(r.GetString(0));
        return set;
    }

    /// <summary>The people in this account's newest running match, or nobody.</summary>
    public List<string> PlayersWith(string account)
    {
        var mine = MatchesOf(account);
        if (mine.Count == 0) return new List<string>();
        using var db = Open();
        using var r = Query(db, "SELECT account_id FROM match_players WHERE match_id = $id", ("$id", mine[0].id));
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    /// <summary>
    /// Takes a match's result: points, counts and history for everyone who joined. Only the first result of a running match
    /// counts, so a repeated report changes nothing. The caller has checked the signature; this still checks the content
    /// against the players the platform put in the match.
    /// </summary>
    public CreditResult CreditMatch(MatchResult result) => Write(db =>
    {
        var status = Scalar(db, "SELECT status FROM matches WHERE id = $id", ("$id", result.MatchId)) as string;
        if (status == "finished") return CreditResult.AlreadyCredited;
        if (status != "running") return CreditResult.Refused;

        var expected = new Dictionary<int, string>();
        using (var r = Query(db, "SELECT seat, account_id FROM match_players WHERE match_id = $id", ("$id", result.MatchId)))
            while (r.Read()) expected[r.GetInt32(0)] = r.GetString(1);
        bool valid = result.Seats.Count == expected.Count
            && result.Seats.Select(s => s.Seat).Distinct().Count() == expected.Count
            && result.Seats.Where(s => s.Placement != 0).Select(s => s.Placement).Distinct().Count() == result.Seats.Count(s => s.Placement != 0)
            && result.Seats.All(s => expected.GetValueOrDefault(s.Seat) == s.AccountId && s.Placement is >= 0 and <= 8
                && (s.Placement > 0 || !s.Joined) && s.Points >= 0 && s.Points <= _catalog.MaxMatchPoints);
        if (!valid) return CreditResult.Refused;

        Run(db, "UPDATE matches SET status = 'finished', ended_at = $now WHERE id = $id", ("$id", result.MatchId), ("$now", Now));
        foreach (var s in result.Seats.Where(s => s.Joined))
        {
            int points = s.Stayed ? s.Points : 0; // whoever leaves the bot to play on earns nothing
            Run(db, "UPDATE match_players SET joined = 1, placement = $place, patron = $patron, champion = $champion, points = $points WHERE match_id = $id AND seat = $seat",
                ("$id", result.MatchId), ("$seat", s.Seat), ("$place", s.Placement), ("$patron", s.Patron), ("$champion", s.Champion), ("$points", points));
            Run(db, "UPDATE accounts SET points = points + $points, games = games + 1, wins = wins + $win, top4 = top4 + $top4 WHERE id = $account",
                ("$account", s.AccountId), ("$points", points), ("$win", s.Placement == 1 ? 1 : 0), ("$top4", s.Placement <= 4 ? 1 : 0));
        }
        Rate(db, result);
        return CreditResult.Credited;
    });

    public long CountAccounts()
    {
        using var db = Open();
        return (long)Scalar(db, "SELECT COUNT(*) FROM accounts")!;
    }

    /// <summary>Copies the database while it's in use.</summary>
    public static void Backup(string from, string to)
    {
        if (!File.Exists(from)) throw new FileNotFoundException("No database at " + from);
        if (File.Exists(to)) throw new IOException(to + " exists already");
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = from, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = to, Pooling = false }.ToString());
        source.Open();
        target.Open();
        long started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        source.BackupDatabase(target);
        Check(target);
        Run(target, "INSERT INTO backups (taken_at) VALUES ($now)", ("$now", started));
        Run(target, "PRAGMA journal_mode = DELETE"); // one file, nothing beside it
    }

    /// <summary>Puts a copy made by <see cref="Backup"/> in the database's place. The platform must not be running.
    /// The database that was there is kept beside it.</summary>
    public static void Restore(string from, string to)
    {
        if (!File.Exists(from)) throw new FileNotFoundException("No backup at " + from);
        File.Copy(from, to + ".restoring", true);
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = to + ".restoring", Pooling = false }.ToString()))
        {
            db.Open();
            Check(db);
            Run(db, "UPDATE backups SET restored_at = $now WHERE restored_at IS NULL", ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        }
        // The write-ahead log belongs to the old database and must never meet the copy.
        foreach (var end in new[] { "", "-wal", "-shm" })
            if (File.Exists(to + end)) File.Move(to + end, to + ".before-restore" + end, true);
        File.Move(to + ".restoring", to);
    }

    private static void Check(SqliteConnection db)
    {
        if (Scalar(db, "PRAGMA integrity_check") as string != "ok") throw new InvalidDataException("The copy failed its integrity check");
    }

    // ---------------- helpers ----------------

    private T Write<T>(Func<SqliteConnection, T> action)
    {
        lock (_writeLock) // SQLite allows one writer; waiting here is cheaper than retrying there
        {
            using var db = Open();
            using var tx = db.BeginTransaction(); // BEGIN IMMEDIATE; rolled back if the action throws
            var result = action(db);
            tx.Commit();
            return result;
        }
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, (string name, object? value)[] args)
    {
        var cmd = db.CreateCommand(); // joins the connection's open transaction by itself
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static int Run(SqliteConnection db, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(db, sql, args);
        return cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection db, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(db, sql, args);
        return cmd.ExecuteScalar();
    }

    private static bool Exists(SqliteConnection db, string sql, params (string, object?)[] args) => Scalar(db, sql, args) != null;

    private static SqliteDataReader Query(SqliteConnection db, string sql, params (string, object?)[] args) => Command(db, sql, args).ExecuteReader();
}
