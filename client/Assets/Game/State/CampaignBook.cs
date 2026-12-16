using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.State
{
    /// <summary>
    /// The player's campaigns, kept in campaign.json on this computer: stars and rewards (<see cref="CampaignProgress"/>) and one
    /// save per chapter and difficulty. It only unlocks looks, so a file edited by hand does no harm. It belongs to the account
    /// that signed in here last (<see cref="Attach"/>); another account's is put aside in a file of its own.
    /// </summary>
    public sealed class CampaignBook
    {
        /// <summary>A chapter that was left halfway.</summary>
        public sealed class Saved
        {
            public string Json, Campaign, Chapter, Difficulty, Round;
            public int Lives;
        }

        public CampaignProgress Progress { get; private set; } = new CampaignProgress();
        private readonly SortedDictionary<string, Saved> _saves = new SortedDictionary<string, Saved>(StringComparer.Ordinal);
        private string _last;
        /// <summary>Server → the id this player has there. Ids of two servers say nothing about each other.</summary>
        private readonly SortedDictionary<string, string> _owners = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private string _account;
        private readonly string _path;

        /// <param name="path">Where to keep it, or null for memory only (test runs).</param>
        public CampaignBook(string path)
        {
            _path = path;
            Load(path);
        }

        private void Load(string path)
        {
            if (path == null || !File.Exists(path)) return;
            try
            {
                var o = J.Parse(File.ReadAllText(path));
                Progress = CampaignProgress.Parse(J.Str(o, "progress"));
                foreach (var s in J.Arr(o, "saves")) if (s is string json && Read(json) is Saved save) _saves[Key(save.Campaign, save.Chapter, save.Difficulty)] = save;
                _last = J.Str(o, "last");
                if (J.Obj(o, "owners") is Dictionary<string, object> owners) foreach (var kv in owners) if (kv.Value is string id) _owners[kv.Key] = id;
            }
            catch (Exception e)
            {
                Debug.LogError("Campaign: " + e.Message);
                try { File.Copy(path, path + ".bad", true); } catch (IOException) { }
            }
        }

        /// <summary>An account has signed in. What was played here before belongs to the first one that does; after that everybody
        /// has their own.</summary>
        public void Attach(string server, string account)
        {
            _account = account;
            if (_owners.TryGetValue(server, out var owner) && owner == account) return;
            if (owner != null)
            {
                Write(Aside(owner));
                Progress = new CampaignProgress();
                _saves.Clear();
                _owners.Clear();
                _last = null;
                Load(Aside(account));
            }
            _owners[server] = account;
            Store();
        }

        public bool BelongsTo(string account) => _account == account;

        /// <summary>The id comes from a server: nothing but letters and digits may become part of a file's name.</summary>
        private string Aside(string account) => _path == null || account.Length > 64 || !account.All(c => c < 128 && char.IsLetterOrDigit(c)) ? null
            : Path.Combine(Path.GetDirectoryName(_path), "campaign-" + account + ".json");

        /// <summary>Adds what the account knows from other devices.</summary>
        public void Merge(IReadOnlyList<CampaignDef> campaigns, string progress)
        {
            if (Progress.Merge(campaigns, CampaignProgress.Parse(progress))) Store();
        }

        private static string Key(string campaign, string chapter, string difficulty) => campaign + "/" + chapter + "/" + difficulty;

        private static Saved Read(string json)
        {
            var o = J.Parse(json);
            return J.Str(o, "chapter") == null ? null : new Saved
            {
                Json = json, Campaign = J.Str(o, "campaign"), Chapter = J.Str(o, "chapter"), Difficulty = J.Str(o, "difficulty"), Round = J.Str(o, "round"), Lives = J.Int(o, "lives"),
            };
        }

        public Saved SaveOf(string campaign, string chapter, string difficulty) => _saves.TryGetValue(Key(campaign, chapter, difficulty), out var s) ? s : null;

        /// <summary>The chapter played last, if it isn't over.</summary>
        public Saved Latest => _last != null && _saves.TryGetValue(_last, out var s) ? s : null;

        /// <summary>The campaign played last, to open the book there.</summary>
        public string LastCampaign => _last?.Split('/')[0];

        public void Keep(string saveJson)
        {
            var s = Read(saveJson);
            if (s == null) return;
            _last = Key(s.Campaign, s.Chapter, s.Difficulty);
            _saves[_last] = s;
            Store();
        }

        public void Forget(string campaign, string chapter, string difficulty)
        {
            if (_saves.Remove(Key(campaign, chapter, difficulty))) Store();
        }

        /// <summary>A chapter was won: returns the rewards given for the first time.</summary>
        public List<RewardDef> Record(CampaignDef c, string chapter, string difficulty, bool[] stars)
        {
            var rewards = Progress.Record(c, chapter, difficulty, stars);
            Store();
            return rewards;
        }

        private void Store() => Write(_path);

        private void Write(string path)
        {
            if (path == null) return;
            var w = new JsonWriter().Obj().Prop("progress", Progress.ToJson()).Prop("last", _last).Obj("owners");
            foreach (var kv in _owners) w.Prop(kv.Key, kv.Value);
            w.End().Arr("saves");
            foreach (var s in _saves.Values) w.Value(s.Json);
            try
            {
                Files.Save(path, w.End().End().ToString());
            }
            catch (IOException e) { Debug.LogError("Campaign not saved: " + e.Message); }
        }
    }

    /// <summary>The "campaign" message: everything around the board in a chapter (docs/12-campaign.md).</summary>
    public sealed class CampaignInfo
    {
        public CampaignDef Campaign;
        public ChapterDef Chapter;
        public string Difficulty, Goal, Arena, Round, RoundName, Challenge;
        public int Number, Rounds, Lives, MaxLives, HiddenFoes, PowerPm;
        public bool Boss, Retry, ShopOpen;
        public readonly List<(string name, string text)> Twists = new List<(string, string)>();
        public readonly List<PveUnit> Foes = new List<PveUnit>(), NextFoes = new List<PveUnit>();
        public readonly List<Vector2Int> Closed = new List<Vector2Int>();
        public readonly HashSet<int> SitsOut = new HashSet<int>();
        public readonly List<Choice> Choices = new List<Choice>();

        public sealed class Choice
        {
            public string Name, Text, Picked;
            public readonly List<Option> Options = new List<Option>();
        }

        public sealed class Option
        {
            public string Id, Name, Text, Unit;
        }

        public static CampaignInfo Parse(GameData data, Dictionary<string, object> m)
        {
            var c = data.Campaigns.Find(x => x.Id == J.Str(m, "campaign"));
            var i = new CampaignInfo
            {
                Campaign = c, Chapter = c?.Chapter(J.Str(m, "chapter") ?? ""), Difficulty = J.Str(m, "difficulty"), Goal = J.Str(m, "goal"), Arena = J.Str(m, "arena"),
                Round = J.Str(m, "round"), RoundName = J.Str(m, "round_name"), Challenge = J.Str(m, "challenge"), Number = J.Int(m, "round_number", 1), Rounds = J.Int(m, "rounds", 1),
                Lives = J.Int(m, "lives"), MaxLives = J.Int(m, "max_lives"), HiddenFoes = J.Int(m, "hidden_foes"), PowerPm = J.Int(m, "power_pm", 1000),
                Boss = J.Bool(m, "boss"), Retry = J.Bool(m, "retry"), ShopOpen = J.Bool(m, "shop_open"),
            };
            foreach (var t in J.Arr(m, "twists")) if (t is Dictionary<string, object> o) i.Twists.Add((J.Str(o, "name"), J.Str(o, "text")));
            Army(data, J.Arr(m, "foes"), i.Foes);
            Army(data, J.Arr(m, "next_foes"), i.NextFoes);
            foreach (var x in J.Arr(m, "closed")) if (x is List<object> cell && cell.Count == 2) i.Closed.Add(new Vector2Int((int)(long)cell[0], (int)(long)cell[1]));
            foreach (var x in J.Arr(m, "sits_out")) if (x is long id) i.SitsOut.Add((int)id);
            foreach (var x in J.Arr(m, "choices"))
            {
                var o = x as Dictionary<string, object>;
                var choice = new Choice { Name = J.Str(o, "name"), Text = J.Str(o, "text"), Picked = J.Str(o, "picked") };
                foreach (var y in J.Arr(o, "options"))
                    if (y is Dictionary<string, object> p) choice.Options.Add(new Option { Id = J.Str(p, "id"), Name = J.Str(p, "name"), Text = J.Str(p, "text"), Unit = J.Str(p, "unit") });
                i.Choices.Add(choice);
            }
            return i;
        }

        private static void Army(GameData data, List<object> from, List<PveUnit> to)
        {
            foreach (var x in from)
                if (x is List<object> u && u.Count >= 4)
                {
                    var unit = new PveUnit { UnitId = (string)u[0], Star = (int)(long)u[1], Col = (int)(long)u[2], Row = (int)(long)u[3] };
                    if (u.Count > 4 && u[4] is List<object> carried)
                        foreach (var i in carried) if (data.Items.Find(i as string ?? "") is ItemDef item) unit.Items.Add(item);
                    to.Add(unit);
                }
        }

        /// <summary>The fight's time limit in seconds, if the story sets one: hold out that long, or win before it.</summary>
        public (string name, float seconds)? Limit
        {
            get
            {
                if (Chapter != null)
                    foreach (var t in Chapter.Twists)
                        if (t.ActiveIn(Number) && t.V("ticks") > 0 && (t.Id == "hold_out" || t.Id == "time_limit"))
                            return (t.Id == "hold_out" ? "Hold out" : "Time limit", t.V("ticks") / Playback.CombatPlayback.TicksPerSecond);
                return null;
            }
        }
    }
}
