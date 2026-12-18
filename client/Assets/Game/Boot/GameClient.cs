using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pantheon.Client.Audio;
using Pantheon.Client.Board;
using Pantheon.Client.Effects;
using Pantheon.Client.Net;
using Pantheon.Client.Osrs;
using Pantheon.Client.Playback;
using Pantheon.Client.State;
using Pantheon.Client.UI;
using Pantheon.Client.Units;
using Pantheon.Sim.Abilities;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;
using Pantheon.Sim.Traits;
using UnityEngine;
using PlayerLook = Pantheon.Client.State.PlayerLook;

namespace Pantheon.Client
{
    /// <summary>
    /// Entry point. Loads /data, builds the scene (camera, light, board, HUD) and talks to a lobby, either the
    /// in-process one (single-player) or Pantheon.Server over WebSocket. It sends intents and shows what the server says.
    /// </summary>
    public sealed class GameClient : MonoBehaviour
    {
        /// <summary>The platform's address, put into the build from deploy/release.json. Players can't change it. For testing:
        /// the argument "-server http://127.0.0.1:5100", and a browser game opened from this computer uses this computer's server.</summary>
        public static string Server => _server ??= FindServer();
        private static string _server;

        private static string FindServer()
        {
            const string local = "http://127.0.0.1:5100";
            bool web = Application.platform == RuntimePlatform.WebGLPlayer;
            if (web && Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var page) && page.IsLoopback) return local;
            var args = web ? Array.Empty<string>() : Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-server");
            if (i >= 0 && i + 1 < args.Length)
            {
                if (Address(args[i + 1]) is string chosen) return chosen;
                Debug.LogError("-server: not an address: " + args[i + 1]);
            }
            return Address(Resources.Load<TextAsset>("server")?.text) ?? local;
        }

        /// <summary>Tidies up an address. Null if it can't be one: https, or http on this computer only.</summary>
        private static string Address(string typed)
        {
            typed = (typed ?? "").Trim().TrimEnd('/');
            return Uri.TryCreate(typed, UriKind.Absolute, out var u) && u.Host.Length > 0 && (u.Scheme == "https" || u.Scheme == "http" && u.IsLoopback) ? typed : null;
        }

        public GameData Data { get; private set; }
        public ClientState State { get; private set; }
        public string Phase { get; private set; } = "";
        public int Seat { get; private set; } = -1;
        public event Action<Dictionary<string, object>> MessageReceived;
        /// <summary>Name, avatar, points and unlocks, kept between games.</summary>
        public Profile Profile { get; private set; }
        /// <summary>Games against bots are recorded here, also when there is an online account.</summary>
        private LocalProfile _local;
        /// <summary>Stars, rewards and saves of the campaigns.</summary>
        public CampaignBook Book { get; private set; }
        /// <summary>The chapter being played as the last "campaign" message told it, or null.</summary>
        public CampaignInfo Campaign { get; private set; }
        private Sim.Campaign.CampaignDef _campaign;
        private Sim.Campaign.ChapterDef _chapter;
        private string _difficulty;
        private bool _match, _lost; // _match: the running game is the platform's
        private Profile Scorer => _match ? Profile : _local;
        public Ui Ui => _ui;
        public OnlinePlay Online { get; private set; }
        public Settings Settings { get; private set; }
        public Hud Hud => _hud;

