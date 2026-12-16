using System;
using System.IO;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.State
{
    /// <summary>
    /// The profile kept on this computer (profile.json), used until there are accounts and when playing without a platform.
    /// Someone could edit the file by hand, which is acceptable because points only buy looks.
    /// </summary>
    public sealed class LocalProfile : Profile
    {
        private const int Remembered = 30;
        private readonly string _path;
        private int _seenThisGame;

        /// <param name="path">Where to save, or null to keep it in memory (test runs).</param>
        public LocalProfile(GameData data, string path, CampaignBook campaigns = null) : base(data, campaigns)
        {
            _path = path;
            if (path == null) return;
            if (!File.Exists(path)) return;
            try { Read(J.Parse(File.ReadAllText(path))); }
            catch (Exception e)
            {
                // Keep the unreadable file so nothing is lost, and start fresh.
                Debug.LogError("Profile: " + e.Message);
                try { File.Copy(path, path + ".bad", true); } catch (IOException) { }
            }
        }

        public override void Patch(string name, string board, PlayerLook look, Action<string> done = null)
        {
            string error = null;
            if (board != null && !Owns(BoardSlot, board)) error = "not_owned";
            if (look != null) foreach (var slot in PlayerLook.Slots) if (!Owns(slot, look[slot])) error = "not_owned";
            if (error == null)
            {
                if (name != null) Name = CleanName(name);
                if (board != null) Board = board;
                if (look != null) Look = look.Copy();
                Save();
                Notify();
            }
            done?.Invoke(error);
        }

        public override void Unlock(string slot, string id, Action<string> done = null)
        {
            int? price = PriceOf(slot, id);
            string error = price == null ? "unknown_item" : FromCampaign(slot, id) ? "not_for_sale" : Owns(slot, id) ? "already_owned" : Points < price ? "not_enough_points" : null;
            if (error == null)
            {
                Points -= price.Value;
                Add(slot, id);
                Save();
                Notify();
            }
            done?.Invoke(error);
        }

        public override void StartGame() => _seenThisGame = 0;

        /// <summary>Takes the points total the server reports for the current game and banks what's new.</summary>
        public override void Earned(int totalThisGame)
        {
            if (totalThisGame <= _seenThisGame) return;
            Points += totalThisGame - _seenThisGame;
            _seenThisGame = totalThisGame;
            Save();
            Notify();
        }

        public override void Finished(GameRecord game)
        {
            Games++;
            if (game.Placement == 1) Wins++;
            if (game.Placement <= 4) Top4++;
            History.Insert(0, game);
            if (History.Count > Remembered) History.RemoveRange(Remembered, History.Count - Remembered);
            Save();
            Notify();
        }

        private void Save()
        {
            if (_path == null) return;
            try
            {
                Files.Save(_path, Write());
            }
            catch (IOException e) { Debug.LogError("Profile not saved: " + e.Message); }
        }
    }
}
