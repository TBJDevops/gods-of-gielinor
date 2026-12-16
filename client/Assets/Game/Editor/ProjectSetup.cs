using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Pantheon.Client.EditorTools
{
    /// <summary>
    /// One-click (or batch mode) project setup, so the project can be rebuilt from scripts instead of hand-made assets:
    ///   Unity.exe -batchmode -quit -projectPath client -executeMethod Pantheon.Client.EditorTools.ProjectSetup.Run
    ///   Unity.exe -batchmode -quit -projectPath client -executeMethod Pantheon.Client.EditorTools.ProjectSetup.BuildWindows
    /// </summary>
    public static class ProjectSetup
    {
        private const string Settings = "Assets/Settings";
        private const string GameResources = "Assets/Game/Resources";
        private const string BootScene = "Assets/Scenes/Boot.unity";

        [MenuItem("Pantheon/Set Up Project")]
        public static void Run()
        {
            Directory.CreateDirectory(Settings);
            Directory.CreateDirectory(GameResources);
            Directory.CreateDirectory("Assets/Scenes");

            // URP: a pipeline asset with one Universal renderer, used by every quality level.
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"{Settings}/PantheonURP.asset");
            if (urp == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, $"{Settings}/PantheonRenderer.asset");
                urp = UniversalRenderPipelineAsset.Create(renderer);
                urp.shadowDistance = 30f;
                AssetDatabase.CreateAsset(urp, $"{Settings}/PantheonURP.asset");
            }
            Quality(urp);
            GraphicsSettings.defaultRenderPipeline = urp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }

            // Shared materials, kept in Resources so builds include their shaders.
            MakeMaterial("PantheonLit", "Universal Render Pipeline/Lit");
            MakeMaterial("PantheonUnlit", "Universal Render Pipeline/Unlit");

            // Boot scene: one GameObject; everything else is built in code.
            if (!File.Exists(BootScene))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Boot").AddComponent<Boot>();
                EditorSceneManager.SaveScene(scene, BootScene);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BootScene, true) };

            PlayerSettings.productName = "Gods of Gielinor";
            PlayerSettings.companyName = "Pantheon";
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Resources/Icon.png") }, IconKind.Any);
            var server = File.Exists("../deploy/release.json") ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText("../deploy/release.json"), "\"server\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value : "";
            File.WriteAllText("Assets/Game/Resources/server.txt", server);
            AssetDatabase.ImportAsset("Assets/Game/Resources/server.txt");
            if (File.Exists("../VERSION")) PlayerSettings.bundleVersion = File.ReadAllText("../VERSION").Trim();
            PlayerSettings.runInBackground = true; // keep simulating time and playback when unfocused
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[setup] Pantheon project set up");
        }

        /// <summary>Anti-aliasing, sharp shadows over the whole board, post-processing and soft contact shadows.</summary>
        private static void Quality(UniversalRenderPipelineAsset urp)
        {
            urp.msaaSampleCount = 4;
            urp.supportsHDR = true;
            urp.shadowDistance = 60f;
            urp.mainLightShadowmapResolution = 4096;
            var soft = new SerializedObject(urp);
            soft.FindProperty("m_SoftShadowsSupported").boolValue = true; // can't be set from code
            soft.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"{Settings}/PantheonRenderer.asset");
            data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if (data.postProcessData == null) Debug.LogError("[setup] URP's PostProcessData not found: no glow");
            if (!data.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().Any())
            {
                var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ao.name = "Contact shadows";
                AssetDatabase.AddObjectToAsset(ao, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ao, out _, out long id);
                var list = new SerializedObject(data);
                var features = list.FindProperty("m_RendererFeatures");
                features.arraySize = 1;
                features.GetArrayElementAtIndex(0).objectReferenceValue = ao;
                var map = list.FindProperty("m_RendererFeatureMap");
                map.arraySize = 1;
                map.GetArrayElementAtIndex(0).longValue = id;
                list.ApplyModifiedPropertiesWithoutUndo();
            }
            var feature = data.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().First();
            var so = new SerializedObject(feature);
            so.FindProperty("m_Settings.AfterOpaque").boolValue = false; // Osrs.shader uses it, so sunlit and glowing parts stay bright
            so.FindProperty("m_Settings.Source").enumValueIndex = 0; // from depth
            so.FindProperty("m_Settings.Intensity").floatValue = 1.6f;
            so.FindProperty("m_Settings.Radius").floatValue = 0.35f;
            so.FindProperty("m_Settings.Falloff").floatValue = 80f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
        }

        private static void MakeMaterial(string name, string shaderName)
        {
            var path = $"{GameResources}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError($"[setup] Shader '{shaderName}' not found (is URP installed?)"); return; }
            AssetDatabase.CreateAsset(new Material(shader), path);
        }

        /// <summary>Compresses the exported models in the build: they are mostly animation frames and shrink to a quarter.</summary>
        private static void Pack(string folder)
        {
            if (!Directory.Exists(folder)) return;
            long before = 0, after = 0;
            System.Threading.Tasks.Parallel.ForEach(Directory.GetFiles(folder, "*.g*", SearchOption.AllDirectories).Where(f => f.EndsWith(".gnpc") || f.EndsWith(".garena") || f.EndsWith(".gtex")), path =>
            {
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length > 2 && bytes[0] == 0x1f && bytes[1] == 0x8b) return;
                using (var file = File.Create(path))
                using (var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionLevel.Optimal)) zip.Write(bytes, 0, bytes.Length);
                System.Threading.Interlocked.Add(ref before, bytes.Length);
                System.Threading.Interlocked.Add(ref after, new FileInfo(path).Length);
            });
            Debug.Log($"[setup] Models packed: {before >> 20} MB to {after >> 20} MB");
        }

        [MenuItem("Pantheon/Build Windows")]
        public static void BuildWindows()
        {
            Run();
            // -build-out: another folder, for when the usual one is in use because somebody is playing.
            var args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-build-out");
            var folder = at >= 0 ? args[at + 1] : "Builds/Windows";
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = folder + "/GodsOfGielinor.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[setup] Build {report.summary.result}: {report.summary.totalErrors} errors, {report.summary.totalSize / (1024 * 1024)} MB");
            if (report.summary.result == BuildResult.Succeeded) 
            {
                Pack(folder + "/GodsOfGielinor_Data/StreamingAssets/osrs");
                foreach (var d in Directory.GetDirectories(folder, "*_*"))
                    if (d.EndsWith("_DoNotShip") || d.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame")) Directory.Delete(d, true);
            }
            if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
