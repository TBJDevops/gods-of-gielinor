using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Pantheon.Client.Net
{
    /// <summary>One WebSocket for text messages. One caller may send and one receive at a time. Whatever goes wrong comes as an
    /// IOException; cancelling as an OperationCanceledException.</summary>
    public interface ISocket : IDisposable
    {
        Task Connect(Uri uri, int timeoutMs, CancellationToken ct);
        Task Send(string text, CancellationToken ct);
        /// <summary>The next message, or null when the other side has closed the socket (see <see cref="CloseCode"/>).</summary>
        Task<string> Receive(CancellationToken ct);
        /// <summary>Why it was closed, or 0.</summary>
        int CloseCode { get; }
        /// <summary>Says goodbye. Takes a second at most and never throws.</summary>
        Task Close();
    }

    public static class Sockets
    {
        public const int MaxMessageBytes = 16 * 1024 * 1024;

        public static ISocket Create() =>
#if UNITY_WEBGL && !UNITY_EDITOR
            new BrowserSocket();
#else
            new SystemSocket();
#endif
    }

    public sealed class SystemSocket : ISocket
    {
        private readonly ClientWebSocket _socket = new ClientWebSocket();
        private readonly byte[] _buffer = new byte[1 << 16];
        private readonly MemoryStream _message = new MemoryStream();

        public int CloseCode => _socket.CloseStatus.HasValue ? (int)_socket.CloseStatus.Value : 0;

        private static bool IsBroken(Exception e) => e is WebSocketException || e is ObjectDisposedException || e is InvalidOperationException;

        public async Task Connect(Uri uri, int timeoutMs, CancellationToken ct)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(timeoutMs);
                try { await _socket.ConnectAsync(uri, timeout.Token).ConfigureAwait(false); }
                catch (Exception e) when (IsBroken(e)) { throw new IOException("can't connect", e); }
            }
        }

        public async Task Send(string text, CancellationToken ct)
        {
            try { await _socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, ct).ConfigureAwait(false); }
            catch (Exception e) when (IsBroken(e)) { throw new IOException("can't send", e); }
        }

        public async Task<string> Receive(CancellationToken ct)
        {
            _message.SetLength(0);
            while (true)
            {
                WebSocketReceiveResult part;
                try { part = await _socket.ReceiveAsync(new ArraySegment<byte>(_buffer), ct).ConfigureAwait(false); }
                catch (Exception e) when (IsBroken(e)) { throw new IOException("the connection broke", e); }
                if (part.MessageType == WebSocketMessageType.Close) { await Close().ConfigureAwait(false); return null; }
                _message.Write(_buffer, 0, part.Count);
                if (_message.Length > Sockets.MaxMessageBytes) throw new IOException("message too big");
                if (part.EndOfMessage) return Encoding.UTF8.GetString(_message.GetBuffer(), 0, (int)_message.Length);
            }
        }

        public async Task Close()
        {
            try
            {
                using (var timeout = new CancellationTokenSource(1000))
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (IsBroken(e) || e is OperationCanceledException || e is IOException) { }
        }

        public void Dispose() => _socket.Dispose();
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    /// <summary>The browser's own WebSocket (Plugins/WebGL/sockets.jslib), looked at once a frame.</summary>
    public sealed class BrowserSocket : ISocket
    {
        [DllImport("__Internal")] private static extern int PantheonSocketOpen(string url);
        /// <summary>0 connecting, 1 open, 2 closed.</summary>
        [DllImport("__Internal")] private static extern int PantheonSocketState(int id);
        [DllImport("__Internal")] private static extern int PantheonSocketCode(int id);
        [DllImport("__Internal")] private static extern void PantheonSocketSend(int id, string text);
        /// <summary>Bytes of the next message including the closing zero, or 0 if there is none.</summary>
        [DllImport("__Internal")] private static extern int PantheonSocketNext(int id);
        [DllImport("__Internal")] private static extern void PantheonSocketRead(int id, byte[] buffer, int size);
        [DllImport("__Internal")] private static extern void PantheonSocketClose(int id);

        private int _id;

        public int CloseCode { get; private set; }

        public async Task Connect(Uri uri, int timeoutMs, CancellationToken ct)
        {
            _id = PantheonSocketOpen(uri.AbsoluteUri);
            double end = UnityEngine.Time.realtimeSinceStartupAsDouble + timeoutMs / 1000.0;
            while (PantheonSocketState(_id) == 0)
            {
                ct.ThrowIfCancellationRequested();
                if (UnityEngine.Time.realtimeSinceStartupAsDouble > end) throw new IOException("can't connect");
                await UnityEngine.Awaitable.NextFrameAsync();
            }
            if (PantheonSocketState(_id) != 1) throw new IOException("can't connect");
        }

        public Task Send(string text, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (PantheonSocketState(_id) != 1) throw new IOException("can't send");
            PantheonSocketSend(_id, text);
            return Task.CompletedTask;
        }

        public async Task<string> Receive(CancellationToken ct)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int size = PantheonSocketNext(_id);
                if (size > 0)
                {
                    var bytes = new byte[size];
                    PantheonSocketRead(_id, bytes, size);
                    return Encoding.UTF8.GetString(bytes, 0, size - 1);
                }
                if (PantheonSocketState(_id) == 2)
                {
                    CloseCode = PantheonSocketCode(_id);
                    if (CloseCode == 1006) throw new IOException("the connection broke"); // the browser's word for "just gone"
                    return null;
                }
                await UnityEngine.Awaitable.NextFrameAsync();
            }
        }

        public Task Close()
        {
            if (_id != 0) PantheonSocketClose(_id);
            return Task.CompletedTask;
        }

        public void Dispose() => Close();
    }
#endif
}
