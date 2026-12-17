using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Client.Net
{
    /// <summary>What a call gave: a value, or an error code from <see cref="PlatformErrors"/>. Calls never throw.</summary>
    public sealed class PlatformResult<T>
    {
        public bool Ok => Error == null;
        public T Value { get; }
        /// <summary>Null if it worked.</summary>
        public string Error { get; }

        private PlatformResult(T value, string error) { Value = value; Error = error; }
        public static PlatformResult<T> Success(T value) => new PlatformResult<T>(value, null);
        public static PlatformResult<T> Failure(string error) => new PlatformResult<T>(default(T), error);
    }

    /// <summary>Error codes. The first group comes from this client, the second from the platform.</summary>
    public static class PlatformErrors
    {
        /// <summary>The platform can't be reached, or keeps failing. Trying again later may work.</summary>
        public const string Offline = "offline";
        /// <summary>The saved account isn't accepted any more. Offer to start a new one with <see cref="PlatformClient.CreateAccount"/>.</summary>
        public const string SignedOut = "signed_out";
        /// <summary>No account on this computer yet: call <see cref="PlatformClient.CreateAccount"/>.</summary>
        public const string NoAccount = "no_account";
        /// <summary>The account couldn't be saved on this computer (disk full, no permission).</summary>
        public const string CannotSave = "cannot_save";
        public const string Cancelled = "cancelled";
        /// <summary>The match server couldn't be started. Queueing again may work.</summary>
        public const string MatchFailed = "match_failed";
        /// <summary>An answer this version of the game doesn't understand.</summary>
        public const string BadResponse = "bad_response";

        public const string RateLimited = "rate_limited";
        public const string Maintenance = "maintenance";
        public const string BadName = "bad_name";
        public const string NotOwned = "not_owned";
        public const string NotForSale = "not_for_sale";
        public const string NotEnoughPoints = "not_enough_points";
        public const string AlreadyUnlocked = "already_unlocked";
        public const string UnknownItem = "unknown_item";
        public const string TooManyMatches = "too_many_matches";
        /// <summary>This game is too old for the server.</summary>
        public const string UpdateRequired = "update_required";
        public const string Banned = "banned";
        public const string WrongPassword = "wrong_password";
        /// <summary>A password needs 8 to 100 characters.</summary>
        public const string BadPassword = "bad_password";
        public const string NameTaken = "name_taken";
        public const string NameChangedRecently = "name_changed_recently";
        public const string InMatch = "in_match";
    }

    /// <summary>The account as the platform knows it. Every call that changes it returns a new one.</summary>
    public sealed class PlatformProfile
    {
        public string AccountId { get; internal set; }
        public string Name { get; internal set; }
        public int Points { get; internal set; }
        public int Games { get; internal set; }
        public int Wins { get; internal set; }
        public int Top4 { get; internal set; }
        /// <summary>See <see cref="Ranks"/>. It means nothing before the first rated game.</summary>
        public int Rating { get; internal set; }
        public int RatedGames { get; internal set; }
        /// <summary>The account has a password. Guests can play, but not chat, have friends or be on a leaderboard.</summary>
        public bool Registered { get; internal set; }
        public string Board { get; internal set; }
        public PlayerLook Look { get; internal set; }
        /// <summary>Newest first, at most 20.</summary>
        public IReadOnlyList<PlatformMatch> History { get; internal set; }
        internal Dictionary<string, HashSet<string>> Unlocked = new Dictionary<string, HashSet<string>>();

        /// <param name="slot">"board", "icon", "frame", "backdrop" or "title".</param>
        public bool Owns(string slot, string id) => Unlocked.TryGetValue(slot, out var ids) && ids.Contains(id);
    }

    public sealed class CampaignSync
    {
        /// <summary>With the rewards in it.</summary>
        public PlatformProfile Profile { get; internal set; }
        public string Progress { get; internal set; }
    }

    public sealed class PlatformMatch
    {
        /// <summary>1 to 8.</summary>
        public int Placement { get; internal set; }
        /// <summary>A god's ID, or null.</summary>
        public string Patron { get; internal set; }
        /// <summary>A champion's ID, or null if the game ended before there was one.</summary>
        public string Champion { get; internal set; }
        public int Points { get; internal set; }
        public int RatingChange { get; internal set; }
        public DateTime EndedAtUtc { get; internal set; }
    }

    /// <summary>While queueing.</summary>
    public sealed class QueueProgress
    {
        /// <summary>Players waiting, this one included (1 to 8).</summary>
        public int Players { get; internal set; }
        public TimeSpan Waited { get; internal set; }
        /// <summary>Until the match starts if nobody else comes; zero when it is starting, null if the platform doesn't say.</summary>
        public TimeSpan? StartsIn { get; internal set; }
    }

    /// <summary>What others can see of a player.</summary>
    public sealed class NetPlayer
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public PlayerLook Look { get; internal set; }
        public int Rating { get; internal set; }
        public int Games { get; internal set; }
        public int Wins { get; internal set; }
        public int Top4 { get; internal set; }

        internal static NetPlayer Read(Dictionary<string, object> o)
        {
            var look = (Dictionary<string, object>)o["look"];
            return new NetPlayer
            {
                Id = Fields.Text(o, "id"), Name = Fields.Text(o, "name"), Look = new PlayerLook(Fields.Text(look, "icon"), Fields.Text(look, "frame"), Fields.Text(look, "backdrop"), Fields.Text(look, "title")),
                Rating = Fields.Number(o, "rating"), Games = Fields.Number(o, "games"), Wins = Fields.Number(o, "wins"), Top4 = Fields.Number(o, "top4"),
            };
        }
    }

    public sealed class Leaderboard
    {
        /// <summary>Place and player, best first.</summary>
        public readonly List<KeyValuePair<int, NetPlayer>> Players = new List<KeyValuePair<int, NetPlayer>>();
        /// <summary>The player's own place among everybody; 0 = not ranked.</summary>
        public int MyPlace { get; internal set; }
    }

    /// <summary>What the platform says about itself, without an account.</summary>
    public sealed class PlatformInfo
    {
        public int Protocol { get; internal set; }
        /// <summary>The release that playing online needs, e.g. "0.8.2"; "" if any will do.</summary>
        public string Release { get; internal set; }
        public string DownloadUrl { get; internal set; }
        public int Online { get; internal set; }
        public bool Maintenance { get; internal set; }
    }

    /// <summary>The way into a match: new WebSocketConnection(match.Url, name, match.JoinToken).</summary>
    public sealed class MatchTicket
    {
        public string Url { get; internal set; }
        public string JoinToken { get; internal set; }
    }

    /// <summary>
    /// The platform's API: account, profile and matchmaking. How to use it from a screen:
    /// <code>
    /// var platform = PlatformAccess.Create("https://play.example.com");   // one for the whole game
    /// async void Open()                                                   // started on the main thread
    /// {
    ///     var r = platform.HasAccount ? await platform.GetProfile() : await platform.CreateAccount(name);
    ///     if (!r.Ok) { Show(r.Error); return; }                           // back on the main thread here
    ///     Show(r.Value);
    ///     var match = await platform.FindMatch(p => ShowQueue(p.Players, p.Waited), cancel.Token);
    ///     if (match.Ok) connection = new WebSocketConnection(match.Value.Url, r.Value.Name, match.Value.JoinToken);
    /// }
    /// </code>
    /// Nothing blocks: the network work runs on the thread pool, and in Unity an await comes back to the main thread.
    /// The account is made by the platform and lives in the refresh token in the <see cref="ITokenStore"/>. Tokens are renewed
    /// when needed, and calls that are safe to repeat are tried up to four times. Calls may overlap.
    /// </summary>
    public sealed class PlatformClient : IDisposable
    {
        private const int Attempts = 4;
        private const int PollMs = 1000;
        private static readonly TimeSpan RenewBefore = TimeSpan.FromSeconds(60);

        private readonly Uri _base;
        private readonly ITokenStore _store;
        private readonly IHttp _http;
        private readonly int _retryMs;
        private readonly object _lock = new object();
        private Task<string> _renewing;
        private volatile AccessToken _access;

        private sealed class AccessToken
        {
            public string Value;
            public DateTime RenewAt;
        }

        /// <param name="baseUrl">https://…; http:// only for this computer, because the tokens would be readable on the way.</param>
        /// <param name="handler">Replaces the network in tests.</param>
        /// <param name="retryMs">The first wait before trying again; it doubles each time.</param>
        public PlatformClient(string baseUrl, ITokenStore store, HttpMessageHandler handler = null, int retryMs = 500)
        {
            _base = new Uri(baseUrl.TrimEnd('/') + "/");
            if (_base.Scheme != "https" && !(_base.Scheme == "http" && _base.IsLoopback)) throw new ArgumentException("The platform's address must start with https://");
            _store = store;
            _http = handler != null ? new SystemHttp(handler) : Http.Create();
            _retryMs = retryMs;
        }

        /// <summary>The address of the social hub.</summary>
        public Uri SocialUri => new Uri((_base.Scheme == "https" ? "wss" : "ws") + "://" + _base.Authority + _base.AbsolutePath + "v1/social");

        /// <summary>True if this computer has an account on this platform.</summary>
        public bool HasAccount => _store.Load() != null;

        /// <summary>Makes a new guest account and saves it here, in place of any other. Only call it when there is none, or after
        /// <see cref="PlatformErrors.SignedOut"/>: the old account can't be reached afterwards.</summary>
        public async Task<PlatformResult<PlatformProfile>> CreateAccount(string name)
        {
            _access = null;
            var body = new JsonWriter().Obj().Prop("name", name).End().ToString();
            var error = await Threads.Run(() => GetTokens("v1/auth/guest", body)).ConfigureAwait(Threads.Same);
            return error != null ? PlatformResult<PlatformProfile>.Failure(error) : await GetProfile().ConfigureAwait(Threads.Same);
        }

        /// <summary>Gives the guest account a name of its own and a password. The value is the recovery code: show it to the player,
        /// because it is the only way back in after a lost password.</summary>
        public Task<PlatformResult<string>> Register(string name, string password) =>
            Call("POST", "v1/auth/register", new JsonWriter().Obj().Prop("name", name).Prop("password", password).End().ToString(), false, o => Text(o, "recovery_code"));

        /// <summary>Signs in on this computer, in place of the account that is here. A guest account that was here is lost.</summary>
        public Task<PlatformResult<string>> SignIn(string name, string password) =>
            Enter("v1/auth/login", new JsonWriter().Obj().Prop("name", name).Prop("password", password).End().ToString());

        /// <summary>Sets a new password with the recovery code and signs in. The value is the new recovery code.</summary>
        public Task<PlatformResult<string>> Recover(string name, string code, string password) =>
            Enter("v1/auth/recover", new JsonWriter().Obj().Prop("name", name).Prop("code", code).Prop("password", password).End().ToString());

        private Task<PlatformResult<string>> Enter(string path, string body) => Threads.Run(async () =>
        {
            string code = null;
            var error = await GetTokens(path, body, false, o => code = Text(o, "recovery_code")).ConfigureAwait(Threads.Same);
            return error != null ? PlatformResult<string>.Failure(error) : PlatformResult<string>.Success(code);
        });

        /// <summary>Signs this computer out. The account stays, if it has a password.</summary>
        public async Task SignOut()
        {
            await Call("POST", "v1/auth/logout", "{}", false, o => true).ConfigureAwait(Threads.Same); // if this fails, the token just runs out
            Forget();
        }

        public Task<PlatformResult<bool>> ChangePassword(string old, string next) =>
            Call("POST", "v1/account/password", new JsonWriter().Obj().Prop("password", old).Prop("new_password", next).End().ToString(), false, o => true);

        /// <summary>Deletes the account and everything in it, for good.</summary>
        /// <param name="password">Null for a guest.</param>
        public async Task<PlatformResult<bool>> DeleteAccount(string password)
        {
            var r = await Call("POST", "v1/account/delete", new JsonWriter().Obj().Prop("password", password ?? "").End().ToString(), false, o => true).ConfigureAwait(Threads.Same);
            if (r.Ok) Forget();
            return r;
        }

        private void Forget()
        {
            _access = null;
            try { _store.Save(null); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <param name="by">"rating" or "wins".</param>
        public Task<PlatformResult<Leaderboard>> GetLeaderboard(string by, bool friends) =>
            Call("GET", "v1/leaderboard?by=" + by + (friends ? "&scope=friends" : ""), null, true, o =>
            {
                var board = new Leaderboard { MyPlace = Number(o, "me") };
                foreach (var row in (List<object>)o["players"])
                {
                    var r = (Dictionary<string, object>)row;
                    board.Players.Add(new KeyValuePair<int, NetPlayer>(Number(r, "place"), NetPlayer.Read((Dictionary<string, object>)r["player"])));
                }
                return board;
            });

        /// <summary>Asks the platform whether it is there and speaks this game's language. Needs no account.</summary>
        public Task<PlatformResult<PlatformInfo>> GetInfo() => Threads.Run(async () =>
        {
            var a = await Send("GET", "v1/info", null, null, false).ConfigureAwait(Threads.Same);
            return a.Error != null ? PlatformResult<PlatformInfo>.Failure(a.Error) : PlatformResult<PlatformInfo>.Success(new PlatformInfo
            {
                Protocol = Number(a.Body, "protocol"), Release = Text(a.Body, "release") ?? "", DownloadUrl = Text(a.Body, "download_url") ?? "", Online = Number(a.Body, "online"), Maintenance = Fields.Flag(a.Body, "maintenance"),
            });
        });

        /// <summary>A valid access token for the social hub, or null.</summary>
        internal async Task<string> Access(bool renew) => await EnsureAccess(renew).ConfigureAwait(Threads.Same) == null ? _access?.Value : null;

        public Task<PlatformResult<PlatformProfile>> GetProfile() => Call("GET", "v1/profile", null, true, ReadProfile);

        /// <summary>The platform may clean the name up: show the one in the answer.</summary>
        public Task<PlatformResult<PlatformProfile>> SetName(string name) => Patch(w => w.Prop("name", name));

        public Task<PlatformResult<PlatformProfile>> SetBoard(string id) => Patch(w => w.Prop("board", id));

        public Task<PlatformResult<PlatformProfile>> SetLook(PlayerLook look) => Patch(look.WriteTo);

        /// <summary>Buys something with points. It isn't put on by this. After <see cref="PlatformErrors.Offline"/> it may have worked
        /// or not: get the profile before trying again.</summary>
        /// <param name="slot">"board", "icon", "frame", "backdrop" or "title".</param>
        public Task<PlatformResult<PlatformProfile>> Unlock(string slot, string id) =>
            Call("POST", "v1/profile/unlock", new JsonWriter().Obj().Prop("slot", slot).Prop("id", id).End().ToString(), false, ReadProfile);

        /// <summary>Gives the account this computer's campaign progress (CampaignProgress as JSON). The value is the account's: the
        /// best of every device. Sending the same again changes nothing.</summary>
        public Task<PlatformResult<CampaignSync>> SyncCampaigns(string progress) =>
            Call("POST", "v1/profile/campaign", new JsonWriter().Obj().Prop("progress", progress).End().ToString(), true,
                o => new CampaignSync { Profile = ReadProfile((Dictionary<string, object>)o["profile"]), Progress = (string)o["progress"] });

        /// <summary>Which release this game is. The platform lets only the newest one play.</summary>
        public string Release { get; set; }

        /// <summary>Queues and waits until a match is ready. Cancelling leaves the queue.</summary>
        /// <param name="onProgress">Called about once a second; in Unity on the main thread.</param>
        /// <param name="ticket">Follow this ticket, which the party's leader has made.</param>
        public async Task<PlatformResult<MatchTicket>> FindMatch(Action<QueueProgress> onProgress, CancellationToken cancel, string ticket = null)
        {
            // No ConfigureAwait(false) in here: onProgress has to run where the caller is.
            bool party = ticket != null;
            while (true)
            {
                if (cancel.IsCancellationRequested)
                {
                    if (ticket != null) _ = Call("DELETE", "v1/matchmaking/" + ticket, null, true, o => true);
                    return PlatformResult<MatchTicket>.Failure(PlatformErrors.Cancelled);
                }
                if (ticket == null)
                {
                    var joined = await Call("POST", "v1/matchmaking", new JsonWriter().Obj().Prop("mode", "normal").Prop("release", Release ?? "").End().ToString(), true, o => Text(o, "ticket_id"));
                    if (!joined.Ok) return PlatformResult<MatchTicket>.Failure(joined.Error);
                    ticket = joined.Value;
                    continue;
                }

                var r = await Call("GET", "v1/matchmaking/" + ticket, null, true, o => o);
                if (!r.Ok)
                {
                    if (r.Error != "unknown_ticket") return PlatformResult<MatchTicket>.Failure(r.Error);
                    if (party) return PlatformResult<MatchTicket>.Failure(PlatformErrors.Cancelled); // somebody stopped the search
                    ticket = null; // the platform was restarted: queue again
                }
                else
                {
                    var status = Text(r.Value, "status");
                    if (status == "ready") return ReadMatch(r.Value);
                    if (status == "failed") return PlatformResult<MatchTicket>.Failure(PlatformErrors.MatchFailed);
                    if (!cancel.IsCancellationRequested)
                        onProgress?.Invoke(new QueueProgress { Players = Number(r.Value, "players"), Waited = TimeSpan.FromMilliseconds(Number(r.Value, "waited_ms")),
                            StartsIn = r.Value.ContainsKey("starts_in_ms") ? TimeSpan.FromMilliseconds(Number(r.Value, "starts_in_ms")) : (TimeSpan?)null });
                }
                try { await Threads.Delay(PollMs, cancel); }
                catch (OperationCanceledException) { }
            }
        }

        /// <summary>The match this account is still in, or a null value if there is none. For offering "Rejoin" after the game was
        /// closed. It also finds a match the player has been knocked out of already; joining that shows the rest of it.</summary>
        public async Task<PlatformResult<MatchTicket>> CurrentMatch()
        {
            var r = await Call("GET", "v1/matchmaking/current", null, true, o => o).ConfigureAwait(Threads.Same);
            if (!r.Ok) return PlatformResult<MatchTicket>.Failure(r.Error);
            return Text(r.Value, "status") == "ready" ? ReadMatch(r.Value) : PlatformResult<MatchTicket>.Success(null);
        }

        public void Dispose() => _http.Dispose();

        // ---------------- requests ----------------

        private Task<PlatformResult<PlatformProfile>> Patch(Action<JsonWriter> write)
        {
            var w = new JsonWriter().Obj();
            write(w);
            return Call("PATCH", "v1/profile", w.End().ToString(), true, ReadProfile);
        }

        private Task<PlatformResult<T>> Call<T>(string method, string path, string body, bool repeatable, Func<Dictionary<string, object>, T> read) => Threads.Run(async () =>
        {
            for (bool renewed = false; ; renewed = true)
            {
                var error = await EnsureAccess(renewed).ConfigureAwait(Threads.Same);
                if (error != null) return PlatformResult<T>.Failure(error);
                var answer = await Send(method, path, body, _access?.Value, repeatable).ConfigureAwait(Threads.Same);
                if (answer.Error == "unauthorized" && !renewed) continue; // e.g. this computer's clock was changed
                if (answer.Error != null) return PlatformResult<T>.Failure(answer.Error == "unauthorized" ? PlatformErrors.SignedOut : answer.Error);
                try { return PlatformResult<T>.Success(read(answer.Body)); }
                catch (Exception e) when (e is FormatException || e is InvalidCastException || e is KeyNotFoundException || e is NullReferenceException)
                {
                    return PlatformResult<T>.Failure(PlatformErrors.BadResponse);
                }
            }
        });

        /// <summary>Makes sure there is a fresh access token. Returns an error code, or null.</summary>
        private async Task<string> EnsureAccess(bool force)
        {
            var before = _access;
            if (!force && before != null && DateTime.UtcNow < before.RenewAt) return null;
            Task<string> renewing;
            lock (_lock)
            {
                if (_access != before && _access != null) return null; // another call has just done it
                // One at a time, because the token can be used once. The others wait for that one's result.
                if (_renewing == null || _renewing.IsCompleted) _renewing = Renew();
                renewing = _renewing;
            }
            return await renewing.ConfigureAwait(Threads.Same);
        }

        private async Task<string> Renew()
        {
            var refresh = _store.Load();
            if (refresh == null) return PlatformErrors.NoAccount;
            return await GetTokens("v1/auth/refresh", new JsonWriter().Obj().Prop("refresh_token", refresh).End().ToString()).ConfigureAwait(Threads.Same);
        }

        private async Task<string> GetTokens(string path, string body, bool repeatable = true, Action<Dictionary<string, object>> read = null)
        {
            var answer = await Send("POST", path, body, null, repeatable).ConfigureAwait(Threads.Same);
            if (answer.Error != null) return answer.Error == "invalid_token" ? PlatformErrors.SignedOut : answer.Error;
            string refresh = Text(answer.Body, "refresh_token"), access = Text(answer.Body, "access_token");
            if (refresh == null || access == null) return PlatformErrors.BadResponse;
            // Saved before it is used: the platform keeps accepting the old token until the new pair has been used once.
            try { _store.Save(refresh); }
            catch (IOException) { return PlatformErrors.CannotSave; }
            catch (UnauthorizedAccessException) { return PlatformErrors.CannotSave; }
            _access = new AccessToken { Value = access, RenewAt = DateTime.UtcNow.AddSeconds(Number(answer.Body, "expires_in")) - RenewBefore };
            read?.Invoke(answer.Body);
            return null;
        }

        private struct Answer
        {
            public Dictionary<string, object> Body;
            public string Error;
        }

        private async Task<Answer> Send(string method, string path, string body, string access, bool repeatable)
        {
            for (int attempt = 1; ; attempt++)
            {
                int wait = _retryMs << (attempt - 1);
                string error = PlatformErrors.Offline;
                var headers = new Dictionary<string, string> { [Protocol.Header] = Protocol.Version.ToString(CultureInfo.InvariantCulture) };
                if (access != null) headers["Authorization"] = "Bearer " + access;
                var response = await _http.Send(method, new Uri(_base, path), headers, body).ConfigureAwait(Threads.Same);
                if (response.Closed) return new Answer { Error = PlatformErrors.Cancelled };
                if (response.Status != 0)
                {
                    var json = Parse(response.Body);
                    if (response.Status >= 200 && response.Status < 300) return json != null ? new Answer { Body = json } : new Answer { Error = PlatformErrors.BadResponse };
                    var code = json != null ? Text(json, "error") : null;
                    if (response.Status == 429)
                    {
                        error = PlatformErrors.RateLimited;
                        if (response.RetryAfter > TimeSpan.FromSeconds(15)) return new Answer { Error = error }; // not worth waiting for
                        wait = Math.Max(wait, (int)response.RetryAfter.TotalMilliseconds);
                    }
                    else if (code == PlatformErrors.Maintenance) return new Answer { Error = code };
                    else if (response.Status < 500) return new Answer { Error = code ?? PlatformErrors.BadResponse };
                }
                if (!repeatable || attempt >= Attempts) return new Answer { Error = error };
                await Threads.Delay(wait + Math.Abs(Guid.NewGuid().GetHashCode() % (_retryMs / 4 + 1))).ConfigureAwait(Threads.Same);
            }
        }

        // ---------------- reading answers ----------------

        private static Dictionary<string, object> Parse(string text)
        {
            try { return Json.Parse(text) as Dictionary<string, object>; }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
        }

        private static string Text(Dictionary<string, object> o, string key) => Fields.Text(o, key);
        private static int Number(Dictionary<string, object> o, string key) => Fields.Number(o, key);

        private PlatformResult<MatchTicket> ReadMatch(Dictionary<string, object> o)
        {
            string url = Text(o, "url"), token = Text(o, "join_token");
            // The join token must be as safe on the way as the rest.
            bool plain = _base.Scheme == "https" && url != null && !url.StartsWith("wss://", StringComparison.Ordinal);
            return url == null || token == null || plain ? PlatformResult<MatchTicket>.Failure(PlatformErrors.BadResponse)
                : PlatformResult<MatchTicket>.Success(new MatchTicket { Url = url, JoinToken = token });
        }

        private static PlatformProfile ReadProfile(Dictionary<string, object> o)
        {
            var look = (Dictionary<string, object>)o["look"];
            var history = new List<PlatformMatch>();
            foreach (var item in (List<object>)o["history"])
            {
                var m = (Dictionary<string, object>)item;
                history.Add(new PlatformMatch
                {
                    Placement = Number(m, "placement"), Patron = Text(m, "patron"), Champion = Text(m, "champion"), Points = Number(m, "points"), RatingChange = Number(m, "rating_change"),
                    EndedAtUtc = DateTimeOffset.FromUnixTimeSeconds((long)m["ended_at"]).UtcDateTime,
                });
            }
            var p = new PlatformProfile
            {
                AccountId = Text(o, "account_id"), Name = Text(o, "name"), Board = Text(o, "board"),
                Points = Number(o, "points"), Games = Number(o, "games"), Wins = Number(o, "wins"), Top4 = Number(o, "top4"),
                Rating = Number(o, "rating"), RatedGames = Number(o, "rated_games"), Registered = Fields.Flag(o, "registered"),
                Look = new PlayerLook(Text(look, "icon"), Text(look, "frame"), Text(look, "backdrop"), Text(look, "title")),
                History = history,
            };
            foreach (var slot in (Dictionary<string, object>)o["unlocked"])
            {
                var ids = new HashSet<string>();
                foreach (var id in (List<object>)slot.Value) ids.Add((string)id);
                p.Unlocked[slot.Key == "boards" ? "board" : slot.Key] = ids;
            }
            return p;
        }
    }

    /// <summary>Reads parsed JSON without throwing.</summary>
    internal static class Fields
    {
        public static string Text(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
        public static long Long(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) && v is long n ? n : 0;
        public static int Number(Dictionary<string, object> o, string key) => (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Long(o, key)));
        public static bool Flag(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) && v is bool b && b;
        public static Dictionary<string, object> Obj(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;
        public static List<object> List(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) && v is List<object> l ? l : new List<object>();
    }
}