        private IConnection _conn;
        private BoardView _board;
        private ArenaView _arena;
        private CombatPlayback _playback;
        private MenuScene _party;
        private Hud _hud;
        private Ui _ui;
        private bool _recorded;
        private int _seq;
        private readonly Dictionary<int, string> _seatNames = new Dictionary<int, string>();

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Data = LoadData();
            if (!AutoPilot.Requested) MoveSaves(Application.persistentDataPath);
            // A self-playing test run must not touch the player's own profile and settings.
            string Kept(string file) => AutoPilot.Requested ? null : Path.Combine(Application.persistentDataPath, file);
            Settings = new Settings(Kept("settings.json"));
            bool firstTime = Kept("profile.json") is string path && (!File.Exists(path) || !File.ReadAllText(path).Contains("\"name\""));
            Book = new CampaignBook(Kept("campaign.json"));
            Profile = _local = new LocalProfile(Data, Kept("profile.json"), Book);
            // The name used to be kept by Unity.
            var oldName = firstTime ? PlayerPrefs.GetString("name", "") : "";
            if (oldName.Length > 0 && oldName != AutoPilot.PlayerName) Profile.Patch(oldName, null, null);
            SetUpScene();
            Settings.Apply();
        }

        /// <summary>The folder for saves has the game's name, which was "Gielinor Auto Chess" until 0.8. Copies what is there, once.</summary>
        private static void MoveSaves(string to)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                var from = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(to)), "Gielinor Auto Chess");
                if (!Directory.Exists(from) || File.Exists(Path.Combine(to, "settings.json")) || File.Exists(Path.Combine(to, "campaign.json")) || Directory.Exists(Path.Combine(to, "accounts"))) return;
                foreach (var file in Directory.GetFiles(from, "*.json").Concat(Directory.Exists(Path.Combine(from, "accounts")) ? Directory.GetFiles(Path.Combine(from, "accounts")) : new string[0]))
                {
                    var target = Path.Combine(to, file.Substring(from.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target, false);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogError("Old saves: " + e.Message); }
#endif
        }

        private void Start()
        {
            ShowMenu();
            Files.Prefetch(Data.Units.Where(u => u.Category == UnitCategory.God || u.Category == UnitCategory.Follower).OrderBy(u => u.Cost).Select(u => Path.Combine(OsrsFiles.Root, "npc", "model.unit." + u.Id + ".gnpc")));
            Online = new OnlinePlay(_ui, _hud, UseProfile, StartMatch);
            Online.Connect();
        }

        /// <summary>Switches to the online account's profile, or with null back to the one on this computer.</summary>
        private void UseProfile(Profile p)
        {
            Profile.Changed -= _hud.RefreshMenu;
            Profile = _ui.Profile = p ?? _local;
            Profile.Changed += _hud.RefreshMenu;
            _hud.RefreshMenu();
        }

        private string _dataDirectory;

        private GameData LoadData()
        {
            string dir;
#if UNITY_EDITOR
            // In the editor, read the repo's /data directly so balance edits need no rebuild.
            try { dir = GameData.FindDataDirectory(Application.dataPath); }
            catch (DirectoryNotFoundException) { dir = Path.Combine(Files.Root, "data"); }
#else
            dir = Path.Combine(Files.Root, "data");
#endif
            dir = _dataDirectory = AutoPilot.DataDirectory ?? dir;
            var data = GameData.LoadFromDirectory(dir);
            var problems = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
            foreach (var p in problems) Debug.LogError("Data: " + p);
            return data;
        }

        private void SetUpScene()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            var rig = cam.gameObject.AddComponent<CameraRig>();
            Sound.Create(cam, Path.Combine(Files.Root, "osrs"));

            if (FindFirstObjectByType<Light>() == null)
            {
                var light = new GameObject("Sun").AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0);
                BoardLights.Create(light);
            }

            var world = new GameObject("World").transform;
            _arena = new GameObject("Arena").AddComponent<ArenaView>();
            _arena.transform.SetParent(world, false);
            _board = new GameObject("Board").AddComponent<BoardView>();
            _board.transform.SetParent(world, false);
            _board.Init(Data);
            _party = new GameObject("Menu scene").AddComponent<MenuScene>();
            _party.transform.SetParent(world, false);
            _party.Init(Data);
            _playback = new GameObject("Playback").AddComponent<CombatPlayback>();
            _playback.transform.SetParent(world, false);
            _playback.Init(Data);
            _playback.OnFinished = (winner, yours) =>
            {
                if (_visit < 0 && winner >= 0)
                {
                    Sound.Play(winner == yours ? "round_won" : "round_lost", 0.5f);
                    Osrs.BoardLife.Cheer(winner == yours);
                    CameraRig.Tint(winner == yours ? new Color(1f, 0.72f, 0.15f) : new Color(0.85f, 0.06f, 0.03f));
                }
                if (winner < 0) _hud.Banner("Draw", Skin.White);
                else if (_visit >= 0) _hud.Banner(winner == yours ? NameOf(_visit) + " wins" : _foe < 0 ? "The monsters win" : NameOf(_foe) + " wins", Skin.White);
                else if (winner == yours) _hud.Banner("Victory", Skin.Yellow);
                else _hud.Banner("Defeat", Skin.Red);
                _hud.Fight.Show(_playback.Count, false);
                ShowHeld();
            };

            _playback.OnSuddenDeath = () => { _hud.Banner("Sudden death in 5 seconds", Skin.Red, 3f); Sound.Play("sudden", 0.5f); };

            _hud = new GameObject("Hud").AddComponent<Hud>();
            _ui = new Ui(Data, _dataDirectory, Profile, Settings);
            _ui.Book = Book;
            _hud.Init(_ui);
            _hud.Round.FightTime = () => _playback.Seconds;
            _hud.OnChapter = StartChapter;
            _hud.OnChange = c => _hud.ShowChoice(c, Campaign?.Round, Choose);
            _playback.OnStory = Story;
            _hud.OnSolo = StartSolo;
            _hud.OnOnline = () => Online.Open();
            _hud.OnRanks = () => Online.ShowLeaderboard();
            _hud.OnLeave = LeaveGame;
            _hud.OnQuit = Application.Quit;
            _hud.OnViewBoard = ViewBoard;
            _hud.OnBuy = slot => Send(new JsonWriter().Obj().Prop("type", MessageTypes.Buy).Prop("slot", slot));
            _hud.OnReroll = () => Send(new JsonWriter().Obj().Prop("type", MessageTypes.Reroll));
            _hud.OnBuyXp = () => Send(new JsonWriter().Obj().Prop("type", MessageTypes.BuyXp));
            _hud.OnReady = () => { Send(new JsonWriter().Obj().Prop("type", MessageTypes.Ready)); if (_chapter == null) _hud.Toast("Ready: waiting for the others"); };

            _hud.OnLock = on => Send(new JsonWriter().Obj().Prop("type", MessageTypes.Lock).Prop("locked", on));
            _hud.OnSellHovered = () =>
            {
                var u = Own(_board.Hovered);
                if (u == null) return;
                if (u.Hero) _hud.Toast(ErrorText("cannot_sell_hero"));
                else Send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", u.Id));
            };
            _hud.OnMoveHovered = () =>
            {
                var u = Own(_board.Hovered);
                if (u == null || Phase == SessionPhases.Combat) return;
                if (u.OnBoard) Send(new JsonWriter().Obj().Prop("type", MessageTypes.Bench).Prop("unit", u.Id));
                else if (FreeCell(u, out int col, out int row)) Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", u.Id).Prop("col", col).Prop("row", row));
            };
            _hud.OnScout = seat =>
            {
                _visit = seat == Seat ? -1 : seat;
                Send(new JsonWriter().Obj().Prop("type", MessageTypes.Watch).Prop("seat", _visit));
                _hud.SetVisit(_visit);
                if (Phase != SessionPhases.Combat) ShowVisited();
            };
            _hud.Bag.UnitAt = at => _hud.IsOverUi(_hud.ToScreen(at)) ? null : _board.UnitAt(_hud.ToScreen(at));
            _hud.Bag.OnAim = _board.Aim;
            _hud.Bag.OnEquip = (item, unit) => Send(new JsonWriter().Obj().Prop("type", MessageTypes.Equip).Prop("item", item).Prop("unit", unit));
            _hud.Bag.OnCombine = (a, b) => Send(new JsonWriter().Obj().Prop("type", MessageTypes.Combine).Prop("a", a).Prop("b", b));

            _board.IsOverUi = rig.IsOverUi = _hud.IsOverUi;
            _board.IsOverSellZone = _hud.IsOverShop;
            _board.OnDragChanged = unit =>
            {
                if (unit != null) Sound.Play("pick", 0.6f);
                _hud.SetSellMode(unit != null, unit != null ? SellValue(unit) : 0);
            };
            _board.OnFull = () => { _hud.Toast(ErrorText("board_full")); Sound.Play("wrong", 0.35f); };
            _board.OnHover = _hud.HoverUnit;
            _board.OnClick = _hud.ClickUnit;
            _board.OnDrop = (unit, col, row) =>
            {
                if (col == -2) Send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", unit));
                else if (col == -1) Send(new JsonWriter().Obj().Prop("type", MessageTypes.Bench).Prop("unit", unit).Prop("slot", row));
                else Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", unit).Prop("col", col).Prop("row", row));
            };
        }

        /// <summary>Whose board or fight is on screen (-1 = the player's own), and who they fight.</summary>
        private int _visit = -1, _foe = -1;

        private string NameOf(int seat) => State?.Player(seat)?.Name ?? (_seatNames.TryGetValue(seat, out var n) ? n : "A player");

        /// <summary>Between fights: the visited player's units, as the last state has them.</summary>
        private void ShowVisited()
        {
            var p = _visit < 0 ? null : State?.Player(_visit);
            if (p != null && !p.Alive || p == null && State != null && !State.Alive)
            {
                // Whoever was watched is out too: on to the healthiest.
                p = null;
                foreach (var o in State.Players) if (o.Alive && (p == null || o.Hp > p.Hp)) p = o;
                if (State.Alive) p = null;
                else if (p == null) return;
                _visit = p?.Seat ?? -1;
                Send(new JsonWriter().Obj().Prop("type", MessageTypes.Watch).Prop("seat", _visit));
                _hud.SetVisit(_visit);
            }
            ShowArena(p?.Arena);
            _board.Scout(p);
            _board.Interactive = p == null && Phase == SessionPhases.Planning && (State?.Alive ?? true);
        }

        /// <summary>Knocked out: on to the healthiest player's board or fight.</summary>
        public void WatchOthers()
        {
            _stays = true;
            PlayerInfo best = null;
            foreach (var o in State.Players) if (o.Alive && (best == null || o.Hp > best.Hp)) best = o;
            if (best != null) _hud.Visit(best.Seat);
        }

        private bool _stays; // watches although knocked out

        private OwnedUnitInfo Own(UnitView v) => v == null ? null : State?.Find(v.OwnedId);

        /// <summary>The first free cell that suits a unit: the front for fighters, the back for those with range.</summary>
        public bool FreeCell(OwnedUnitInfo unit, out int col, out int row)
        {
            bool back = Data.HasUnit(unit.UnitId) && Data.Unit(unit.UnitId).Stats.Range >= 3;
            int[] cols = { 3, 2, 4, 1, 5, 0, 6 };
            for (int r = 0; r < HexLayout.RowsPerTeam; r++)
                foreach (var c in cols)
                {
                    int at = back ? HexLayout.RowsPerTeam - 1 - r : r;
                    if (State.Units.Exists(u => u.OnBoard && u.Col == c && u.Row == at) || Campaign != null && Campaign.Closed.Contains(new Vector2Int(c, at))) continue;
                    col = c;
                    row = at;
                    return true;
                }
            col = row = -1;
            return false;
        }

        public BoardView Board => _board;

        /// <summary>What the shop would pay; only for show, the server decides. A champion can't be sold (0).</summary>
        private int SellValue(UnitView unit)
        {
            var owned = State?.Find(unit.OwnedId);
            if (owned == null || owned.Hero || !Data.HasUnit(owned.UnitId)) return 0;
            int cost = Data.Unit(owned.UnitId).Cost;
            return owned.Star <= 1 ? cost : cost * (owned.Star == 2 ? 3 : 9) - 1;
        }

        // ---------------- menu / connecting ----------------

        private void ShowMenu(string message = null)
        {
            Disconnect();
            _playback.Clear();
            _board.Render(new ClientState());
            _board.Interactive = false;
            _board.SetPlanningVisible(false);
            _board.SetTilesVisible(false);
            Phase = "";
            Sound.Music("menu");
            _hud.ShowMenu(message);
        }

        /// <summary>Behind the menu: the party on the player's own board, or the whole board being looked at.</summary>
        private void ViewBoard(string id)
        {
            ShowArena(id);
            Sound.Music(id ?? "menu");
            CameraRig.SetMenu(id == null);
            if (id == null) _party.Show(Environment.TickCount);
            else _party.Hide();
        }

        private void LeaveMenu()
        {
            _party.Hide();
            CameraRig.SetMenu(false);
            _board.SetTilesVisible(true);
        }

        /// <summary>The autopilot films every fight on this board, whoever owns it.</summary>
        internal string FilmBoard;

        private void ShowArena(string id)
        {
            id = FilmBoard ?? id ?? _chapter?.Arena ?? Profile.Board;
            if (_conn != null) Sound.Music(id);
            if (id == _arena.Current) return;
            _arena.Show(id);
            Juice.SetAir(id);
        }

        public void StartSolo()
        {
            Disconnect();
            var seed = AutoPilot.Seed ?? (ulong)DateTime.UtcNow.Ticks; // the client picks the seed; the sim only consumes it
            _conn = new LocalConnection(Data, Profile.Name, seed, new LobbyOptions());
        }

        // ---------------- campaign ----------------

        /// <param name="goOn">Continue from the chapter's save, if there is one.</param>
        public void StartChapter(string campaign, string chapter, string difficulty, bool goOn)
        {
            var c = Data.Campaigns.Find(x => x.Id == campaign);
            var ch = c?.Chapter(chapter);
            if (ch == null) return;
            Disconnect();
            _hud.ShowMenu(); // clears what the last game left
            _campaign = c;
            _chapter = ch;
            _difficulty = difficulty;
            var save = goOn ? Book.SaveOf(campaign, chapter, difficulty)?.Json : null;
            var conn = new CampaignConnection(Data, campaign, chapter, difficulty, save, (ulong)DateTime.UtcNow.Ticks, Profile.Name);
            _conn = conn;
            if (conn.SaveRejected) _hud.Toast("The game has changed since you saved: the chapter starts again", 5f);
        }

        public bool Fighting => _playback.Playing;

        public void Choose(string option) => Send(new JsonWriter().Obj().Prop("type", Sim.Campaign.CampaignMessages.Choose).Prop("option", option));

        public void LeaveGame()
        {
            var from = _campaign;
            ShowMenu();
            if (from != null) _hud.Book.Open(from.Id);
        }

        /// <summary>Words for what the story does in a fight.</summary>
        private void Story(string kind, int count, UnitView who)
        {
            string name = who != null && Data.HasUnit(who.UnitId) ? Data.Unit(who.UnitId).Name : "";
            switch (kind)
            {
                case "smoke": if (count > 0) _hud.Toast(count == 1 ? "A torch is out" : count + " torches are out", 1.6f); break;
                case "flees": _hud.Toast(name + " flees!", 3f); break;
                case "protect_failed": _hud.Toast(name + " is lost", 3f); break;
                case "phase_smoke": _hud.Banner("Fill my soul with smoke!", Skin.White, 2.2f); break;
                case "phase_shadow": _hud.Banner("Darken my shadow!", new Color(0.75f, 0.5f, 1f), 2.2f); break;
                case "phase_blood": _hud.Banner("Flood my lungs with blood!", Skin.Red, 2.2f); break;
                case "phase_ice": _hud.Banner("Infuse me with the power of ice!", Skin.Cyan, 2.2f); break;
                case "phase_zaros": _hud.Banner("NOW, THE POWER OF ZAROS!", new Color(0.75f, 0.5f, 1f), 2.6f); break;
            }
        }

        private void ChapterOver(Dictionary<string, object> m)
        {
            var c = _campaign;
            var ch = _chapter;
            bool won = J.Bool(m, "won");
            Sound.Jingle(won ? "chapter" : "lost");
            var stars = new bool[3];
            var list = J.Arr(m, "stars");
            for (int i = 0; i < 3 && i < list.Count; i++) stars[i] = list[i] is bool b && b;
            var before = Book.Progress.Stars(c.Id, ch.Id, _difficulty);
            bool finished = Book.Progress.CampaignFinished(c, _difficulty);
            var rewards = won ? Book.Record(c, ch.Id, _difficulty, stars) : new List<Sim.Campaign.RewardDef>();
            if (won) (Profile as AccountProfile)?.Sync(Book);
            if (won && !finished && Book.Progress.CampaignFinished(c, _difficulty)) _hud.Story.AddPage(c.Era, c.Name, c.Outro);
            int at = c.Chapters.IndexOf(ch);
            var difficulty = _difficulty;
            Action next = null;
            if (won && at + 1 < c.Chapters.Count) next = () => { LeaveGame(); _hud.Book.Open(c.Id, c.Chapters[at + 1].Id, difficulty); };
            _hud.Story.Then(() => _hud.ShowChapterEnd(CampaignResult.Build(_ui, ch, won, stars, before, rewards, J.Str(m, "challenge"), next, () => StartChapter(c.Id, ch.Id, difficulty, false), LeaveGame)));
        }

        // ---------------- other games ----------------

        /// <summary>A match the platform found.</summary>
        private void StartMatch(MatchTicket ticket, string name)
        {
            Disconnect();
            _hud.Show(OnlineScreens.Busy("Joining the game...", () => ShowMenu()));
            _conn = new WebSocketConnection(ticket.Url, name, ticket.JoinToken);
            _match = _hud.Ranked = _ui.InMatch = true;
        }

        /// <summary>Straight to a lobby server without a platform, for development (-autoplay-server).</summary>
        public void StartDirect(string url)
        {
            Disconnect();
            _hud.Show(OnlineScreens.Busy("Joining the game...", () => ShowMenu()));
            _conn = new WebSocketConnection(url, Profile.Name);
        }

        public LinkState? Link => (_conn as WebSocketConnection)?.State;

        /// <summary>Loses the connection as a bad network would (for the autopilot).</summary>
        public void BreakConnection() => (_conn as WebSocketConnection)?.BreakForTesting();

        private void Disconnect()
        {
            // Leaving after being knocked out still counts as a finished game.
            if (_chapter == null && State != null && !State.Alive && State.Placement > 0) Record(State.Placement, State.Points);
            _visit = _foe = -1;
            _stays = false;
            _recorded = _match = _lost = _hud.Ranked = _ui.InMatch = false;
            _hud.SetLink(null);
            _held.Clear();
            _conn?.Dispose();
            _conn = null;
            State = null;
            Seat = -1;
            _campaign = null;
            _chapter = null;
            Campaign = null;
            _board.ShowStory(null);
        }

        private void Record(int placement, int points)
        {
            if (_recorded) return;
            _recorded = true;
            Scorer.Finished(new GameRecord
            {
                Placement = placement, Points = points, Patron = State?.Patron, Champion = State?.Champion,
                EndedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            });
        }

        private void OnDestroy()
        {
            Online?.Dispose();
            Disconnect();
        }

        public void Send(JsonWriter message)
        {
            if (_conn == null) return;
            _conn.Send(message.Prop("seq", ++_seq).End().ToString());
        }

        // ---------------- messages ----------------

        private void Update()
        {
            Online?.Update();
            if (_conn == null) return;
            _conn.Update();
            while (_conn != null && _conn.TryReceive(out var json)) Handle(json);
            if (_conn == null) return;
            if (_conn.IsClosed) { ShowMenu(_conn.CloseReason); return; }
            bool lost = Link == LinkState.Reconnecting;
            if (lost == _lost) return;
            _lost = lost;
            _hud.SetLink(lost ? "Connection lost. Reconnecting..." : null);
        }

        public void ToMenu() => ShowMenu();

        /// <summary>Shows messages without a lobby (the autopilot's showcase).</summary>
        public void Preview(string json) => Handle(json);

        private void Handle(string json)
        {
            var msg = J.Parse(json);
            if (msg == null) return;
            switch (J.Type(msg))
            {
                case MessageTypes.Welcome:
                    // Also comes after a lost connection, followed by everything needed to carry on.
                    _held.Clear();
                    _playback.Clear();
                    Seat = J.Int(msg, "seat");
                    _seatNames.Clear();
                    foreach (var s in J.Arr(msg, "seats"))
                    {
                        var seat = s as Dictionary<string, object>;
                        _seatNames[J.Int(seat, "seat")] = J.Str(seat, "name");
                    }
                    if (_chapter != null) { SendLook(); break; }
                    Scorer.StartGame();
                    if (_match) break; // the account decides look and board
                    Send(new JsonWriter().Obj().Prop("type", MessageTypes.SetArena).Prop("id", Profile.Board));
                    SendLook();
                    break;

                case MessageTypes.Phase:
                    ShowHeld();
                    Phase = J.Str(msg, "phase");
                    LeaveMenu();
                    Sound.Music(_arena.Current);
                    if (State == null || State.Alive) _visit = -1; // everyone starts a phase at home
                    _hud.SetPhase(Phase, J.Int(msg, "ms_left"), J.Str(msg, "round"), J.Bool(msg, "untimed"));
                    _boss = BossOf(msg);
                    if (_chapter == null) _board.ShowBoss(_boss);
                    if (Phase == SessionPhases.PatronPick)
                    {
                        var gods = new List<string>();
                        foreach (var g in J.Arr(msg, "gods")) gods.Add(g as string);
                        _hud.ShowPatronPick(gods, god => Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickPatron).Prop("god", god)));
                    }
                    else if (Phase == SessionPhases.Planning)
                    {
                        _playback.Clear();
                        ShowArena(null);
                        _board.SetPlanningVisible(true);
                        _board.Interactive = true;
                        if (_boss != null) _hud.Toast($"Boss round: {Data.Unit(_boss.Boss).Name}. Slay it for the best loot.", 6f);
                    }
                    else if (Phase == SessionPhases.Exchange)
                    {
                        _playback.Clear();
                        ShowArena(Profile.Board);
                        _board.SetPlanningVisible(true);
                        _board.Interactive = false;
                    }
                    else if (Phase == SessionPhases.Combat)
                    {
                        _board.Interactive = _chapter == null && (State?.Alive ?? false); // the bench
                    }
                    break;

                case MessageTypes.State:
                    var old = State;
                    State = ClientState.Parse(msg);
                    bool outcome = _outcome; // the first state after a fight, sent together with it
                    _outcome = false;
                    if (_playback.Playing && (outcome || old?.Round != State.Round)) { var told = State; _held.Add(() => GameSounds.Changed(Data, old, told)); }
                    else GameSounds.Changed(Data, old, State);
                    if (_chapter == null) Scorer.Earned(State.Points);
                    _board.Render(State);
                    if (Phase == SessionPhases.Planning && (_visit >= 0 || _stays)) ShowVisited();
                    if (_playback.Playing) { var after = State; _held.Add(() => _hud.Render(after)); if (_chapter == null) _hud.RenderShop(after); }
                    else _hud.Render(State);
                    if (Phase == SessionPhases.Planning && State.Offer.Count > 0)
                        _hud.ShowChampionOffer(State.Offer, id => Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickChampion).Prop("id", id)));
                    else if (Phase == SessionPhases.Planning && State.FavorOffer.Count > 0)
                        _hud.ShowFavorOffer(State.FavorOffer, State.FavorRerolls, id => Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickFavor).Prop("id", id)),
                            () => Send(new JsonWriter().Obj().Prop("type", MessageTypes.RerollFavors)));
                    else if (Phase == SessionPhases.Planning && State.ItemOffer.Count > 0)
                        _hud.ShowItemOffer(State.ItemOffer, id => Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickItem).Prop("id", id)));
                    else if (_chapter != null) { } // a "campaign" message follows, which knows about its own choices
                    else if (Phase != SessionPhases.Exchange && (Phase != SessionPhases.PatronPick || State.Patron != null)) _hud.CloseOffer();
                    break;

                case Sim.Campaign.CampaignMessages.Campaign:
                {
                    var was = Campaign;
                    var info = Campaign = CampaignInfo.Parse(Data, msg);
                    if (_playback.Playing) _held.Add(() => _hud.SetCampaign(info));
                    else _hud.SetCampaign(info);
                    _board.ShowStory(Phase == SessionPhases.Planning ? info : null);
                    if (info.Retry && was != null && info.Lives < was.Lives) _hud.Toast(info.Lives == 1 ? "The round is lost. This is your last life: try it again." : $"The round is lost. {info.Lives} lives left: try it again.", 5f);
                    if (Phase != SessionPhases.Planning || State == null || State.Offer.Count + State.FavorOffer.Count + State.ItemOffer.Count > 0) break;
                    var open = info.Choices.Find(x => x.Picked == null && x.Options.Count > 0);
                    if (open != null) _hud.ShowChoice(open, info.Round, Choose);
                    else _hud.CloseOffer();
                    break;
                }

                case Sim.Campaign.CampaignMessages.Story:
                    Sound.Play("page", 0.8f);
                    _hud.Story.Add(msg, Campaign, _campaign?.Name, "chapter " + (_campaign?.Chapters.IndexOf(_chapter) + 1));
                    break;

                case Sim.Campaign.CampaignMessages.Hint:
                    _hud.SetHint(J.Str(msg, "text"));
                    break;

                case Sim.Campaign.CampaignMessages.Save:
                    if (_chapter == null) break;
                    if (J.Obj(msg, "save") == null) Book.Forget(_campaign.Id, _chapter.Id, _difficulty);
                    else { int from = json.IndexOf("\"save\":", StringComparison.Ordinal) + 7; Book.Keep(json.Substring(from, json.Length - 1 - from)); }
                    break;

                case Sim.Campaign.CampaignMessages.Result:
                    ChapterOver(msg);
                    break;

                case MessageTypes.Exchange:
                    Sound.Play("bell", 0.35f);
                    _hud.ShowExchange(msg, slot => Send(new JsonWriter().Obj().Prop("type", MessageTypes.ExchangePick).Prop("slot", slot)));
                    break;

                case MessageTypes.Combat:
                    _board.SetPlanningVisible(false, bench: _chapter == null && J.Int(msg, "seat", Seat) == Seat && (State?.Alive ?? false));
                    ShowArena(J.Str(msg, "arena")); // away fights are on the opponent's board
                    int viewed = J.Int(msg, "seat", Seat);
                    _visit = viewed == Seat ? -1 : viewed;
                    _foe = _chapter != null || J.Bool(msg, "pve") ? -1 : J.Int(msg, "opponent", -1);
                    _hud.SetVisit(_visit);
                    _hud.SetVersus(viewed, _foe);
                    _playback.Play(msg);
                    _hud.Fight.Show(_playback.Count, true);
                    Sound.Play(_playback.Boss != null ? "boss" : "fight", 0.35f);
                    if (_playback.Boss != null) _hud.Banner(Data.Unit(_playback.Boss).Name, Skin.Red, 2.5f);
                    break;

                case MessageTypes.RoundResult:
                    _outcome = true;
                    if (_playback.Playing) _held.Add(() => ShowRoundResult(msg));
                    else ShowRoundResult(msg);
                    break;

                case MessageTypes.GameOver:
                {
                    var places = new List<Standing>();
                    foreach (var p in J.Arr(msg, "placements"))
                    {
                        var o = p as Dictionary<string, object>;
                        int seat = J.Int(o, "seat");
                        var known = State?.Player(seat);
                        places.Add(new Standing
                        {
                            Seat = seat, Placement = J.Int(o, "placement"), Points = J.Int(o, "points"), Name = J.Str(o, "name"), You = seat == Seat, Patron = known?.Patron,
                            Look = PlayerLook.Parse(J.Obj(o, "look")) ?? (known != null ? PlayersPanel.LookOf(_ui, State, known) : PlayerLook.For(Data.Cosmetics, seat, J.Str(o, "name"))),
                        });
                        if (seat != Seat) continue;
                        Scorer.Earned(J.Int(o, "points"));
                        Record(J.Int(o, "placement"), J.Int(o, "points"));
                        int place = J.Int(o, "placement");
                        Sound.Jingle(place == 1 ? "won" : place <= 4 ? "placed" : "lost");
                    }
                    _hud.ShowGameOver(places, _match ? "for your account" : Profile == _local ? "you have " + _local.Points : "in your offline profile", () => ShowMenu());
                    break;
                }

                case MessageTypes.Ack:
                    if (!J.Bool(msg, "ok")) { _hud.Toast(ErrorText(J.Str(msg, "error"))); Sound.Play("wrong", 0.35f); }
                    break;

                case MessageTypes.Error:
                    Debug.LogWarning("Server: " + J.Str(msg, "message"));
                    break;
            }
            MessageReceived?.Invoke(msg);
        }

        /// <summary>The avatar the others see. A server from before avatars answers with an error, which is only logged.</summary>
        private void SendLook()
        {
            var w = new JsonWriter().Obj().Prop("type", "set_look");
            foreach (var slot in PlayerLook.Slots) w.Prop(slot, Profile.Look[slot]);
            Send(w);
        }

        // The server sends a fight's outcome together with the fight; it is shown once the fight has been played back.
        private readonly List<Action> _held = new List<Action>();

        private void ShowHeld()
        {
            foreach (var show in _held) show();
            _held.Clear();
        }

        private bool _outcome;
        private PveGroup _boss;

        /// <summary>The boss a planning phase announces, or null.</summary>
        private PveGroup BossOf(Dictionary<string, object> msg)
        {
            var foes = J.Arr(msg, "foes");
            if (foes.Count == 0 || !Data.HasUnit(J.Str(msg, "boss") ?? "")) return null;
            var b = new PveGroup { Boss = J.Str(msg, "boss"), HpPm = J.Int(msg, "boss_hp_pm", 1000), DamagePm = J.Int(msg, "boss_damage_pm", 1000) };
            CampaignInfo.Army(Data, foes, b.Units);
            return b;
        }

        private void ShowRoundResult(Dictionary<string, object> msg)
        {
            foreach (var f in J.Arr(msg, "fights"))
            {
                var o = f as Dictionary<string, object>;
                bool isA = J.Int(o, "a") == Seat;
                bool isB = J.Int(o, "b") == Seat && !J.Bool(o, "ghost");
                if (!isA && !isB) continue;
                int damage = isA ? J.Int(o, "damage_a") : J.Int(o, "damage_b");
                if (damage > 0 && _chapter == null) _hud.Toast($"You lost {damage} health", 3f);
            }
            foreach (var l in J.Arr(msg, "loot"))
            {
                var o = l as Dictionary<string, object>;
                if (J.Int(o, "seat", -1) != Seat) continue;
                var items = new List<string>();
                J.Ids(o, "items", items);
                Sound.Play("loot", 0.5f);
                var units = new List<string>();
                J.Ids(o, "units", units);
                _hud.ShowLoot(J.Int(o, "gold"), units, items, J.Bool(o, "slain"), J.Bool(o, "choice"));
            }
            foreach (var e in J.Arr(msg, "eliminated"))
            {
                int seat = (int)(long)e;
                if (seat == Seat && _chapter == null && State != null && !State.Alive && State.Players.FindAll(p => p.Alive).Count > 1)
                {
                    Sound.Jingle("lost");
                    _hud.ShowOut(State.Placement, State.Points, WatchOthers, () => ShowMenu());
                    continue;
                }
                if (seat != Seat) Sound.Play("gong", 0.25f);
                _hud.Toast(seat == Seat ? "You were eliminated" : $"{(_seatNames.TryGetValue(seat, out var n) ? n : "A player")} was eliminated", 3f);
            }
        }

        private static string ErrorText(string code)
        {
            switch (code)
            {
                case "not_enough_gold": return "Not enough gold";
                case "bench_full": return "Bench is full";
                case "board_full": return "Board is full: level up for more slots";
                case "wrong_phase": return "Not now";
                case "cannot_bench_hero": return "That unit can't go to the bench";
                case "cannot_sell_hero": return "That unit can't be sold";
                case "max_level": return "Already max level";
                case "item_slots_full": return "That unit can't hold more items";
                case "not_combinable": return "These two don't make anything";
                case "already_has_domain": return "That unit already counts for this god";
                case "unit_is_fighting": return "That unit is fighting";
                case "nothing_to_take_off": return "That unit has no items";
                case "cannot_sell_guest": case "cannot_bench_guest": return "That unit is only lent to you";
                case "inventory_full": return "No room for its items: use some first";
                case "not_your_turn": return "It's not your turn";
                case "already_taken": return "Someone else took that one";
                case "already_chosen": return "You have already chosen";
                case "no_reroll_left": return "No rerolls left";
                case "shop_closed": return "There is no shop here";
                default: return string.IsNullOrEmpty(code) ? "Can't do that" : Hud.Cap(code.Replace('_', ' '));
            }
        }
    }
}
