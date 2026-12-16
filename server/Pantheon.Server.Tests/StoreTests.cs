using Microsoft.Data.Sqlite;
using Pantheon.Common;
using Pantheon.Platform;
using Pantheon.Sim.Campaign;

namespace Pantheon.Server.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly TestClock _clock = new();
    private readonly Store _store;

    public StoreTests() => _store = Setup.NewStore(_dir, _clock);
    public void Dispose() => _dir.Dispose();

    private string AccountWith(int points)
    {
        var id = _store.CreateGuest("Tester").AccountId;
        while (points > 0)
        {
            int part = Math.Min(points, 500);
            Assert.Equal(CreditResult.Credited, _store.CreditMatch(Setup.PlayMatch(_store, "m" + Store.RandomId(), (id, 1, part, true))));
            points -= part;
        }
        return id;
    }

    private static string Code(Action action) => Assert.Throws<ApiError>(action).Code;

    // ---------------- tokens ----------------

    [Fact]
    public void Refreshing_rotates_the_token()
    {
        var first = _store.CreateGuest("A");
        var second = _store.Refresh(first.RefreshToken, out _)!;
        Assert.Equal(first.AccountId, second.AccountId);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.False(_store.ConfirmToken(second.RefreshId, "somebody else")); // ids are given out again after a restore
        Assert.True(_store.ConfirmToken(second.RefreshId, second.AccountId)); // the client has used the new pair
        Assert.Null(_store.Refresh(first.RefreshToken, out var reused));
        Assert.Equal(first.AccountId, reused);
        Assert.NotNull(_store.Refresh(second.RefreshToken, out reused)); // the real one still works
        Assert.Null(reused);
    }

    [Fact]
    public void A_lost_answer_does_not_lock_the_player_out()
    {
        var first = _store.CreateGuest("A");
        var lost = _store.Refresh(first.RefreshToken, out _)!;
        var second = _store.Refresh(first.RefreshToken, out _);
        Assert.NotNull(second);
        Assert.Null(_store.Refresh(lost.RefreshToken, out _)); // only one of the two can live
        Assert.False(_store.ConfirmToken(lost.RefreshId, lost.AccountId));
        // Using the new refresh token also ends the old one, even if its access token never was used.
        Assert.NotNull(_store.Refresh(second!.RefreshToken, out _));
        Assert.Null(_store.Refresh(first.RefreshToken, out _));
    }

    [Fact]
    public void Refresh_tokens_expire_and_unknown_ones_are_refused()
    {
        var pair = _store.CreateGuest("A");
        Assert.Null(_store.Refresh("nonsense", out _));
        _clock.Advance(TimeSpan.FromDays(401));
        Assert.Null(_store.Refresh(pair.RefreshToken, out _));
    }

    [Fact]
    public void Tokens_are_not_in_the_database()
    {
        var pair = _store.CreateGuest("A");
        _store.Refresh(pair.RefreshToken, out _);
        SqliteConnection.ClearAllPools(); // closes the files, which also empties the WAL into the database
        foreach (var file in Directory.GetFiles(_dir.Path))
            Assert.DoesNotContain(pair.RefreshToken, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file)));
    }

    // ---------------- unlocks ----------------

    [Fact]
    public void Unlocking_takes_the_points_once()
    {
        var id = AccountWith(200);
        Assert.Equal("not_owned", Code(() => _store.UpdateProfile(id, null, new Dictionary<string, string?> { ["board"] = "lumbridge_castle" })));
        var p = _store.Unlock(id, "board", "lumbridge_castle"); // 150
        Assert.Equal(50, p.Points);
        Assert.Contains("lumbridge_castle", p.Unlocked["board"]);
        Assert.Equal("already_unlocked", Code(() => _store.Unlock(id, "board", "lumbridge_castle")));
        Assert.Equal("already_unlocked", Code(() => _store.Unlock(id, "board", "duel_arena"))); // free
        Assert.Equal("not_enough_points", Code(() => _store.Unlock(id, "frame", "steel"))); // 75
        Assert.Equal("unknown_item", Code(() => _store.Unlock(id, "board", "nowhere")));
        Assert.Equal("unknown_item", Code(() => _store.Unlock(id, "name = 'x' --", "imp")));
        Assert.Equal("unknown_item", Code(() => _store.Unlock(id, null, null)));
        Assert.Equal(50, _store.GetProfile(id)!.Points);
        Assert.Equal("lumbridge_castle", _store.UpdateProfile(id, null, new Dictionary<string, string?> { ["board"] = "lumbridge_castle" }).Board);
    }

    [Fact]
    public void Points_cannot_be_spent_twice_at_the_same_time()
    {
        var id = AccountWith(150);
        string[] frames = { "steel", "mithril" }, boards = { "lumbridge_castle" }; // 75, 150, 150: only one of them, or steel
        int bought = 0;
        Parallel.For(0, 60, i =>
        {
            try
            {
                if (i % 3 == 0) _store.Unlock(id, "board", boards[0]); else _store.Unlock(id, "frame", frames[i % 3 - 1]);
                Interlocked.Increment(ref bought);
            }
            catch (ApiError) { }
        });
        var p = _store.GetProfile(id)!;
        Assert.Equal(1, bought);
        Assert.True(p.Points is 0 or 75);
    }

    [Fact]
    public void Points_always_equal_what_was_earned_minus_what_was_spent()
    {
        var id = AccountWith(700);
        _store.Unlock(id, "icon", "starlight");
        _store.Unlock(id, "title", "champion");
        Assert.Equal(700 - 100 - 300, _store.GetProfile(id)!.Points);
        using var db = new SqliteConnection("Data Source=" + _dir.File("platform.db"));
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM accounts a WHERE points != (SELECT COALESCE(SUM(points), 0) FROM match_players WHERE account_id = a.id) - (SELECT COALESCE(SUM(price), 0) FROM unlocks WHERE account_id = a.id)";
        Assert.Equal(0L, cmd.ExecuteScalar());
    }

    [Fact]
    public void Campaign_progress_gives_its_rewards_and_never_points()
    {
        var c = Setup.Catalog.Campaigns[0];
        var won = new CampaignProgress();
        foreach (var ch in c.Chapters) won.Record(c, ch.Id, Difficulties.Adventurer, new[] { true, false, false });
        var id = AccountWith(100);

        var (profile, progress) = _store.SyncCampaigns(id, won);
        Assert.Equal(100, profile.Points);
        foreach (var r in c.Rewards) Assert.Equal(r.When is "chapter" or "finish", profile.Unlocked[r.Slot].Contains(r.Id));
        var board = c.Rewards.First(r => r.Slot == "board");
        Assert.Equal(board.Id, _store.UpdateProfile(id, null, new Dictionary<string, string?> { ["board"] = board.Id }).Board);

        // An empty device takes nothing away and learns what the others did. Once more changes nothing.
        (profile, progress) = _store.SyncCampaigns(id, new CampaignProgress());
        Assert.Contains(board.Id, profile.Unlocked["board"]);
        Assert.True(progress.CampaignFinished(c, Difficulties.Adventurer));
        Assert.Equal(progress.ToJson(), _store.SyncCampaigns(id, won).progress.ToJson());

        // Another account has none of it, and it goes when the account goes.
        var other = _store.CreateGuest("B").AccountId;
        Assert.DoesNotContain(board.Id, _store.SyncCampaigns(other, new CampaignProgress()).profile.Unlocked["board"]);
        Assert.Equal("unauthorized", Code(() => _store.SyncCampaigns("nobody", won)));
    }

    [Fact]
    public void Every_campaign_reward_can_be_given()
    {
        foreach (var r in Setup.Catalog.Campaigns.SelectMany(c => c.Rewards)) Assert.Equal("campaign", Setup.Catalog.Find(r.Slot, r.Id)?.Source);
    }

    [Fact]
    public void Campaign_rewards_are_neither_free_nor_for_sale()
    {
        var json = File.ReadAllText(Path.Combine(Setup.DataDir, "cosmetics.json"))
            .Replace("\"titles\": [", "\"titles\": [{\"id\": \"hero\", \"name\": \"Hero\", \"source\": \"campaign\"}, {\"id\": \"hero2\", \"name\": \"Hero\", \"price\": 0, \"source\": \"campaign\"},");
        var catalog = new Catalog(File.ReadAllText(Path.Combine(Setup.DataDir, "boards.json")), json);
        using var dir = new TempDir();
        var store = Setup.NewStore(dir, catalog: catalog);
        var id = store.CreateGuest("A").AccountId;
        foreach (var title in new[] { "hero", "hero2" })
        {
            Assert.DoesNotContain(title, store.GetProfile(id)!.Unlocked["title"]);
            Assert.Equal("not_for_sale", Code(() => store.Unlock(id, "title", title)));
            Assert.Equal("not_owned", Code(() => store.UpdateProfile(id, null, new Dictionary<string, string?> { ["title"] = title })));
        }
    }

    // ---------------- matches ----------------

    [Fact]
    public void A_match_is_credited_exactly_once()
    {
        string a = _store.CreateGuest("A").AccountId, b = _store.CreateGuest("B").AccountId;
        var result = Setup.PlayMatch(_store, "m1", (a, 1, 120, true), (b, 5, 35, true));
        var credits = new System.Collections.Concurrent.ConcurrentBag<CreditResult>();
        Parallel.For(0, 20, _ => credits.Add(_store.CreditMatch(result)));
        Assert.Equal(1, credits.Count(c => c == CreditResult.Credited));
        Assert.Equal(19, credits.Count(c => c == CreditResult.AlreadyCredited));
        var p = _store.GetProfile(a)!;
        Assert.Equal((120, 1, 1, 1), (p.Points, p.Games, p.Wins, p.Top4));
        Assert.Equal(("saradomin", "vannaka", 1, 120), (p.History.Single().Patron, p.History.Single().Champion, p.History.Single().Placement, p.History.Single().Points));
        var q = _store.GetProfile(b)!;
        Assert.Equal((35, 1, 0, 0), (q.Points, q.Games, q.Wins, q.Top4));
    }

    [Fact]
    public void Leaving_earns_nothing_and_not_joining_does_not_count()
    {
        string a = _store.CreateGuest("A").AccountId, b = _store.CreateGuest("B").AccountId;
        var result = Setup.PlayMatch(_store, "m1", (a, 2, 90, false), (b, 3, 70, false));
        result.Seats[1] = result.Seats[1] with { Joined = false };
        Assert.Equal(CreditResult.Credited, _store.CreditMatch(result));
        Assert.Equal((0, 1), (_store.GetProfile(a)!.Points, _store.GetProfile(a)!.Games));
        Assert.Equal((0, 0), (_store.GetProfile(b)!.Points, _store.GetProfile(b)!.Games));
        Assert.Empty(_store.GetProfile(b)!.History);
    }

    [Fact]
    public void Results_that_do_not_fit_the_match_are_refused()
    {
        string a = _store.CreateGuest("A").AccountId, b = _store.CreateGuest("B").AccountId;
        var good = Setup.PlayMatch(_store, "m1", (a, 1, 100, true), (b, 2, 50, true));
        MatchResult With(int i, SeatResult s) { var seats = good.Seats.ToList(); seats[i] = s; return new MatchResult("m1", seats); }
        var bad = new[]
        {
            good with { MatchId = "m2" },
            new MatchResult("m1", good.Seats.Take(1).ToList()),
            With(1, good.Seats[0]),
            With(1, good.Seats[1] with { AccountId = a }),
            With(1, good.Seats[1] with { Placement = 1 }),
            With(1, good.Seats[1] with { Placement = 9 }),
            With(1, good.Seats[1] with { Placement = 0 }),
            With(1, good.Seats[1] with { Points = -5 }),
            With(1, good.Seats[1] with { Points = 1_000_000 }),
        };
        Assert.All(bad, r => Assert.Equal(CreditResult.Refused, _store.CreditMatch(r)));
        Assert.Equal(CreditResult.Credited, _store.CreditMatch(good));
        Assert.Equal(150, _store.GetProfile(a)!.Points + _store.GetProfile(b)!.Points);
    }

    [Fact]
    public void A_failed_match_gives_nothing_afterwards()
    {
        var a = _store.CreateGuest("A").AccountId;
        var result = Setup.PlayMatch(_store, "m1", (a, 1, 100, true));
        Assert.Single(_store.MatchesOf(a));
        Assert.True(_store.FailMatch("m1"));
        Assert.False(_store.FailMatch("m1"));
        Assert.Equal(CreditResult.Refused, _store.CreditMatch(result));
        Assert.Empty(_store.MatchesOf(a));
        Assert.Equal(0, _store.GetProfile(a)!.Points);
    }

    // ---------------- the file ----------------

    [Fact]
    public void A_backup_taken_while_in_use_opens_with_everything_in_it()
    {
        var id = AccountWith(150);
        _store.Unlock(id, "board", "lumbridge_castle");
        using var other = new TempDir();
        Store.Backup(_dir.File("platform.db"), other.File("platform.db"));
        var restored = Setup.NewStore(other);
        Assert.Contains("lumbridge_castle", restored.GetProfile(id)!.Unlocked["board"]);
        Assert.Throws<IOException>(() => Store.Backup(_dir.File("platform.db"), other.File("platform.db")));
    }

    [Fact]
    public void After_a_restore_players_keep_the_accounts_they_used_since_the_backup()
    {
        var store = Setup.NewStore(_dir); // real time here, like the backup itself
        var old = store.CreateGuest("Old");
        Store.Backup(_dir.File("platform.db"), _dir.File("backup.db"));
        var current = store.Refresh(old.RefreshToken, out _)!;
        store.ConfirmToken(current.RefreshId, current.AccountId);
        var newcomer = store.CreateGuest("New");
        SqliteConnection.ClearAllPools();

        Store.Restore(_dir.File("backup.db"), _dir.File("platform.db"));
        var restored = Setup.NewStore(_dir);
        Assert.True(File.Exists(_dir.File("platform.db.before-restore")));
        var next = restored.Refresh(current.RefreshToken, out _);
        Assert.Equal(old.AccountId, next!.AccountId);
        Assert.True(restored.ConfirmToken(next.RefreshId, next.AccountId));
        Assert.Null(restored.Refresh(current.RefreshToken, out _)); // from here on the usual rules
        Assert.Null(restored.Refresh(newcomer.RefreshToken, out _)); // this account isn't in the backup
        Assert.Null(restored.Refresh(current.RefreshToken[..^4] + "AAAA", out _));
    }

    /// <summary>The database after: a backup, then more rotations, then restoring that backup.</summary>
    private (Store store, string stolen, string current) RestoreWithAStolenToken()
    {
        var store = Setup.NewStore(_dir, _clock);
        _clock.Advance(TimeSpan.FromSeconds(-30)); // the backup itself uses real time, so these tokens are made around it
        var first = store.CreateGuest("Victim");
        Store.Backup(_dir.File("platform.db"), _dir.File("backup.db"));
        _clock.Advance(TimeSpan.FromSeconds(40));
        var stolen = store.Refresh(first.RefreshToken, out _)!;
        _clock.Advance(TimeSpan.FromSeconds(1));
        var current = store.Refresh(stolen.RefreshToken, out _)!;
        store.ConfirmToken(current.RefreshId, current.AccountId);
        SqliteConnection.ClearAllPools();
        Store.Restore(_dir.File("backup.db"), _dir.File("platform.db"));
        using var db = new SqliteConnection("Data Source=" + _dir.File("platform.db"));
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE backups SET restored_at = restored_at + 60";
        cmd.ExecuteNonQuery();
        return (Setup.NewStore(_dir, _clock), stolen.RefreshToken, current.RefreshToken);
    }

    [Fact]
    public void After_a_restore_a_replaced_token_is_refused_once_the_player_is_back()
    {
        var (store, stolen, current) = RestoreWithAStolenToken();
        Assert.NotNull(store.Refresh(current, out _));
        Assert.Null(store.Refresh(stolen, out _));
    }

    [Fact]
    public void After_a_restore_the_player_takes_the_account_back_from_a_replaced_token()
    {
        var (store, stolen, current) = RestoreWithAStolenToken();
        var thief = store.Refresh(stolen, out _)!;
        Assert.True(store.ConfirmToken(thief.RefreshId, thief.AccountId));
        Assert.NotNull(store.Refresh(current, out _));
        Assert.False(store.ConfirmToken(thief.RefreshId, thief.AccountId));
        Assert.Null(store.Refresh(thief.RefreshToken, out _));
        Assert.Null(store.Refresh(stolen, out _));
    }

    [Fact]
    public void Old_refresh_tokens_do_not_pile_up()
    {
        var pair = _store.CreateGuest("A");
        for (int i = 0; i < 50; i++) pair = _store.Refresh(pair.RefreshToken, out _)!;
        using var db = new SqliteConnection("Data Source=" + _dir.File("platform.db"));
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM refresh_tokens";
        Assert.InRange((long)cmd.ExecuteScalar()!, 1, 10);
    }

    [Fact]
    public void A_database_from_a_newer_version_is_left_alone()
    {
        using (var db = new SqliteConnection("Data Source=" + _dir.File("platform.db")))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 999";
            cmd.ExecuteNonQuery();
        }
        Assert.Throws<InvalidOperationException>(() => Setup.NewStore(_dir));
    }
}
