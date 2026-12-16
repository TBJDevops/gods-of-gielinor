using System;
using System.Collections.Generic;
using Pantheon.Sim.Data;

namespace Pantheon.Client.State
{
    /// <summary>A player's avatar: one id from each slot of data/cosmetics.json.</summary>
    public sealed class PlayerLook
    {
        public static readonly string[] Slots = { "icon", "frame", "backdrop", "title" };

        public string Icon, Frame, Backdrop, Title;

        public string this[string slot]
        {
            get => slot == "icon" ? Icon : slot == "frame" ? Frame : slot == "backdrop" ? Backdrop : Title;
            set
            {
                if (slot == "icon") Icon = value;
                else if (slot == "frame") Frame = value;
                else if (slot == "backdrop") Backdrop = value;
                else Title = value;
            }
        }

        public PlayerLook Copy() => (PlayerLook)MemberwiseClone();

        /// <summary>A "look" object from a message or profile, or null when there is none.</summary>
        public static PlayerLook Parse(Dictionary<string, object> o)
        {
            if (o == null) return null;
            var l = new PlayerLook();
            foreach (var s in Slots) l[s] = J.Str(o, s);
            return l;
        }

        /// <summary>For players the server sent no look for: always the same one for the same seat and name.</summary>
        public static PlayerLook For(CosmeticsConfig c, int seat, string name)
        {
            uint h = 2166136261;
            foreach (var ch in name ?? "") h = (h ^ ch) * 16777619;
            h = (h ^ (uint)(seat * 7919)) * 16777619;
            string Pick(string slot, uint by)
            {
                var list = c.Slot(slot);
                return list.Count == 0 ? null : list[(int)(by % (uint)list.Count)].Id;
            }
            return new PlayerLook { Icon = Pick("icon", h), Frame = Pick("frame", h / 31), Backdrop = Pick("backdrop", h / 977), Title = Pick("title", h / 4001) };
        }
    }

    /// <summary>One finished game.</summary>
    public sealed class GameRecord
    {
        public int Placement, Points, RatingChange;
        public string Patron, Champion, EndedAt;
    }

    /// <summary>
    /// What the player keeps between games: name, avatar, board, points, unlocks and past games. The fields are those of the
    /// platform's GET /v1/profile (docs/09), and changing them goes through two calls that may answer later.
    /// <see cref="LocalProfile"/> keeps everything on this computer, <see cref="AccountProfile"/> is an online account.
    /// </summary>
    public abstract class Profile
    {
        public const string DefaultName = "Adventurer";
        public const int NameLength = 20;
        /// <summary>The slot name for boards; the others are in <see cref="PlayerLook.Slots"/>.</summary>
        public const string BoardSlot = "board";

        public string Name { get; protected set; } = DefaultName;
        public int Points { get; protected set; }
        public int Games { get; protected set; }
        public int Wins { get; protected set; }
        public int Top4 { get; protected set; }
        public string Board { get; protected set; }
        public PlayerLook Look { get; protected set; } = new PlayerLook();
        /// <summary>Newest first.</summary>
        public readonly List<GameRecord> History = new List<GameRecord>();

        /// <summary>Anything above changed.</summary>
        public event Action Changed;

        protected readonly GameData Data;
        private readonly Dictionary<string, HashSet<string>> _unlocked = new Dictionary<string, HashSet<string>>();

        protected Profile(GameData data, CampaignBook campaigns = null)
        {
            Data = data;
            Campaigns = campaigns;
            Tidy();
        }

        // ---------------- what a server-backed profile overrides ----------------

        /// <summary>Changes the parts that aren't null. Answers null when done, or an error code.</summary>
        public abstract void Patch(string name, string board, PlayerLook look, Action<string> done = null);

        /// <summary>Buys a board or avatar item with points. Answers null when done, or an error code.</summary>
        public abstract void Unlock(string slot, string id, Action<string> done = null);

        /// <summary>Asks for the latest version.</summary>
        public virtual void Refresh() { }

        /// <summary>A game began.</summary>
        public virtual void StartGame() { }

        /// <summary>The points total the game server reports for the current game. With a platform, the platform adds them up.</summary>
        public virtual void Earned(int totalThisGame) { }

        /// <summary>The current game is over for this player.</summary>
        public virtual void Finished(GameRecord game) => Refresh();

        // ---------------- shared ----------------

        /// <summary>The player's campaigns, which unlock things on their own; null for an online account, where the platform says what they gave.</summary>
        protected readonly CampaignBook Campaigns;

