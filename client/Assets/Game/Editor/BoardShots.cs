using System;
using System.IO;
using System.Linq;
using Pantheon.Client.Osrs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Pantheon.Client.EditorTools
{
    /// <summary>
    /// Pictures of boards from the game's camera, without a build: for placing them (ArenaView.Sites). Yellow is the playing area.
    ///   Unity.exe -batchmode -quit -projectPath client -executeMethod Pantheon.Client.EditorTools.BoardShots.Run -boards kbd_lair,fight_caves -out C:/somewhere
    /// </summary>
    public static class BoardShots
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            var folder = Arg("-out") ?? "Logs/boards";
            Directory.CreateDirectory(folder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; // as in GameClient
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            var view = new GameObject("Arena").AddComponent<ArenaView>();
            var floor = ArenaView.PlayingArea;
            foreach (var (from, to) in new[]
            {
                (new Vector2(floor.xMin, floor.yMin), new Vector2(floor.xMax, floor.yMin)), (new Vector2(floor.xMax, floor.yMin), new Vector2(floor.xMax, floor.yMax)),
                (new Vector2(floor.xMax, floor.yMax), new Vector2(floor.xMin, floor.yMax)), (new Vector2(floor.xMin, floor.yMax), new Vector2(floor.xMin, floor.yMin)),
            })
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                var mid = (from + to) / 2;
                bar.position = new Vector3(mid.x, 0.06f, mid.y);
                bar.localScale = new Vector3(Mathf.Abs(to.x - from.x) + 0.06f, 0.02f, Mathf.Abs(to.y - from.y) + 0.06f);
                bar.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.yellow };
            }
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            foreach (var id in (Arg("-boards") ?? "duel_arena").Split(','))
            {
                view.Show(id);
                foreach (var (name, zoom, fight) in new[] { ("far", Board.CameraRig.Far, 0f), ("fight", 1f, 1f), ("near", Board.CameraRig.Near, 0f) })
                {
                    Board.CameraRig.Frame(cam, zoom, fight);
                    cam.Render();
                    Save(rt, folder + "/" + id + "_" + name + ".png");
                }
                cam.orthographic = true; // and from above, north up
                cam.orthographicSize = 26;
                cam.transform.SetPositionAndRotation(new Vector3(0, 60, 6), Quaternion.Euler(90, 0, 0));
                cam.Render();
                Save(rt, folder + "/" + id + "_above.png");
                cam.orthographic = false;
            }
        }

        private static void Save(RenderTexture rt, string path)
        {
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }
    }
}
