using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Pantheon.Client.Net;
using Pantheon.Common;
using Pantheon.Platform;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>Accounts with a password, friends, parties, chat and rankings, with the game's own client code.</summary>
public class SocialTests
{
    private const string Password = "correct horse";

    private static CancellationToken After(int seconds) => new CancellationTokenSource(TimeSpan.FromSeconds(seconds)).Token;

    private static Task<TestPlatform> Platform(Action<PlatformOptions>? change = null) => TestPlatform.Start(null, o =>
    {
        o.GuestsPerHourPerAddress = o.SignInsPer10MinutesPerAddress = 1000;
        o.RequestsPerMinutePerAddress = 10000;
        change?.Invoke(o);
    });

    private static async Task<T> Ok<T>(Task<PlatformResult<T>> call)
    {
        var r = await call;
        Assert.True(r.Ok, r.Error);
        return r.Value;
    }

    /// <summary>A player with the hub open. Its events are pumped by <see cref="Until"/>, as the game's frames do.</summary>
    private sealed class Player : IDisposable
    {
        public required PlatformClient Client;
        public SocialClient Social = null!;
        public string Id => Social.You!.Id;
        public readonly List<string> Refused = new(), Done = new(), Tickets = new();
        public void Dispose() { Social.Dispose(); Client.Dispose(); }
    }

    private static async Task Until(Func<bool> condition, string what, params Player[] players)
    {
        await TestPlatform.WaitUntil(() => { foreach (var p in players) p.Social.Update(); return condition(); }, what, 10);
    }

    private static async Task<Player> Join(TestPlatform platform, string name, bool register = true)
    {
        var client = platform.Client();
        await Ok(client.CreateAccount(register ? "Guest" : name));
        if (register) await Ok(client.Register(name, Password));
        var p = new Player { Client = client, Social = new SocialClient(client) };
        p.Social.Refused += (code, _) => p.Refused.Add(code);
        p.Social.Done += (what, _) => p.Done.Add(what);
        p.Social.Ticket += p.Tickets.Add;
        await Until(() => p.Social.Connected, name + " is connected", p);
        return p;
    }

    private static async Task Befriend(Player a, Player b)
    {
        a.Social.AddFriend(b.Social.You!.Name);
        await Until(() => b.Social.Incoming.Count > 0, "the request arrives", a, b);
        b.Social.AddFriendById(a.Id);
        await Until(() => a.Social.IsFriend(b.Id) && b.Social.IsFriend(a.Id), "they are friends", a, b);
    }

    // ---------------- accounts ----------------

    [Fact]
    public async Task A_guest_registers_and_signs_in_on_another_computer_and_keeps_everything()
    {
        await using var platform = await Platform();
        using var home = platform.Client();
        var guest = await Ok(home.CreateAccount("Bob"));
        Assert.False(guest.Registered);
        var code = await Ok(home.Register("Zezima Two", Password));
        Assert.Matches("^([A-Z0-9]{4}-){4}[A-Z0-9]{4}$", code);

        using var laptop = platform.Client();
        Assert.Equal("wrong_password", (await laptop.SignIn("Zezima Two", "wrong horse")).Error);
        Assert.Equal("wrong_password", (await laptop.SignIn("Nobody Here", Password)).Error);
        await Ok(laptop.SignIn("zezima_two", Password)); // the same name, written another way
        var there = await Ok(laptop.GetProfile());
        Assert.Equal((guest.AccountId, "Zezima Two", true), (there.AccountId, there.Name, there.Registered));
        await Ok(home.GetProfile()); // both stay signed in

        // Signing out ends one computer, at once.
        await laptop.SignOut();
        Assert.False(laptop.HasAccount);
        await Ok(home.GetProfile());

        // Lost password: the code works once, gives a new one, and ends all other sessions.
        using var lost = platform.Client();
        Assert.Equal("wrong_password", (await lost.Recover("Zezima Two", "AAAA-BBBB-CCCC-DDDD-EEEE", "another horse")).Error);
        var next = await Ok(lost.Recover("Zezima Two", code.ToLowerInvariant().Replace("-", " "), "another horse"));
        Assert.NotEqual(code, next);
        Assert.Equal("signed_out", (await home.GetProfile()).Error);
        Assert.Equal("wrong_password", (await home.Recover("Zezima Two", code, "third horse")).Error);
        Assert.Equal("wrong_password", (await home.SignIn("Zezima Two", Password)).Error);

        // Changing it needs the old one.
        Assert.Equal("wrong_password", (await lost.ChangePassword("nope nope", "fourth horse")).Error);
        await Ok(lost.ChangePassword("another horse", "fourth horse"));
        await Ok(lost.GetProfile());
        await Ok(home.SignIn("Zezima Two", "fourth horse"));

        Assert.Equal("wrong_password", (await home.DeleteAccount("nope nope")).Error);
        await Ok(home.DeleteAccount("fourth horse"));
        Assert.Equal("wrong_password", (await lost.SignIn("Zezima Two", "fourth horse")).Error);
    }

