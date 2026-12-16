using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Pantheon.Sim.Campaign;
using Pantheon.Client.Net;
using Pantheon.Common;
using Pantheon.Platform;
using Pantheon.Sim.Net;

namespace Pantheon.Server.Tests;

/// <summary>The HTTP API, called raw and through the client's PlatformClient.</summary>
public class PlatformApiTests
{
    private static async Task<T> Ok<T>(Task<PlatformResult<T>> call)
    {
        var r = await call;
        Assert.True(r.Ok, r.Error);
        return r.Value;
    }

    private static async Task<(int status, string error)> Raw(string url, HttpMethod method, string? body = null, string? token = null, string? signature = null)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(method, url);
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (signature != null) request.Headers.Add(RequestSignature.Header, signature);
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        using var json = text.StartsWith('{') ? JsonDocument.Parse(text) : null;
        return ((int)response.StatusCode, json != null && json.RootElement.TryGetProperty("error", out var e) ? e.GetString()! : "");
    }

    [Fact]
    public async Task Bad_requests_get_clear_refusals()
    {
        await using var p = await TestPlatform.Start();
        var url = p.Url;
        Assert.Equal((401, "unauthorized"), await Raw(url + "/v1/profile", HttpMethod.Get));
        Assert.Equal((401, "unauthorized"), await Raw(url + "/v1/profile", HttpMethod.Get, token: "abc.def"));
        Assert.Equal((401, "unauthorized"), await Raw(url + "/v1/matchmaking", HttpMethod.Post, "{\"mode\":\"normal\"}"));
        Assert.Equal((401, "invalid_token"), await Raw(url + "/v1/auth/refresh", HttpMethod.Post, "{\"refresh_token\":\"x\"}"));
        Assert.Equal((401, "invalid_token"), await Raw(url + "/v1/auth/refresh", HttpMethod.Post, "{}"));
        Assert.Equal((400, "bad_request"), await Raw(url + "/v1/auth/guest", HttpMethod.Post, "nope"));
        Assert.Equal((400, "bad_request"), await Raw(url + "/v1/auth/guest", HttpMethod.Post, new string('[', 5000)));
        Assert.Equal((413, "too_large"), await Raw(url + "/v1/auth/guest", HttpMethod.Post, "{\"name\":\"" + new string('a', 20000) + "\"}"));
        Assert.Equal((404, "not_found"), await Raw(url + "/v1/nothing", HttpMethod.Get));
        Assert.Equal((200, ""), await Raw(url + "/healthz", HttpMethod.Get));
    }

    [Fact]
    public async Task The_internal_side_is_not_on_the_public_port()
    {
        await using var p = await TestPlatform.Start();
        foreach (var path in new[] { "/metrics", "/Metrics", "//metrics", "/v1/../metrics", "/%6detrics" })
            Assert.Equal(404, (await Raw(p.Url + path, HttpMethod.Get)).status);
        foreach (var path in new[] { "/admin/drain", "/internal/matches/m1/result" })
            Assert.Equal(404, (await Raw(p.Url + path, HttpMethod.Post)).status);
        Assert.Equal(404, (await Raw(p.InternalUrl + "/v1/profile", HttpMethod.Get)).status);
        Assert.Equal(200, (await Raw(p.InternalUrl + "/metrics", HttpMethod.Get)).status);
        Assert.Equal(200, (await Raw(p.InternalUrl + "/admin/drain", HttpMethod.Post)).status);
        using var client = p.Client();
        await Ok(client.CreateAccount("A"));
        Assert.Equal(PlatformErrors.Maintenance, (await client.FindMatch(_ => { }, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Only_the_match_itself_can_report_its_result()
    {
        await using var p = await TestPlatform.Start();
        var keys = new PlatformKeys(p.Options.LoadOrCreateKey());
        var account = p.Store.CreateGuest("A").AccountId;
        var body = JsonSerializer.Serialize(Setup.PlayMatch(p.Store, "m1", (account, 1, 100, true)), Wire.Json);
        var url = p.InternalUrl + "/internal/matches/m1/result";
        string Sign(string match) => RequestSignature.Create(keys.ForMatch(match), match, Encoding.UTF8.GetBytes(body), DateTimeOffset.UtcNow);

        Assert.Equal((401, "bad_signature"), await Raw(url, HttpMethod.Post, body));
        Assert.Equal((401, "bad_signature"), await Raw(url, HttpMethod.Post, body, signature: Sign("m2")));
        Assert.Equal((401, "bad_signature"), await Raw(url, HttpMethod.Post, body.Replace("100", "101"), signature: Sign("m1")));
        Assert.Equal(0, p.Store.GetProfile(account)!.Points);
        Assert.Equal((200, ""), await Raw(url, HttpMethod.Post, body, signature: Sign("m1")));
        Assert.Equal((200, ""), await Raw(url, HttpMethod.Post, body, signature: Sign("m1"))); // a repeat is fine and changes nothing
        Assert.Equal(100, p.Store.GetProfile(account)!.Points);
    }

    [Fact]
    public async Task Requests_are_limited()
    {
        await using var p = await TestPlatform.Start(change: o => { o.GuestsPerHourPerAddress = 2; o.RequestsPerMinutePerAccount = 12; });
        using var client = p.Client();
        await Ok(client.CreateAccount("A"));
        var guests = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => Raw(p.Url + "/v1/auth/guest", HttpMethod.Post, "{\"name\":\"x\"}")));
        Assert.Equal(1, guests.Count(r => r.status == 200));
        Assert.Equal(29, guests.Count(r => r == (429, "rate_limited")));
        for (int i = 0; i < 11; i++) await Ok(client.GetProfile()); // CreateAccount used one
        Assert.Equal(PlatformErrors.RateLimited, (await client.Unlock("board", "kbd_lair")).Error); // isn't repeated by the client
    }

    [Fact]
    public async Task A_made_up_forwarded_address_does_not_get_around_the_limits()
    {
        await using var p = await TestPlatform.Start(change: o => o.GuestsPerHourPerAddress = 1);
        using var http = new HttpClient();
        async Task<int> Guest(string forwarded)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, p.Url + "/v1/auth/guest") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            request.Headers.Add("X-Forwarded-For", forwarded);
            using var response = await http.SendAsync(request);
            return (int)response.StatusCode;
        }
        // Only the last entry is the proxy's; what comes before it was sent by the client.
        Assert.Equal(200, await Guest("1.1.1.1, 5.5.5.5"));
        Assert.Equal(429, await Guest("2.2.2.2, 5.5.5.5"));
        Assert.Equal(200, await Guest("5.5.5.5, 6.6.6.6"));
        // One home has a whole IPv6 /64.
        Assert.Equal(200, await Guest("2001:db8:1:2::1"));
        Assert.Equal(429, await Guest("2001:db8:1:2:ffff::9"));
    }

    // ---------------- PlatformClient ----------------

    [Fact]
    public async Task Campaign_progress_goes_to_the_account()
    {
        await using var p = await TestPlatform.Start();
        using var client = p.Client();
        var id = (await Ok(client.CreateAccount("A"))).AccountId;
        var c = Setup.Catalog.Campaigns[0];
        var won = new CampaignProgress();
        foreach (var d in new[] { Difficulties.Adventurer, Difficulties.Legend })
            foreach (var ch in c.Chapters) won.Record(c, ch.Id, d, new[] { true, true, true });
        var synced = await Ok(client.SyncCampaigns(won.ToJson()));
        Assert.All(c.Rewards, r => Assert.True(synced.Profile.Owns(r.Slot, r.Id)));
        Assert.Equal(won.ToJson(), synced.Progress);
        Assert.Equal(0, synced.Profile.Points);

        // Nonsense is no progress, however it is made, and takes nothing away.
        foreach (var bad in new[] { "", "nonsense", "[]", new string('[', 10000), "{\"stars\":{\"a\":\"b\"},\"rewards\":[\"board/kbd_lair\"]}" })
            Assert.Equal(won.ToJson(), (await Ok(client.SyncCampaigns(bad))).Progress);
        Assert.DoesNotContain("kbd_lair", p.Store.GetProfile(id)!.Unlocked["board"]); // has a price

        var url = p.Url + "/v1/profile/campaign";
        Assert.Equal((401, "unauthorized"), await Raw(url, HttpMethod.Post, "{\"progress\":\"{}\"}"));
        Assert.Equal("bad_request", (await client.SyncCampaigns(null!)).Error);
        Assert.Equal("too_large", (await client.SyncCampaigns(new string('x', 20000))).Error);
    }

    [Fact]
    public async Task The_client_manages_its_profile()
    {
        await using var p = await TestPlatform.Start();
        using var dir = new TempDir();
        using var client = p.Client(new FileTokenStore(dir.Path, p.Url));
        Assert.False(client.HasAccount);
        Assert.Equal(PlatformErrors.NoAccount, (await client.GetProfile()).Error);

        var created = await Ok(client.CreateAccount(" <Zezima> "));
        Assert.Equal("Zezima", created.Name);
        Assert.True(created.Owns("board", "duel_arena") && created.Owns("icon", "imp") && !created.Owns("board", "kbd_lair"));
        Assert.Equal("Bob", (await Ok(client.SetName("Bob"))).Name);
        Assert.Equal(PlatformErrors.BadName, (await client.SetName("<>")).Error);
        Assert.Equal(PlatformErrors.NotOwned, (await client.SetBoard("kbd_lair")).Error);
        Assert.Equal(PlatformErrors.NotEnoughPoints, (await client.Unlock("board", "kbd_lair")).Error);
        Assert.Equal(PlatformErrors.UnknownItem, (await client.SetBoard("nowhere")).Error);
        Assert.Equal("imp", (await Ok(client.SetLook(new PlayerLook("imp", "bronze", "stone", "adventurer")))).Look.Icon);

        p.Store.CreditMatch(Setup.PlayMatch(p.Store, "m1", (created.AccountId, 1, 500, true)));
        p.Store.CreditMatch(Setup.PlayMatch(p.Store, "m2", (created.AccountId, 2, 300, true)));
        var rich = await Ok(client.Unlock("board", "kbd_lair"));
        Assert.Equal(50, rich.Points);
        Assert.Equal("kbd_lair", (await Ok(client.SetBoard("kbd_lair"))).Board);

        // The same computer later: the saved token signs in again.
        using (var later = p.Client(new FileTokenStore(dir.Path, p.Url)))
            Assert.Equal(created.AccountId, (await Ok(later.GetProfile())).AccountId);
        // Many calls at once share one renewal.
        using var busy = p.Client(new FileTokenStore(dir.Path, p.Url));
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => busy.GetProfile())), r => Assert.True(r.Ok, r.Error));
    }

    [Fact]
    public async Task The_client_reports_trouble_instead_of_throwing()
    {
        using (var nobody = new PlatformClient($"http://127.0.0.1:{Setup.FreePort()}", new MemoryTokenStore("x"), retryMs: 1))
            Assert.Equal(PlatformErrors.Offline, (await nobody.GetProfile()).Error);
        Assert.Throws<ArgumentException>(() => new PlatformClient("http://play.example.com", new MemoryTokenStore()));

        await using var p = await TestPlatform.Start(change: o => o.QueueWaitMs = 60000);
        using var stranger = p.Client(new MemoryTokenStore("not a token"));
        Assert.Equal(PlatformErrors.SignedOut, (await stranger.GetProfile()).Error);

        using var client = p.Client();
        await Ok(client.CreateAccount("A"));
        using var cancel = new CancellationTokenSource(300);
        Assert.Equal(PlatformErrors.Cancelled, (await client.FindMatch(_ => { }, cancel.Token)).Error);
    }

    /// <summary>Loses the answers to the first requests: the platform acted, but the client never hears of it.</summary>
    private sealed class LossyNetwork : DelegatingHandler
    {
        private int _toLose;
        public LossyNetwork(int toLose) : base(new HttpClientHandler()) => _toLose = toLose;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = await base.SendAsync(request, ct);
            return Interlocked.Decrement(ref _toLose) < 0 ? response : throw new HttpRequestException("lost");
        }
    }

    [Fact]
    public async Task Lost_answers_do_not_cost_the_account()
    {
        await using var p = await TestPlatform.Start();
        var store = new MemoryTokenStore();
        using (var client = p.Client(store)) await Ok(client.CreateAccount("A"));
        using var again = new PlatformClient(p.Url, store, new LossyNetwork(2), retryMs: 1);
        Assert.Equal("A", (await Ok(again.GetProfile())).Name);
    }
}