        /// <summary>True if it can only be earned in a campaign: then it has no price.</summary>
        public bool FromCampaign(string slot, string id) =>
            (slot == BoardSlot ? Data.Boards.Find(id ?? "")?.Source : Data.Cosmetics.Slot(slot).Find(c => c.Id == id)?.Source) == "campaign";

        public bool Owns(string slot, string id)
        {
            if (FromCampaign(slot, id) && Campaigns != null) return Campaigns.Progress.HasReward(slot, id);
            int? price = PriceOf(slot, id);
            return price == 0 || price.HasValue && _unlocked.TryGetValue(slot, out var set) && set.Contains(id);
        }

        /// <summary>Points it costs, or null if there is no such item.</summary>
        public int? PriceOf(string slot, string id) =>
            slot == BoardSlot ? Data.Boards.Find(id ?? "")?.Price : Data.Cosmetics.Slot(slot).Find(c => c.Id == id)?.Price;

        protected void Add(string slot, string id)
        {
            if (!_unlocked.TryGetValue(slot, out var set)) _unlocked[slot] = set = new HashSet<string>();
            set.Add(id);
        }

        protected void ForgetUnlocks() => _unlocked.Clear();

        protected void Notify() => Changed?.Invoke();

        /// <summary>Anything missing or not owned goes back to the first free choice.</summary>
        protected void Tidy()
        {
            if (string.IsNullOrWhiteSpace(Name)) Name = DefaultName;
            if (Board == null || !Owns(BoardSlot, Board)) Board = Data.Boards.Boards.Find(b => b.Price == 0)?.Id;
            foreach (var slot in PlayerLook.Slots)
                if (!Owns(slot, Look[slot])) Look[slot] = Data.Cosmetics.Slot(slot).Find(c => c.Price == 0)?.Id;
        }

        public static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            return name.Length == 0 ? DefaultName : name.Length > NameLength ? name.Substring(0, NameLength) : name;
        }

        /// <summary>Takes over everything in a profile object (the platform's answer, or the local file).</summary>
        protected void Read(Dictionary<string, object> o)
        {
            Name = J.Str(o, "name") ?? Name;
            Points = Math.Max(0, J.Int(o, "points"));
            Games = J.Int(o, "games");
            Wins = J.Int(o, "wins");
            Top4 = J.Int(o, "top4");
            Board = J.Str(o, "board");
            Look = PlayerLook.Parse(J.Obj(o, "look")) ?? new PlayerLook();
            _unlocked.Clear();
            foreach (var id in J.Arr(o, "unlocked")) if (id is string s) Add(BoardSlot, s); // files from before avatars: a list of boards
            var by = J.Obj(o, "unlocked");
            foreach (var id in J.Arr(by, "boards")) if (id is string s) Add(BoardSlot, s);
            foreach (var slot in PlayerLook.Slots)
                foreach (var id in J.Arr(by, slot)) if (id is string s) Add(slot, s);
            History.Clear();
            foreach (var item in J.Arr(o, "history"))
            {
                var g = item as Dictionary<string, object>;
                History.Add(new GameRecord
                {
                    Placement = J.Int(g, "placement"), Points = J.Int(g, "points"), Patron = J.Str(g, "patron"),
                    Champion = J.Str(g, "champion"), EndedAt = J.Str(g, "ended_at"),
                });
            }
            Tidy();
            Notify();
        }

        protected string Write()
        {
            var w = new JsonWriter().Obj().Prop("name", Name).Prop("points", Points).Prop("games", Games).Prop("wins", Wins).Prop("top4", Top4)
                .Prop("board", Board);
            w.Obj("look");
            foreach (var slot in PlayerLook.Slots) w.Prop(slot, Look[slot]);
            w.End();
            w.Obj("unlocked");
            Ids("boards", BoardSlot);
            foreach (var slot in PlayerLook.Slots) Ids(slot, slot);
            w.End();
            w.Arr("history");
            foreach (var g in History)
                w.Obj().Prop("placement", g.Placement).Prop("patron", g.Patron).Prop("champion", g.Champion).Prop("points", g.Points).Prop("ended_at", g.EndedAt).End();
            return w.End().End().ToString();

            void Ids(string name, string slot)
            {
                w.Arr(name);
                if (_unlocked.TryGetValue(slot, out var set))
                {
                    var ids = new List<string>(set);
                    ids.Sort(StringComparer.Ordinal);
                    foreach (var id in ids) w.Value(id);
                }
                w.End();
            }
        }
    }
}