    [Fact]
    public async Task Names_and_passwords_are_checked_and_a_taken_name_stays_taken()
    {
        await using var platform = await Platform();
        using var a = platform.Client();
        using var b = platform.Client();
        await Ok(a.CreateAccount("A"));
        await Ok(b.CreateAccount("B"));
        foreach (var bad in new[] { "ab", "<b>Bob</b>", "Вова Иван", "- -", "Bob (bot)" }) Assert.Equal("bad_name", (await a.Register(bad, Password)).Error);
        Assert.Equal("bad_password", (await a.Register("Iron Man", "short")).Error);
        await Ok(a.Register("Iron Man", Password));
        Assert.Equal("already_registered", (await a.Register("Other", Password)).Error);
        Assert.Equal("name_taken", (await b.Register("iron-man", Password)).Error);
        Assert.Equal("name_taken", (await b.SetName("IronMan")).Error); // a guest can't wear it either
        Assert.Equal("Adventurer", (await Ok(platform.Client().CreateAccount("Iron Man"))).Name);

        Assert.Equal("Steel Man", (await Ok(a.SetName("Steel Man"))).Name);
        Assert.Equal("name_changed_recently", (await a.SetName("Rune Man")).Error);
        Assert.Equal("STEEL man", (await Ok(a.SetName("STEEL man"))).Name); // the same name
        await Ok(b.Register("Iron Man", Password)); // free again
    }

    [Fact]
    public async Task Guessing_passwords_is_slowed_down()
    {
        await using var platform = await Platform(o => o.SignInsPer10MinutesPerAddress = 3);
        using var thief = platform.Client();
        for (int i = 0; i < 3; i++) Assert.Equal("wrong_password", (await thief.SignIn("Iron Man", "guess " + i)).Error);
        Assert.Equal("rate_limited", (await thief.SignIn("Iron Man", "guess 4")).Error);
    }

