using System;
using System.Threading;
using System.Threading.Tasks;

namespace Pantheon.Client.Net
{
    /// <summary>
    /// Where network work runs. On a PC that is the thread pool. A browser gives the game one thread and no timers, so there
    /// everything stays on the main thread and waits frame by frame. Network code therefore uses only this for
    /// <c>Task.Run</c>, <c>Task.Delay</c> and <c>ConfigureAwait</c>, and no SemaphoreSlim, CancelAfter or HttpClient of its own.
    /// </summary>
    public static class Threads
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        /// <summary>For ConfigureAwait: whether to come back to the thread that waited.</summary>
        public const bool Same = true;

        /// <summary>Something to wait for that another place sets. Whoever waits goes on at once: "asynchronously" would mean
        /// the thread pool, which a browser doesn't have, and the waiting would never end.</summary>
        public static TaskCompletionSource<bool> NewSignal() => new TaskCompletionSource<bool>();

        public static Task Run(Func<Task> work) => work();
        public static Task<T> Run<T>(Func<Task<T>> work) => work();

        public static async Task Delay(int ms, CancellationToken ct = default(CancellationToken))
        {
            double end = UnityEngine.Time.realtimeSinceStartupAsDouble + ms / 1000.0;
            while (UnityEngine.Time.realtimeSinceStartupAsDouble < end)
            {
                ct.ThrowIfCancellationRequested();
                await UnityEngine.Awaitable.NextFrameAsync();
            }
            ct.ThrowIfCancellationRequested();
        }
#else
        /// <summary>For ConfigureAwait: whether to come back to the thread that waited.</summary>
        public const bool Same = false;

        /// <summary>Something to wait for that another place sets. Setting it never runs the waiting code itself.</summary>
        public static TaskCompletionSource<bool> NewSignal() => new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        public static Task Run(Func<Task> work) => Task.Run(work);
        public static Task<T> Run<T>(Func<Task<T>> work) => Task.Run(work);
        public static Task Delay(int ms, CancellationToken ct = default(CancellationToken)) => Task.Delay(ms, ct);
#endif
    }
}
