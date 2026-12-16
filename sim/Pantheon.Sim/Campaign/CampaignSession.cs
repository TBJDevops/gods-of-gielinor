using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Net;

namespace Pantheon.Sim.Campaign
{
    /// <summary>
    /// One chapter being played, independent of the transport: the campaign's counterpart of <see cref="LobbySession"/>.
    /// It takes the same client messages and sends the same welcome, phase, state, combat and round_result messages
    /// (plus <see cref="CampaignMessages"/>), so the client's board, shop and playback work unchanged.
    /// Planning has no clock: it ends with "ready". Combat ends with "ready" or when its playback time is over.
    /// </summary>
    public sealed class CampaignSession
    {
        private const int Seat = 0;
        private const int SaveVersion = 1;

        public Game Game { get; }
        public CampaignRun Run { get; }
        public string Phase { get; private set; } = SessionPhases.Planning;
        public bool IsFinished => Phase == SessionPhases.Finished;
        /// <summary>True if a save was given but didn't fit this version of the game any more, so the chapter began again.</summary>
        public bool SaveRejected { get; private set; }

        private readonly GameData _data;
        private readonly LobbyOptions _options;
        private PlayerLook _look;
        private readonly ulong _seed;
        private readonly string _playerName;
        /// <summary>Every accepted input so far, which is also the save: replaying it gives the same game.</summary>
        private readonly List<string> _journal = new List<string>();
        private Action<string> _send;
        private long _deadline;
        private int _hint;

        private CampaignSession(GameData data, CampaignDef campaign, ChapterDef chapter, string difficulty, ulong seed, string playerName, Action<string> send, LobbyOptions? options)
        {
            _data = data;
            _seed = seed;
            _playerName = playerName;
            _send = send;
            _options = options ?? new LobbyOptions();
            _look = PlayerLook.Default(data.Cosmetics);
            Run = new CampaignRun(data, campaign, chapter, difficulty);
            Game = new Game(data, seed, 1, Run);
            Game.StartGame();
        }

        /// <summary>Starts a chapter. Messages go to <paramref name="send"/>, beginning at once.</summary>
        public static CampaignSession Start(GameData data, string campaignId, string chapterId, string difficulty, ulong seed,
            string playerName, Action<string> send, LobbyOptions? options = null)
        {
            var s = New(data, campaignId, chapterId, difficulty, seed, playerName, send, options);
            s.Open(resumed: false);
            return s;
        }

        private static CampaignSession New(GameData data, string campaignId, string chapterId, string difficulty, ulong seed, string playerName, Action<string> send, LobbyOptions? options)
        {
            var c = data.Campaigns.Find(x => x.Id == campaignId) ?? throw new KeyNotFoundException($"Unknown campaign '{campaignId}'");
            var ch = c.Chapter(chapterId) ?? throw new KeyNotFoundException($"Unknown chapter '{chapterId}'");
            if (!Difficulties.IsKnown(difficulty)) throw new ArgumentException($"Unknown difficulty '{difficulty}'");
            return new CampaignSession(data, c, ch, difficulty, seed, playerName, send, options);
        }

        // ---------------- Messages in ----------------

