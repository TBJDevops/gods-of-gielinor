using System.Collections.Concurrent;
using System.IO;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;
using UnityEngine;

namespace Pantheon.Client.Net
{
    // The parts of Net that need Unity. Everything else in this folder is plain C# and is also compiled and tested without
    // Unity (server/Pantheon.ClientNet): don't use UnityEngine there.

    /// <summary>
    /// Single-player: runs the server's own <see cref="LobbySession"/> in-process with 7 bots.
    /// Same code path as online play; only the transport differs.
    /// </summary>
    public sealed class LocalConnection : IConnection
    {
        private readonly LobbySession _lobby;
        private readonly int _seat;
        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private readonly double _start;

        /// <param name="look">The player's avatar, or null for the free one.</param>
        /// <param name="board">The player's board, or null for the free one.</param>
        public LocalConnection(GameData data, string playerName, ulong seed, LobbyOptions options, PlayerLook look = null, string board = null)
        {
            _start = LocalClock.Now;
            _lobby = new LobbySession("local-" + seed, data, seed, options);
            _seat = _lobby.AddHuman(playerName, msg => _inbox.Enqueue(msg), look, board);
            _lobby.Start(NowMs);
        }

        private long NowMs => (long)((LocalClock.Now - _start) * 1000.0);

        public void Send(string json) => _lobby.Receive(_seat, json, NowMs);
        public bool TryReceive(out string json) => _inbox.TryDequeue(out json);
        public void Update() => _lobby.Tick(NowMs);
        public bool IsClosed => false;
        public string CloseReason => "";
        public void Dispose() => _lobby.Disconnect(_seat);
    }

    /// <summary>The time of games in this process. The same as the real time, except while the autopilot films: then a frame takes as long as it
    /// will in the film, and the rest of the time it took is held back, or the rounds would run ahead of the picture.</summary>
    public static class LocalClock
    {
        public static double Held;
        public static double Now => Time.realtimeSinceStartupAsDouble - Held;
    }

    /// <summary>A campaign chapter: the sim's <see cref="CampaignSession"/> in-process, over the same protocol.</summary>
    public sealed class CampaignConnection : IConnection
    {
        private readonly CampaignSession _session;
        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private readonly double _start = LocalClock.Now;

        /// <summary>True if a save was given but came from another version of the game, so the chapter began again.</summary>
        public bool SaveRejected => _session.SaveRejected;

        /// <param name="save">Continue from here; null, or a save that can't be read, starts the chapter.</param>
        public CampaignConnection(GameData data, string campaign, string chapter, string difficulty, string save, ulong seed, string playerName)
        {
            if (save != null) _session = CampaignSession.Resume(data, save, playerName, _inbox.Enqueue);
            if (_session == null) _session = CampaignSession.Start(data, campaign, chapter, difficulty, seed, playerName, _inbox.Enqueue);
        }

        private long NowMs => (long)((LocalClock.Now - _start) * 1000.0);

        public void Send(string json) => _session.Receive(json, NowMs);
        public bool TryReceive(out string json) => _inbox.TryDequeue(out json);
        public void Update() => _session.Tick(NowMs);
        public bool IsClosed => false;
        public string CloseReason => "";
        public void Dispose() { }
    }

    public static class PlatformAccess
    {
        /// <summary>A platform client that keeps this computer's account in Application.persistentDataPath.</summary>
        public static PlatformClient Create(string url) =>
            new PlatformClient(url, new FileTokenStore(Path.Combine(Application.persistentDataPath, "accounts"), url));
    }
}
