using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Pantheon.Client.Net;
using Pantheon.Client.State;
using Pantheon.Client.UI;
using Pantheon.Sim.Net;
using UnityEngine;

namespace Pantheon.Client
{
    /// <summary>
    /// Online play: the account, friends and chat, the queue and the way into a match. Each step shows its window and then waits
    /// for the platform; if the player has gone elsewhere meanwhile (<see cref="_turn"/> has moved on), the answer is dropped.
    /// </summary>
    public sealed class OnlinePlay : IDisposable
    {
        private readonly Ui _ui;
        private readonly Hud _hud;
        private readonly Action<Profile> _use;
        private readonly Action<MatchTicket, string> _join;
        private PlatformClient _client;
        private AccountProfile _account;
        private CancellationTokenSource _search;
        private string _url, _following;
        private int _turn;

        /// <summary>Friends, party and chat; null without an account.</summary>
        public SocialClient Social { get; private set; }
        public bool HasAccount => _client != null && _client.HasAccount;
        public PlatformInfo Latest { get; private set; }
        /// <summary>The platform connection (for the autopilot).</summary>
        public PlatformClient Client => _client;

        /// <param name="use">Called with the account's profile once the platform has answered, or null to go back to the local one.</param>
        /// <param name="join">Enters a match under this name.</param>
        public OnlinePlay(Ui ui, Hud hud, Action<Profile> use, Action<MatchTicket, string> join)
        {
            _ui = ui;
            _hud = hud;
            _use = use;
            _join = join;
            ui.Online = this;
            ui.Social.OnAccount = Account;
        }

        /// <summary>Another server, for the autopilot (-autoplay-platform).</summary>
        public void Use(string server) { if (server == _url) return; _url = server; Connect(); }

        /// <summary>The way into the game: fetches the account if this computer has one for the server, else asks for it.
        /// Nothing else is reachable before that, except the offline game when there is no server.</summary>
        public async void Connect()
        {
            Stop();
            SetSocial(null);
            _client?.Dispose();
            _url ??= GameClient.Server;
            _account = null;
            _ui.Link = null;
            _use(null);
            // A self-playing test run must not touch the player's own account.
            var client = _client = AutoPilot.Requested ? new PlatformClient(_url, new MemoryTokenStore()) : PlatformAccess.Create(_url);
            client.Release = Application.version;
            _outdated = false;
            _checked = Time.realtimeSinceStartup;
            if (AutoPilot.SkipsLogin) return;
            Gate(LoginScreen.Stage.Checking);
            var info = await client.GetInfo();
            if (client != _client) return;
            if (!info.Ok) { NoServer(info.Error); return; }
            Latest = info.Value;
            if (IsOld(info.Value)) { AskUpdate(); return; }
            if (!client.HasAccount) Gate(LoginScreen.Stage.Form);
            else
            {
                var r = await client.GetProfile();
                if (client != _client) return;
                if (r.Ok)
                {
                    Take(r.Value);
                    if (_account.Registered) Pass();
                    else { Gate(LoginScreen.Stage.Form); AskPassword(null, _account.Name); } // from before passwords
                }
                else if (r.Error == PlatformErrors.SignedOut || r.Error == PlatformErrors.NoAccount) Gate(LoginScreen.Stage.Form);
                else if (r.Error == PlatformErrors.Banned) Gate(LoginScreen.Stage.Form, OnlineScreens.Explain(r.Error));
                else { NoServer(r.Error); return; }
            }
        }

        private void NoServer(string error) => Gate(LoginScreen.Stage.NoServer,
            error == PlatformErrors.Maintenance ? OnlineScreens.Explain(error) : "The game server can't be reached. It may be down, or your internet connection is.");

        private const string NameKey = "login_name"; // the last name that signed in here

        private void Gate(LoginScreen.Stage stage, string note = null, string name = null) => _hud.SetGate(() => LoginScreen.Build(stage, note, name ?? PlayerPrefs.GetString(NameKey, ""),
            new LoginScreen.Actions
            {
                SignIn = SignIn, Create = () => AskName(null), Forgot = () => AskCode(null), Again = Connect, Offline = Offline, Settings = _hud.ShowSettings, Quit = () => _hud.OnQuit?.Invoke(),
            }));

        private void Offline()
        {
            Stop();
            _ui.Link = "Offline";
            _hud.SetGate(null);
            _ui.Social.Redraw();
        }