        public void Receive(string json, long nowMs)
        {
            var msg = ClientMessage.TryParse(json);
            if (msg == null) { _send(ServerMessages.Error("Message must be a JSON object with a \"type\"")); return; }
            if (msg.Type == MessageTypes.Ready)
            {
                _send(ServerMessages.Ack(msg.Seq, ActionError.None));
                if (Phase == SessionPhases.Planning) { Step("ready"); EndPlanning(nowMs); }
                else if (Phase == SessionPhases.Combat) EndCombat();
                return;
            }
            if (msg.Type == MessageTypes.SetArena) { _send(ServerMessages.Ack(msg.Seq, ActionError.None)); return; } // the story decides where we are

            if (msg.Type == MessageTypes.SetLook)
            {
                var look = PlayerLook.From(msg);
                bool known = look.IsKnown(_data.Cosmetics);
                if (known) _look = look;
                _send(ServerMessages.Ack(msg.Seq, known ? null : ProtocolErrors.UnknownLook));
                return;
            }

            if (msg.Type == MessageTypes.ExchangePick) { _send(ServerMessages.Ack(msg.Seq, ActionError.WrongPhase)); return; } // never open here

            var input = ToInput(msg);
            if (input == null) { _send(ServerMessages.Error($"Unknown message type '{msg.Type}'")); return; }
            int stars = Stars(), components = Items(ItemKind.Component), made = Items(ItemKind.Combined), sacks = Items(ItemKind.Sack);
            bool fight = Phase == SessionPhases.Combat; // then only items can be used, and not on fielded units (Game.BoardLocked)
            var result = Phase == SessionPhases.Planning || fight && IsItemInput(input) ? Apply(input) : ActionError.WrongPhase;
            _send(ServerMessages.Ack(msg.Seq, result));
            if (result != ActionError.None) return;
            _journal.Add(input);
            if (fight) { _send(StateJson(_look)); return; } // what comes next stays a surprise: no "campaign" yet
            SendBoard();
            Step(msg.Type == CampaignMessages.Choose ? "choose" : msg.Type);
            if (Stars() > stars) Step("star_up");
            if (msg.Type != MessageTypes.Equip) return;
            if (Items(ItemKind.Combined) > made && Items(ItemKind.Component) < components) Step(MessageTypes.Combine); // the unit held the other half
            if (Items(ItemKind.Sack) < sacks) Step(MessageTypes.UseSack);
        }

        /// <summary>Ends the combat phase once its playback time has passed.</summary>
        public void Tick(long nowMs)
        {
            if (Phase == SessionPhases.Combat && nowMs >= _deadline) EndCombat();
        }

        /// <summary>How many items of a kind the player has, in the inventory and on units.</summary>
        private int Items(ItemKind kind) => Run.Player.Inventory.Concat(Run.Player.Units.SelectMany(u => u.Items)).Count(i => i.Kind == kind);

        private int Stars() => Run.Player.Units.Where(u => !u.IsFixed).Select(u => u.Star).DefaultIfEmpty(0).Max();

        // ---------------- Inputs and saves ----------------

        // An input is a short text ("b2" = buy slot 2), so a save stays small and readable.

        private static string? ToInput(ClientMessage m)
        {
            string N(string key) => m.Int(key).ToString(CultureInfo.InvariantCulture);
            switch (m.Type)
            {
                case MessageTypes.Buy: return "b" + N("slot");
                case MessageTypes.Sell: return "s" + N("unit");
                case MessageTypes.Reroll: return "r";
                case MessageTypes.BuyXp: return "x";
                case MessageTypes.Place: return "p" + N("unit") + "," + N("col") + "," + N("row");
                case MessageTypes.Bench: return "h" + N("unit") + (m.Int("slot") >= 0 ? "," + N("slot") : "");
                case MessageTypes.PickChampion: return "c" + (m.Str("id") ?? "");
                case MessageTypes.Equip: return "e" + N("item") + "," + N("unit");
                case MessageTypes.Combine: return "m" + N("a") + "," + N("b");
                case MessageTypes.UseSack: return "k" + N("unit");
                case MessageTypes.PickItem: return "i" + (m.Str("id") ?? "");
                case MessageTypes.PickFavor: return "f" + (m.Str("id") ?? "");
                case MessageTypes.RerollFavors: return "g";
                case MessageTypes.Lock: return m.Bool("locked") ? "l1" : "l0";
                case CampaignMessages.Choose: return "o" + (m.Str("option") ?? "");
                default: return null;
            }
        }

        private static bool IsItemInput(string input) => input[0] == 'e' || input[0] == 'm' || input[0] == 'k';

