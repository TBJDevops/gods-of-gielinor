using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Pantheon.Common;

namespace Pantheon.Platform;

/// <summary>Accounts with a name and a password, and the rating.</summary>
public sealed partial class Store
{
    /// <summary>Signed-in computers per account; the one unused for longest is signed out first.</summary>
    private const int MaxSessions = 10;
    private const int PasswordRounds = 600_000;
    private static readonly TimeSpan BetweenNames = TimeSpan.FromDays(7);

    private static long NewSession() => BitConverter.ToInt64(RandomNumberGenerator.GetBytes(8)) & long.MaxValue;

    // ---------------- passwords ----------------

    /// <summary>salt (16 bytes) + PBKDF2-SHA256. Takes a moment on purpose: never call it inside a transaction.</summary>
    private static byte[] HashPassword(string password, byte[]? salt = null)
    {
        salt ??= RandomNumberGenerator.GetBytes(16);
        return salt.Concat(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password.Normalize()), salt, PasswordRounds, HashAlgorithmName.SHA256, 32)).ToArray();
    }

    private static readonly byte[] NoPassword = HashPassword("nobody");

    private static bool IsPassword(string password, byte[]? stored)
    {
        // An unknown name takes just as long, so the answer's time doesn't tell which names exist.
        bool same = CryptographicOperations.FixedTimeEquals(HashPassword(password, (stored ?? NoPassword)[..16]), stored ?? NoPassword);
        return same && stored != null;
    }

    /// <summary>A code to write down, e.g. K7QM-2XPA-…: the only way back in after a lost password, as there is no e-mail address.</summary>
    private static string NewRecoveryCode()
    {
        const string letters = "ABCDEFGHJKMNPQRSTVWXYZ23456789"; // nothing that looks like something else
        return string.Join("-", Enumerable.Range(0, 5).Select(_ => new string(Enumerable.Range(0, 4).Select(_ => letters[RandomNumberGenerator.GetInt32(letters.Length)]).ToArray())));
    }

    private static byte[] HashRecovery(string code) => Hash(new string(code.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()));

    // ---------------- register and sign in ----------------

    /// <summary>Gives a guest account a name nobody else has and a password. Everything in it stays. Returns the recovery code.</summary>
    public string Register(string account, string name, string password)
    {
        var hash = HashPassword(password);
        var code = NewRecoveryCode();
        Write(db =>
        {
            if (LoginOf(db, account) != null) throw new ApiError(409, "already_registered");
            FreeLogin(db, account, NameRules.Login(name));
            return Run(db, "UPDATE accounts SET name = $name, login = $login, password = $password, recovery = $recovery, registered_at = $now WHERE id = $id",
                ("$name", name), ("$login", NameRules.Login(name)), ("$password", hash), ("$recovery", HashRecovery(code)), ("$now", Now), ("$id", account));
        });
        return code;
    }

    /// <summary>Null if the name or the password is wrong.</summary>
    public TokenPair? SignIn(string name, string password)
    {
        string? account = null;
        byte[]? stored = null;
        using (var db = Open())
        using (var r = Query(db, "SELECT id, password FROM accounts WHERE login = $login", ("$login", NameRules.Login(name))))
            if (r.Read()) (account, stored) = (r.GetString(0), (byte[])r[1]);
        return IsPassword(password, stored) ? Write(db => NewSignIn(db, account!)) : null;
    }

    private TokenPair NewSignIn(SqliteConnection db, string account)
    {
        if (BannedUntil(db, account) > Now) throw new ApiError(403, "banned");
        var pair = NewToken(db, account, NewSession());
        Run(db, """
            DELETE FROM refresh_tokens WHERE account_id = $id AND session NOT IN
                (SELECT session FROM refresh_tokens WHERE account_id = $id GROUP BY session ORDER BY MAX(id) DESC LIMIT $n)
            """, ("$id", account), ("$n", MaxSessions));
        return pair;
    }

    /// <summary>A new password with the recovery code, which is used up: there is a new one in the answer. Signs out everywhere.</summary>
    public (TokenPair pair, string code)? Recover(string name, string code, string password)
    {
        var hash = HashPassword(password);
        var next = NewRecoveryCode();
        return Write<(TokenPair, string)?>(db =>
        {
            if (Scalar(db, "SELECT id FROM accounts WHERE login = $login AND recovery = $code", ("$login", NameRules.Login(name)), ("$code", HashRecovery(code))) is not string account) return null;
            Run(db, "UPDATE accounts SET password = $password, recovery = $code WHERE id = $id", ("$password", hash), ("$code", HashRecovery(next)), ("$id", account));
            Run(db, "DELETE FROM refresh_tokens WHERE account_id = $id", ("$id", account));
            return (NewSignIn(db, account), next);
        });
    }

    /// <summary>True if this is the account's password.</summary>
    public bool CheckPassword(string account, string password)
    {
        using var db = Open();
        return IsPassword(password, Scalar(db, "SELECT password FROM accounts WHERE id = $id", ("$id", account)) as byte[]);
    }

    /// <summary>Signs out every other computer.</summary>
    public void ChangePassword(string account, string password, long keepToken)
    {
        var hash = HashPassword(password);
        Write(db =>
        {
            Run(db, "UPDATE accounts SET password = $password WHERE id = $id AND login IS NOT NULL", ("$password", hash), ("$id", account));
            return Run(db, "DELETE FROM refresh_tokens WHERE account_id = $id AND session <> (SELECT session FROM refresh_tokens WHERE id = $keep)", ("$id", account), ("$keep", keepToken));
        });
    }

    /// <summary>Signs out the computer this token belongs to.</summary>
    public void SignOut(string account, long token) => Write(db =>
        Run(db, "DELETE FROM refresh_tokens WHERE account_id = $id AND session = (SELECT session FROM refresh_tokens WHERE id = $token)", ("$id", account), ("$token", token)));

    /// <summary>Removes the account and everything about it. Not during a match: its result names everybody who played.</summary>
    public void DeleteAccount(string account) => Write(db =>
    {
        if (Exists(db, "SELECT 1 FROM matches m JOIN match_players p ON p.match_id = m.id WHERE m.status = 'running' AND p.account_id = $id", ("$id", account))) throw new ApiError(409, "in_match");
        return Run(db, "DELETE FROM accounts WHERE id = $id", ("$id", account));
    });

    // ---------------- names ----------------

    private static string? LoginOf(SqliteConnection db, string account) => Scalar(db, "SELECT login FROM accounts WHERE id = $id", ("$id", account)) as string;

    private static void FreeLogin(SqliteConnection db, string account, string login)
    {
        if (Exists(db, "SELECT 1 FROM accounts WHERE login = $login AND id <> $id", ("$login", login), ("$id", account))) throw new ApiError(409, "name_taken");
    }

    private void Rename(SqliteConnection db, string account, string name)
    {
        if (Scalar(db, "SELECT name FROM accounts WHERE id = $id", ("$id", account)) as string == name) return;
        var old = LoginOf(db, account);
        var login = NameRules.Login(name);
        FreeLogin(db, account, login); // a guest can't carry a registered player's name either
        if (old != null)
        {
            if (!NameRules.IsUsername(name)) throw new ApiError(400, "bad_name");
            long changed = (long)Scalar(db, "SELECT name_changed_at FROM accounts WHERE id = $id", ("$id", account))!;
            if (old != login && changed > Now - (long)BetweenNames.TotalSeconds) throw new ApiError(409, "name_changed_recently");
            Run(db, "UPDATE accounts SET login = $login, name_changed_at = $changed WHERE id = $id", ("$login", login), ("$changed", old == login ? changed : Now), ("$id", account));
        }
        Run(db, "UPDATE accounts SET name = $name WHERE id = $id", ("$name", name), ("$id", account));
    }

    /// <summary>True if a registered player has this name.</summary>
    public bool IsTaken(string name)
    {
        using var db = Open();
        return Exists(db, "SELECT 1 FROM accounts WHERE login = $login", ("$login", NameRules.Login(name)));
    }

    // ---------------- bans ----------------

    private static long BannedUntil(SqliteConnection db, string account) => Scalar(db, "SELECT banned_until FROM accounts WHERE id = $id", ("$id", account)) as long? ?? 0;

    public bool IsBanned(string account)
    {
        using var db = Open();
        return BannedUntil(db, account) > Now;
    }

    public bool IsMuted(string account)
    {
        using var db = Open();
        return (Scalar(db, "SELECT muted_until FROM accounts WHERE id = $id", ("$id", account)) as long? ?? 0) > Now;
    }

    public void Mute(string account, TimeSpan time) => Write(db => Run(db, "UPDATE accounts SET muted_until = $until WHERE id = $id", ("$until", Now + (long)time.TotalSeconds), ("$id", account)));
    public void Ban(string account, TimeSpan time) => Write(db => Run(db, "UPDATE accounts SET banned_until = $until WHERE id = $id", ("$until", Now + (long)time.TotalSeconds), ("$id", account)));

    // ---------------- rating ----------------

    public int RatingOf(string account)
    {
        using var db = Open();
        return (int)(Scalar(db, "SELECT rating FROM accounts WHERE id = $id", ("$id", account)) as long? ?? Pantheon.Sim.Net.Ranks.Start);
    }

    /// <summary>
    /// After a ranked match every two people in it count as a duel that the better placed one won (Elo). Bots don't count, so
    /// playing against bots alone changes nothing. Leaving doesn't help: the placement counts, whoever played it out.
    /// </summary>
    private static void Rate(SqliteConnection db, MatchResult result)
    {
        if (Scalar(db, "SELECT ranked FROM matches WHERE id = $id", ("$id", result.MatchId)) is not 1L) return;
        var players = new List<(string id, int place, int rating, int games, int party)>();
        foreach (var s in result.Seats.Where(s => s.Joined && s.Placement > 0))
        {
            using var r = Query(db, "SELECT a.rating, a.rated_games, p.party FROM accounts a JOIN match_players p ON p.account_id = a.id AND p.match_id = $match WHERE a.id = $id", ("$id", s.AccountId), ("$match", result.MatchId));
            if (r.Read()) players.Add((s.AccountId, s.Placement, r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)));
        }
        foreach (var p in players)
        {
            // Friends who came together aren't compared with each other: they could lift one of them on purpose.
            var others = players.Where(o => o.id != p.id && (o.party != p.party || o.party == 0)).ToList();
            if (others.Count == 0) continue;
            if (p.place == 1) Run(db, "UPDATE accounts SET rated_wins = rated_wins + 1 WHERE id = $id", ("$id", p.id));
            double won = others.Sum(o => (p.place < o.place ? 1 : 0) - 1 / (1 + Math.Pow(10, (o.rating - p.rating) / 400.0)));
            // The more people, the more the result says. New players get to their place faster.
            double most = (p.games < 15 ? 60 : 36) * Math.Sqrt(others.Count / 7.0);
            int change = Math.Max((int)Math.Round(most * won / others.Count, MidpointRounding.AwayFromZero), 100 - p.rating);
            Run(db, "UPDATE accounts SET rating = rating + $change, rated_games = rated_games + 1 WHERE id = $id", ("$change", change), ("$id", p.id));
            Run(db, "UPDATE match_players SET rating_change = $change WHERE match_id = $match AND account_id = $id", ("$change", change), ("$match", result.MatchId), ("$id", p.id));
        }
    }
}
