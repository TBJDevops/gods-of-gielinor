using System;
using System.IO;
using Pantheon.Client.Board;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Pantheon.Client.State
{
    /// <summary>Choices about this computer: interface size, graphics, shake. Kept in settings.json, apart from the profile,
    /// because they stay here when profiles move to a server. Window size and full screen are remembered by Unity itself.</summary>
    public sealed class Settings
    {
        public static readonly int[] UiScales = { 80, 90, 100, 110, 120, 130 };
        public static readonly string[] Qualities = { "Low", "Medium", "High" };
        public static readonly int[] Shakes = { 0, 50, 100 };

        /// <summary>Interface size in percent.</summary>
        public int UiScale { get; private set; } = Application.isMobilePlatform ? 130 : 100;
        /// <summary>Index in <see cref="Qualities"/>.</summary>
        public int Quality { get; private set; } = Application.isMobilePlatform ? 0 : Application.platform == RuntimePlatform.WebGLPlayer ? 1 : 2;
        /// <summary>Screen shake in percent.</summary>
        public int Shake { get; private set; } = 100;
        public static readonly int[] Volumes = { 0, 25, 50, 75, 100 };
        /// <summary>How loud the music and the sounds are, in percent.</summary>
        public int Music { get; private set; } = 50;
        public int Effects { get; private set; } = 50;
        /// <summary>The address of the platform for online play.</summary>
        public string Server { get; private set; }

        public event Action Changed;

        private readonly string _path, _default;

        /// <param name="path">Where to save, or null to keep them in memory (test runs).</param>
        public Settings(string path, string defaultServer)
        {
            _path = path;
            Server = _default = defaultServer;
            if (path == null || !File.Exists(path)) return;
            try
            {
                var o = J.Parse(File.ReadAllText(path));
                UiScale = Mathf.Clamp(J.Int(o, "ui_scale", UiScale), 60, 160);
                Quality = Mathf.Clamp(J.Int(o, "quality", Quality), 0, Qualities.Length - 1);
                Shake = Mathf.Clamp(J.Int(o, "shake", Shake), 0, 100);
                Music = Mathf.Clamp(J.Int(o, "music", Music), 0, 100);
                Effects = Mathf.Clamp(J.Int(o, "effects", Effects), 0, 100);
                // Only a choice of the player's own is kept, so that a later build can bring another address.
                if (J.Str(o, "server") != "http://127.0.0.1:5100") Server = Address(J.Str(o, "server")) ?? Server;
            }
            catch (Exception e) { Debug.LogError("Settings: " + e.Message); }
        }

        public void SetUiScale(int v) { UiScale = v; Done(); }
        public void SetQuality(int v) { Quality = v; Done(); }
        public void SetShake(int v) { Shake = v; Done(); }
        public void SetMusic(int v) { Music = v; Done(); }
        public void SetEffects(int v) { Effects = v; Done(); }
        public void SetServer(string v) { if (v == Server) return; Server = v; Done(); }

        /// <summary>Tidies up a typed address. Null if it can't be one: https, or http on this computer only.</summary>
        public static string Address(string typed)
        {
            typed = (typed ?? "").Trim().Trim('"', '\'', '<', '>', '.', ',').TrimEnd('/'); // as copied from a message
            if (typed.IndexOfAny(new[] { ' ', '\n', '\r', '\t' }) >= 0) return null;
            if (typed.Length == 0) return null;
            if (!typed.Contains("://")) typed = (typed.StartsWith("localhost") || typed.StartsWith("127.") ? "http://" : "https://") + typed;
            return Uri.TryCreate(typed, UriKind.Absolute, out var u) && u.Host.Length > 0 && (u.Scheme == "https" || u.Scheme == "http" && u.IsLoopback) ? typed : null;
        }

        private void Done()
        {
            Apply();
            Changed?.Invoke();
            if (_path == null) return;
            try
            {
                var w = new JsonWriter().Obj().Prop("ui_scale", UiScale).Prop("quality", Quality).Prop("shake", Shake).Prop("music", Music).Prop("effects", Effects);
                if (Server != _default) w.Prop("server", Server);
                Files.Save(_path, w.End().ToString());
            }
            catch (IOException e) { Debug.LogError("Settings not saved: " + e.Message); }
        }

        /// <summary>Puts the choices into effect (the interface size is read by the HUD).</summary>
        public void Apply()
        {
            CameraRig.ShakeScale = Shake / 100f;
            Audio.Sound.SetVolumes(Music, Effects);
            CameraRig.SetGlow(Quality > 0);
            Osrs.BoardLights.Set(few: Quality == 0);
            if (Application.isEditor) return; // the next lines would change the project's own asset
            if (!(QualitySettings.renderPipeline is UniversalRenderPipelineAsset urp)) return;
            urp.msaaSampleCount = Quality == 0 ? 1 : Quality == 1 ? 2 : 4;
            urp.renderScale = Quality == 0 ? 0.75f : 1f;
            urp.shadowDistance = Quality == 0 ? 0f : 60f;
            urp.mainLightShadowmapResolution = Quality == 1 ? 2048 : 4096;
            foreach (var data in urp.rendererDataList)
                if (data != null)
                    foreach (var feature in data.rendererFeatures)
                        if (feature != null) feature.SetActive(Quality == 2); // contact shadows
        }
    }
}
