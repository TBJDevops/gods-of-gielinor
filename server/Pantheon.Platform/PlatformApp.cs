using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Pantheon.Sim.Campaign;
using Pantheon.Common;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

public sealed record GameFiles(string DataDir);

/// <summary>A key for each use, all from the master key.</summary>
public sealed class PlatformKeys
{
    private readonly byte[] _master;
    public byte[] Access { get; }
    public byte[] Refresh { get; }
    public PlatformKeys(byte[] master) { _master = master; Access = Keys.Derive(master, "access"); Refresh = Keys.Derive(master, "refresh"); }
    public byte[] ForMatch(string matchId) => Keys.ForMatch(_master, matchId);
}

public sealed class Counter
{
    private long _value;
    public void Add() => Interlocked.Increment(ref _value);
    public long Value => Interlocked.Read(ref _value);
}

public sealed class Metrics
{
    public readonly Counter MatchesStarted = new(), MatchesFailed = new(), MatchesFinished = new(), ResultsRefused = new(),
        RateLimited = new(), GuestsCreated = new(), TokensReused = new();
}

/// <summary>
/// The platform: accounts, profiles, matchmaking and starting match servers. Two ports: the public API (/v1, /healthz) and
/// an internal one (/internal, /metrics, /admin) that must stay unreachable from outside.
/// </summary>
public static class PlatformApp
{
    private sealed record AccessClaims(string Account, long Refresh);
    private const string AccessPurpose = "access";
    private static readonly object AccountItem = new(), SessionItem = new();

    // Request bodies. Everything is optional here; the handlers check.
    private sealed record GuestRequest(string? Name);
    private sealed record RefreshRequest(string? RefreshToken);
    private sealed record LookRequest(string? Icon, string? Frame, string? Backdrop, string? Title);
    private sealed record ProfileRequest(string? Name, string? Board, LookRequest? Look);
    private sealed record UnlockRequest(string? Slot, string? Id);
    private sealed record CampaignRequest(string? Progress);
    private sealed record QueueRequest(string? Mode, string? Release);
    private sealed record SignInRequest(string? Name, string? Password);
    private sealed record RecoverRequest(string? Name, string? Code, string? Password);
    private sealed record PasswordRequest(string? Password, string? NewPassword);