    [Fact]
    public async Task Wrong_passwords_lock_out_the_guesser_and_not_the_player()
    {
        await using var platform = await Platform(o => { o.SignInsPer10MinutesPerAddress = 1000; o.AddressHeader = "X-Real-IP"; });
        using var owner = platform.Client();
        await Ok(owner.CreateAccount("Guest"));
        await Ok(owner.Register("Iron Man", Password));
        async Task<HttpStatusCode> Try(string address, string password)
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.Add("X-Real-IP", address);
            return (await http.PostAsJsonAsync(platform.Url + "/v1/auth/login", new { name = "Iron Man", password })).StatusCode;
        }
        for (int i = 0; i < 15; i++) Assert.Equal(HttpStatusCode.Unauthorized, await Try("203.0.113.7", "guess " + i));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Try("203.0.113.7", Password));
        Assert.Equal(HttpStatusCode.OK, await Try("203.0.113.8", Password));
    }

    [Fact]
    public async Task A_new_password_ends_the_thiefs_connection()
    {
        await using var platform = await Platform();
        using var ann = await Join(platform, "Ann");
        using var thief = new Player { Client = platform.Client() };
        await Ok(thief.Client.SignIn("Ann", Password));
        thief.Social = new SocialClient(thief.Client);
        await Until(() => thief.Social.Connected, "the thief is in", thief, ann);
        await Ok(ann.Client.ChangePassword(Password, "a new password"));
        await Until(() => !thief.Social.Connected, "thrown out", thief, ann);
        for (int i = 0; i < 20; i++) { ann.Social.Update(); thief.Social.Update(); await Task.Delay(100); }
        Assert.False(thief.Social.Connected);
        await Until(() => ann.Social.Connected, "Ann is back by herself", ann);
    }

    [Fact]
    public void Reports_and_messages_cannot_fill_the_disk()
    {
        using var dir = new TempDir();
        var store = Setup.NewStore(dir);
        string a = store.CreateGuest("A").AccountId, b = store.CreateGuest("B").AccountId;
        for (int i = 0; i < 5; i++) store.Report(a, b, "the same");
        Assert.Single(store.OpenReports(100));
        for (int i = 0; i < 19; i++) store.Report(a, b, "line " + i);
        Assert.Equal("rate_limited", Assert.Throws<ApiError>(() => store.Report(a, b, "one more")).Code);
        store.CloseReport(null);
        Assert.Empty(store.OpenReports());
        Assert.Throws<ApiError>(() => store.Report(a, b, "closing them doesn't help today"));

        for (int i = 0; i < 130; i++) store.AddMessage(a, b, "m" + i);
        store.AddMessage(b, a, "answer");
        var kept = store.Messages(a, b, 1000);
        Assert.Equal((101, "m30", "answer"), (kept.Count, kept[0].Text, kept[^1].Text));
    }

    [Fact]
    public async Task The_website_sees_the_first_ten_and_nothing_private()
    {
        await using var platform = await Platform(o => o.WebOrigins.Add("https://example.org"));
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add("Origin", "https://example.org");
        var answer = await http.GetAsync(platform.Url + "/v1/top");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("https://example.org", answer.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("{\"players\":[]}", await answer.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(platform.Url + "/v1/leaderboard?by=rating")).StatusCode);
    }

    [Fact]
    public void Friends_who_search_together_cannot_lift_each_other()
    {
        using var dir = new TempDir();
        var store = Setup.NewStore(dir);
        var p = Enumerable.Range(0, 3).Select(i => store.CreateGuest("P" + i).AccountId).ToArray();
        foreach (var x in p) store.Register(x, "Player" + x[^4..], Password);
        MatchResult Play(string id, params int[] parties)
        {
            store.CreateMatch(id, p.Take(parties.Length).Select((x, i) => new MatchSeat(i, x, "x", Setup.Look, "duel_arena")).ToList(), true, parties);
            return new MatchResult(id, parties.Select((_, i) => new SeatResult(i, p[i], i + 1, null, null, 1, true, true)).ToList());
        }
        Assert.Equal(CreditResult.Credited, store.CreditMatch(Play("m1", 1, 1)));
        Assert.Equal(new[] { 1000, 1000 }, p.Take(2).Select(store.RatingOf));
        Assert.Empty(store.Leaderboard("wins", null));
        Assert.Equal(CreditResult.Credited, store.CreditMatch(Play("m2", 1, 1, 0)));
        Assert.True(store.RatingOf(p[0]) > 1000 && store.RatingOf(p[0]) == store.RatingOf(p[1]) && store.RatingOf(p[2]) < 1000);
        Assert.Equal(p[0], store.Leaderboard("wins", null).Single().Player.Id);
    }

    [Fact]
    public async Task An_old_game_is_told_to_update()
    {
        await using var platform = await Platform();
        using var http = new HttpClient();
        var tokens = await (await http.PostAsJsonAsync(platform.Url + "/v1/auth/guest", new { name = "Old" })).Content.ReadFromJsonAsync<Dictionary<string, object>>();
        foreach (var (version, status) in new[] { (null, 426), ("1", 426), ((Protocol.Version + 1).ToString(), 503), (Protocol.Version.ToString(), 200) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, platform.Url + "/v1/matchmaking") { Content = new StringContent("{\"mode\":\"normal\"}", Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens!["access_token"].ToString());
            if (version != null) request.Headers.Add(Protocol.Header, version);
            using var response = await http.SendAsync(request);
            Assert.Equal(status, (int)response.StatusCode);
        }
        using var client = platform.Client();
        Assert.Equal(Protocol.Version, (await Ok(client.GetInfo())).Protocol);
    }

    [Theory]
    [InlineData("0.8.1", "0.8.2", true)]
    [InlineData("0.9.0", "0.10.0", true)]
    [InlineData("0.8.2", "0.8.2", false)]
    [InlineData("0.8.3", "0.8.2", false)]
    [InlineData(null, "0.8.2", true)]
    [InlineData("nonsense", "0.8.2", true)]
    [InlineData(null, null, false)]
    public void Releases_compare_by_number(string? mine, string? newest, bool old) => Assert.Equal(old, Protocol.IsOlder(mine, newest));

    [Fact]
    public async Task Only_the_newest_release_may_play()
    {
        var list = "{\"version\":\"0.8.2\"}";
        var files = WebApplication.CreateSlimBuilder().Build();
        files.Urls.Add($"http://127.0.0.1:{Setup.FreePort()}");
        files.MapGet("/latest.json", () => list == "" ? Results.StatusCode(500) : Results.Text(list));
        await files.StartAsync();
        await using var _ = files;
        await using var platform = await Platform(o => { o.ReleaseUrl = files.Urls.First() + "/latest.json"; o.ReleaseCheckMs = 30; o.ReleaseGraceMs = 1500; o.MaxQueuedPerAddress = 100; });
        using var ann = await Join(platform, "Ann");
        using var bob = await Join(platform, "Bob");
        async Task<string> Release() => (await Ok(ann.Client.GetInfo())).Release;
        async Task Shows(string version) { for (int i = 0; await Release() != version; i++) { Assert.True(i < 200, "the platform sees " + version); await Task.Delay(30); } }
        async Task<string?> Play(string? release) { ann.Client.Release = release; return (await ann.Client.FindMatch(_ => { }, After(30))).Error; }

        await Shows("0.8.2");
        Assert.Equal(PlatformErrors.UpdateRequired, await Play("0.8.1"));
        Assert.Equal(PlatformErrors.UpdateRequired, await Play(null)); // the games of before this check
        Assert.Null(await Play("0.8.2"));

        // Both connected without saying their release: a party is no way around it.
        await Befriend(ann, bob);
        ann.Social.Invite(bob.Id);
        await Until(() => bob.Social.Invites.Count == 1, "the invitation arrives", ann, bob);
        bob.Social.Answer(bob.Social.Invites[0], true);
        await Until(() => ann.Social.Party?.Members.Count == 2, "a party of two", ann, bob);
        ann.Social.StartParty(true);
        await Until(() => ann.Refused.Contains(PlatformErrors.UpdateRequired), "the party is refused", ann, bob);
        Assert.Empty(bob.Tickets);

        // A new release leaves time for the browser version; a list that can't be read changes nothing.
        list = "{\"version\":\"0.8.3\"}";
        await Task.Delay(300);
        Assert.Equal("0.8.2", await Release());
        await Shows("0.8.3");
        foreach (var broken in new[] { "", "{}", "[1]", "nothing", "{\"version\":7}", "{\"version\":\"9.9\"}" }) { list = broken; await Task.Delay(100); }
        Assert.Equal("0.8.3", await Release());
    }

    [Fact]
    public async Task Only_the_websites_allowed_may_call_from_a_browser()
    {
        await using var platform = await Platform(o => o.WebOrigins.Add("https://play.example.com"));
        using var http = new HttpClient();
        async Task<bool> Allowed(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, platform.Url + "/v1/profile");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "PATCH");
            request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,x-pantheon-protocol");
            using var response = await http.SendAsync(request);
            return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var v) && v.Single() == origin;
        }
        Assert.True(await Allowed("https://play.example.com"));
        Assert.False(await Allowed("https://evil.example.com"));
    }

    // ---------------- friends and chat ----------------

    [Fact]
    public async Task Friends_find_each_other_see_what_the_other_does_and_talk()
    {
        await using var platform = await Platform();
        using var ann = await Join(platform, "Ann");
        using var bob = await Join(platform, "Bob");
        ann.Social.AddFriend("Nobody Here");
        ann.Social.AddFriend("Ann");
        await Until(() => ann.Refused.Count == 2, "both are refused", ann);
        Assert.Equal(new[] { "unknown_player", "thats_you" }, ann.Refused);

        ann.Social.Say(ChatChannels.Direct, "hello stranger", bob.Id);
        await Until(() => ann.Refused.Contains("not_friends"), "strangers can't write", ann, bob);
        await Befriend(ann, bob);
        Assert.True(ann.Social.Friends.Single().IsOnline);

        ann.Social.Say(ChatChannels.Direct, "  hi‮ <b>Bob</b>\n\nhow are   you ", bob.Id);
        await Until(() => bob.Social.Lines(ann.Id).Count == 1, "the message arrives", ann, bob);
        Assert.Equal("hi <b>Bob</b> how are you", bob.Social.Lines(ann.Id)[0].Text);
        Assert.True(bob.Social.IsUnread(ann.Id));
        Assert.False(ann.Social.IsUnread(bob.Id));

        // Away and back: the friend sees it, and the messages are still there.
        bob.Social.Dispose();
        await Until(() => !ann.Social.Friends.Single().IsOnline, "Bob is gone", ann);
        ann.Social.Say(ChatChannels.Direct, "are you there?", bob.Id);
        await Until(() => ann.Social.Lines(bob.Id).Count == 2, "it is sent", ann);
        using var back = new Player { Client = platform.Client() };
        await Ok(back.Client.SignIn("Bob", Password));
        back.Social = new SocialClient(back.Client);
        await Until(() => back.Social.Connected && ann.Social.Friends.Single().IsOnline, "Bob is back", ann, back);
        back.Social.LoadHistory(ann.Id);
        await Until(() => back.Social.Lines(ann.Id).Count == 2, "the history comes", back);
        Assert.Equal("are you there?", back.Social.Lines(ann.Id)[1].Text);

        ann.Social.RemoveFriend(bob.Id);
        await Until(() => ann.Social.Friends.Count == 0 && back.Social.Friends.Count == 0, "no friends any more", ann, back);
    }

    [Fact]
    public async Task Public_chat_reaches_everybody_but_not_those_who_block_and_not_from_guests()
    {
        PlatformOptions options = null!;
        await using var platform = await Platform(o => { options = o; o.Admins.Add("Mod Ash"); o.BlockedWords = "goblinface, imp brain"; });
        using var ann = await Join(platform, "Ann");
        using var bob = await Join(platform, "Bob");
        using var guest = await Join(platform, "Guest", register: false);
        using var mod = await Join(platform, "Mod Ash");
        Assert.False(mod.Social.Admin); // a name is no proof: names change hands
        mod.Social.Say(ChatChannels.Global, "/me");
        await Until(() => mod.Social.Lines("global").Any(l => l.Text.Contains(mod.Id)), "the id is shown", mod);
        options.Admins.Add(mod.Id);

        ann.Social.Say(ChatChannels.Global, "you GoblinFace");
        await Until(() => bob.Social.Lines("global").Count == 1 && guest.Social.Lines("global").Count == 1, "everybody hears it", ann, bob, guest, mod);
        Assert.Equal("you **********", bob.Social.Lines("global")[0].Text);
        guest.Social.Say(ChatChannels.Global, "me too");
        await Until(() => guest.Refused.Contains("register_first"), "guests only listen", guest);

        bob.Social.Report(bob.Social.Lines("global")[0].Id);
        bob.Social.Block(ann.Id);
        await Until(() => bob.Social.Blocked.Count == 1 && bob.Done.Contains("reported"), "blocked and reported", bob);
        ann.Social.Say(ChatChannels.Global, "again");
        ann.Social.AddFriend("Bob"); // goes nowhere, and doesn't say so
        await Until(() => guest.Social.Lines("global").Count == 2 && ann.Done.Contains("asked"), "the others hear it", ann, bob, guest);
        bob.Social.Update();
        Assert.Single(bob.Social.Lines("global"));
        Assert.Empty(bob.Social.Incoming);

        // Moderators see the report as it was said, and can act. Others can't.
        ann.Social.Say(ChatChannels.Global, "/ban 1 Bob");
        mod.Social.Say(ChatChannels.Global, "/reports");
        mod.Social.Say(ChatChannels.Global, "/mute 10 Ann");
        await Until(() => mod.Social.Lines("global").Any(l => l.From == null && l.Text.Contains("can't chat")) && ann.Refused.Contains("unknown_command"), "commands work", ann, mod);
        Assert.Contains(mod.Social.Lines("global"), l => l.Text.Contains("[global] you **********"));
        ann.Social.Say(ChatChannels.Global, "hello?");
        await Until(() => ann.Refused.Contains("muted"), "muted", ann);

        mod.Social.Say(ChatChannels.Global, "/ban 2 Ann");
        await Until(() => !ann.Social.Connected, "Ann is thrown out", ann, mod);
        Assert.Equal("banned", (await ann.Client.GetProfile()).Error);
        Assert.Equal("banned", (await platform.Client().SignIn("Ann", Password)).Error);
    }

    [Fact]
    public async Task An_admin_plans_an_update_and_every_game_counts_down()
    {
        PlatformOptions options = null!;
        await using var platform = await Platform(o => options = o);
        using var ann = await Join(platform, "Ann");
        using var mod = await Join(platform, "Mod Ash");
        options.Admins.Add(mod.Id);
        Assert.Null(ann.Social.UpdateAt);

        ann.Social.Say(ChatChannels.Global, "/update 30"); // not everybody's business
        await Until(() => ann.Refused.Contains("unknown_command"), "refused", ann, mod);
        foreach (var wrong in new[] { "/update", "/update 0", "/update -5", "/update 99999", "/update soon" }) mod.Social.Say(ChatChannels.Global, wrong);
        await Until(() => mod.Refused.Count(r => r == "unknown_command") == 5, "nonsense is refused", ann, mod);
        Assert.Null(ann.Social.UpdateAt);

        mod.Social.Say(ChatChannels.Global, "/update 60");
        await Until(() => ann.Social.UpdateAt != null && ann.Social.Lines("global").Any(l => l.Text.Contains("60 minutes")), "Ann sees it", ann, mod);
        Assert.InRange((ann.Social.UpdateAt!.Value - DateTime.UtcNow).TotalMinutes, 59, 60);
        Assert.InRange((ann.Social.ClosesAt!.Value - DateTime.UtcNow).TotalMinutes, 14, 15);
        using var late = await Join(platform, "Late"); // whoever comes later sees it too
        Assert.NotNull(late.Social.UpdateAt);

        mod.Social.Say(ChatChannels.Global, "/update 30");
        await Until(() => ann.Social.ClosesAt < DateTime.UtcNow, "too late for a game", ann, mod);
        Assert.Equal("maintenance", (await ann.Client.FindMatch(_ => { }, After(10))).Error);

        mod.Social.Say(ChatChannels.Global, "/update off");
        await Until(() => ann.Social.UpdateAt == null && late.Social.UpdateAt == null, "called off", ann, mod, late);
    }

    [Fact]
    public async Task Shouting_is_slowed_down_and_broken_messages_end_nothing()
    {
        await using var platform = await Platform();
        using var ann = await Join(platform, "Ann");
        for (int i = 0; i < 12; i++) ann.Social.Say(ChatChannels.Global, "spam " + i);
        await Until(() => ann.Refused.Contains("slow_down"), "too fast", ann);
        Assert.InRange(ann.Social.Lines("global").Count, 5, 7);
        ann.Social.Say("nonsense", "x");
        ann.Social.Say(ChatChannels.Match, "x");
        ann.Social.Say(ChatChannels.Global, new string('x', 5000)); // too long for the protocol: this one costs the connection
        await Until(() => !ann.Social.Connected, "cut off", ann);
        await Until(() => ann.Social.Connected, "and back again", ann);

        // Without a valid token nobody gets in.
        using var socket = new SystemSocket();
        await socket.Connect(ann.Client.SocialUri, 5000, After(5));
        await socket.Send("{\"type\":\"hello\",\"token\":\"nonsense\"}", After(5));
        Assert.Null(await socket.Receive(After(5)));
        Assert.Equal(CloseCodes.BadJoin, socket.CloseCode);
    }

    // ---------------- parties ----------------

    [Fact]
    public async Task A_party_gets_into_the_same_match_and_talks_there()
    {
        await using var platform = await Platform(o => o.QueueWaitMs = 1000);
        using var ann = await Join(platform, "Ann");
        using var bob = await Join(platform, "Bob");
        using var cat = await Join(platform, "Cat");
        cat.Social.Invite(ann.Id);
        await Until(() => cat.Refused.Contains("not_friends"), "only friends", cat);
        await Befriend(ann, bob);

        ann.Social.Invite(bob.Id);
        await Until(() => bob.Social.Invites.Count == 1, "the invitation arrives", ann, bob);
        bob.Social.Answer(bob.Social.Invites[0], true);
        await Until(() => ann.Social.Party?.Members.Count == 2 && bob.Social.Party?.Members.Count == 2, "a party of two", ann, bob);
        Assert.True(ann.Social.IsLeader);
        bob.Social.StartParty(false);
        await Until(() => bob.Refused.Contains("not_leader"), "only the leader starts", bob);

        ann.Social.StartParty(true);
        await Until(() => ann.Tickets.Count == 1 && bob.Tickets.Count == 1, "both get a ticket", ann, bob);
        var tickets = await Task.WhenAll(new[] { ann, bob }.Select(p => Ok(p.Client.FindMatch(_ => { }, After(30), p.Tickets[0]))));
        Assert.Equal(tickets[0].Url, tickets[1].Url);
        await Until(() => cat.Social.Connected && ann.Social.Friends.Single().Status == "match", "friends see it", ann, bob, cat);

        ann.Social.Say(ChatChannels.Match, "good luck");
        ann.Social.Say(ChatChannels.Party, "let's go");
        await Until(() => bob.Social.Lines("match").Count == 1 && bob.Social.Lines("party").Count == 1, "Bob reads it", ann, bob, cat);
        Assert.Empty(cat.Social.Lines("match"));

        bob.Social.LeaveParty();
        await Until(() => ann.Social.Party == null && bob.Social.Party == null, "one alone is no party", ann, bob);
    }

    // ---------------- the queue and the ranking ----------------

    private sealed class Allocator : IMatchAllocator
    {
        public bool HasCapacity => true;
        public int Running => 0;
        public bool Draining { get; set; }
        public (long, double) Usage() => (0, 0);
        public readonly List<MatchRequest> Started = new();
        public Task<string> Start(MatchRequest r) { Started.Add(r); return Task.FromResult("ws://m/" + r.MatchId); }
    }

    [Fact]
    public async Task The_queue_keeps_parties_together_and_puts_similar_players_into_one_match()
    {
        using var dir = new TempDir();
        var clock = new TestClock();
        var store = Setup.NewStore(dir, clock);
        var allocator = new Allocator();
        var queue = new Matchmaker(new PlatformOptions { QueueWaitMs = 30000 }, store, allocator, new PlatformKeys(new byte[32]), new UpdatePlan(new PlatformOptions(), clock), clock, NullLogger<Matchmaker>.Instance);
        string New(string name) => store.CreateGuest(name).AccountId;

        var strong = Enumerable.Range(0, 7).Select(i => New("Strong" + i)).ToList();
        for (int m = 0; m < 12; m++) // they beat seven weak ones each time
        {
            var weak = New("Weak");
            foreach (var s in strong) store.CreditMatch(Setup.PlayMatch(store, $"x{m}{s}", (s, 1, 0, true), (weak, 2, 0, true)));
        }
        Assert.All(strong, s => Assert.True(store.RatingOf(s) > 1080));

        var first = New("First");
        queue.Join(first, "1");
        clock.Advance(TimeSpan.FromMilliseconds(10));
        foreach (var s in strong) queue.Join(s, "2");
        clock.Advance(TimeSpan.FromMilliseconds(10));
        var party = Enumerable.Range(0, 3).Select(i => new QueuePlayer(New("Party" + i), "3")).ToList();
        queue.Join(party, false);
        var normal = Enumerable.Range(0, 4).Select(i => New("Normal" + i)).ToList();
        foreach (var n in normal) queue.Join(n, "4");

        await Task.WhenAll(queue.Tick());
        var match = Assert.Single(allocator.Started); // the strong ones alone are seven: they wait a little longer
        Assert.Equal(party.Select(p => p.Account).Concat(normal).Append(first).Order(), match.Seats.Select(s => s.AccountId).Order());
        Assert.True(match.Ranked);

        // A private party starts at once, and one who leaves takes the party along.
        queue.Join(party, true);
        await Task.WhenAll(queue.Tick());
        Assert.Equal((3, false), (allocator.Started[1].Seats.Count, allocator.Started[1].Ranked));
    }

    [Fact]
    public void The_rating_follows_placements_among_people_only()
    {
        using var dir = new TempDir();
        var store = Setup.NewStore(dir);
        var p = Enumerable.Range(0, 3).Select(i => store.CreateGuest("P" + i).AccountId).ToArray();
        store.CreditMatch(Setup.PlayMatch(store, "m1", (p[0], 2, 10, true), (p[1], 5, 5, true), (p[2], 8, 0, false)));
        var ratings = p.Select(store.RatingOf).ToArray();
        Assert.True(ratings[0] > 1000 && ratings[2] < 1000);
        Assert.Equal(1000, ratings[1]);
        Assert.Equal(3000, ratings.Sum());
        Assert.Equal(ratings[0] - 1000, store.GetProfile(p[0])!.History[0].RatingChange);

        store.CreditMatch(Setup.PlayMatch(store, "m2", (p[0], 8, 0, true))); // alone with bots
        Assert.Equal(ratings[0], store.RatingOf(p[0]));

        // Private matches pay points but don't count.
        store.CreateMatch("m3", new[] { new MatchSeat(0, p[0], "x", Setup.Look, "duel_arena"), new MatchSeat(1, p[1], "x", Setup.Look, "duel_arena") }, ranked: false);
        Assert.Equal(CreditResult.Credited, store.CreditMatch(new MatchResult("m3", new() { new(0, p[0], 8, null, null, 1, true, true), new(1, p[1], 1, null, null, 9, true, true) })));
        Assert.Equal(ratings, p.Select(store.RatingOf));

        // Only registered players are listed, except among friends.
        Assert.Empty(store.Leaderboard("rating", null));
        for (int i = 0; i < 3; i++) store.Register(p[i], "Player " + i, Password);
        Assert.Equal(new[] { "Player 0", "Player 1", "Player 2" }, store.Leaderboard("rating", null).Select(r => r.Player.Name));
        Assert.Equal((1, 3), (store.PlaceOf(p[0], "rating"), store.PlaceOf(p[2], "rating")));
        Assert.Empty(store.Leaderboard("wins", null)); // Player 1 only won in private
        store.Befriend(p[0], p[2]);
        store.Befriend(p[2], p[0]);
        Assert.Equal(2, store.Leaderboard("rating", p[0]).Count);
        Assert.Throws<ApiError>(() => store.Leaderboard("points; DROP TABLE accounts", null));
    }
}