        /// <summary>Signed in: the menu opens, and with it a game that is still running.</summary>
        private async void Pass()
        {
            if (_outdated) return;
            int turn = Step();
            PlayerPrefs.SetString(NameKey, _account.Name);
            _hud.SetGate(null);
            var current = await _client.CurrentMatch();
            if (turn == _turn && current.Ok && current.Value != null) _hud.Show(OnlineScreens.Rejoin(() => Join(current.Value), Leave, Leave));
        }

        private void Take(PlatformProfile p)
        {
            if (_account == null) _account = new AccountProfile(_ui.Data, _client, p) { OnRated = _hud.ShowRating };
            else _account.Take(p);
            _ui.Link = null;
            if (p.Registered)
            {
                _ui.Book.Attach(Host, p.AccountId);
                _account.Sync(_ui.Book);
            }
            if (Social == null) SetSocial(new SocialClient(_client));
            _use(_account);
        }

        private void SetSocial(SocialClient s)
        {
            Social?.Dispose();
            Social = s;
            _ui.Social.Use(s);
            if (s == null) return;
            s.Refused += (code, about) => _ui.Say(Why(code));
            s.Done += (what, name) => _ui.Say(what == "asked" ? name + " has been asked" : what == "friends" ? name + " is your friend now" : what == "reported" ? "Thank you, it will be looked at" : name ?? "Done");
            s.Ticket += Follow;
            s.Spoke += talk => _hud.Heard(s, talk);
        }

        /// <summary>Call every frame.</summary>
        public void Update()
        {
            Social?.Update();
            if (Latest != null && !_outdated && Time.realtimeSinceStartup - _checked > RecheckSeconds) Recheck();
        }

        private string Host => new Uri(_url).Authority;

        // ---------------- account ----------------

        /// <summary>"Play online" was chosen.</summary>
        public void Open()
        {
            if (_outdated) AskUpdate();
            else if (_account == null && !AutoPilot.SkipsLogin) Connect(); // was offline
            else if (Social?.Party != null && Social.Party.Members.Count > 1)
            {
                if (Social.IsLeader) Social.StartParty(false);
                else _ui.Say("The leader of your party starts the game");
            }
            else Enter();
        }

        private void AskName(string note, string name = null) => _hud.Show(AccountScreens.Create(note, name, CreateAccount, Leave));

        /// <summary>What was chosen in the friends panel, the profile or the account window.</summary>
        public void Account(string what)
        {
            switch (what)
            {
                case "retry": Connect(); break;
                case "register": AskPassword(null, _account?.Name); break;
                case "password": _hud.Show(AccountScreens.ChangePassword(null, ChangePassword, Leave)); break;
                case "sign_out": SignOut(); break;
                case "delete": _hud.Show(AccountScreens.Delete(null, _account.Registered, DeleteAccount, Leave)); break;
                default:
                    if (_account == null) Connect();
                    else _hud.Show(AccountScreens.Overview(_account, Account, Leave));
                    break;
            }
        }

        /// <param name="password">Null for a guest account, which only the autopilot still makes.</param>
        public async void CreateAccount(string name, string password)
        {
            // A guest that didn't get its name is still there: it only needs another one.
            if (password != null && _account != null && !_account.Registered) { Register(name, password); return; }
            int turn = Step();
            var client = _client;
            _hud.Show(OnlineScreens.Busy("Making your account...", Leave));
            var r = await client.CreateAccount(Profile.CleanName(name));
            if (client != _client) return;
            if (r.Ok) { _account = null; SetSocial(null); Take(r.Value); }
            if (turn != _turn) return;
            if (r.Ok && password != null) Register(name, password);
            else if (r.Ok) Search();
            else AskName(OnlineScreens.Explain(r.Error), name);
        }

        private void AskPassword(string note, string name) => _hud.Show(AccountScreens.Register(note, name, Register, Leave));

        private async void Register(string name, string password)
        {
            int turn = Step();
            var client = _client;
            _hud.Show(OnlineScreens.Busy("Saving your password...", Leave));
            var r = await client.Register(name, password);
            if (client != _client) return;
            if (!r.Ok) { if (turn == _turn) AskName(OnlineScreens.Explain(r.Error), name); return; }
            // Shown even if the player has clicked on: it never comes again.
            Step();
            _hud.Show(AccountScreens.Code(r.Value, Pass));
            SetSocial(new SocialClient(client)); // the hub learns who somebody is when they connect
            var p = await client.GetProfile();
            if (client == _client && p.Ok) Take(p.Value);
        }

