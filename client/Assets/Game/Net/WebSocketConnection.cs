using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Client.Net
{
    public enum LinkState
    {
        /// <summary>Not connected yet.</summary>
        Connecting,
        Open,
        /// <summary>The connection was lost and is being made again; a bot plays meanwhile. Show "Reconnecting…".</summary>
        Reconnecting,
        /// <summary>Over: see <see cref="WebSocketConnection.CloseReason"/>.</summary>
        Closed,
        /// <summary>The game has ended. Nothing more will come, but that's no error.</summary>
        Finished,
    }

    /// <summary>
    /// Online: a WebSocket to Pantheon.Server. Sends "join" first, and pings so both sides notice a dead connection.
    /// With a join token (a match from the platform) it reconnects by itself: the server then sends welcome, phase, state and,
    /// in a fight, combat again, exactly as a new client would get them. Without a token a lost connection is final.
    /// The network work runs where <see cref="Threads"/> puts it; the game only touches the queues.
    /// </summary>
    public sealed class WebSocketConnection : IConnection
    {
        /// <summary>How long to keep trying after the connection is lost. Shorter than the server's patience (2 minutes).</summary>
        public const int ReconnectForMs = 90000;
        private const int PingEveryMs = 20000;
        private const int DeadAfterMs = 50000;
        private const int ConnectTimeoutMs = 10000;
        private static readonly string PingMessage = new JsonWriter().Obj().Prop("type", MessageTypes.Ping).End().ToString();
        private static readonly string PongStart = "{\"type\":\"" + MessageTypes.Pong + "\"";
        private static readonly string GameOverStart = "{\"type\":\"" + MessageTypes.GameOver + "\"";

        private readonly Uri _uri;
        private readonly string _join;
        private readonly bool _canReconnect;
        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private volatile Session _session;
        private volatile bool _gameOver;
        private volatile string _closeReason = "";
        private int _state = (int)LinkState.Connecting;

        /// <param name="token">The platform's join token, or null for a server without a platform.</param>
        public WebSocketConnection(string url, string playerName, string token = null)
        {
            _uri = new Uri(url);
            var join = new JsonWriter().Obj().Prop("type", MessageTypes.Join).Prop("name", playerName);
            if (token != null) join.Prop("token", token);
            _join = join.End().ToString();
            _canReconnect = token != null;
            _ = Threads.Run(Run);
        }

        public LinkState State => (LinkState)Volatile.Read(ref _state);
        /// <summary>The connection failed for good. Stays false after game_over: the final screen isn't an error.</summary>
        public bool IsClosed => State == LinkState.Closed;
        /// <summary>Text for the player.</summary>
        public string CloseReason => _closeReason;

        /// <summary>Sends an intent. Dropped while there is no connection: the game has moved on by the time it's back.</summary>
        public void Send(string json) => _session?.Send(json);

        public bool TryReceive(out string json) => _inbox.TryDequeue(out json);
        public void Update() { }

        /// <summary>Drops the connection as a bad network would (for tests).</summary>
        public void BreakForTesting() => _session?.Abort();

        private async Task Run()
        {
            var lost = DateTime.UtcNow;
            int attempt = 0;
            while (!_cts.IsCancellationRequested)
            {
                string reason;
                try
                {
                    using (var session = new Session(_uri, _cts.Token))
                    {
                        await session.Connect(_join).ConfigureAwait(Threads.Same);
                        _session = session;
                        // Counts as connected again once the server has answered; a refused token never gets here.
                        int code = await session.Receive(json =>
                        {
                            if (State != LinkState.Open) Set(LinkState.Open);
                            attempt = 0;
                            if (json.StartsWith(PongStart, StringComparison.Ordinal)) return;
                            if (json.StartsWith(GameOverStart, StringComparison.Ordinal)) _gameOver = true;
                            _inbox.Enqueue(json);
                        }).ConfigureAwait(Threads.Same);
                        reason = Explain(code);
                        if (CloseCodes.IsFinal(code) && !_gameOver) { Close(reason); return; }
                    }
                }
                catch (Exception e) when (e is OperationCanceledException || e is IOException || e is ObjectDisposedException)
                {
                    reason = State == LinkState.Connecting ? "Couldn't connect to the server" : "The connection was lost";
                }
                finally { _session = null; }

                if (_gameOver) { Set(LinkState.Finished); return; }
                if (!_canReconnect) { Close(reason); return; }
                if (State == LinkState.Open) { lost = DateTime.UtcNow; Set(LinkState.Reconnecting); }
                if ((DateTime.UtcNow - lost).TotalMilliseconds > ReconnectForMs) { Close(reason); return; }
                // 0.5, 1, 2, 4, 5, 5 … seconds, a little different for everyone so they don't all return at once.
                int wait = Math.Min(5000, 500 << Math.Min(attempt++, 4));
                try { await Threads.Delay(wait + Math.Abs(Guid.NewGuid().GetHashCode() % 300), _cts.Token).ConfigureAwait(Threads.Same); }
                catch (OperationCanceledException) { return; }
            }
        }

        private static string Explain(int code)
        {
            switch (code)
            {
                case CloseCodes.BadJoin: return "The match didn't accept you, or it is over";
                case CloseCodes.Replaced: return "You joined from somewhere else";
                case CloseCodes.RateLimited: return "The server closed the connection: too many messages";
                case CloseCodes.Full: return "The server is full";
                case CloseCodes.GoingAway: return "The server is shutting down";
                default: return "Server closed the connection";
            }
        }

        private void Set(LinkState state)
        {
            // Closed is final: a late message can't reopen a disposed connection.
            int seen;
            do
            {
                seen = Volatile.Read(ref _state);
                if (seen == (int)LinkState.Closed) return;
            } while (Interlocked.CompareExchange(ref _state, (int)state, seen) != seen);
        }

        private void Close(string reason)
        {
            if (IsClosed) return;
            _closeReason = reason;
            Set(LinkState.Closed);
        }

        /// <summary>Leaves the match. Never blocks.</summary>
        public void Dispose()
        {
            Close("Disconnected");
            var session = _session;
            _ = Threads.Run(async () =>
            {
                if (session != null) await session.SayGoodbye().ConfigureAwait(Threads.Same);
                _cts.Cancel();
            });
        }

        /// <summary>One connection, from connecting to its end.</summary>
        private sealed class Session : IDisposable
        {
            private readonly Uri _uri;
            private readonly ISocket _socket = Sockets.Create();
            private readonly CancellationTokenSource _cts;
            private readonly ConcurrentQueue<string> _outbox = new ConcurrentQueue<string>();
            private volatile TaskCompletionSource<bool> _signal = Threads.NewSignal();
            private long _lastHeard;

            public Session(Uri uri, CancellationToken ct)
            {
                _uri = uri;
                _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            }

            public async Task Connect(string join)
            {
                await _socket.Connect(_uri, ConnectTimeoutMs, _cts.Token).ConfigureAwait(Threads.Same);
                await _socket.Send(join, _cts.Token).ConfigureAwait(Threads.Same);
            }

            public void Send(string json)
            {
                _outbox.Enqueue(json);
                _signal.TrySetResult(true);
            }

            /// <summary>Reads until the server closes the socket. Returns the close code.</summary>
            public async Task<int> Receive(Action<string> onMessage)
            {
                Heard();
                var sending = SendLoop();
                try
                {
                    while (await _socket.Receive(_cts.Token).ConfigureAwait(Threads.Same) is string message)
                    {
                        Heard();
                        onMessage(message);
                    }
                    return _socket.CloseCode;
                }
                finally
                {
                    _cts.Cancel();
                    _signal.TrySetResult(true);
                    await sending.ConfigureAwait(Threads.Same);
                }
            }

            private void Heard() => Interlocked.Exchange(ref _lastHeard, DateTime.UtcNow.Ticks);

            private async Task SendLoop()
            {
                try
                {
                    var ping = Threads.Delay(PingEveryMs, _cts.Token);
                    while (!_cts.IsCancellationRequested)
                    {
                        await Task.WhenAny(_signal.Task, ping).ConfigureAwait(Threads.Same);
                        _signal = Threads.NewSignal(); // before emptying the queue, so nothing added meanwhile is missed
                        while (_outbox.TryDequeue(out var json)) await _socket.Send(json, _cts.Token).ConfigureAwait(Threads.Same);
                        if (!ping.IsCompleted) continue;
                        // Every ping gets an answer, so a long silence means the connection is dead.
                        if (DateTime.UtcNow.Ticks - Interlocked.Read(ref _lastHeard) > TimeSpan.TicksPerMillisecond * DeadAfterMs) { Abort(); return; }
                        await _socket.Send(PingMessage, _cts.Token).ConfigureAwait(Threads.Same);
                        ping = Threads.Delay(PingEveryMs, _cts.Token);
                    }
                }
                catch (Exception e) when (e is IOException || e is OperationCanceledException || e is ObjectDisposedException)
                {
                    Abort(); // the receive loop then ends too
                }
            }

            public Task SayGoodbye() => _socket.Close();

            public void Abort()
            {
                try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            }

            public void Dispose()
            {
                Abort();
                _socket.Dispose();
                _cts.Dispose();
            }
        }
    }
}