    /// <param name="configure">Lets tests replace services.</param>
    public static WebApplication Build(PlatformOptions options, Action<IServiceCollection>? configure = null)
    {
        var files = new GameFiles(options.GameDataDir ?? GameData.FindDataDirectory(AppContext.BaseDirectory));
        var catalog = Catalog.Load(files.DataDir);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.UseJsonLogs();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Listen(IPAddress.Parse(options.Bind), options.Port);
            k.Listen(IPAddress.Parse(options.InternalBind), options.InternalPort);
            k.Limits.MaxRequestBodySize = 16 * 1024;
            k.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(60);
            k.Limits.MaxConcurrentConnections = 2000;
        });
        var services = builder.Services;
        services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(15));
        services.AddSingleton(options).AddSingleton(files).AddSingleton(catalog).AddSingleton(new PlatformKeys(options.LoadOrCreateKey()));
        services.AddSingleton<Metrics>().AddSingleton<ConfirmedTokens>().AddSingleton(TimeProvider.System);
        services.AddSingleton(sp => new Store(options.DatabasePath, catalog, sp.GetRequiredService<TimeProvider>(), TimeSpan.FromDays(options.RefreshTokenDays), sp.GetRequiredService<PlatformKeys>().Refresh));
        if (options.HostKey != "")
        {
            services.AddSingleton<HostMatchAllocator>().AddSingleton<IMatchAllocator>(sp => sp.GetRequiredService<HostMatchAllocator>());
            services.AddHostedService(sp => sp.GetRequiredService<HostMatchAllocator>());
        }
        else
        {
            services.AddSingleton<ProcessMatchAllocator>().AddSingleton<IMatchAllocator>(sp => sp.GetRequiredService<ProcessMatchAllocator>());
            services.AddHostedService(sp => sp.GetRequiredService<ProcessMatchAllocator>()); // first: it finds running matches again
        }
        services.AddSingleton<UpdatePlan>().AddSingleton<Matchmaker>().AddSingleton<SocialHub>().AddSingleton<PasswordGate>().AddSingleton<ReleaseWatch>();
        services.AddHostedService(sp => sp.GetRequiredService<ReleaseWatch>());
        services.AddHostedService(sp => sp.GetRequiredService<Matchmaker>());
        services.AddHostedService(sp => sp.GetRequiredService<SocialHub>());
        services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(options.WebOrigins.ToArray())
            .WithMethods("GET", "POST", "PATCH", "DELETE").WithHeaders("authorization", "content-type", Protocol.Header.ToLowerInvariant()).WithExposedHeaders("retry-after").SetPreflightMaxAge(TimeSpan.FromHours(1))));
        AddRateLimits(services, options);
        configure?.Invoke(services);

        var app = builder.Build();
        var log = app.Services.GetRequiredService<ILogger<Store>>();
        app.UseClientAddress(options.TrustedProxies);
        app.UseAddressHeader(options.AddressHeader);
        app.Use((context, next) => Guard(context, next, options.InternalPort, log));
        app.Use((context, next) => { Authenticate(context); return next(context); });
        app.UseRouting();
        app.UseCors();
        app.UseWebSockets();
        app.UseRateLimiter();
        MapApi(app, options, log);
        MapInternal(app, options, log);
        return app;
    }

    // ---------------- around every request ----------------

    /// <summary>Keeps the two ports apart, and turns refusals and bad input into {"error": code}.</summary>
    private static async Task Guard(HttpContext context, RequestDelegate next, int internalPort, ILogger log)
    {
        var path = context.Request.Path;
        bool isInternal = path.StartsWithSegments("/internal") || path.StartsWithSegments("/metrics") || path.StartsWithSegments("/admin");
        if (isInternal != (context.Connection.LocalPort == internalPort)) { await WriteError(context, 404, "not_found"); return; }
        context.Response.Headers.CacheControl = "no-store";
        try { await next(context); }
        catch (ApiError e) { await WriteError(context, e.Status, e.Code); }
        catch (BadHttpRequestException e) { await WriteError(context, e.StatusCode, e.StatusCode == 413 ? "too_large" : "bad_request"); }
        catch (JsonException) { await WriteError(context, 400, "bad_request"); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception e)
        {
            log.LogError(e, "{Method} {Path} failed", context.Request.Method, path.Value);
            await WriteError(context, 500, "internal");
        }
    }

    private static async Task WriteError(HttpContext context, int status, string code)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new { error = code }, Wire.Json);
    }

    /// <summary>Reads the access token, if there is one, before the rate limits: they count per account. Handlers that need
    /// an account ask for it with <see cref="Account"/>.</summary>
    private static void Authenticate(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.Ordinal)) return;
        if (ReadToken(context.RequestServices, header[7..]) is not { } claims) return;
        context.Items[AccountItem] = claims.Account;
        context.Items[SessionItem] = claims.Refresh;
    }

    private static AccessClaims? ReadToken(IServiceProvider services, string token)
    {
        var claims = SignedToken.TryRead<AccessClaims>(services.GetRequiredService<PlatformKeys>().Access, AccessPurpose, token, services.GetRequiredService<TimeProvider>().GetUtcNow());
        return claims != null && services.GetRequiredService<ConfirmedTokens>().Confirm(claims.Refresh, claims.Account) ? claims : null;
    }

    private static string Account(HttpContext context) => context.Items[AccountItem] as string ?? throw new ApiError(401, "unauthorized");

    /// <summary>Passwords are slow to check on purpose. A few at a time, so that they can't keep the whole server busy, and
    /// only so many wrong ones for one name: few from one address, and more from everywhere together, so that nobody can lock
    /// a player out from a single computer.</summary>
    private sealed class PasswordGate
    {
        private const int WrongPerHour = 15, WrongPerHourFromAll = 300;
        private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount / 2));
        private readonly Dictionary<(string name, string address), (int wrong, DateTimeOffset since)> _wrong = new();
        private readonly TimeProvider _time;
        public PasswordGate(TimeProvider time) => _time = time;

        /// <param name="name">Whose password is being tried, or null if none is.</param>
        /// <param name="work">Returns null if the password was wrong.</param>
        public async Task<T> Run<T>(string? name, string address, Func<T?> work) where T : class
        {
            var now = _time.GetUtcNow();
            if (name != null)
                lock (_wrong)
                {
                    if (_wrong.Count > 10000) foreach (var old in _wrong.Where(w => now - w.Value.since > TimeSpan.FromHours(1)).Select(w => w.Key).ToList()) _wrong.Remove(old);
                    bool Many((string, string) key, int most) => _wrong.TryGetValue(key, out var w) && now - w.since < TimeSpan.FromHours(1) && w.wrong >= most;
                    if (Many((name, address), WrongPerHour) || Many((name, ""), WrongPerHourFromAll)) throw new ApiError(429, "rate_limited");
                }
            if (!await _slots.WaitAsync(TimeSpan.FromSeconds(8))) throw new ApiError(503, "busy");
            T? result;
            try { result = await Task.Run(work); }
            finally { _slots.Release(); }
            if (result != null) return result;
            if (name != null)
                lock (_wrong)
                    foreach (var key in new[] { (name, address), (name, "") })
                        _wrong[key] = _wrong.TryGetValue(key, out var w) && now - w.since < TimeSpan.FromHours(1) ? (w.wrong + 1, w.since) : (1, now);
            throw new ApiError(401, "wrong_password");
        }
    }

    private static string CheckPassword(string? password) => password is { Length: >= 8 and <= 100 } ? password : throw new ApiError(400, "bad_password");

    /// <summary>Marks a refresh token as received the first time its access token is used, and remembers which ones are done.</summary>
    private sealed class ConfirmedTokens
    {
        private readonly Store _store;
        private readonly ConcurrentDictionary<long, bool> _done = new();
        public ConfirmedTokens(Store store) => _store = store;

        public bool Confirm(long refreshId, string account)
        {
            if (_done.ContainsKey(refreshId)) return true;
            if (!_store.ConfirmToken(refreshId, account)) return false;
            if (_done.Count > 50000) _done.Clear();
            _done[refreshId] = true;
            return true;
        }

        /// <summary>After a sign-out or a ban: everybody is looked up again once.</summary>
        public void Forget() => _done.Clear();
    }

    private static void AddRateLimits(IServiceCollection services, PlatformOptions options)
    {
        static RateLimitPartition<string> PerMinute(string key, int permits) => RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = permits, TokensPerPeriod = Math.Max(1, permits / 6), ReplenishmentPeriod = TimeSpan.FromSeconds(10), QueueLimit = 0,
        });
        services.AddRateLimiter(o =>
        {
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(c => c.Connection.LocalPort == options.InternalPort
                    ? RateLimitPartition.GetNoLimiter("internal") : PerMinute(Hosting.AddressKey(c), options.RequestsPerMinutePerAddress)),
                PartitionedRateLimiter.Create<HttpContext, string>(c => c.Items[AccountItem] is string account
                    ? PerMinute(account, options.RequestsPerMinutePerAccount) : RateLimitPartition.GetNoLimiter("none")));
            o.AddPolicy("guest", c => RateLimitPartition.GetFixedWindowLimiter(Hosting.AddressKey(c),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = options.GuestsPerHourPerAddress, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
            o.AddPolicy("signin", c => RateLimitPartition.GetFixedWindowLimiter(Hosting.AddressKey(c),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = options.SignInsPer10MinutesPerAddress, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
            o.OnRejected = async (rejected, _) =>
            {
                var context = rejected.HttpContext;
                context.RequestServices.GetRequiredService<Metrics>().RateLimited.Add();
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after))
                    context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(after.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                await WriteError(context, 429, "rate_limited");
            };
        });
    }

    private static async Task<T> Read<T>(HttpContext context) where T : class =>
        await JsonSerializer.DeserializeAsync<T>(context.Request.Body, Wire.Json, context.RequestAborted) ?? throw new ApiError(400, "bad_request");

    // ---------------- the public API (contract: docs/09-hosting.md) ----------------

    private static void MapApi(WebApplication app, PlatformOptions options, ILogger log)
    {
        var store = app.Services.GetRequiredService<Store>();
        var matchmaker = app.Services.GetRequiredService<Matchmaker>();
        var metrics = app.Services.GetRequiredService<Metrics>();
        var time = app.Services.GetRequiredService<TimeProvider>();
        var keys = app.Services.GetRequiredService<PlatformKeys>();

        var confirmed = app.Services.GetRequiredService<ConfirmedTokens>();
        var gate = app.Services.GetRequiredService<PasswordGate>();
        var hub = app.Services.GetRequiredService<SocialHub>();
        hub.Revoked += confirmed.Forget;

        string Access(TokenPair pair) =>
            SignedToken.Create(keys.Access, AccessPurpose, new AccessClaims(pair.AccountId, pair.RefreshId), time.GetUtcNow().AddMinutes(options.AccessTokenMinutes));
        IResult Tokens(TokenPair pair, string? recoveryCode = null) => Results.Json(new
        {
            pair.AccountId,
            pair.RefreshToken,
            AccessToken = Access(pair),
            ExpiresIn = options.AccessTokenMinutes * 60,
            RecoveryCode = recoveryCode,
        }, Wire.Json);

        var releases = app.Services.GetRequiredService<ReleaseWatch>();
        app.MapGet("/healthz", () => Results.Json(new { status = "ok" }));
        // The game asks this before it goes online.
        app.MapGet("/v1/info", () => Results.Json(new { protocol = Protocol.Version, release = releases.Required, options.DownloadUrl, online = hub.OnlineCount, maintenance = app.Services.GetRequiredService<IMatchAllocator>().Draining || app.Services.GetRequiredService<UpdatePlan>().Closed }, Wire.Json));

        app.MapPost("/v1/auth/guest", async (HttpContext context) =>
        {
            var name = NameRules.Clean((await Read<GuestRequest>(context)).Name);
            // A registered player's name is theirs alone.
            var pair = store.CreateGuest(name.Length == 0 || store.IsTaken(name) ? "Adventurer" : name);
            metrics.GuestsCreated.Add();
            return Tokens(pair);
        }).RequireRateLimiting("guest");

        app.MapPost("/v1/auth/refresh", async (HttpContext context) =>
        {
            var pair = store.Refresh((await Read<RefreshRequest>(context)).RefreshToken ?? "", out var reused);
            if (reused != null)
            {
                confirmed.Forget();
                metrics.TokensReused.Add();
                hub.Drop(reused);
                log.LogWarning("an old refresh token of account {Account} was used again", reused);
            }
            return Tokens(pair ?? throw new ApiError(401, "invalid_token"));
        });

        // Turns the guest account of this game into a registered one.
        app.MapPost("/v1/auth/register", async (HttpContext context) =>
        {
            var account = Account(context);
            var request = await Read<SignInRequest>(context);
            var name = NameRules.Clean(request.Name);
            if (name != request.Name?.Trim() || !NameRules.IsUsername(name)) throw new ApiError(400, "bad_name");
            var password = CheckPassword(request.Password);
            var code = await gate.Run(null, "", () => store.Register(account, name, password));
            hub.ProfileChanged(account);
            return Results.Json(new { RecoveryCode = code }, Wire.Json);
        }).RequireRateLimiting("signin");

        app.MapPost("/v1/auth/login", async (HttpContext context) =>
        {
            var request = await Read<SignInRequest>(context);
            string name = request.Name ?? "", password = request.Password ?? "";
            if (name.Length > 60 || password.Length > 100) throw new ApiError(401, "wrong_password");
            return Tokens(await gate.Run(NameRules.Login(name), Hosting.AddressKey(context), () => store.SignIn(name, password)));
        }).RequireRateLimiting("signin");

        app.MapPost("/v1/auth/recover", async (HttpContext context) =>
        {
            var request = await Read<RecoverRequest>(context);
            string name = request.Name ?? "", code = request.Code ?? "", password = CheckPassword(request.Password);
            if (name.Length > 60 || code.Length > 60) throw new ApiError(401, "wrong_password");
            var recovered = await gate.Run("recover " + NameRules.Login(name), Hosting.AddressKey(context), () => store.Recover(name, code, password) is { } r ? Tuple.Create(r.pair, r.code) : null);
            confirmed.Forget();
            hub.Drop(recovered.Item1.AccountId);
            return Tokens(recovered.Item1, recovered.Item2);
        }).RequireRateLimiting("signin");

        app.MapPost("/v1/auth/logout", (HttpContext context) =>
        {
            store.SignOut(Account(context), (long)context.Items[SessionItem]!);
            confirmed.Forget();
            hub.Drop(Account(context)); // the other computers of the account connect again
            return Results.Json(new { ok = true });
        });

        app.MapPost("/v1/account/password", async (HttpContext context) =>
        {
            var account = Account(context);
            long session = (long)context.Items[SessionItem]!;
            var request = await Read<PasswordRequest>(context);
            string old = request.Password ?? "", next = CheckPassword(request.NewPassword);
            if (old.Length > 100) throw new ApiError(401, "wrong_password");
            await gate.Run(account, Hosting.AddressKey(context), () =>
            {
                if (!store.CheckPassword(account, old)) return null;
                store.ChangePassword(account, next, session);
                return account;
            });
            confirmed.Forget();
            hub.Drop(account); // whoever was signed in elsewhere can't come back
            return Results.Json(new { ok = true });
        }).RequireRateLimiting("signin");

        app.MapPost("/v1/account/delete", async (HttpContext context) =>
        {
            var account = Account(context);
            var password = (await Read<SignInRequest>(context)).Password ?? "";
            if (password.Length > 100) throw new ApiError(401, "wrong_password");
            if (store.IsRegistered(account)) await gate.Run(account, Hosting.AddressKey(context), () => store.CheckPassword(account, password) ? account : null);
            matchmaker.LeaveAny(account);
            store.DeleteAccount(account);
            confirmed.Forget();
            hub.Drop(account);
            return Results.Json(new { ok = true });
        }).RequireRateLimiting("signin");

        app.Map("/v1/social", (HttpContext context) => hub.Handle(context, token => ReadToken(context.RequestServices, token)?.Account));

        var boards = new ConcurrentDictionary<string, (DateTimeOffset at, List<RankedPlayer> players)>();
        app.MapGet("/v1/leaderboard", (HttpContext context, string? by, string? scope) =>
        {
            var account = Account(context);
            List<RankedPlayer> players;
            if (scope == "friends") players = store.Leaderboard(by, account);
            else
            {
                players = Everybody(by);
            }
            return Results.Json(new { players, me = store.PlaceOf(account, by) }, Wire.Json);
        });

        // For the website: the first ten, with nothing but what the board in the game shows everybody. No account needed.
        app.MapGet("/v1/top", () => Results.Json(new { players = Everybody("rating").Take(10).Select(p => new { p.Place, p.Player.Name, p.Player.Rating, p.Player.Wins, p.Player.Games }) }, Wire.Json));

        List<RankedPlayer> Everybody(string? by)
        {
            var now = time.GetUtcNow();
            if (!boards.TryGetValue(by ?? "", out var cached) || now - cached.at > TimeSpan.FromSeconds(30)) boards[by ?? ""] = cached = (now, store.Leaderboard(by, null));
            return cached.players;
        }

        app.MapGet("/v1/profile", (HttpContext context) => ProfileJson(store.GetProfile(Account(context)) ?? throw new ApiError(401, "unauthorized")));

        app.MapPatch("/v1/profile", async (HttpContext context) =>
        {
            var account = Account(context);
            var request = await Read<ProfileRequest>(context);
            string? name = request.Name == null ? null : NameRules.Clean(request.Name);
            if (name?.Length == 0) throw new ApiError(400, "bad_name");
            var changed = ProfileJson(store.UpdateProfile(account, name, new Dictionary<string, string?>
            {
                ["board"] = request.Board, ["icon"] = request.Look?.Icon, ["frame"] = request.Look?.Frame,
                ["backdrop"] = request.Look?.Backdrop, ["title"] = request.Look?.Title,
            }));
            hub.ProfileChanged(account);
            return changed;
        });

        app.MapPost("/v1/profile/unlock", async (HttpContext context) =>
        {
            var account = Account(context);
            var request = await Read<UnlockRequest>(context);
            return ProfileJson(store.Unlock(account, request.Slot, request.Id));
        });

        // Campaign progress of this computer → the account's, with everything from all of the player's devices.
        app.MapPost("/v1/profile/campaign", async (HttpContext context) =>
        {
            var account = Account(context);
            var sent = (await Read<CampaignRequest>(context)).Progress ?? throw new ApiError(400, "bad_request");
            var (profile, progress) = store.SyncCampaigns(account, CampaignProgress.Parse(sent));
            return Results.Json(new { Profile = ProfileBody(profile), Progress = progress.ToJson() }, Wire.Json);
        });

        app.MapPost("/v1/matchmaking", async (HttpContext context) =>
        {
            var account = Account(context);
            // Rather no match than one in which the player sees other rules than the server plays by.
            if (!int.TryParse(context.Request.Headers[Protocol.Header], out int version) || version < Protocol.Version) throw new ApiError(426, "update_required");
            if (version > Protocol.Version) throw new ApiError(503, "maintenance"); // this server is about to be updated
            var request = await Read<QueueRequest>(context);
            if (Protocol.IsOlder(request.Release, releases.Required)) throw new ApiError(426, "update_required");
            if (request.Mode != "normal") throw new ApiError(400, "unknown_mode");
            return Results.Json(new { TicketId = matchmaker.Join(account, Hosting.AddressKey(context)) }, Wire.Json);
        });

        app.MapGet("/v1/matchmaking/current", (HttpContext context) =>
            Results.Json(matchmaker.Current(Account(context)) ?? new TicketStatus("none", 0, 0, null, null), Wire.Json));

        app.MapGet("/v1/matchmaking/{id}", (HttpContext context, string id) => Results.Json(matchmaker.Get(Account(context), id), Wire.Json));

        app.MapDelete("/v1/matchmaking/{id}", (HttpContext context, string id) =>
        {
            matchmaker.Leave(Account(context), id);
            return Results.Json(new { ok = true });
        });

        app.MapFallback(() => Results.Json(new { error = "not_found" }, statusCode: 404));
    }

    private static IResult ProfileJson(Profile p) => Results.Json(ProfileBody(p), Wire.Json);

    private static object ProfileBody(Profile p)
    {
        var unlocked = p.Unlocked.ToDictionary(u => u.Key == Catalog.BoardSlot ? "boards" : u.Key, u => u.Value);
        return new { p.AccountId, p.Name, p.Points, p.Games, p.Wins, p.Top4, p.Board, p.Look, Unlocked = unlocked, p.History, p.Rating, p.RatedGames, p.Registered };
    }

    // ---------------- the internal port ----------------

    private static void MapInternal(WebApplication app, PlatformOptions options, ILogger log)
    {
        var store = app.Services.GetRequiredService<Store>();
        var keys = app.Services.GetRequiredService<PlatformKeys>();
        var metrics = app.Services.GetRequiredService<Metrics>();
        var allocator = app.Services.GetRequiredService<IMatchAllocator>();
        var matchmaker = app.Services.GetRequiredService<Matchmaker>();

        app.MapPost("/internal/matches/{id}/result", async (HttpContext context, string id) =>
        {
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
            var body = buffer.ToArray();
            if (!RequestSignature.IsValid(keys.ForMatch(id), id, body, context.Request.Headers[RequestSignature.Header], DateTimeOffset.UtcNow))
                throw new ApiError(401, "bad_signature");
            var result = JsonSerializer.Deserialize<MatchResult>(body, Wire.Json);
            if (result?.Seats == null || result.MatchId != id) throw new ApiError(400, "bad_request");
            var credit = store.CreditMatch(result);
            if (credit == CreditResult.Refused)
            {
                metrics.ResultsRefused.Add();
                log.LogError("result of match {Match} refused", id);
                throw new ApiError(409, "refused");
            }
            if (credit == CreditResult.Credited)
            {
                metrics.MatchesFinished.Add();
                log.LogInformation("match {Match} finished", id);
            }
            return Results.Json(new { ok = true, duplicate = credit == CreditResult.AlreadyCredited });
        });

        if (allocator is HostMatchAllocator hosts)
            app.MapPost("/internal/hosts/sync", async (HttpContext context) =>
            {
                if (!hosts.IsHost(context.Request.Headers[HostSync.Header])) throw new ApiError(401, "unauthorized");
                context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 256 * 1024; // it lists every match
                var report = await Read<HostReport>(context);
                if (report.HostId is not { Length: > 0 and <= 64 } || report.PublicUrl is not { Length: > 0 and <= 300 } || report.Running == null) throw new ApiError(400, "bad_request");
                return Results.Json(await hosts.Sync(report, context.RequestAborted), Wire.Json);
            });

        // With hosts, others than this machine can reach the port.
        void Operator(HttpContext context)
        {
            if (allocator is HostMatchAllocator h && !h.IsHost(context.Request.Headers[HostSync.Header])) throw new ApiError(401, "unauthorized");
        }

        // Before maintenance: POST /admin/drain, then wait until pantheon_matches_running is 0.
        app.MapPost("/admin/drain", (HttpContext c) => { Operator(c); allocator.Draining = true; return Results.Json(new { draining = true, running = allocator.Running }); });
        app.MapPost("/admin/resume", (HttpContext c) => { Operator(c); allocator.Draining = false; return Results.Json(new { draining = false, running = allocator.Running }); });

        app.MapGet("/metrics", () =>
        {
            var sb = new StringBuilder();
            void Line(string name, string type, long value) =>
                sb.Append("# TYPE pantheon_").Append(name).Append(' ').Append(type).Append("\npantheon_").Append(name).Append(' ').Append(value).Append('\n');
            Line("matches_running", "gauge", allocator.Running);
            var (matchMemory, matchCpu) = allocator.Usage();
            Line("matches_memory_bytes", "gauge", matchMemory);
            Line("matches_cpu_milliseconds", "gauge", (long)(matchCpu * 1000));
            if (allocator is HostMatchAllocator hosted) Line("hosts", "gauge", hosted.Hosts);
            Line("online_players", "gauge", app.Services.GetRequiredService<SocialHub>().OnlineCount);
            Line("draining", "gauge", allocator.Draining ? 1 : 0);
            Line("queue_players", "gauge", matchmaker.Queued);
            Line("accounts", "gauge", store.CountAccounts());
            Line("matches_started_total", "counter", metrics.MatchesStarted.Value);
            Line("matches_finished_total", "counter", metrics.MatchesFinished.Value);
            Line("matches_failed_total", "counter", metrics.MatchesFailed.Value);
            Line("results_refused_total", "counter", metrics.ResultsRefused.Value);
            Line("guests_created_total", "counter", metrics.GuestsCreated.Value);
            Line("refresh_tokens_reused_total", "counter", metrics.TokensReused.Value);
            Line("requests_rate_limited_total", "counter", metrics.RateLimited.Value);
            Line("process_memory_bytes", "gauge", Environment.WorkingSet);
            return Results.Text(sb.ToString(), "text/plain; version=0.0.4");
        });
    }
}