        private void AskCode(string note, string name = null) => _hud.Show(AccountScreens.Recover(note, name, Recover, Leave));

        private async void SignIn(string name, string password)
        {
            int turn = Step();
            var client = _client;
            _hud.Show(OnlineScreens.Busy("Signing in...", Leave));
            var r = await client.SignIn(name, password);
            if (client != _client) return;
            if (!r.Ok) { if (turn == _turn) Gate(LoginScreen.Stage.Form, OnlineScreens.Explain(r.Error), name); return; }
            await Fresh(client);
            if (_account != null) Pass(); else Connect();
        }

        private async void Recover(string name, string code, string password)
        {
            int turn = Step();
            var client = _client;
            _hud.Show(OnlineScreens.Busy("Checking the code...", Leave));
            var r = await client.Recover(name, code, password);
            if (client != _client) return;
            if (!r.Ok) { if (turn == _turn) AskCode(r.Error == PlatformErrors.WrongPassword ? "That code doesn't belong to that name." : OnlineScreens.Explain(r.Error), name); return; }
            Step();
            _hud.Show(AccountScreens.Code(r.Value, () => { if (_account != null) Pass(); else Connect(); }));
            await Fresh(client);
        }

        /// <summary>Another account is signed in now.</summary>
        private async System.Threading.Tasks.Task Fresh(PlatformClient client)
        {
            _account = null;
            SetSocial(null);
            var p = await client.GetProfile();
            if (client == _client && p.Ok) Take(p.Value);
        }

        private async void ChangePassword(string old, string next)
        {
            int turn = Step();
            _hud.Show(OnlineScreens.Busy("Saving your password...", Leave));
            var r = await _client.ChangePassword(old, next);
            if (turn != _turn) return;
            if (!r.Ok) { _hud.Show(AccountScreens.ChangePassword(OnlineScreens.Explain(r.Error), ChangePassword, Leave)); return; }
            Leave();
            _ui.Say("Your password is changed");
        }

        private async void SignOut()
        {
            int turn = Step();
            _hud.Show(OnlineScreens.Busy("Signing out...", Leave));
            await _client.SignOut();
            if (turn == _turn) _hud.Close();
            Connect();
        }

        private async void DeleteAccount(string password)
        {
            int turn = Step();
            _hud.Show(OnlineScreens.Busy("Deleting the account...", Leave));
            var r = await _client.DeleteAccount(password);
            if (!r.Ok) { if (turn == _turn) _hud.Show(AccountScreens.Delete(OnlineScreens.Explain(r.Error), password != null, DeleteAccount, Leave)); return; }
            if (turn == _turn) _hud.Close();
            Connect();
            _ui.Say("The account is deleted");
        }

        // ---------------- people ----------------

        /// <param name="line">The chat line that led here; 0 = none.</param>
        public void ShowPlayer(NetPlayer p, long line = 0)
        {
            if (Social != null) _hud.Show(PlayerScreen.Build(_ui, Social, p, line, _hud.OpenTalk, _hud.Close));
        }

        public async void ShowLeaderboard(string by = "rating", bool friends = false)
        {
            if (_account == null) { _ui.Say("Sign in to see the leaderboard"); return; }
            int turn = Step();
            Show(null, null);
            var r = await _client.GetLeaderboard(by, friends);
            if (turn == _turn) Show(r.Ok ? r.Value : null, r.Ok ? null : OnlineScreens.Explain(r.Error));

            void Show(Leaderboard b, string problem) =>
                _hud.Show(LeaderboardScreen.Build(_ui, by, friends, b, problem, _account?.Id, ShowLeaderboard, p => { if (p.Id != _account?.Id) ShowPlayer(p); }, Leave));
        }

        // ---------------- playing ----------------

        private async void Enter()
        {
            int turn = Step();
            var client = _client;
            _hud.Show(OnlineScreens.Busy("Connecting...", Leave));
            var r = await client.GetProfile();
            if (client != _client) return;
            if (r.Ok) Take(r.Value);
            if (turn != _turn) return;
            if (!r.Ok) { Fail(r.Error, Enter); return; }
            var current = await client.CurrentMatch();
            if (turn != _turn) return;
            if (current.Ok && current.Value != null) _hud.Show(OnlineScreens.Rejoin(() => Join(current.Value), Search, Leave));
            else Search();
        }

