using System;

namespace Pantheon.Client.Net
{
    /// <summary>
    /// A link to a lobby. The client only sends intents and reads server messages; it never computes results.
    /// Messages are read on the main thread with <see cref="TryReceive"/>.
    /// </summary>
    public interface IConnection : IDisposable
    {
        void Send(string json);
        bool TryReceive(out string json);
        /// <summary>Called every frame on the main thread.</summary>
        void Update();
        bool IsClosed { get; }
        string CloseReason { get; }
    }
}