        private ActionError Apply(string input)
        {
            var rest = input.Substring(1);
            int Number(int i)
            {
                var parts = rest.Split(',');
                return i < parts.Length && int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : -1;
            }
            switch (input[0])
            {
                case 'b': return Game.Buy(Seat, Number(0));
                case 's': return Game.Sell(Seat, Number(0));
                case 'r': return Game.Reroll(Seat);
                case 'x': return Game.BuyXp(Seat);
                case 'p': return Game.PlaceOnBoard(Seat, Number(0), Number(1), Number(2));
                case 'h': return Game.MoveToBench(Seat, Number(0), rest.Contains(',') ? Number(1) : -1);
                case 'c': return Game.PickChampion(Seat, rest);
                case 'e': return Game.Equip(Seat, Number(0), Number(1));
                case 'm': return Game.Combine(Seat, Number(0), Number(1));
                case 'k': return Game.UseSack(Seat, Number(0));
                case 'i': return Game.PickItem(Seat, rest);
                case 'f': return Game.PickFavor(Seat, rest);
                case 'g': return Game.RerollFavors(Seat);
                case 'l': return Game.LockShop(Seat, rest == "1");
                case 'o': return Run.Choose(rest);
                default: return ActionError.UnknownUnit;
            }
        }

        private const string Fight = "!";

        /// <summary>The save: where we are, every input so far, and a fingerprint to notice when the rules have changed since.</summary>
        public string SaveJson() =>
            new JsonWriter().Obj().Prop("version", SaveVersion).Prop("campaign", Run.Campaign.Id).Prop("chapter", Run.Chapter.Id)
                .Prop("difficulty", Run.Difficulty).Prop("round", Run.RoundName).Prop("lives", Run.Lives)
                .Prop("seed", _seed.ToString(CultureInfo.InvariantCulture)).Prop("inputs", string.Join(" ", _journal)).Prop("check", Fingerprint()).End().ToString();

        /// <summary>
        /// Continues a saved chapter. If the save no longer fits (the game was updated), the chapter starts again and
        /// <see cref="SaveRejected"/> is true. Returns null if the save can't be read or names an unknown chapter.
        /// </summary>
        public static CampaignSession? Resume(GameData data, string saveJson, string playerName, Action<string> send, LobbyOptions? options = null)
        {
            CampaignSession s;
            string inputs, check;
            try
            {
                var o = Json.Parse(saveJson) as Dictionary<string, object?>;
                if (o == null) return null;
                string T(string key) => o.TryGetValue(key, out var v) && v is string t ? t : "";
                if (!ulong.TryParse(T("seed"), NumberStyles.None, CultureInfo.InvariantCulture, out var seed)) return null;
                inputs = T("inputs");
                check = T("check");
                s = New(data, T("campaign"), T("chapter"), T("difficulty"), seed, playerName, _ => { }, options);
                if (!s.Replay(inputs) || s.Fingerprint() != check)
                {
                    s = New(data, T("campaign"), T("chapter"), T("difficulty"), seed, playerName, _ => { }, options);
                    s.SaveRejected = true;
                }
            }
            catch (Exception e) when (e is FormatException || e is KeyNotFoundException || e is ArgumentException) { return null; }
            s._send = send;
            s.Open(resumed: !s.SaveRejected);
            return s;
        }

        private bool Replay(string inputs)
        {
            foreach (var input in inputs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Run.Finished) return false;
                if (input == Fight) Game.EndPlanning();
                else if (Apply(input) != ActionError.None) return false;
                _journal.Add(input);
            }
            return !Run.Finished;
        }