        private void Search() => Search(null);

        /// <summary>The party's leader has started: everybody follows the same ticket.</summary>
        private void Follow(string ticket)
        {
            if (_search != null && ticket == _following) return;
            if (!_hud.InMenu)
            {
                if (_ui.InMatch) return; // still in an online game
                _hud.OnLeave?.Invoke();
            }
            Search(ticket);
        }

        private async void Search(string ticket)
        {
            int turn = Step();
            _following = ticket;
            var search = _search = new CancellationTokenSource();
            var window = new OnlineScreens.Searching(_ui, Leave) { ShowsSocial = true };
            _hud.Show(window);
            var r = await _client.FindMatch(p => { if (turn == _turn) window.Set(p.Players, p.Waited, p.StartsIn); }, search.Token, ticket);
            if (turn != _turn) return;
            if (r.Ok) Join(r.Value);
            else if (r.Error == PlatformErrors.Cancelled) { Leave(); _ui.Say("The search was stopped"); }
            else Fail(r.Error, ticket == null ? Search : (Action)Open);
        }

        private void Join(MatchTicket ticket)
        {
            Step();
            _join(ticket, _account.Name);
        }

        /// <summary>Before a planned update no game starts any more; then it helps to know when.</summary>
        private string Why(string error) => error == PlatformErrors.Maintenance && Social?.UpdateAt is DateTime at && at > DateTime.UtcNow
            ? $"The server is updated in {(at - DateTime.UtcNow).TotalMinutes:0} min, too soon for a whole game. You can play online again after that." : OnlineScreens.Explain(error);

        private void Fail(string error, Action again)
        {
            if (error == PlatformErrors.SignedOut || error == PlatformErrors.NoAccount) Gate(LoginScreen.Stage.Form, OnlineScreens.Explain(error), _account?.Name);
            else if (error == PlatformErrors.UpdateRequired) AskUpdate();
            else _hud.Show(OnlineScreens.Problem(Why(error), again, Leave));
        }

        // ---------------- updating ----------------

        /// <summary>The launcher says where it is when it starts the game (docs/15-multiplayer.md).</summary>
        private static string Launcher => Environment.GetEnvironmentVariable("GIELINOR_LAUNCHER");

        private const float RecheckSeconds = 300;
        private bool _outdated;
        private float _checked;

        private static bool IsOld(PlatformInfo info) => info.Protocol > Protocol.Version || Protocol.IsOlder(Application.version, info.Release);

        /// <summary>A game that stays open for hours learns of a new version too.</summary>
        private async void Recheck()
        {
            _checked = Time.realtimeSinceStartup;
            var client = _client;
            var info = await client.GetInfo();
            if (client != _client || !info.Ok) return;
            Latest = info.Value;
            if (IsOld(info.Value)) AskUpdate();
        }

        /// <summary>Nothing but the update from here on. A running game goes on to its end; the screen comes with the menu.</summary>
        private void AskUpdate()
        {
            Stop();
            _outdated = true;
            var launcher = Launcher;
            var page = Latest?.DownloadUrl;
            if (Application.platform == RuntimePlatform.WebGLPlayer) Show("Reload this page to get it.", null);
            else if (!string.IsNullOrEmpty(launcher) && File.Exists(launcher))
                Show("The game closes, updates itself and starts again.", () => { Process.Start(launcher); Application.Quit(); });
            else if (page != null && page.StartsWith("https://", StringComparison.Ordinal)) Show("You can get it from the download page.", () => Application.OpenURL(page));
            else Show("Ask whoever gave you the game for it.", null);

            void Show(string how, Action update) => _hud.SetGate(() => LoginScreen.Build(LoginScreen.Stage.Outdated, "You need it to play. " + how, null,
                new LoginScreen.Actions { Update = update, Settings = _hud.ShowSettings, Quit = () => _hud.OnQuit?.Invoke() }));
        }

        private void Leave()
        {
            Stop();
            _hud.Close();
        }

        private int Step()
        {
            Stop();
            return _turn;
        }

        /// <summary>Leaves the queue and drops whatever is still on its way.</summary>
        private void Stop()
        {
            _turn++;
            _search?.Cancel();
            _search = null;
        }

        public void Dispose()
        {
            Stop();
            Social?.Dispose();
            _client?.Dispose();
        }
    }
}
