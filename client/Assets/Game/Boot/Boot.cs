using UnityEngine;

namespace Pantheon.Client
{
    /// <summary>
    /// Put on one GameObject in the Boot scene. Creates the game client (and the autopilot when -autoplay is passed).
    /// Everything else is built in code, so scenes hold no game state.
    /// </summary>
    public sealed class Boot : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // The page around the game (WebGLTemplates/Gielinor/index.html).
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void GacReady();
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void GacFailed();
#endif

        private void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            StartCoroutine(State.Files.Prepare(Begin, _ => GacFailed()));
#else
            Begin();
#endif
        }

        private void Begin()
        {
            var go = new GameObject("GameClient");
            go.AddComponent<GameClient>();
            if (AutoPilot.Requested) go.AddComponent<AutoPilot>();
#if UNITY_WEBGL && !UNITY_EDITOR
            GacReady();
#endif
        }
    }
}
