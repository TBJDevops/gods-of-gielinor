using System;
using System.Globalization;
using System.Threading.Tasks;
using Pantheon.Client.Net;
using Pantheon.Sim.Data;

namespace Pantheon.Client.State
{
    /// <summary>The profile of the player's online account. The platform decides everything; this shows its last answer.</summary>
    public sealed class AccountProfile : Profile
    {
        private readonly PlatformClient _client;

        public string Id { get; private set; }
        public int Rating { get; private set; }
        /// <summary>It has a name of its own and a password.</summary>
        public bool Registered { get; private set; }
        /// <summary>The result of a rated game has arrived: the change and the new rating.</summary>
        public Action<int, int> OnRated;

        public AccountProfile(GameData data, PlatformClient client, PlatformProfile first) : base(data)
        {
            _client = client;
            Take(first);
        }

        public void Take(PlatformProfile p)
        {
            Id = p.AccountId;
            Rating = p.Rating;
            Registered = p.Registered;
            Name = p.Name;
            Points = p.Points;
            Games = p.Games;
            Wins = p.Wins;
            Top4 = p.Top4;
            Board = p.Board;
            Look = new PlayerLook();
            foreach (var slot in PlayerLook.Slots) Look[slot] = p.Look.Get(slot);
            ForgetUnlocks();
            foreach (var slot in p.Unlocked) foreach (var id in slot.Value) Add(slot.Key, id);
            History.Clear();
            foreach (var m in p.History)
                History.Add(new GameRecord
                {
                    Placement = m.Placement, Points = m.Points, Patron = m.Patron, Champion = m.Champion, RatingChange = m.RatingChange,
                    EndedAt = m.EndedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                });
            Tidy();
            Notify();
        }

        private async Task<string> Do(Task<PlatformResult<PlatformProfile>> call)
        {
            var r = await call;
            if (r.Ok) Take(r.Value);
            return r.Error;
        }

        public override async void Patch(string name, string board, PlayerLook look, Action<string> done = null)
        {
            string error = null;
            if (name != null) error = await Do(_client.SetName(CleanName(name)));
            if (error == null && board != null) error = await Do(_client.SetBoard(board));
            if (error == null && look != null) error = await Do(_client.SetLook(new Pantheon.Sim.Net.PlayerLook(look.Icon, look.Frame, look.Backdrop, look.Title)));
            done?.Invoke(error);
        }

        public override async void Unlock(string slot, string id, Action<string> done = null)
        {
            var error = await Do(_client.Unlock(slot, id));
            // The answer got lost: it may have worked.
            if (error == PlatformErrors.Offline && await Do(_client.GetProfile()) == null && Owns(slot, id)) error = null;
            done?.Invoke(error);
        }

        /// <summary>Campaigns are played without the server, so the account is told what was won: after signing in and after every
        /// chapter. What other devices have won comes back. Without a connection it waits for the next time.</summary>
        public async void Sync(CampaignBook book)
        {
            var r = await _client.SyncCampaigns(book.Progress.ToJson());
            if (!r.Ok || !book.BelongsTo(Id)) return; // somebody else may have signed in meanwhile
            book.Merge(Data.Campaigns, r.Value.Progress);
            Take(r.Value.Profile);
        }

        public override async void Refresh() => await Do(_client.GetProfile());

        /// <summary>The match reports its result to the platform by itself, a moment after the end.</summary>
        public override async void Finished(GameRecord game)
        {
            int before = Games;
            foreach (int wait in new[] { 1500, 3000, 6000, 15000 })
            {
                await Threads.Delay(wait);
                await Do(_client.GetProfile());
                if (Games == before) continue;
                if (History.Count > 0 && History[0].RatingChange != 0) OnRated?.Invoke(History[0].RatingChange, Rating);
                return;
            }
        }
    }
}
