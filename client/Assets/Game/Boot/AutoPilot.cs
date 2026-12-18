using Pantheon.Client.Board;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client
{
    /// <summary>
    /// Smoke test for the real client: with -autoplay on the command line it plays a game by itself through the
    /// same intents a person sends (pick patron, buy, place, ready), saves screenshots, logs what happened and quits.
    ///   GodsOfGielinor.exe -autoplay [-autoplay-out DIR] [-autoplay-rounds 10] [-autoplay-server ws://host:5080/ws] [-autoplay-boards] [-autoplay-showcase] [-autoplay-screens] [-autoplay-data DIR] [-autoplay-scale 120] [-autoplay-platform http://127.0.0.1:5100]
    ///     [-autoplay-campaign 1,dragon_of_crandor/elvarg] [-autoplay-speed 3]
    ///     [-autoplay-film 4]: pictures 60 times a second of every fight from stage 4 on, for a video (tools/press/trailer.py); -autoplay-board a,b,c: a board for each in turn
    /// -autoplay-campaign plays chapters instead: a number stands for that chapter of every storyline.
    /// -autoplay-boards first looks at every board and unlocks one; -autoplay-screens opens every menu screen, and the cards during
    /// the game; -autoplay-data plays with another /data folder. It never touches the player's saved profile, settings or account.
    /// -autoplay-platform makes a test account there, queues, plays the match and loses the connection once on the way.
    /// </summary>
    public sealed partial class AutoPilot : MonoBehaviour
    {
        private GameClient _client;
        private string _outDir;
        private int _maxRounds = 10;
        private string _server;
        private int _planningRounds;
        private string _readyRound = "";
        private bool _busy, _quitting, _staged; // staged: the messages are our own
        private readonly HashSet<string> _shots = new HashSet<string>();
        private float _started;

        public static string PlayerName => Arg("-autoplay-name") ?? "Autopilot";
        /// <summary>-autoplay-data: try out the interface with other data.</summary>
        public static string DataDirectory => Requested ? Arg("-autoplay-data") : null;

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private static bool Has(string name) => Environment.GetCommandLineArgs().Contains(name);

        /// <summary>Test runs go straight to the menu, except the one about accounts.</summary>
        public static bool SkipsLogin => Requested && !Has("-autoplay-social");

        public static bool Requested => Environment.GetCommandLineArgs().Contains("-autoplay");

        private void Start()
        {
            _client = GetComponent<GameClient>();
            _outDir = Arg("-autoplay-out") ?? Path.Combine(Application.persistentDataPath, "autoplay");
            if (int.TryParse(Arg("-autoplay-rounds"), out var r)) _maxRounds = r;
            if (Films && r == 0) _maxRounds = 9999;
            _server = Arg("-autoplay-server");
            Directory.CreateDirectory(_outDir);
            _client.MessageReceived += OnMessage;
            if (Has("-autoplay-watch")) StartCoroutine(TryWatching());
            _started = Time.realtimeSinceStartup;
            Log($"start: out={_outDir} rounds={_maxRounds} server={_server ?? "(single player)"}");
            StartCoroutine(Begin());
        }

        private IEnumerator Begin()
        {
            _client.Profile.Patch(PlayerName, null, null);
            if (int.TryParse(Arg("-autoplay-scale"), out var scale)) _client.Settings.SetUiScale(scale);
            yield return new WaitForSeconds(3f);
            yield return Shot("00_menu");
            if (Has("-autoplay-screens")) yield return Screens();
            if (Environment.GetCommandLineArgs().Contains("-autoplay-boards"))
            {
                foreach (var b in _client.Data.Boards.Boards)
                {
                    _client.Hud.ShowBoards(b.Id);
                    yield return new WaitForSeconds(0.6f);
                    yield return Shot("board_" + b.Id);
                }
                var p = _client.Profile;
                var pick = _client.Data.Boards.Boards.First(b => b.Price > 0);
                int start = p.Points;
                string first = null, second = null, used = null;
                if (start < pick.Price) p.Unlock(Profile.BoardSlot, pick.Id, e => first = e);
                else first = "not_enough_points";
                p.StartGame();
                p.Earned(pick.Price + 20);
                p.Unlock(Profile.BoardSlot, pick.Id, e => second = e);
                p.Patch(null, pick.Id, null, e => used = e);
                bool refused = first == "not_enough_points", bought = second == null && used == null && p.Owns(Profile.BoardSlot, pick.Id) && p.Board == pick.Id && p.Points == start + 20;
                Log(refused && bought ? $"PASS: unlocked {pick.Id}" : "FAIL: unlocking a board");
                _client.Hud.ShowBoards(pick.Id);
                yield return new WaitForSeconds(0.4f);
                yield return Shot("board_unlocked");
                _shots.Clear();
            }
            if (Environment.GetCommandLineArgs().Contains("-autoplay-showcase")) yield return Showcase();
            if (Has("-autoplay-life")) { yield return LifeLook(); yield return Quit(0); yield break; }
            if (Arg("-autoplay-platform") is string platform)
            {
                _client.Online.Use(platform);
                if (Has("-autoplay-social")) { yield return Friends(platform); yield break; }
                _client.Hud.OnOnline();
                yield return new WaitForSeconds(0.5f);
                yield return Shot("online_1_name");
                _client.Online.CreateAccount(PlayerName, null);
                yield return new WaitForSeconds(4f);
                yield return Shot("online_2_search");
                Log(_client.Profile is AccountProfile ? "PASS: online account" : "FAIL: no online account");
                if (_client.Profile is AccountProfile) yield break;
                yield return new WaitForSeconds(16f);
                StartCoroutine(Quit(1, "online_2_problem"));
                yield break;
            }
            if (Films && Arg("-autoplay-board") is string own && _client.Data.Boards.Boards.Find(b => b.Id == own) is var wanted && wanted != null && wanted.Price > 0)
            {
                var pr = _client.Profile; // a video's player has the board already
                pr.StartGame();
                pr.Earned(wanted.Price);
                pr.Unlock(Profile.BoardSlot, own, e => Log(e == null ? "video: board unlocked" : "video: board " + e));
                yield return new WaitForSeconds(0.3f);
            }
            if (Has("-autoplay-film")) NextFilmBoard();
            else if (Arg("-autoplay-board") is string place) _client.Profile.Patch(null, place, null, e => Log(e == null ? "PASS: plays on " + place : "FAIL: board " + e));
            if (Has("-autoplay-press")) { yield return Press(File.ReadAllLines(Arg("-autoplay-press"))); StartCoroutine(Quit(0)); yield break; }
            if (Has("-autoplay-light")) { yield return Lights(); StartCoroutine(Quit(0)); yield break; }
            if (Has("-autoplay-models")) { yield return Models(); StartCoroutine(Quit(0)); yield break; }
            if (float.TryParse(Arg("-autoplay-speed"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var speed)) Time.timeScale = _fast = speed;
            if (Arg("-autoplay-campaign") is string chapters) { yield return Campaigns(chapters); yield break; }
            if (Films) yield return VideoStart();
            if (_server != null) _client.StartDirect(_server);
            else _client.StartSolo();
        }

        // ---------------- -autoplay-social ----------------

        private readonly List<Net.PlatformClient> _others = new List<Net.PlatformClient>();
        private readonly List<Net.SocialClient> _talkers = new List<Net.SocialClient>();

        /// <summary>Presses a button of the open window by its text.</summary>
        private void Press(string text)
        {
            if (!_client.Hud.Press(text)) Log("FAIL: no button " + text);
        }

        private IEnumerator Wait(Func<bool> until, string what)
        {
            float at = Time.realtimeSinceStartup;
            while (!until() && Time.realtimeSinceStartup - at < 45f) yield return null;
            Log((until() ? "PASS: " : "FAIL: ") + what + $" ({Time.realtimeSinceStartup - at:0.0} s)");
        }

        /// <summary>Accounts, friends, chat, a party and its game, with three made-up players on the same platform.</summary>
        private IEnumerator Friends(string platform)
        {
            var hud = _client.Hud;
            yield return new WaitForSeconds(1f);
            yield return Shot("social_login");
            var secret = Guid.NewGuid().ToString("N");
            _client.Online.CreateAccount(PlayerName, secret);
            yield return Wait(() => _client.Profile is AccountProfile a && a.Registered && _client.Online.Social != null && _client.Online.Social.Connected, "registered and connected");
            yield return Shot("social_code");
            Press("I have saved it");
            yield return new WaitForSeconds(1f);
            Log(hud.Gate == null && hud.InMenu ? "PASS: past the login screen" : "FAIL: still at the login screen");
            // A campaign won on this computer gives its rewards to the account.
            var tale = _client.Data.Campaigns[0];
            foreach (var ch in tale.Chapters) _client.Book.Record(tale, ch.Id, Sim.Campaign.Difficulties.Adventurer, new[] { true, true, false });
            ((AccountProfile)_client.Profile).Sync(_client.Book);
            var prize = tale.Rewards.Find(r => r.When == "finish" && r.Slot == "board");
            yield return Wait(() => _client.Profile.Owns(prize.Slot, prize.Id), "the account has the campaign's board");
            yield return Screen("account_boards", () => hud.ShowBoards(_client.Profile.Board));
            yield return Screen("account_titles", () => hud.ShowProfile("title"));
            hud.Close();
            var me = _client.Online.Social;
            foreach (var name in new[] { "Sir Vant", "Juna", "Old Bones" })
            {
                var c = new Net.PlatformClient(platform, new Net.MemoryTokenStore());
                _others.Add(c);
                var made = c.CreateAccount(name);
                while (!made.IsCompleted) yield return null;
                var saved = c.Register(name, secret);
                while (!saved.IsCompleted) yield return null;
                _talkers.Add(new Net.SocialClient(c));
            }
            yield return Wait(() => _talkers.TrueForAll(t => t.Connected), "three others connected");
            var (vant, juna, bones) = (_talkers[0], _talkers[1], _talkers[2]);
            foreach (var t in _talkers) t.AddFriend(PlayerName);
            yield return Wait(() => me.Incoming.Count == 3, "three requests");
            me.AddFriendById(vant.You.Id);
            me.AddFriendById(juna.You.Id);
            yield return Wait(() => me.Friends.Count == 2, "two friends");
            vant.Say("global", "Anyone up for a game? I want to try the Barrows brothers.");
            juna.Say("global", "Sure, one minute");
            yield return new WaitForSeconds(1.2f);
            me.Say("global", "Count me in <b>too</b> <3");
            juna.Say("direct", "Are you playing Zaros again?", me.You.Id);
            yield return Wait(() => me.Lines("global").Count >= 3 && me.IsUnread(juna.You.Id), "chat arrived");
            yield return Screen("social_chat", () => _client.Ui.Social.Open("global"));
            yield return Screen("social_direct", () => _client.Ui.Social.Open(juna.You.Id));
            yield return Screen("social_friends", () => _client.Ui.Social.ShowFriends());
            yield return Screen("social_player", () => _client.Online.ShowPlayer(juna.You));
            yield return Screen("social_account", () => _client.Online.Account("overview"));
            yield return Screen("social_board", () => _client.Online.ShowLeaderboard());
            yield return Screen("social_profile", () => hud.ShowProfile());
            hud.Close();
            bones.Invite(me.You.Id); // not a friend: refused
            vant.Invite(me.You.Id);
            yield return Wait(() => me.Invites.Count == 1, "only the friend's invitation arrives");
            yield return Screen("social_invite", null);
            if (me.Invites.Count > 0) me.Answer(me.Invites[0], true);
            yield return Wait(() => me.Party != null && me.Party.Members.Count == 2, "in a party");
            yield return Screen("social_party", null);
            vant.StartParty(false);
            yield return new WaitForSeconds(2.5f);
            yield return Shot("social_search");
            _maxRounds = 3; // the third begins with a lost connection
            yield return Wait(() => _client.Phase.Length > 0, "the party's game began");
            while (_client.Phase != SessionPhases.Planning) yield return null;
            yield return new WaitForSeconds(1f);
            me.Say("match", "Good luck everyone");
            yield return new WaitForSeconds(0.6f);
            yield return Screen("social_match", () => hud.OpenChat(true));
            yield return Wait(() => me.Lines("match").Count == 1, "chat of the game");
            hud.OpenChat(false);
            juna.Say("direct", "Beat them!", me.You.Id);
            yield return Screen("social_toast", null);
        }

        private Dictionary<string, object> _ended;
        private string _tale; // the chapter being played, for the names of pictures

        private IEnumerator Campaigns(string which)
        {
            var hud = _client.Hud;
            var all = _client.Data.Campaigns.OrderBy(c => c.Order).ToList();
            var list = new List<(string c, string ch)>();
            foreach (var w in which.Split(','))
                if (int.TryParse(w, out int n)) foreach (var c in all) list.Add((c.Id, c.Chapters[n - 1].Id));
                else list.Add((w.Split('/')[0], w.Split('/')[1]));
            foreach (var c in all) yield return Screen("campaign_" + c.Id, () => hud.Book.Open(c.Id));
            bool left = false;
            foreach (var (c, ch) in list)
            {
                _tale = ch;
                _ended = null;
                _readyRound = "";
                _client.StartChapter(c, ch, Sim.Campaign.Difficulties.Adventurer, false);
                float fought = 0;
                while (_ended == null || hud.Story.Busy)
                {
                    if (hud.Story.Busy)
                    {
                        yield return new WaitForSeconds(0.5f);
                        if (_shots.Add(ch + "_story" + (_client.Phase.Length > 0 ? _client.State?.Round : ""))) yield return Shot(ch + "_story_" + (_client.State?.Round ?? "0") + "_" + _shots.Count);
                        yield return null;
                        hud.Story.Next();
                    }
                    else if (_client.Phase == SessionPhases.Combat && !_client.Fighting)
                    {
                        fought += Time.deltaTime;
                        if (fought > 1.5f) { fought = -100; _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Ready)); }
                    }
                    else if (_client.Phase == SessionPhases.Planning) fought = 0;
                    if (!left && _client.Campaign?.Number == 3 && _client.Phase == SessionPhases.Planning && !hud.Story.Busy && !_busy)
                    {
                        // Leave halfway and come back.
                        left = true;
                        var before = _client.State;
                        _client.LeaveGame();
                        yield return Screen("campaign_saved", null);
                        _readyRound = "";
                        _client.StartChapter(c, ch, Sim.Campaign.Difficulties.Adventurer, true);
                        yield return new WaitForSeconds(0.5f);
                        var now = _client.State;
                        Log(now != null && now.Round == before.Round && now.Units.Count == before.Units.Count && now.Gold == before.Gold ? "PASS: went on from the save" : $"FAIL: save: round {now?.Round}, {now?.Units.Count} units, {now?.Gold} gold instead of {before.Round}, {before.Units.Count}, {before.Gold}");
                    }
                    yield return null;
                }
                yield return new WaitForSeconds(0.5f);
                yield return Shot(ch + "_result");
                Log($"PASS: chapter {c}/{ch} played to its end, won={J.Bool(_ended, "won")} lives={J.Int(_ended, "lives")} round={J.Str(_ended, "round")}");
                _client.LeaveGame();
                yield return null;
            }
            yield return Screen("campaign_after", () => hud.Book.Open(list[0].c));
            foreach (var board in _client.Data.Boards.Boards.Where(b => b.Source == "campaign").Take(1))
            {
                hud.ShowBoards(board.Id);
                yield return new WaitForSeconds(3f);
                yield return Shot("ui_boards_campaign");
            }
            yield return Screen("profile_campaign", () => hud.ShowProfile("icon", "gilded_elvarg"));
            StartCoroutine(Quit(0));
        }

        /// <summary>-autoplay-light [-autoplay-only board,board]: every board with units on it, and how long a frame takes.</summary>
        private IEnumerator Lights()
        {
            var ui = FindFirstObjectByType<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            int sync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var cast = new[] { "saradomin_knight", "zamorak_monk", "general_graardor", "kreearra", "nex", "dharok", "kril_tsutsaroth", "goblin", "commander_zilyana", "armadyl_mage", "zaros_warrior", "growler" };
            var only = Arg("-autoplay-only")?.Split(',');
            foreach (var b in _client.Data.Boards.Boards.Where(b => only == null || only.Contains(b.Id)))
            {
                _client.Hud.ShowBoards(b.Id);
                yield return new WaitForSeconds(0.3f);
                ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
                var units = new GameObject("Cast").transform;
                for (int i = 0; i < cast.Length; i++)
                {
                    var m = Osrs.OsrsFiles.Model("model.unit." + cast[i]);
                    if (m == null) continue;
                    var body = Osrs.OsrsBody.Create(m, units);
                    body.transform.localPosition = new Vector3(-4.5f + 3f * (i % 4), 0, -3f + 3f * (i / 4));
                    body.transform.localRotation = Quaternion.Euler(0, i < 4 ? 0 : 180, 0);
                }
                yield return new WaitForSeconds(3f); // smoke and embers need a moment
                float from = Time.realtimeSinceStartup;
                for (int f = 0; f < 120; f++) yield return null;
                Log($"{b.Id}: {(Time.realtimeSinceStartup - from) / 120 * 1000:0.00} ms a frame");
                yield return Shot("light_" + b.Id);
                Osrs.BoardLife.Cheer(true);
                yield return new WaitForSeconds(1.1f);
                yield return Shot("cheer_" + b.Id);
                Destroy(units.gameObject);
                ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            }
            QualitySettings.vSyncCount = sync;
        }

        /// <summary>-autoplay-press FILE: pictures for the website and the press, as tools/press/shots.txt describes them:
        /// "shot NAME BOARD eye x y z look x y z fov F" followed by "unit ID x z turn [clip at [size]]" lines, or
        /// "cut ID turn clip at", one unit alone on nothing. "film NAME BOARD eye x y z look x y z fov F to x y z look x y z seconds S" moves
        /// the camera while the units move; their clip then starts at the given second.</summary>
        private IEnumerator Press(string[] lines)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            float N(string s) => float.Parse(s, c);
            var ui = FindFirstObjectByType<UIDocument>().rootVisualElement;
            for (int i = 0; i < lines.Length; i++)
            {
                var w = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0 || w[0] == "#" || w[0] == "unit") continue;
                var stage = new GameObject("Press").transform;
                bool film = w[0] == "film";
                void Put(string id, Vector3 at, float turn, string clip, float t, float size)
                {
                    var body = Osrs.OsrsBody.Create(Osrs.OsrsFiles.Model("model.unit." + id), stage, still: !film);
                    body.transform.localPosition = at;
                    body.transform.localRotation = Quaternion.Euler(0, turn, 0);
                    body.transform.localScale = Vector3.one * Units.UnitModels.SizeOf(id) * size;
                    if (film && clip != "idle") StartCoroutine(Act());
                    else if (!film && clip != null) body.Pose(clip, t);
                    IEnumerator Act() { yield return new WaitForSeconds(0.8f + t); if (body != null) body.Play(clip); }
                }
                var cam = new GameObject("Press camera").AddComponent<Camera>();
                cam.enabled = false;
                cam.farClipPlane = 300;
                if (w[0] == "cut")
                {
                    stage.position = new Vector3(0, -200, 0);
                    Put(w[1], Vector3.zero, N(w[2]), w.Length > 3 ? w[3] : null, w.Length > 4 ? N(w[4]) : 0, 1);
                    yield return null;
                    var b = stage.GetComponentInChildren<MeshRenderer>().bounds;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.clear;
                    cam.fieldOfView = 16;
                    float half = Mathf.Max(b.extents.y, Mathf.Max(b.extents.x, b.extents.z)) * 1.15f;
                    cam.transform.position = b.center + new Vector3(0, half * 0.6f, -half / Mathf.Tan(8f * Mathf.Deg2Rad) - b.extents.z);
                    cam.transform.LookAt(b.center);
                    Shader.SetGlobalFloat("_OsrsSolid", 0.85f);
                    Osrs.BoardLights.ForPortrait(true);
                    Take(cam, 1400, 1400, "cut_" + w[1]);
                    Osrs.BoardLights.ForPortrait(false);
                    Shader.SetGlobalFloat("_OsrsSolid", 0);
                }
                else
                {
                    _client.Hud.ShowBoards(w[2]);
                    yield return new WaitForSeconds(0.3f);
                    ui.style.display = DisplayStyle.None;
                    for (int k = i + 1; k < lines.Length && lines[k].StartsWith("unit "); k++)
                    {
                        var u = lines[k].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        Put(u[1], new Vector3(N(u[2]), 0, N(u[3])), N(u[4]), u.Length > 5 ? u[5] : null, u.Length > 6 ? N(u[6]) : 0, u.Length > 7 ? N(u[7]) : 1);
                    }
                    cam.CopyFrom(Camera.main);
                    cam.enabled = false;
                    var full = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
                    full.renderPostProcessing = true;
                    cam.transform.position = new Vector3(N(w[4]), N(w[5]), N(w[6]));
                    cam.transform.LookAt(new Vector3(N(w[8]), N(w[9]), N(w[10])));
                    cam.fieldOfView = N(w[12]);
                    yield return new WaitForSeconds(0.5f);
                    if (film)
                    {
                        Vector3 V(int at) => new Vector3(N(w[at]), N(w[at + 1]), N(w[at + 2]));
                        float seconds = N(w[22]);
                        cam.enabled = true;
                        cam.depth = 50;
                        StartCoroutine(Film(w[1], seconds));
                        for (float from = Time.time, at = 0; at < 1; at = (Time.time - from) / seconds)
                        {
                            cam.transform.position = Vector3.Lerp(V(4), V(14), at);
                            cam.transform.LookAt(Vector3.Lerp(V(8), V(18), at));
                            yield return null;
                        }
                        yield return new WaitForSeconds(0.2f);
                    }
                    else Take(cam, 3840, 2160, w[1]);
                    ui.style.display = DisplayStyle.Flex;
                }
                Destroy(cam.gameObject);
                Destroy(stage.gameObject);
                yield return null;
            }

            void Take(Camera cam, int width, int height, string name)
            {
                var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var shot = new Texture2D(width, height, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                RenderTexture.active = null;
                cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(_outDir, name + ".png"), shot.EncodeToPNG());
                Destroy(shot);
                Destroy(rt);
                Log("picture " + name);
            }
        }

        /// <summary>-autoplay-models: every unit, speakers included, from the front and close by, 12 to a page, smallest first. Sizes are those of the board.</summary>
        private IEnumerator Models()
        {
            const float far = -300f;
            var ids = Directory.GetFiles(Path.Combine(Osrs.OsrsFiles.Root, "npc"), "model.unit.*.gnpc").Select(f => Path.GetFileNameWithoutExtension(f).Substring("model.unit.".Length)).ToList();
            float Tall(string id) { var m = Osrs.OsrsFiles.Model("model.unit." + id); return Units.UnitModels.SizeOf(id) * Mathf.Max(m.Bounds.size.y, Mathf.Max(m.Bounds.size.x, m.Bounds.size.z) * 0.6f); }
            ids = ids.OrderBy(Tall).ThenBy(i => i, StringComparer.Ordinal).ToList();
            var cam = new GameObject("Model camera").AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.36f, 0.4f, 0.44f);
            cam.orthographic = true;
            var rt = new RenderTexture(1920, 1440, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.aspect = 4f / 3f;
            var folder = Path.Combine(_outDir, "models");
            Directory.CreateDirectory(folder);
            var index = new List<string>();
            var posed = new[] { "azzanadra", "hazeel", "general_khazard", "camp_lucien", "armadyl_ranger", "armadyl_warrior", "armadyl_mage" }.SelectMany(i => new[] { i + "|block", i + "|attack" }).ToList();
            int plain = (ids.Count + 11) / 12;
            for (int page = 0; page < plain + 2; page++)
            {
                var poses = page < plain ? null : posed.Skip((page - plain) * 8).Take(8).ToList();
                var here = poses?.Select(x => x.Split('|')[0]).ToList() ?? ids.Skip(page * 12).Take(12).ToList();
                float cell = Mathf.Max(1.4f, here.Max(Tall) * 1.25f);
                var stage = new GameObject("Models").transform;
                stage.position = new Vector3(0, far, 0);
                cam.orthographicSize = cell * 1.5f;
                cam.transform.rotation = Quaternion.Euler(12f, 0, 0);
                cam.transform.position = stage.position - cam.transform.forward * 60f;
                cam.farClipPlane = 200f;
                for (int i = 0; i < here.Count; i++)
                {
                    var spot = new GameObject(here[i]).transform;
                    spot.SetParent(stage, false);
                    spot.position = stage.position + cam.transform.right * ((i % 4 - 1.5f) * cell) + cam.transform.up * ((1 - i / 4) * cell - cell * 0.36f);
                    var view = Units.UnitModels.Create(_client.Data, here[i], 1, spot);
                    view.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                    if (poses != null) view.GetComponentInChildren<Osrs.OsrsBody>().Pose(poses[i].Split('|')[1], 0.5f);
                    foreach (var t in view.GetComponentsInChildren<Transform>()) if (t.name == "Stars") t.gameObject.SetActive(false);
                    var label = Units.Look.Text(spot, (poses?[i] ?? here[i]).Replace('_', ' ').Replace("|", ", "), Color.white, cell * 0.011f);
                    label.transform.rotation = cam.transform.rotation;
                    label.transform.position = spot.position - cam.transform.up * (cell * 0.07f) - cam.transform.forward * 20f;
                }
                yield return null;
                yield return null;
                cam.Render();
                RenderTexture.active = rt;
                var shot = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, $"models_{page + 1:00}.png"), shot.EncodeToPNG());
                Destroy(shot);
                Destroy(stage.gameObject);
                index.Add($"models_{page + 1:00}: " + string.Join(", ", here));
            }
            File.WriteAllLines(Path.Combine(folder, "index.txt"), index);
            Log($"PASS: {ids.Count} models on {index.Count} pages");
        }

        /// <summary>-autoplay-screens: every screen of the menu.</summary>
        private IEnumerator Screens()
        {
            var hud = _client.Hud;
            var data = _client.Data;
            var p = _client.Profile;
            // A purse and a past, so the screens have something to show. Nothing of this is saved.
            p.StartGame();
            p.Earned(640);
            p.Unlock("frame", "rune");
            var look = p.Look.Copy();
            look.Frame = "rune";
            p.Patch(null, null, look);
            int[] places = { 1, 4, 2, 7, 1, 3 };
            for (int i = 0; i < places.Length; i++)
                p.Finished(new GameRecord { Placement = places[i], Points = 60 - places[i] * 5, Patron = i % 2 == 0 ? "saradomin" : "zamorak", Champion = data.Champions[i % data.Champions.Count].Id, EndedAt = $"2026-12-{10 + i}T20:00:00Z" });
            hud.ShowMenu();
            yield return Screen("menu_player", null);
            hud.Updates.Pretend = DateTime.UtcNow.AddMinutes(30);
            yield return Screen("update_menu", null);
            hud.Updates.Pretend = null;
            foreach (var tab in new[] { "icon", "frame", "backdrop", "title", "record" }) yield return Screen("profile_" + tab, () => hud.ShowProfile(tab));
            yield return Screen("profile_locked", () => hud.ShowProfile("icon", data.Cosmetics.Slot("icon").Last().Id));
            yield return Screen("settings", hud.ShowSettings);
            var ui = _client.Ui;
            yield return Screen("online_name", () => hud.Show(UI.AccountScreens.Create(null, null, (_, __) => { }, hud.Close)));
            yield return Screen("account_wrong", () => { hud.Show(UI.AccountScreens.Create(null, "krizz", (_, __) => { }, hud.Close)); Press("Create"); });
            yield return Screen("account_recover", () => hud.Show(UI.AccountScreens.Recover(null, "Zezima", (_, __, ___) => { }, hud.Close)));
            yield return Screen("account_code", () => hud.Show(UI.AccountScreens.Code("ABCD-EFGH-JKLM-NPQR-STUV", hud.Close)));
            yield return Screen("account_update", () => hud.SetGate(() => UI.LoginScreen.Build(UI.LoginScreen.Stage.Outdated, "You need it to play. The game closes, updates itself and starts again.", null,
                new UI.LoginScreen.Actions { Update = hud.Close, Settings = hud.ShowSettings, Quit = hud.Close })));
            yield return Screen("login", () => hud.SetGate(() => UI.LoginScreen.Build(UI.LoginScreen.Stage.Form, null, null, new UI.LoginScreen.Actions { Settings = hud.ShowSettings, Quit = hud.Close })));
            (FindFirstObjectByType<UnityEngine.UIElements.UIDocument>().rootVisualElement.focusController.focusedElement as UnityEngine.UIElements.VisualElement)?.Blur();
            yield return Screen("login_filled", () => hud.SetGate(() => UI.LoginScreen.Build(UI.LoginScreen.Stage.Form, null, "Zezima", new UI.LoginScreen.Actions { Settings = hud.ShowSettings, Quit = hud.Close })));
            yield return new WaitForSeconds(0.45f);
            yield return Shot("ui_login_caret");
            hud.SetGate(null);
            var queue = new UI.OnlineScreens.Searching(ui, hud.Close);
            yield return Screen("online_search", () => { hud.Show(queue); queue.Set(3, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(18)); });
            yield return Screen("online_offline", () => hud.Show(UI.OnlineScreens.Problem(UI.OnlineScreens.Explain(Net.PlatformErrors.Offline), () => { }, hud.Close)));
            yield return Screen("online_rejoin", () => hud.Show(UI.OnlineScreens.Rejoin(() => { }, () => { }, hud.Close)));
            yield return Screen("guide_units", () => hud.ShowGuide("Units"));
            yield return Screen("guide_unit", () => hud.ShowGuide("vannaka"));
            yield return Screen("guide_traits", () => hud.ShowGuide("Traits"));
            yield return Screen("guide_items", () => hud.ShowGuide("Items"));
            yield return Screen("guide_component", () => hud.ShowGuide("shark"));
            yield return Screen("guide_favors", () => hud.ShowGuide("Favors"));
            yield return Screen("guide_champions", () => hud.ShowGuide("Champions"));
            yield return Screen("guide_rules", () => hud.ShowGuide("How to play"));
            yield return Screen("boards", () => hud.ShowBoards(p.Board));
            hud.Close();
            // The choices with everything the data has, and a full late-game board.
            yield return Screen("all_gods", () => hud.ShowPatronPick(data.PlayableGods(), _ => { }));
            yield return Screen("champions", () => hud.ShowChampionOffer(data.Champions.Take(2).Select(c => c.Id).ToList(), _ => { }));
            hud.CloseOffer();
            _staged = true;
            _client.Preview("{\"type\":\"welcome\",\"seat\":0,\"seats\":[]}");
            _client.Preview("{\"type\":\"phase\",\"phase\":\"planning\",\"round\":\"5-3\",\"ms_left\":30000}");
            _client.Preview(LateGame());
            yield return Screen("late_game", null);
            yield return Screen("late_trait", hud.TipFirstTrait);
            _client.Ui.Tip.Hide();
            // Carrying items: onto a unit, onto a unit with a component, onto another item, and where it can't go.
            var bag = hud.Bag;
            var named = new[] { ("late_drag_give", 2, 0), ("late_drag_full", 2, 1), ("late_drag_makes", 0, 3) };
            foreach (var (name, item, unit) in named)
            {
                bag.PickUp(item);
                yield return Screen(name, () => bag.Move(hud.ToPanel(Camera.main.WorldToScreenPoint(_client.Board.ViewOf(unit).transform.position + Vector3.up * 0.5f))));
                bag.Cancel();
            }
            bag.PickUp(0);
            yield return Screen("late_drag_combine", () => bag.Move(bag.TileAt(1)));
            bag.Cancel();
            yield return Screen("late_bag_tip", () => _client.Ui.Tip.Show(bag.Root, UI.ItemCard.Build(_client.Ui, data.Items.Get("shark"))));
            _client.Ui.Tip.Hide();
            yield return Screen("late_loot", () => hud.ShowLoot(3, new List<string> { "goblin" }, new List<string> { "shark", "bow_string" }));
            yield return Screen("late_loot_boss", () => hud.ShowLoot(14, new List<string> { "goblin" }, new List<string> { "shark", "bow_string" }, slain: true, choice: true));
            yield return Screen("late_unit", () => hud.ClickUnit(_client.Board.ViewOf(1)));
            hud.ClickUnit(null);
            foreach (var tier in new[] { "coin_pouch small_but_quick front_line", "drill_mage second_wind prayer_group", "god_symbol wrath elite_guard" })
                yield return Screen("favor_" + tier.Split(' ')[0], () => hud.ShowFavorOffer(tier.Split(' '), 1, _ => { }, () => { }));
            yield return Screen("favor_aside", () => hud.PeekBoard(true));
            yield return Screen("item_offer", () => hud.ShowItemOffer(new[] { "abyssal_whip", "serpentine_helm", "kodai_wand", "ring_of_life" }, _ => { }));
            _client.Preview("{\"type\":\"phase\",\"phase\":\"exchange\",\"round\":\"4-4\",\"ms_left\":7000}");
            yield return Screen("exchange_wait", () => _client.Preview(Exchange(1, "0,7", "3,5,1")));
            yield return Screen("exchange_pick", () => _client.Preview(Exchange(2, "0,2", "3,5,1,6")));
            _client.Preview("{\"type\":\"phase\",\"phase\":\"planning\",\"round\":\"5-3\",\"ms_left\":30000}");
            _client.Preview(LateGame());
            yield return Screen("late_player", () => { hud.ClickUnit(null); hud.PinPlayer(3); });
            _client.Preview("{\"type\":\"game_over\",\"placements\":[" + string.Join(",", Enumerable.Range(0, 8).Select(i => $"{{\"seat\":{i},\"name\":\"{(i == 0 ? PlayerName : "Player " + (i + 1))}\",\"placement\":{(i + 6) % 8 + 1},\"points\":{100 - i * 10}}}")) + "]}");
            yield return Screen("game_over", null);
            _client.ToMenu();
            _staged = false;
            yield return new WaitForSeconds(0.3f);
            _shots.Clear();
            Log("PASS: menu screens");
        }

        /// <summary>A made-up exchange in which some seats have chosen.</summary>
        private string Exchange(int turn, string waiting, string taken)
        {
            var items = _client.Data.Items.Of(ItemKind.Combined);
            var seats = taken.Split(',');
            return "{\"type\":\"exchange\",\"done\":false,\"turn\":" + turn + ",\"ms_left\":7000,\"groups\":[[3,5],[1,6],[0,2],[4,7]],\"waiting\":[" + waiting + "],\"slots\":["
                + string.Join(",", Enumerable.Range(0, 9).Select(i => $"{{\"item\":\"{items[i * 4].Id}\",\"unit\":\"{(i % 2 == 0 ? "goblin" : "saradomin_knight")}\",\"taken_by\":{(i % 2 == 1 && i / 2 < seats.Length ? seats[i / 2] : "null")}}}")) + "]}";
        }

        /// <summary>A made-up state message with nine strong units, a full bench and busy opponents.</summary>
        private string LateGame()
        {
            var data = _client.Data;
            var pool = data.Units.Where(u => u.Category != UnitCategory.Creep && u.Category != UnitCategory.Hero).OrderByDescending(u => u.Cost).ThenBy(u => u.Id, StringComparer.Ordinal).ToList();
            var champion = data.Champions[0];
            var w = new JsonWriter().Obj().Prop("type", "state").Prop("round", "5-3");
            w.Obj("you").Prop("seat", 0).Prop("hp", 37).Prop("gold", 54).Prop("level", 9).Prop("xp", 12).Prop("xp_to_next", 80).Prop("board_slots", 9).Prop("bench_size", 9)
                .Prop("reroll_cost", 2).Prop("xp_cost", 4).Prop("patron", "saradomin").Prop("champion", champion.Id).Prop("tier", 2).Prop("renown", 13).Prop("win_streak", 4)
                .Prop("loss_streak", 0).Prop("alive", true).Prop("placement", 0).Prop("points", 0);
            w.Arr("shop");
            for (int i = 0; i < 5; i++) w.Value(pool[i * 7 % pool.Count].Id);
            w.End().Arr("offer").End().Arr("slayer_tasks").Value(champion.SlayerTasks[0].Id).End().Arr("units");
            for (int i = 0; i < 18; i++)
            {
                w.Obj().Prop("id", i).Prop("unit", i == 0 ? champion.HeroUnit : pool[i * 3 % pool.Count].Id).Prop("star", 1 + i % 3).Prop("hero", i == 0).Prop("board", i < 9);
                if (i < 9) w.Prop("col", i % 7).Prop("row", i < 7 ? 3 : 1); else w.Prop("slot", i - 9);
                w.Prop("item_slots", 3);
                Ids("items", i == 1 ? "abyssal_whip twisted_bow symbol_of_zaros" : i == 2 ? "kodai_wand" : i == 3 ? "shark" : i == 5 ? "dinhs_bulwark bow_string" : "");
                w.End();
            }
            w.End();
            Ids("inventory", "dragon_dagger shark prayer_potion grimy_herb_sack rune_kiteshield symbol_of_bandos");
            Ids("favors", "coin_pouch second_wind wrath");
            w.Prop("inventory_slots", 10).Prop("free_rerolls", 3).Prop("shop_locked", true).Prop("favor_rerolls", 1);
            w.Obj("next_income").Prop("base", 5).Prop("interest", 5).Prop("interest_max", 7).Prop("streak", 2).End();
            w.End();
            void Ids(string key, string ids)
            {
                w.Arr(key);
                foreach (var id in ids.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) w.Value(id);
                w.End();
            }
            w.Arr("factions");
            foreach (var t in data.Traits.Where(t => Units.Look.FactionColor(t.Id) != null).Take(4)) w.Value(t.Id);
            w.End().Arr("players");
            var gods = data.PlayableGods();
            for (int i = 0; i < 8; i++)
            {
                w.Obj().Prop("seat", i).Prop("name", i == 0 ? PlayerName : i == 3 ? "Twenty Letters Long" : "Player " + (i + 1)).Prop("bot", i > 0).Prop("hp", i == 7 ? 0 : 90 - i * 12).Prop("level", 8)
                    .Prop("patron", gods[i % gods.Count]).Prop("champion", champion.Id).Prop("alive", i < 7).Prop("placement", i < 7 ? 0 : 8).Prop("bench_count", i);
                w.Arr("board_units");
                for (int k = 0; k < 9; k++)
                {
                    w.Obj().Prop("unit", pool[(i * 5 + k * 2) % pool.Count].Id).Prop("star", 1 + k % 3).Prop("col", k % 7).Prop("row", k < 7 ? 0 : 2);
                    Ids("items", k == 0 ? "scythe_of_vitur ring_of_life shark" : k == 3 ? "voidwaker" : "");
                    w.End();
                }
                w.End();
                Ids("favors", i % 2 == 0 ? "stocked_shop heroic" : "gods_whisper");
                w.End();
            }
            return w.End().End().ToString();
        }

        private IEnumerator Screen(string name, Action open)
        {
            open?.Invoke();
            yield return new WaitForSeconds(0.8f); // pictures are taken a few per frame
            yield return Shot("ui_" + name);
        }

        /// <summary>The cards and windows of a running game, once each.</summary>
        private IEnumerator Cards(ClientState s)
        {
            var hud = _client.Hud;
            var unit = FindObjectsByType<Units.UnitView>(FindObjectsSortMode.None).Where(u => u.OwnedId >= 0).OrderByDescending(u => u.Star).FirstOrDefault();
            if (_shots.Add("update_game"))
            {
                hud.Updates.Pretend = DateTime.UtcNow.AddSeconds(302);
                yield return new WaitForSeconds(2.2f);
                yield return Screen("update_game", null);
                hud.Updates.Pretend = DateTime.UtcNow;
                yield return Screen("update_now", null);
                hud.Updates.Pretend = null;
            }
            if (unit != null && _shots.Add("cards_unit")) yield return Screen($"r{s.Round}_unit_card", () => hud.ClickUnit(unit));
            if (unit != null && _shots.Add("cards_deeper"))
            {
                var trait = _client.Data.Unit(unit.UnitId).AllTraits().First(_client.Data.HasTrait);
                yield return Screen($"r{s.Round}_unit_deeper", () => _client.Ui.Tip.Deeper(() => UI.TraitCard.Build(_client.Ui, _client.Data.Trait(trait))));
            }
            if (_shots.Add("cards_mouse"))
            {
                void Check(string what, bool ok) => Log($"{(ok ? "PASS" : "FAIL")}: {what}");
                // The real events of a right click on a shop card, then on a trait in it, then a click elsewhere.
                var tip = _client.Ui.Tip;
                tip.Drop();
                Right(hud.Shop.FirstCard);
                Check("a right click keeps a shop card open", tip.Depth == 1);
                yield return new WaitForSeconds(0.2f);
                Right(tip.Inner);
                Check("a right click in it goes deeper", tip.Depth == 2);
                yield return Screen($"r{s.Round}_shop_kept", null);
                Right(hud.Shop.FirstCard, 0);
                Check("a click elsewhere closes it", tip.Depth == 0);
                yield return null;
            }
            if (_shots.Add("cards_trait")) { hud.ClickUnit(null); yield return Screen($"r{s.Round}_trait_tip", hud.TipFirstTrait); }
            if (_planningRounds >= 5 && _shots.Add("cards_player"))
            {
                yield return Screen($"r{s.Round}_player", () => hud.PinPlayer(s.Players.First(x => x.Seat != s.Seat && x.Alive).Seat));
                yield return Screen($"r{s.Round}_shop_tip", hud.TipFirstShop);
                hud.ClickUnit(null);
                yield return Screen($"r{s.Round}_pause", hud.ShowPause);
                hud.Close();
            }
        }

        private static void Right(UnityEngine.UIElements.VisualElement e, int button = 1)
        {
            if (e == null) return;
            using var down = UnityEngine.UIElements.PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = button, mousePosition = e.worldBound.center });
            down.target = e;
            e.SendEvent(down);
            using var up = UnityEngine.UIElements.PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = button, mousePosition = Vector2.zero });
            up.target = e;
            e.SendEvent(up);
        }

        private void Update()
        {
            foreach (var t in _talkers) t.Update();
            if (Time.unscaledDeltaTime > 0.5f) Log($"slow: a frame took {Time.unscaledDeltaTime:0.0} s");
            _hand?.Tick(_client.Phase == SessionPhases.Combat);
            if (_fast > 1f && !Films && _server == null) Net.LocalClock.Held -= Time.unscaledDeltaTime * (_fast - 1f); // the game's own server keeps up
            if (!_quitting && !Films && Time.realtimeSinceStartup - _started > 2400f)
            {
                Log("FAIL: timed out after 40 minutes");
                StartCoroutine(Quit(3));
            }
        }

        /// <summary>Loses the connection and waits for it to come back.</summary>
        private IEnumerator Break()
        {
            yield return new WaitForSeconds(1.5f);
            _client.BreakConnection();
            float at = Time.realtimeSinceStartup;
            while (_client.Link != Net.LinkState.Reconnecting && Time.realtimeSinceStartup - at < 5f) yield return null;
            bool noticed = _client.Link == Net.LinkState.Reconnecting;
            yield return null;
            yield return Shot("online_3_reconnecting");
            while (_client.Link != Net.LinkState.Open && Time.realtimeSinceStartup - at < 30f) yield return null;
            Log(noticed && _client.Link == Net.LinkState.Open ? $"PASS: reconnected after {Time.realtimeSinceStartup - at:0.0} s" : $"FAIL: reconnecting, state {_client.Link}");
        }

        /// <summary>After an online match: the result has to reach the account.</summary>
        private IEnumerator Account()
        {
            yield return new WaitForSeconds(1f);
            yield return Shot("99_game_over");
            float at = Time.realtimeSinceStartup;
            while (_client.Profile.Games == 0 && Time.realtimeSinceStartup - at < 30f) yield return null;
            var p = _client.Profile;
            Log(p.Games == 1 && p.History.Count == 1 ? $"PASS: account has the game: place {p.History[0].Placement}, {p.Points} points" : "FAIL: the result didn't reach the account");
            _client.ToMenu();
            yield return new WaitForSeconds(1f);
            yield return Shot("online_4_menu");
            _client.Hud.ShowProfile("record");
            yield return new WaitForSeconds(1f);
            StartCoroutine(Quit(0, "online_5_record"));
        }

        private void OnMessage(Dictionary<string, object> msg)
        {
            if (_quitting || _staged) return;
            switch (J.Type(msg))
            {
                case MessageTypes.Phase:
                    var phase = J.Str(msg, "phase");
                    Log($"phase {phase} round={J.Str(msg, "round")} ms={J.Int(msg, "ms_left")}");
                    Mark($"phase {phase} {J.Str(msg, "round")}");
                    if (phase == SessionPhases.PatronPick && Films) StartCoroutine(VideoPatron(J.Arr(msg, "gods").Select(g => (string)g).ToList()));
                    else if (phase == SessionPhases.PatronPick) StartCoroutine(PickPatron(J.Arr(msg, "gods").Select(g => (string)g).ToList()));
                    if (phase == SessionPhases.Planning && _planningRounds == 2 && _client.Online != null && Arg("-autoplay-platform") != null && _shots.Add("break")) StartCoroutine(Break());
                    if (phase == SessionPhases.Planning && _tale == null && ++_planningRounds > _maxRounds)
                    {
                        Log($"PASS: played {_maxRounds} rounds");
                        StartCoroutine(Films ? VideoEnd(null) : Quit(0));
                    }
                    break;
                case MessageTypes.State:
                    if (_client.Phase == SessionPhases.Planning && !_busy) StartCoroutine(Step());
                    break;
                case Sim.Campaign.CampaignMessages.Result:
                    _ended = msg;
                    break;
                case MessageTypes.Exchange:
                    if (J.Bool(msg, "done")) Log("PASS: exchange finished");
                    else StartCoroutine(Trade(msg));
                    break;
                case MessageTypes.Ack:
                    if (!J.Bool(msg, "ok"))
                    {
                        Log($"action refused: {J.Str(msg, "error")}");
                        if (_client.Phase == SessionPhases.Planning && _client.State != null) Ready(_client.State);
                    }
                    break;
                case MessageTypes.Combat:
                    var events = J.Arr(msg, "events");
                    Log($"combat round={J.Str(msg, "round")} events={events.Count} ticks={J.Int(msg, "ticks")} pve={J.Bool(msg, "pve")} team={J.Int(msg, "your_team")} board={J.Str(msg, "arena")}");
                    Mark($"fight {J.Str(msg, "round")} pve={J.Bool(msg, "pve")} board={J.Str(msg, "arena")}");
                    if (Films) StartCoroutine(Aside());
                    else StartCoroutine(CombatShot(J.Str(msg, "round"), J.Str(msg, "arena") != _client.Profile.Board));
                    break;
                case MessageTypes.RoundResult:
                    foreach (var f in J.Arr(msg, "fights"))
                    {
                        var o = (Dictionary<string, object>)f;
                        if (J.Int(o, "a") == _client.Seat || J.Int(o, "b") == _client.Seat)
                            Mark($"result {J.Str(msg, "round")} won={J.Int(o, "winner") == _client.Seat}");
                            Log($"result round={J.Str(msg, "round")} winner={J.Int(o, "winner")} damage_a={J.Int(o, "damage_a")} damage_b={J.Int(o, "damage_b")}");
                    }
                    break;
                case MessageTypes.GameOver:
                    Log("PASS: game over");
                    foreach (var pl in J.Arr(msg, "placements")) if (J.Int((Dictionary<string, object>)pl, "seat") == _client.Seat) Log("placed " + J.Int((Dictionary<string, object>)pl, "placement") + " at " + _client.State?.Round);
                    if (Films) { StartCoroutine(VideoEnd(msg)); break; }
                    if (_client.Profile is AccountProfile) { StartCoroutine(Account()); break; }
                    StartCoroutine(Quit(0, "99_game_over"));
                    break;
            }
        }

        /// <summary>The rarer events: shields, a miss, a push, a shade and a summon, and how the Mahjarrat leave.</summary>
        private IEnumerator Events(List<string> ev)
        {
            ev.Clear();
            string[] team = { "dharok", "ahrim", "karil", "general_khazard", "hazeel", "azzanadra", "lucien" };
            for (int i = 0; i < team.Length; i++) if (_client.Data.HasUnit(team[i])) ev.Add(Spawn(i, 0, team[i], 1, i, 3));
            ev.Add(Spawn(10, 1, "goblin", 1, 0, 4));
            ev.Add(Spawn(11, 1, "goblin", 1, 3, 5));
            ev.Add("{\"t\":10,\"type\":\"shield\",\"dst\":0,\"amount\":100}");
            ev.Add("{\"t\":24,\"type\":\"damage\",\"src\":10,\"dst\":0,\"amount\":60,\"shielded\":60,\"kind\":\"physical\"}");
            ev.Add("{\"t\":28,\"type\":\"damage\",\"src\":10,\"dst\":0,\"amount\":70,\"shielded\":40,\"kind\":\"physical\"}");
            ev.Add("{\"t\":30,\"type\":\"damage\",\"src\":10,\"dst\":1,\"amount\":0,\"kind\":\"physical\"}");
            ev.Add("{\"t\":30,\"type\":\"push\",\"src\":11,\"col\":3,\"row\":7}");
            ev.Add("{\"t\":30,\"type\":\"death\",\"dst\":10}");
            ev.Add(Spawn(12, 1, "goblin", 1, 1, 5).Replace("\"t\":0", "\"t\":34").Replace("}", ",\"kind\":\"shade\",\"dst\":10}"));
            ev.Add(Spawn(13, 0, "crypt_spider", 1, 1, 2).Replace("\"t\":0", "\"t\":34").Replace("}", ",\"kind\":\"summon\",\"dst\":0}"));
            ev.Add("{\"t\":34,\"type\":\"trait_proc\",\"src\":2,\"trait\":\"zaros\"}");
            ev.Add("{\"t\":32,\"type\":\"teleport\",\"src\":2,\"col\":5,\"row\":4}");
            ev.Add("{\"t\":36,\"type\":\"trait_proc\",\"src\":2,\"trait\":\"wilderness\",\"kind\":\"gold\",\"amount\":1}");
            for (int i = 3; i < 7; i++) ev.Add($"{{\"t\":52,\"type\":\"death\",\"dst\":{i}}}");
            Stage("duel_arena", "2-1", false, ev);
            yield return new WaitForSeconds(1.55f);
            yield return Shot("show_events0");
            yield return new WaitForSeconds(0.45f);
            yield return Shot("show_events1");
            var hit = FindObjectsByType<Units.UnitView>(FindObjectsSortMode.None).FirstOrDefault(u => u.CombatId == 0);
            Log(hit != null && hit.MaxHp - hit.Hp == 30 && hit.Shield == 0 ? "PASS: a shield takes its part of a hit" : $"FAIL: shielded hit cost {(hit == null ? -1 : hit.MaxHp - hit.Hp)} health, expected 30");
            yield return new WaitForSeconds(0.9f);
            yield return Shot("show_events2");
        }

        /// <summary>-autoplay-showcase: every unit side by side, then a staged boss fight. For looking at sizes and effects.</summary>
        private IEnumerator Showcase()
        {
            var units = _client.Data.Units.OrderBy(u => Units.UnitModels.SizeOf(u.Id) * (Osrs.OsrsFiles.Model("model.unit." + u.Id)?.Bounds.max.y ?? 1)).Select(u => u.Id).Where(u => !Units.UnitModels.IsBoss(u)).ToList();
            var ev = new List<string>();
            for (int page = 0; page * 21 < units.Count; page++)
            {
                ev.Clear();
                for (int i = 0; i < 21 && page * 21 + i < units.Count; i++) ev.Add(Spawn(i, 0, units[page * 21 + i], 1, i % 7, i / 7 * 3));
                Stage("duel_arena", "1-1", false, ev);
                yield return new WaitForSeconds(1.2f);
                yield return Shot("show_lineup" + page);
            }
            // The largest units beside people: do they still leave their neighbours visible?
            string[] giants = { "vorkath", "verzik_vitur", "tztok_jad", "kalphite_queen", "callisto", "crystalline_hunllef" };
            for (int page = 0; page < 2; page++)
            {
                ev.Clear();
                for (int i = 0; i < 21; i++)
                {
                    int c = i % 7, r = 1 + i / 7;
                    ev.Add(Spawn(i, 0, r == 2 && c % 2 == 1 ? giants[page * 3 + c / 2] : "varrock_guard", 2, c, r));
                }
                Stage("duel_arena", "1-1", false, ev);
                yield return new WaitForSeconds(1.2f);
                yield return Shot("show_giants" + page);
            }
            yield return Events(ev);

            ev.Clear();
            string[] team = { "saradomin_knight", "vannaka", "gargoyle", "justiciar_zachariah", "saradomin_ranger", "saradomin_priest", "zamorak_monk", "bloodveld" };
            int[] col = { 2, 3, 4, 1, 1, 3, 5, 5 }, row = { 3, 3, 3, 3, 0, 0, 1, 3 };
            for (int i = 0; i < team.Length; i++) ev.Add(Spawn(i, 0, team[i], 1 + i % 3, col[i], row[i]));
            ev.Add(Spawn(20, 1, "king_black_dragon", 2, 3, 5));
            ev.Add(Spawn(21, 1, "aviansie", 2, 1, 8));
            ev.Add(Spawn(22, 1, "cow", 2, 5, 4));
            for (int t = 20; t < 200; t += 4)
            {
                int i = t / 4 % team.Length, foe = t % 12 == 0 ? 22 : 20;
                ev.Add($"{{\"t\":{t},\"type\":\"attack\",\"src\":{i},\"dst\":{foe}}}");
                ev.Add($"{{\"t\":{t + 2},\"type\":\"damage\",\"src\":{i},\"dst\":{foe},\"amount\":{30 + t % 41},\"kind\":\"{(i > 4 ? "magic" : "physical")}\"{(t % 20 == 0 ? ",\"crit\":true" : "")}}}");
                if (t % 16 == 0)
                {
                    ev.Add($"{{\"t\":{t},\"type\":\"attack\",\"src\":20,\"dst\":{t / 16 % 4}}}");
                    ev.Add($"{{\"t\":{t + 6},\"type\":\"damage\",\"src\":20,\"dst\":{t / 16 % 4},\"amount\":180,\"kind\":\"magic\"}}");
                }
                if (t % 24 == 0)
                {
                    var a = _client.Data.Unit(team[i]).Ability.Id;
                    ev.Add($"{{\"t\":{t},\"type\":\"cast\",\"src\":{i},\"ability\":\"{a}\"}}");
                    ev.Add($"{{\"t\":{t + 3},\"type\":\"damage\",\"src\":{i},\"dst\":20,\"amount\":150,\"kind\":\"magic\",\"ability\":\"{a}\"}}");
                }
                if (t == 40) ev.Add($"{{\"t\":{t},\"type\":\"shield\",\"dst\":0,\"amount\":400}}");
                if (t == 60) ev.Add($"{{\"t\":{t},\"type\":\"status_add\",\"dst\":7,\"status\":\"blood_frenzy\"}}");
            }
            ev.Add("{\"t\":150,\"type\":\"death\",\"dst\":22}");
            ev.Add("{\"t\":204,\"type\":\"death\",\"dst\":20}");
            ev.Add("{\"t\":230,\"type\":\"combat_end\",\"winner\":0}");
            ev = ev.Select((e, i) => (e, i, t: int.Parse(System.Text.RegularExpressions.Regex.Match(e, "\"t\":(\\d+)").Groups[1].Value))).OrderBy(x => x.t).ThenBy(x => x.i).Select(x => x.e).ToList();
            Stage("kbd_lair", "4-6", true, ev);
            float[] at = { 0.3f, 2.3f, 3.3f, 4.3f, 5.6f, 7.3f, 10.4f, 11.9f };
            float now = 0;
            for (int i = 0; i < at.Length; i++)
            {
                yield return new WaitForSeconds(at[i] - now);
                now = at[i];
                yield return Shot("show_boss" + i);
            }
            _shots.Clear();
            Log("PASS: showcase");
        }

        private static string Spawn(int id, int team, string unit, int star, int col, int row) =>
            $"{{\"t\":0,\"type\":\"spawn\",\"src\":{id},\"team\":{team},\"unit\":\"{unit}\",\"star\":{star},\"amount\":{(unit == "king_black_dragon" ? 6000 : 900)},\"col\":{col},\"row\":{row}}}";

        private void Stage(string arena, string round, bool pve, List<string> events)
        {
            _client.Preview($"{{\"type\":\"phase\",\"phase\":\"combat\",\"round\":\"{round}\",\"ms_left\":30000}}");
            _client.Preview($"{{\"type\":\"combat\",\"round\":\"{round}\",\"arena\":\"{arena}\",\"your_team\":0,\"pve\":{(pve ? "true" : "false")},\"ticks\":0,\"events\":[{string.Join(",", events)}]}}");
        }

        private IEnumerator Trade(Dictionary<string, object> msg)
        {
            yield return new WaitForSeconds(0.6f);
            bool mine = J.Arr(msg, "waiting").Any(x => (int)(long)x == _client.Seat);
            if (_shots.Add("exchange" + _client.State.Round + mine)) yield return Shot($"r{_client.State.Round}_exchange_{(mine ? "pick" : "wait")}");
            if (!mine) yield break;
            var slots = J.Arr(msg, "slots");
            int free = slots.FindIndex(x => J.Int((Dictionary<string, object>)x, "taken_by", -1) < 0);
            Log("exchange: take " + J.Str((Dictionary<string, object>)slots[free], "item"));
            if (_hand != null)
            {
                Mark("exchange");
                var item = J.Str((Dictionary<string, object>)slots[free], "item");
                bool taken = false;
                yield return Do(Find(NameOf(item)), () => taken, () => { taken = true; _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.ExchangePick).Prop("slot", free)); }, "exchange");
                yield break;
            }
            _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.ExchangePick).Prop("slot", free));
        }

        private IEnumerator PickPatron(List<string> gods)
        {
            yield return new WaitForSeconds(0.5f);
            yield return Shot("01_patron_pick");
            _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickPatron).Prop("god", gods[0]));
        }

        /// <summary>One action per state message: each successful action brings a fresh state, which triggers the next.</summary>
        private IEnumerator Step()
        {
            _busy = true;
            yield return null; // let the board and HUD render this state first
            while (_client.Hud.Story.Busy) yield return null;
            var s = _client.State;
            if (_hand != null && s != null && _client.Phase == SessionPhases.Planning && _readyRound != Key(s)) yield return new WaitForSeconds(Beat(0.2f, 0.5f)); // a hand thinks a moment
            if (_hand != null && _client.State != s) { _busy = false; StartCoroutine(Step()); yield break; }
            _busy = false;
            if (s == null || _client.Phase != SessionPhases.Planning || _readyRound == Key(s) || !s.Alive) yield break;
            if (Has("-autoplay-watch") && s.Round[0] >= '2' && s.Offer.Count + s.FavorOffer.Count + s.ItemOffer.Count == 0)
            {
                // Loses on purpose, to be knocked out soon.
                var unit = s.Units.FirstOrDefault(u => !u.Hero && !u.Guest);
                if (unit != null && _watched) { _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", unit.Id)); yield break; }
                if (_watched) { Ready(s); yield break; }
            }

            if (_client.Campaign?.Choices.Find(c => c.Picked == null && c.Options.Count > 0) is CampaignInfo.Choice choice && s.Offer.Count + s.FavorOffer.Count + s.ItemOffer.Count == 0)
            {
                _busy = true;
                yield return new WaitForSeconds(0.3f);
                yield return Shot($"{_tale}_choice_{s.Round}");
                _busy = false;
                Log("choose " + choice.Options[0].Id);
                _client.Choose(choice.Options[0].Id);
                yield break;
            }

            if (s.Offer.Count > 0)
            {
                yield return Shot($"r{s.Round}_champion_offer");
                Log($"pick champion {s.Offer[0]}");
                if (_hand != null) { _busy = true; yield return Choose(s.Offer, s.Offer[0], () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickChampion).Prop("id", s.Offer[0])), "champion"); _busy = false; Next(s); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickChampion).Prop("id", s.Offer[0]));
                yield break;
            }

            if (s.FavorOffer.Count > 0)
            {
                yield return new WaitForSeconds(0.3f);
                if (_shots.Add("favor" + s.Round + s.FavorRerolls)) yield return Shot($"r{s.Round}_favor{s.FavorRerolls}");
                bool again = s.FavorRerolls > 0 && _hand == null && Seed == null;
                if (_hand != null) { _busy = true; yield return Choose(s.FavorOffer, s.FavorOffer[0], () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickFavor).Prop("id", s.FavorOffer[0])), "favor"); _busy = false; Next(s); yield break; }
                Log(again ? "favors: reroll" : $"pick favor {s.FavorOffer[0]}");
                _client.Send(again ? new JsonWriter().Obj().Prop("type", MessageTypes.RerollFavors) : new JsonWriter().Obj().Prop("type", MessageTypes.PickFavor).Prop("id", s.FavorOffer[0]));
                yield break;
            }
            if (s.ItemOffer.Count > 0)
            {
                yield return new WaitForSeconds(0.3f);
                yield return Shot($"r{s.Round}_item_offer");
                Log($"pick item {s.ItemOffer[0]}");
                if (_hand != null) { _busy = true; yield return Choose(s.ItemOffer, s.ItemOffer[0], () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickItem).Prop("id", s.ItemOffer[0])), "item"); _busy = false; Next(s); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickItem).Prop("id", s.ItemOffer[0]));
                yield break;
            }
            if (s.Inventory.Count > 0 && s.BoardCount > 0)
            {
                _busy = true;
                bool used = false;
                yield return UseItem(s, done => used = done);
                _busy = false;
                if (_client.State != s) { StartCoroutine(Step()); yield break; } // the answer came while this was busy
                if (used) yield break;
            }

            if (Has("-autoplay-screens") && _tale == null && !_keysTried && _planningRounds >= 3 && s.Gold >= 10 && s.Units.Any(u => !u.OnBoard) && s.Units.Any(u => u.OnBoard && !u.Hero))
            {
                _keysTried = _busy = true;
                yield return TryKeys();
                _busy = false;
                StartCoroutine(Step());
                yield break;
            }

            if (Has("-autoplay-drag") && !_dragsTried && s.BoardCount >= s.BoardSlots && s.Gold >= 5 && s.Units.Count(u => !u.OnBoard) is int waiting && waiting > 0 && waiting < s.BenchSize
                && s.Units.Any(u => u.OnBoard && !u.Hero && !u.Guest))
            {
                _dragsTried = _busy = true;
                yield return TryDrags();
                _busy = false;
                StartCoroutine(Step());
                yield break;
            }

            if (_hand != null)
            {
                bool acted = false;
                yield return Plays(s, a => acted = a);
                if (acted) yield break;
            }
            else
            {
            int bench = s.Units.Count(u => !u.OnBoard);
            // Buy what makes a star, then what is dear, while there's room.
            int best = -1, bestWorth = 0;
            for (int i = 0; i < s.Shop.Count; i++)
            {
                var id = s.Shop[i];
                if (id == null || !_client.Data.HasUnit(id)) continue;
                int cost = _client.Data.Unit(id).Cost, worth = cost + 4 * s.Units.Count(u => u.UnitId == id && u.Star < 3);
                if (cost <= s.Gold && worth > bestWorth) { best = i; bestWorth = worth; }
            }
            bool open = _client.Campaign == null || _client.Campaign.ShopOpen;
            if (open && best >= 0 && bench < s.BenchSize - 1 && (bestWorth > 4 || s.Units.Count < s.BoardSlots + 3))
            {
                if (_hand != null) { _busy = true; yield return Do(_client.Hud.Shop.CardAt(best), () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Buy).Prop("slot", best)), "buy"); _busy = false; Next(s); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Buy).Prop("slot", best));
                yield break;
            }

            // Fill the board from the bench.
            int Worth(OwnedUnitInfo u) => _client.Data.Unit(u.UnitId).Cost * (u.Star == 1 ? 10 : u.Star == 2 ? 30 : 90);
            var benched = s.Units.Where(u => !u.OnBoard).OrderByDescending(Worth).FirstOrDefault();
            if (benched != null && s.BoardCount < s.BoardSlots && _client.FreeCell(benched, out int col, out int row))
            {
                if (_hand != null) { yield return ByHand(s, Carry(benched.Id, HexLayout.LocalToWorld(col, row)), () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", benched.Id).Prop("col", col).Prop("row", row))); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", benched.Id).Prop("col", col).Prop("row", row));
                yield break;
            }
            // Someone better takes the weakest one's place.
            var weakest = s.Units.Where(u => u.OnBoard && !u.Hero && !u.Guest).OrderBy(Worth).FirstOrDefault();
            if (benched != null && weakest != null && Worth(benched) > Worth(weakest))
            {
                if (_hand != null) { yield return ByHand(s, Carry(benched.Id, HexLayout.LocalToWorld(weakest.Col, weakest.Row)), () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", benched.Id).Prop("col", weakest.Col).Prop("row", weakest.Row))); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", benched.Id).Prop("col", weakest.Col).Prop("row", weakest.Row));
                yield break;
            }
            if (bench >= s.BenchSize - 1 && s.Units.Where(u => !u.OnBoard).OrderBy(Worth).First() is OwnedUnitInfo spare)
            {
                if (_hand != null) { yield return ByHand(s, Carry(spare.Id, Vector3.zero, sell: true), () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", spare.Id))); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", spare.Id));
                yield break;
            }
            if (s.XpToNext > 0 && s.Gold >= s.XpCost + 3)
            {
                if (_hand != null) { _busy = true; yield return Do(_client.Hud.Shop.XpButton, () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.BuyXp)), "xp"); _busy = false; Next(s); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.BuyXp));
                yield break;
            }
            if (open && s.Gold >= 12)
            {
                if (_hand != null) { _busy = true; yield return Do(_client.Hud.Shop.RerollButton, () => _client.State != s, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Reroll)), "reroll"); _busy = false; Next(s); yield break; }
                _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.Reroll));
                yield break;
            }
            }

            if (_hand != null)
            {
                _busy = true;
                yield return Look(s);
                if (_client.State == s && _client.Phase == SessionPhases.Planning)
                {
                    yield return _hand.MoveTo(_client.Hud.Shop.ReadyButton);
                    yield return new WaitForSeconds(Beat(0.15f, 0.35f));
                    yield return _hand.Press(true);
                    Ready(s);
                    yield return _hand.Press(false);
                }
                _busy = false;
                Next(s);
                yield break;
            }
            yield return new WaitForSeconds(1.2f); // the camera glides back from the fight
            if (_tale != null ? _shots.Add(_tale + s.Round) : _shots.Count < 90) yield return Shot((_tale != null ? _tale + "_" : "r") + s.Round + "_planning");
            if (Has("-autoplay-screens") && _planningRounds >= 3 && _client.Phase == SessionPhases.Planning && _readyRound != Key(s)) { _busy = true; yield return Cards(s); _busy = false; }
            Ready(s);
        }

        /// <summary>Drags the first item that has a use: two components together in the bag (once), otherwise onto the strongest unit that can take it.</summary>
        private IEnumerator UseItem(ClientState s, Action<bool> done)
        {
            var hud = _client.Hud;
            for (int i = 0; i < s.Inventory.Count; i++)
            {
                for (int k = i + 1; k < s.Inventory.Count && !_combined; k++)
                {
                    if (UI.ItemUse.OnItem(_client.Data, s.Inventory[i], s.Inventory[k]).Problem != null) continue;
                    _combined = true;
                    yield return Drag(i, hud.Bag.TileAt(k), $"r{s.Round}_combine", $"{s.Inventory[i]} + {s.Inventory[k]}");
                    done(true);
                    yield break;
                }
                foreach (var u in s.Units.Where(u => u.OnBoard).OrderByDescending(u => u.Star).ThenByDescending(u => _client.Data.Unit(u.UnitId).Cost))
                {
                    if (UI.ItemUse.OnUnit(_client.Data, s.Inventory[i], u).Problem != null || s.Inventory[i] == "grimy_herb_sack") continue;
                    var view = _client.Board.ViewOf(u.Id);
                    yield return Drag(i, hud.ToPanel(Camera.main.WorldToScreenPoint(view.transform.position + Vector3.up * 0.4f)), u.Items.Count > 0 ? $"r{s.Round}_equip_more" : $"r{s.Round}_equip", $"{s.Inventory[i]} to {u.UnitId}");
                    done(true);
                    yield break;
                }
            }
            done(false);
        }

        private bool _combined, _keysTried, _dragsTried, _watched;

        /// <summary>Visits another board and another fight, is knocked out, and watches the rest.</summary>
        private IEnumerator TryWatching()
        {
            var hud = _client.Hud;
            bool Is(string phase) => _client.State != null && _client.Phase == phase;
            yield return new WaitUntil(() => Is(SessionPhases.Planning) && _client.State.Round == "2-1" && !hud.Offering);
            hud.VisitNext(1);
            yield return new WaitForSeconds(0.8f);
            yield return Shot("watch_board");
            Log("watch: board: " + (_client.Board.Scouting ? "ok" : "FAILED"));
            hud.Visit(-1);
            yield return new WaitForSeconds(0.5f);
            Log("watch: back home: " + (!_client.Board.Scouting ? "ok" : "FAILED"));
            yield return new WaitUntil(() => Is(SessionPhases.Combat) && _client.State.Round != "1-3" && _client.Fighting);
            yield return new WaitForSeconds(3f);
            yield return Shot("watch_own_fight");
            hud.VisitNext(1);
            yield return new WaitForSeconds(1f);
            yield return Shot("watch_other_fight");
            hud.Visit(-1);
            yield return new WaitForSeconds(1f);
            yield return Shot("watch_back_fight");
            _watched = true;
            yield return new WaitUntil(() => _client.State != null && !_client.State.Alive && !_client.Fighting);
            yield return new WaitForSeconds(1f);
            yield return Shot("watch_out");
            hud.Close();
            _client.WatchOthers();
            for (int i = 0; i < 2; i++)
            {
                yield return new WaitUntil(() => Is(SessionPhases.Planning));
                yield return new WaitForSeconds(2f);
                yield return Shot("watch_out_board" + i);
                Log("watch: board when out: " + (_client.Board.Scouting ? "ok" : "FAILED"));
                yield return new WaitUntil(() => Is(SessionPhases.Combat) && _client.Fighting);
                yield return new WaitForSeconds(3f);
                yield return Shot("watch_out_fight" + i);
                Log("watch: fight when out: ok");
            }
            Log("watch: done");
            Application.Quit();
        }

        /// <summary>A made-up shop: nothing owned, one owned, two owned (makes 2 stars), and seven of nine (makes 3).</summary>
        private IEnumerator ShopMarks()
        {
            var real = _client.State;
            var shown = new ClientState { Round = real.Round, Level = 6, Gold = 4, XpToNext = 20, XpCost = 4, RerollCost = 2, BoardSlots = 6, Hp = 80 };
            var ids = _client.Data.Units.Where(u => u.Cost > 0 && u.Domains.Count > 0).OrderBy(u => u.Cost).Select(u => u.Id).Where((_, i) => i % 9 == 0).Take(5).ToList();
            shown.Shop.AddRange(ids);
            void Have(int card, int star, int count) { for (int i = 0; i < count; i++) shown.Units.Add(new OwnedUnitInfo { Id = 9000 + shown.Units.Count, UnitId = ids[card], Star = star }); }
            Have(1, 1, 1); Have(2, 1, 2); Have(3, 2, 2); Have(3, 1, 2); Have(4, 2, 1);
            _client.Hud.RenderShop(shown);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("shop_marks");
            _client.Hud.RenderShop(_client.State);
        }

        /// <summary>Buys, rerolls, locks and sorts the bench while a fight is shown.</summary>
        private IEnumerator ShopInFight()
        {
            yield return new WaitUntil(() => _client.Phase == SessionPhases.Combat && _client.Fighting);
            yield return new WaitForSeconds(2f);
            void Check(string what, bool ok) => Log($"fight shop: {what}: {(ok ? "ok" : "FAILED")}");
            var s = _client.State;
            int slot = s.Shop.FindIndex(x => x != null && _client.Data.Unit(x).Cost <= s.Gold);
            _client.Hud.OnBuy(slot);
            yield return new WaitForSeconds(0.6f);
            Check("buy", _client.State.Gold < s.Gold);
            _client.Hud.OnLock(true);
            yield return new WaitForSeconds(0.6f);
            Check("lock", _client.State.ShopLocked && _client.Hud.Shop.Locked);
            var unit = _client.State.Units.First(u => !u.OnBoard);
            int to = unit.Slot == 4 ? 5 : 4;
            _client.Board.PickUp(_client.Board.ViewOf(unit.Id));
            _client.Board.Carry(HexLayout.BenchToWorld(to, s.BenchSize));
            _client.Board.PutDown(false);
            yield return new WaitForSeconds(0.6f);
            Check("sort the bench", _client.State.Find(unit.Id)?.Slot == to);
            yield return Shot("fight_shop");
            int gold = _client.State.Gold;
            if (gold >= 2) { _client.Hud.OnReroll(); yield return new WaitForSeconds(0.6f); Check("reroll", _client.State.Gold < gold); }
            gold = _client.State.Gold;
            if (gold >= 4) { _client.Hud.OnBuyXp(); yield return new WaitForSeconds(0.6f); Check("xp", _client.State.Gold < gold); }
        }

        /// <summary>Drags units and a shop card the way the mouse does, and checks what the server made of it.</summary>
        private IEnumerator TryDrags()
        {
            var board = _client.Board;
            IEnumerator Move(int id, Vector3 to, string shot)
            {
                board.PickUp(board.ViewOf(id));
                board.Carry(to);
                yield return new WaitForSeconds(0.3f);
                yield return Shot(shot);
                board.PutDown(false);
                yield return new WaitForSeconds(0.8f);
            }
            void Check(string what, bool ok) => Log($"drag: {what}: {(ok ? "ok" : "FAILED")}");
            var s = _client.State;
            var benched = s.Units.First(u => !u.OnBoard);
            var fielded = s.Units.First(u => u.OnBoard && !u.Hero && !u.Guest);
            _client.FreeCell(benched, out int col, out int row);
            yield return Move(benched.Id, HexLayout.LocalToWorld(col, row), "drag_full");
            Check("full board refuses", !_client.State.Find(benched.Id).OnBoard && _client.State.BoardCount == s.BoardCount);
            yield return Move(fielded.Id, HexLayout.BenchToWorld(benched.Slot, s.BenchSize) + Vector3.forward * 0.9f, "drag_swap");
            Check("swap with a benched unit", _client.State.Find(benched.Id).OnBoard && !_client.State.Find(fielded.Id).OnBoard);
            int free = 0;
            while (_client.State.Units.Any(u => !u.OnBoard && u.Slot == free)) free++;
            yield return Move(benched.Id, HexLayout.BenchToWorld(free, s.BenchSize) + Vector3.back * 1.5f, "drag_bench");
            Check("to a free bench slot", !_client.State.Find(benched.Id).OnBoard);
            yield return Move(benched.Id, HexLayout.LocalToWorld(col, row), "drag_place");
            Check("placed again when there's room", _client.State.Find(benched.Id).OnBoard);

            var mover = _client.State.Units.First(u => !u.OnBoard);
            int last = s.BenchSize - 1;
            yield return Move(mover.Id, HexLayout.BenchToWorld(last, s.BenchSize), "drag_sort");
            Check("to another bench slot", _client.State.Find(mover.Id)?.Slot == last);
            _client.Hud.InspectItem(_client.Data.Items.Of(Pantheon.Sim.Data.ItemKind.Component).First().Id);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("item_recipes");
            yield return ShopMarks();
            StartCoroutine(ShopInFight());

            var card = _client.Hud.Shop.FirstCard;
            if (card == null) yield break;
            int gold = _client.State.Gold;
            Vector2 from = card.worldBound.center, to2 = _client.Hud.ToPanel(Camera.main.WorldToScreenPoint(HexLayout.BenchToWorld(4, s.BenchSize)));
            void Mouse(EventType type, Vector2 at)
            {
                var e = new Event { type = type, mousePosition = at, button = 0, clickCount = 1 };
                using (EventBase p = type == EventType.MouseDown ? PointerDownEvent.GetPooled(e) : type == EventType.MouseUp ? PointerUpEvent.GetPooled(e) : (EventBase)PointerMoveEvent.GetPooled(e))
                {
                    p.target = card;
                    card.SendEvent(p);
                }
            }
            Mouse(EventType.MouseDown, from);
            Mouse(EventType.MouseDrag, Vector2.Lerp(from, to2, 0.5f));
            Mouse(EventType.MouseDrag, to2);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("drag_shop");
            Mouse(EventType.MouseUp, to2);
            yield return new WaitForSeconds(0.8f);
            Check("shop card onto the bench", _client.State.Gold < gold);
        }

        /// <summary>Every key of the list in Settings does what it says.</summary>
        private IEnumerator TryKeys()
        {
            var hud = _client.Hud;
            IEnumerator Try(string what, KeyCode key, Func<ClientState, ClientState, bool> worked)
            {
                var was = _client.State;
                hud.Press(key);
                float until = Time.realtimeSinceStartup + 3f;
                while (_client.State == was && Time.realtimeSinceStartup < until) yield return null;
                Log(_client.State != was && worked(was, _client.State) ? $"PASS: key {key}, {what}" : $"FAIL: key {key}, {what}");
                yield return null;
            }
            yield return Try("reroll", KeyCode.D, (a, b) => b.Gold < a.Gold || b.FreeRerolls < a.FreeRerolls);
            yield return Try("buy XP", KeyCode.F, (a, b) => b.Gold < a.Gold && (b.Xp != a.Xp || b.Level > a.Level));
            yield return Try("lock", KeyCode.L, (a, b) => b.ShopLocked);
            yield return Shot("ui_shop_locked");
            yield return Try("unlock", KeyCode.L, (a, b) => !b.ShopLocked);
            var mine = _client.State.Units.First(u => u.OnBoard && !u.Hero);
            _client.Board.Pointed = _client.Board.ViewOf(mine.Id);
            yield return Try("to the bench", KeyCode.W, (a, b) => !b.Find(mine.Id).OnBoard);
            _client.Board.Pointed = _client.Board.ViewOf(mine.Id);
            yield return Try("to the board", KeyCode.W, (a, b) => b.Find(mine.Id).OnBoard);
            var spare = _client.State.Units.First(u => !u.OnBoard);
            _client.Board.Pointed = _client.Board.ViewOf(spare.Id);
            yield return Try("sell", KeyCode.E, (a, b) => b.Find(spare.Id) == null);
            _client.Board.Pointed = null;
        }

        private IEnumerator Drag(int item, Vector2 to, string shot, string what)
        {
            if (_hand != null) { Log("item: " + what); yield return CarryItem(item, to); yield break; }
            var bag = _client.Hud.Bag;
            bag.PickUp(item);
            bag.Move(to);
            if (_shots.Count < 90 && _shots.Add(shot)) { yield return new WaitForSeconds(0.35f); yield return Shot(shot); }
            Log("item: " + what);
            bag.Drop();
        }

        /// <summary>A round of a campaign may be tried again, with fewer lives.</summary>
        private string Key(ClientState s) => _tale == null ? s.Round : s.Round + "/" + s.Hp;

        private void Ready(ClientState s)
        {
            if (_readyRound == Key(s)) return;
            _readyRound = Key(s);
            Log($"ready round={s.Round} hp={s.Hp} gold={s.Gold} level={s.Level} board={s.BoardCount}/{s.BoardSlots} units={s.Units.Count}");
            _client.Hud.Press(KeyCode.Space);
        }

        /// <summary>The screen 60 times a second as pictures in a folder. The game moves on exactly one picture a frame, however long
        /// saving it takes, so the film is smooth on any computer.</summary>
        private IEnumerator Film(string name, float seconds)
        {
            const int rate = 60;
            var folder = Path.Combine(_outDir, name);
            Directory.CreateDirectory(folder);
            var end = new WaitForEndOfFrame();
            Time.captureFramerate = rate;
            yield return end;
            double last = Time.realtimeSinceStartupAsDouble;
            int next = 0;
            for (; next < seconds * rate && !_quitting; next++)
            {
                yield return end;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(folder, $"{next:0000}.jpg"), shot.EncodeToJPG(93));
                Destroy(shot);
                double now = Time.realtimeSinceStartupAsDouble;
                Net.LocalClock.Held += now - last - 1.0 / rate;
                last = now;
            }
            Time.captureFramerate = 0;
            Log($"film {name}: {next} pictures");
        }

        private int _filmed;

        private void NextFilmBoard()
        {
            var boards = Arg("-autoplay-board")?.Split(',');
            if (boards != null) _client.FilmBoard = boards[_filmed++ % boards.Length];
        }

        private IEnumerator CombatShot(string round, bool away)
        {
            if (int.TryParse(Arg("-autoplay-film"), out int stage))
            {
                if (round[0] - '0' >= stage) { yield return new WaitForSeconds(1.2f); yield return Film("fight_" + round, 8f); NextFilmBoard(); }
                yield break;
            }
            yield return new WaitForSeconds(2.5f);
            if (_quitting || _tale == null && _shots.Count >= (away ? 110 : 100)) yield break;
            var name = _tale != null ? _tale + "_" : "r";
            yield return Shot($"{name}{round}_combat");
            yield return new WaitForSeconds(_tale != null ? 5f : 2f);
            if (!_quitting && _client.Phase == SessionPhases.Combat) yield return Shot($"{name}{round}_combat2");
        }

        private IEnumerator Shot(string name)
        {
            if (Films) yield break;
            yield return new WaitForEndOfFrame();
            var path = Path.Combine(_outDir, name.Replace('-', '_') + ".png");
            ScreenCapture.CaptureScreenshot(path);
            _shots.Add(name);
            Log("screenshot " + path);
        }

        private IEnumerator Quit(int code, string shot = null)
        {
            _quitting = true;
            yield return new WaitForSeconds(1.5f);
            if (shot != null) yield return Shot(shot);
            yield return new WaitForSeconds(0.5f);
            Log($"quit {code}");
            CleanExit.Code = code;
            Application.Quit(code);
        }

        private static void Log(string text) => Debug.Log("[autoplay] " + text);
    }
}
