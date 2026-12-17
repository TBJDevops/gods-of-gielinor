using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace Pantheon.Client
{
    /// <summary>
    /// Makes sure that a closed game really ends. Unity can hang while it shuts down, for example on a thread that still has a
    /// connection open. The window is gone then, but the program stays and its files are in use, so the launcher can't update them.
    /// </summary>
    internal static class CleanExit
    {
        /// <summary>What the program returns; the autopilot sets it.</summary>
        public static int Code;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const int GraceMs = 4000;

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Watch() => Application.quitting += () =>
        {
            PlayerPrefs.Save();
            // Unity stops managed threads near the end of its shutdown, which runs the finally block too: everything is saved by then.
            new Thread(() => { try { Thread.Sleep(GraceMs); } finally { TerminateProcess(GetCurrentProcess(), (uint)Code); } }) { IsBackground = true }.Start();
        };
#endif
    }
}
