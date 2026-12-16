using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Pantheon.Common;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Server;

/// <summary>Limits for one game socket. A bad or broken client must not be able to hurt the others.</summary>
public sealed class SocketLimits
{
    /// <summary>Time to send a valid join after connecting.</summary>
    public int HandshakeMs = 10000;
    /// <summary>Closed after this long without any message. Clients send a ping every 20 s.</summary>
    public int IdleMs = 90000;
    /// <summary>Closed if one message can't be delivered in this time.</summary>
    public int SendMs = 15000;
    public int MaxMessageBytes = 8 * 1024;
    public double MessagesPerSecond = 30;
    public int MessageBurst = 120;
    /// <summary>A client that reads slower than the game writes is closed when its queue is this long. A fight's log is
    /// some 100 KB and a state 4 KB, so this is several rounds; on reconnecting it gets a fresh snapshot instead.</summary>
    public int MaxQueuedMessages = 512;
    public int MaxQueuedChars = 8 * 1024 * 1024;

    public int MaxConnections = 256;
    public int MaxConnectionsPerAddress = 16;
    /// <summary>New connections from one address: this many at once, then <see cref="ConnectsPerSecond"/>.</summary>
    public int ConnectBurst = 40;
    public int ConnectsPerSecond = 5;
}

/// <summary>What a joined socket talks to.</summary>
public interface IGameSeat
{
    void Receive(string json);
    void Leave();
}

/// <summary>
/// One client's WebSocket: reads and checks messages, answers pings, and sends from a bounded queue with one writer, so
/// sends never overlap and <see cref="Send"/> never blocks the game.
/// </summary>
public sealed class GameSocket
{
    /// <summary>Handles the first message. Returns the seat; or null after calling <see cref="Close"/> to end the connection,
    /// or without it to let the client try again.</summary>
    public delegate IGameSeat? Joiner(ClientMessage join, GameSocket socket);

    private static readonly string PongMessage = new JsonWriter().Obj().Prop("type", MessageTypes.Pong).End().ToString();

    private readonly WebSocket _socket;
    private readonly SocketLimits _limits;
    private readonly ILogger _log;
    private readonly Channel<string> _outbox;
    private readonly CancellationTokenSource _abort;
    private readonly object _closeLock = new();
    private int _queuedChars;
    private readonly long _opened = Environment.TickCount64;
    private long _lastHeard = Environment.TickCount64;
    private volatile bool _joined;
    private volatile bool _dropQueue;
    private volatile int _closeCode;
    private string _closeReason = "";

    public GameSocket(WebSocket socket, SocketLimits limits, ILogger log, CancellationToken ct)
    {
        _socket = socket;
        _limits = limits;
        _log = log;
        _outbox = Channel.CreateBounded<string>(new BoundedChannelOptions(limits.MaxQueuedMessages) { SingleReader = true });
        _abort = CancellationTokenSource.CreateLinkedTokenSource(ct);
    }

    /// <summary>Queues a message. Never blocks; a client whose queue is full is disconnected.</summary>
    public void Send(string message)
    {
        if (_closeCode != 0) return;
        if (Interlocked.Add(ref _queuedChars, message.Length) > _limits.MaxQueuedChars || !_outbox.Writer.TryWrite(message))
            Close(CloseCodes.TooSlow, "too slow", dropQueue: true);
    }

    /// <summary>Ends the connection after sending what is queued (unless <paramref name="dropQueue"/>). The first call counts.</summary>
    public void Close(int code, string reason, bool dropQueue = false)
    {
        lock (_closeLock)
        {
            if (_closeCode != 0) return;
            _closeReason = reason;
            _dropQueue = dropQueue;
            _closeCode = code;
            _outbox.Writer.TryComplete();
            // A client that never answers the close, or doesn't take the rest of its queue, is cut off.
            _abort.CancelAfter(dropQueue ? 2000 : _limits.SendMs);
        }
        if (_joined && code != CloseCodes.Finished) _log.LogInformation("socket closed by server: {Reason}", reason);
    }

    /// <summary>Runs the connection until it ends.</summary>
    public async Task Run(Joiner joiner)
    {
        using var deadlines = new Timer(_ => CheckDeadlines(), null, 1000, 1000);
        var writing = Task.Run(WriteLoop);
        IGameSeat? seat = null;
        try
        {
            var buffer = new byte[_limits.MaxMessageBytes];
            var bucket = new TokenBucket(_limits.MessagesPerSecond, _limits.MessageBurst, Environment.TickCount64);
            while (await ReadMessage(buffer) is { } text)
            {
                if (_closeCode != 0) continue; // only waiting for the client's side of the close
                long now = Environment.TickCount64;
                Volatile.Write(ref _lastHeard, now);
                if (!bucket.TryTake(now)) { Close(CloseCodes.RateLimited, "too many messages", dropQueue: true); continue; }

                var message = ClientMessage.TryParse(text);
                if (message?.Type == MessageTypes.Ping) { Send(PongMessage); continue; }
                if (seat != null) { seat.Receive(text); continue; }
                if (message == null || message.Type != MessageTypes.Join)
                {
                    Send(ServerMessages.Error("First message must be {\"type\":\"join\",\"name\":\"...\"}"));
                    continue;
                }
                seat = joiner(message, this);
                if (seat != null) _joined = true;
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (Exception e)
        {
            // A bug in handling one message ends this connection, not the match.
            _log.LogError(e, "message handling failed");
            Close(1011, "internal error", dropQueue: true);
        }
        finally
        {
            seat?.Leave();
            Close(CloseCodes.Finished, "bye");
            await writing;
            if (_socket.State != WebSocketState.Closed) _socket.Abort(); // after a clean close this would cut off the last bytes
            _abort.Dispose();
        }
    }

    private void CheckDeadlines()
    {
        long now = Environment.TickCount64;
        if (!_joined && now - _opened > _limits.HandshakeMs) Close(CloseCodes.BadJoin, "no join");
        else if (now - Volatile.Read(ref _lastHeard) > _limits.IdleMs) Close(CloseCodes.Idle, "idle");
    }

    private async Task WriteLoop()
    {
        try
        {
            while (!_dropQueue && await _outbox.Reader.WaitToReadAsync(_abort.Token))
                while (!_dropQueue && _outbox.Reader.TryRead(out var message))
                {
                    Interlocked.Add(ref _queuedChars, -message.Length);
                    await WithTimeout(ct => _socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, ct));
                }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        Close(CloseCodes.GoingAway, "connection lost", dropQueue: true); // does nothing unless sending has just failed
        try
        {
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await WithTimeout(ct => _socket.CloseOutputAsync((WebSocketCloseStatus)_closeCode, _closeReason, ct));
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
    }

    private async Task WithTimeout(Func<CancellationToken, Task> send)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token);
        timeout.CancelAfter(_limits.SendMs);
        try { await send(timeout.Token); }
        catch (OperationCanceledException) { Close(CloseCodes.TooSlow, "send timed out", dropQueue: true); throw; }
    }

    /// <summary>One text message, or null when the socket closes.</summary>
    private async Task<string?> ReadMessage(byte[] buffer)
    {
        int length = 0;
        while (true)
        {
            var result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), _abort.Token);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            length += result.Count;
            if (result.EndOfMessage) return result.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(buffer, 0, length) : "";
            if (length < buffer.Length) continue;
            Close((int)WebSocketCloseStatus.MessageTooBig, "message too big", dropQueue: true);
            length = 0; // throw away the rest, until the client answers the close
        }
    }
}