        /// <summary>FNV-1a over what the player can see: equal only if the replay led to the same place.</summary>
        private string Fingerprint()
        {
            ulong h = 14695981039346656037;
            foreach (char c in StateJson(PlayerLook.Default(_data.Cosmetics)) + CampaignMessages.State(Run)) h = unchecked((h ^ c) * 1099511628211);
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        // ---------------- Rounds ----------------

        private void Open(bool resumed)
        {
            _send(ServerMessages.Welcome(Seat, "campaign", new[] { (Seat, _playerName, false, _look) }));
            if (!resumed) _send(CampaignMessages.StoryLines(Run.Campaign, "chapter_intro", Run.Chapter.Name, Run.Chapter.Intro, Array.Empty<LineDef>()));
            BeginPlanning();
        }

        private void BeginPlanning()
        {
            Phase = SessionPhases.Planning;
            Game.BoardLocked = false;
            _send(CampaignMessages.Phase(Phase, Run.RoundName, Run.Stage, 0, untimed: true));
            SendBoard();
            if (!Run.Retrying && Run.Now.Before.Count > 0)
                _send(CampaignMessages.StoryLines(Run.Campaign, "before_round", Run.Now.Name, null, Run.Now.Before));
            _hint = 0;
            if (Run.Now.Hints.Count > 0) _send(CampaignMessages.HintText(Run.Now.Hints[0]));
            _send(CampaignMessages.SaveMessage(SaveJson()));
        }

        private void EndPlanning(long nowMs)
        {
            var round = Run.Now;
            int stage = Run.Stage, lives = Run.Lives;
            _journal.Add(Fight);
            if (round.Hints.Count > 0) _send(CampaignMessages.HintText(null));

            var record = Game.EndPlanning();
            var fight = record.Fights[0];
            int ms = fight.Ticks * _options.MsPerTick + _options.CombatGraceMs;
            Phase = SessionPhases.Combat;
            Game.BoardLocked = true;
            _deadline = nowMs + ms;
            _send(CampaignMessages.Phase(Phase, record.Round, stage, ms, untimed: false));
            _send(ServerMessages.Combat(record, fight, Seat, _ => Run.Chapter.Arena));
            _send(ServerMessages.RoundResult(record));
            _after = Run.Lives < lives ? null : round;
            if (!Run.Finished) _send(CampaignMessages.SaveMessage(SaveJson())); // quitting during the replay doesn't undo the fight
        }

        /// <summary>The round just won, or null if it was lost.</summary>
        private RoundDef? _after;

        private void EndCombat()
        {
            if (_after == null && !Run.Finished)
                _send(CampaignMessages.StoryLines(Run.Campaign, "round_lost", Run.Now.Name, null, Array.Empty<LineDef>()));
            else if (_after != null && _after.After.Count > 0)
                _send(CampaignMessages.StoryLines(Run.Campaign, "after_round", _after.Name, null, _after.After));
            if (!Run.Finished) { BeginPlanning(); return; }

            Phase = SessionPhases.Finished;
            _send(CampaignMessages.Phase(Phase, Run.RoundName, Run.Stage, 0, untimed: true));
            SendBoard();
            _send(CampaignMessages.StoryLines(Run.Campaign, Run.Won ? "chapter_won" : "chapter_lost", Run.Chapter.Name,
                Run.Won ? Run.Chapter.Outro : null, Run.Won ? Run.Chapter.Won : Run.Chapter.Lost));
            _send(CampaignMessages.SaveMessage(null)); // nothing left to continue
            _send(CampaignMessages.ResultMessage(Run));
        }

        private string StateJson(PlayerLook look) => ServerMessages.State(Game, Seat, _ => _playerName, _ => false, _ => Run.Chapter.Arena, _ => look);

        private void SendBoard()
        {
            _send(StateJson(_look));
            _send(CampaignMessages.State(Run));
        }

        /// <summary>Moves the tutorial on when the player did what the current hint asks for.</summary>
        private void Step(string done)
        {
            var hints = Run.Now.Hints;
            if (_hint >= hints.Count || hints[_hint].Until != done) return;
            _hint++;
            _send(CampaignMessages.HintText(_hint < hints.Count ? hints[_hint] : null));
        }
    }
}
